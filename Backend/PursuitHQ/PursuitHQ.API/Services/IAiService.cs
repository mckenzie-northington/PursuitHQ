namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The only place the app talks to an AI provider. Features depend on this,
    /// never on Gemini directly, so the provider can be swapped in one place.
    /// </summary>
    public interface IAiService
    {
        bool IsConfigured { get; }

        /// <summary>
        /// Plain completion, no external tools.
        ///
        /// One flat string, so the instructions and anything a student supplied
        /// share the same position. Only safe for prompts built entirely from
        /// literals in this source. Anything carrying student content should use
        /// the <see cref="AiPrompt"/> overload instead.
        /// </summary>
        Task<string> CompleteAsync(string prompt, string? model = null, CancellationToken ct = default);

        /// <summary>
        /// Completion with the instructions and the student's content kept
        /// apart: the instructions go in the provider's system position, the
        /// material goes in the content position, and the two cannot be
        /// confused for one another by wording alone.
        /// </summary>
        Task<string> CompleteAsync(AiPrompt prompt, string? model = null, CancellationToken ct = default);

        /// <summary>
        /// Completion grounded in Google Search. Returns the text plus the
        /// citations the model actually used - those carry real URLs from real
        /// search results, unlike any link the model writes into its prose.
        /// </summary>
        Task<GroundedResult> CompleteWithSearchAsync(
            string prompt, string? model = null, CancellationToken ct = default);
    }

    /// <summary>
    /// A prompt with its parts separated.
    ///
    /// <see cref="System"/> is ours and is built only from literals.
    /// <see cref="Input"/> is the student's and is always data.
    /// </summary>
    public record AiPrompt
    {
        /// <summary>
        /// The instructions. Goes in the provider's system position.
        ///
        /// Build this from literals written in this source. Interpolating
        /// anything a student supplied into it puts their text in the system
        /// position and defeats the whole point of the separation.
        /// </summary>
        public string System { get; init; } = string.Empty;

        /// <summary>
        /// Everything the student supplied: their question, their uploaded
        /// material, and the transcript so far.
        ///
        /// Callers fence each part of this with <see cref="PromptFence"/>
        /// before putting it here. Fencing is the caller's job rather than
        /// this layer's because the caller also needs the same per-request tag
        /// for the markers it asks the model to emit, and one tag per request
        /// is easier to reason about than two.
        /// </summary>
        public string Input { get; init; } = string.Empty;
    }

    public record Citation(string Url, string Title);

    public record GroundedResult(string Text, IReadOnlyList<Citation> Citations);
}
