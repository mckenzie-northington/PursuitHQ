using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Gemini implementation. The API key travels in a header, never in the
    /// query string, so it cannot leak through logs or browser history.
    /// </summary>
    public class GeminiAiService : IAiService
    {
        private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/interactions";

        private readonly HttpClient _http;
        private readonly AiOptions _options;
        private readonly ILogger<GeminiAiService> _logger;
        private readonly AiCallGate _gate;

        public GeminiAiService(
            HttpClient http, IOptions<AiOptions> options, ILogger<GeminiAiService> logger,
            AiCallGate gate)
        {
            _http = http;
            _options = options.Value;
            _logger = logger;
            _gate = gate;
        }

        public bool IsConfigured => _options.IsConfigured;

        public async Task<string> CompleteAsync(
            AiPrompt prompt, AiCallSettings settings, CancellationToken ct = default)
        {
            // Before anything is sent: no reserved credit, no call. See AiCallGate.
            _gate.EnsureOpen();

            using var json = await SendAsync(
                BuildInput(prompt), settings, ct,
                systemInstruction: prompt.System, responseSchema: prompt.ResponseSchema);

            _gate.Record(ReadUsage(json, settings.Model));

            // "incomplete" means the model stopped at max_output_tokens, which
            // counts thinking too. The text may be cut off mid-sentence or be
            // empty altogether, so it is never used - the caller refunds.
            if (IsIncomplete(json))
            {
                _logger.LogWarning(
                    "Gemini stopped at the output cap ({Cap} tokens, model {Model}); the answer was discarded.",
                    settings.MaxOutputTokens, settings.Model);

                throw new AiIncompleteException();
            }

            var text = ExtractText(json);

            if (string.IsNullOrWhiteSpace(text))
            {
                // A 200 with nothing readable in it means the response is
                // shaped differently than any of the paths ExtractText knows.
                // Logging the actual JSON is the only way to find out which.
                var raw = json.RootElement.GetRawText();

                _logger.LogWarning(
                    "Gemini returned a success with no readable text. Raw response: {Raw}",
                    raw.Length > 2000 ? raw[..2000] : raw);
            }

            return text;
        }

        /// <summary>Plain text, or text and attachments as a list of parts.</summary>
        private static object BuildInput(AiPrompt prompt)
        {
            if (prompt.Attachments.Count == 0) return prompt.Input;

            var parts = new List<object> { new { type = "text", text = prompt.Input } };

            parts.AddRange(prompt.Attachments.Select(file => (object)new
            {
                type = file.ContentType == "application/pdf" ? "document" : "image",
                // Written as base64 by the serializer, which saves holding a
                // second, larger copy of the file as text.
                data = file.Bytes,
                mime_type = file.ContentType
            }));

            return parts;
        }

        /// <summary>
        /// The interaction's status. "incomplete" is what Gemini reports when
        /// the output cap was reached before the answer finished.
        /// </summary>
        private static bool IsIncomplete(JsonDocument doc) =>
            doc.RootElement.TryGetProperty("status", out var status)
            && status.ValueKind == JsonValueKind.String
            && string.Equals(status.GetString(), "incomplete", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Token counts from interaction.usage. Output does not include
        /// thinking; both are billed at the output price.
        /// </summary>
        private static AiCallUsage ReadUsage(JsonDocument doc, string model)
        {
            long Read(JsonElement usage, string name) =>
                usage.TryGetProperty(name, out var v) && v.TryGetInt64(out var n) ? n : 0;

            if (!doc.RootElement.TryGetProperty("usage", out var u) || u.ValueKind != JsonValueKind.Object)
            {
                return new AiCallUsage(model, 0, 0, 0);
            }

            return new AiCallUsage(
                model,
                Read(u, "total_input_tokens"),
                Read(u, "total_output_tokens"),
                Read(u, "total_thought_tokens"));
        }

        /// <summary>
        /// How long to wait before each retry. Three attempts total, spread far
        /// enough apart to outlast a brief capacity spike without leaving the
        /// student staring at a spinner.
        /// </summary>
        private static readonly TimeSpan[] RetryDelays =
        {
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(5)
        };

        /// <summary>
        /// Server-side failures worth retrying. A shared model gets busy, and
        /// the same request a few seconds later usually succeeds.
        ///
        /// 429 is deliberately NOT in this list. That is a quota, not a blip -
        /// retrying it just burns time before failing with the same message.
        /// </summary>
        private static bool IsTransient(int status) =>
            status is 500 or 502 or 503 or 504;

        private async Task<JsonDocument> SendAsync(
            object prompt, AiCallSettings settings, CancellationToken ct,
            string? systemInstruction = null, object? responseSchema = null)
        {
            if (!IsConfigured)
            {
                throw new InvalidOperationException(
                    "AI is not configured. Run: dotnet user-secrets set \"Ai:ApiKey\" \"<your Gemini key>\"");
            }

            var payload = new Dictionary<string, object?>
            {
                ["model"] = settings.Model,

                // The output cap and the thinking level, set on every call.
                // Without a cap one request can produce up to the model's
                // maximum (65,536 tokens) and bill for all of it. Thinking
                // counts toward the cap, so it is pinned explicitly rather
                // than left to a default that could use the whole budget
                // thinking and return nothing.
                ["generation_config"] = new Dictionary<string, object>
                {
                    ["max_output_tokens"] = settings.MaxOutputTokens,
                    ["thinking_level"] = settings.ThinkingLevel
                }
            };

            // The separation that makes prompt injection survivable.
            //
            // "system_instruction" is where the provider puts our rules, and
            // nothing a student typed is ever placed here. Their text goes in
            // "input", which the model treats as the thing being discussed
            // rather than as the rules for discussing it. When these shared one
            // flat string, the only thing distinguishing instruction from
            // content was wording - and wording is exactly what an attacker
            // controls.
            if (!string.IsNullOrWhiteSpace(systemInstruction))
            {
                payload["system_instruction"] = systemInstruction;
            }

            payload["input"] = prompt;

            // Structured output: the answer comes back as JSON text matching
            // this schema. Top level in the Interactions API, not inside
            // generation_config.
            if (responseSchema is not null)
            {
                payload["response_format"] = new Dictionary<string, object>
                {
                    ["type"] = "text",
                    ["mime_type"] = "application/json",
                    ["schema"] = responseSchema
                };
            }

            var serialized = JsonSerializer.SerializeToUtf8Bytes(payload);

            for (var attempt = 0; ; attempt++)
            {
                // A request message cannot be sent twice, so each attempt
                // builds its own.
                using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
                {
                    Content = new ByteArrayContent(serialized)
                    {
                        Headers = { ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" } }
                    }
                };

                request.Headers.Add("x-goog-api-key", _options.ApiKey);

                using var response = await _http.SendAsync(request, ct);
                var body = await response.Content.ReadAsStringAsync(ct);

                if (response.IsSuccessStatusCode) return JsonDocument.Parse(body);

                var status = (int)response.StatusCode;

                _logger.LogWarning("Gemini returned {Status} on attempt {Attempt}: {Body}",
                    status, attempt + 1, body.Length > 500 ? body[..500] : body);

                // Gemini explains itself in the response body - quota exceeded,
                // model overloaded, bad key. Passing that through beats a
                // generic message that leaves you guessing.
                var detail = ExtractApiError(body);

                if (IsTransient(status) && attempt < RetryDelays.Length)
                {
                    await Task.Delay(RetryDelays[attempt], ct);
                    continue;
                }

                if (status == 429)
                {
                    // The detail goes to the log, not to the student.
                    //
                    // This is the one failure a student will actually meet once
                    // a daily quota is set on the provider, and "Gemini rate
                    // limit or quota: RESOURCE_EXHAUSTED ..." tells them nothing
                    // they can act on while naming a service they did not know
                    // was involved. What they need to know is that it is not
                    // their fault and roughly when to come back.
                    _logger.LogWarning("Gemini rate limit or quota reached: {Detail}", detail);

                    throw new HttpRequestException(
                        "The AI features have hit their limit for now. Nothing is wrong with what "
                        + "you sent - try again in a few minutes, or tomorrow if the day's "
                        + "allowance has been used up. Everything else in PursuitHQ still works.");
                }

                if (IsTransient(status))
                {
                    // Said plainly, because there is nothing wrong with the
                    // request and nothing for the student to fix.
                    throw new HttpRequestException(
                        "Gemini is busy right now and did not answer after "
                        + $"{RetryDelays.Length + 1} tries. This is temporary - wait a minute and "
                        + $"try again. (It said: {detail})");
                }

                throw new HttpRequestException($"Gemini returned {status}: {detail}");
            }
        }

        /// <summary>Pulls the human-readable message out of an API error body.</summary>
        private static string ExtractApiError(string body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);

                if (doc.RootElement.TryGetProperty("error", out var error))
                {
                    var message = error.TryGetProperty("message", out var m)
                        ? m.GetString()
                        : null;

                    var status = error.TryGetProperty("status", out var st)
                        ? st.GetString()
                        : null;

                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        return status is null ? message! : $"{message} ({status})";
                    }
                }
            }
            catch (JsonException)
            {
                // Not JSON - fall through to the raw text.
            }

            return body.Length > 300 ? body[..300] : body;
        }

        /// <summary>
        /// Pulls the model's text out of the response. The shape varies a
        /// little between API versions, so several known locations are tried
        /// before giving up.
        /// </summary>
        private static string ExtractText(JsonDocument doc)
        {
            var root = doc.RootElement;

            if (root.TryGetProperty("output_text", out var direct) &&
                direct.ValueKind == JsonValueKind.String)
            {
                return direct.GetString() ?? string.Empty;
            }

            var sb = new StringBuilder();

            if (root.TryGetProperty("output", out var output) &&
                output.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in output.EnumerateArray())
                {
                    if (!item.TryGetProperty("content", out var content)) continue;
                    if (content.ValueKind != JsonValueKind.Array) continue;

                    foreach (var part in content.EnumerateArray())
                    {
                        if (part.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                        {
                            sb.Append(t.GetString());
                        }
                    }
                }
            }

            if (sb.Length > 0) return sb.ToString();

            // Older candidates/parts shape.
            if (root.TryGetProperty("candidates", out var candidates) &&
                candidates.ValueKind == JsonValueKind.Array)
            {
                foreach (var candidate in candidates.EnumerateArray())
                {
                    if (!candidate.TryGetProperty("content", out var content)) continue;
                    if (!content.TryGetProperty("parts", out var parts)) continue;

                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.TryGetProperty("text", out var t))
                        {
                            sb.Append(t.GetString());
                        }
                    }
                }
            }

            if (sb.Length > 0) return sb.ToString();

            // Last resort: walk the whole document and take every "text"
            // string in it. The known shapes above are cheap and precise;
            // this catches a response layout that has changed since they were
            // written, which is better than showing the student nothing.
            CollectText(root, sb);

            return sb.ToString();
        }

        private static void CollectText(JsonElement el, StringBuilder sb)
        {
            switch (el.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var prop in el.EnumerateObject())
                    {
                        if (prop.NameEquals("text") && prop.Value.ValueKind == JsonValueKind.String)
                        {
                            sb.Append(prop.Value.GetString());
                        }
                        else
                        {
                            CollectText(prop.Value, sb);
                        }
                    }
                    break;

                case JsonValueKind.Array:
                    foreach (var item in el.EnumerateArray()) CollectText(item, sb);
                    break;
            }
        }
    }
}
