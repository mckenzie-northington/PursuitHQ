namespace PursuitHQ.API.Services
{
    /// <summary>
    /// How to reach Gemini. What to ask it for - models, output caps and the
    /// limits on each student - lives in the "Plans" section (PlanOptions),
    /// so all of that is in one place.
    /// </summary>
    public class AiOptions
    {
        public const string SectionName = "Ai";

        /// <summary>Gemini API key from Google AI Studio. Server-side only.</summary>
        public string ApiKey { get; set; } = string.Empty;

        public int TimeoutSeconds { get; set; } = 60;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
    }
}
