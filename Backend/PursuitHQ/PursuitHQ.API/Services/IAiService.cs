namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The only place the app talks to an AI provider. Features depend on this,
    /// never on Gemini directly, so the provider can be swapped in one place.
    ///
    /// Every call is metered: the implementation refuses to run unless the
    /// request holds a credit reserved through IEntitlementService (see
    /// AiCallGate). A new feature cannot reach the model without going through
    /// the limits.
    /// </summary>
    public interface IAiService
    {
        bool IsConfigured { get; }

        /// <summary>
        /// Completion with the instructions and the student's content kept
        /// apart: the instructions go in the provider's system position, the
        /// material goes in the content position, and the two cannot be
        /// confused for one another by wording alone.
        ///
        /// Throws <see cref="AiIncompleteException"/> when the model stopped
        /// at the output cap, because a cut-off answer is not a usable one and
        /// the student must not be charged for it.
        /// </summary>
        Task<string> CompleteAsync(AiPrompt prompt, AiCallSettings settings, CancellationToken ct = default);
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

        /// <summary>
        /// Pictures and PDFs to read along with <see cref="Input"/>. As much the
        /// student's content as the text is: a photo can have instructions
        /// written in it, so the system half must say they are not to be
        /// followed.
        /// </summary>
        public IReadOnlyList<AiAttachment> Attachments { get; init; } = Array.Empty<AiAttachment>();

        /// <summary>
        /// A JSON Schema the answer must follow (Gemini structured output), or
        /// null for free text. Structured output makes the shape reliable, not
        /// the content: the caller still validates every field, because a
        /// well-formed answer can still hold a date that does not exist.
        /// </summary>
        public object? ResponseSchema { get; init; }
    }

    /// <param name="Bytes">
    /// A picture already re-encoded by IProfilePhotoService, never the raw
    /// upload, or a PDF whose type and length have been checked.
    /// </param>
    public record AiAttachment(byte[] Bytes, string ContentType);

    /// <summary>
    /// The model hit its output cap and stopped part-way. A subclass of
    /// HttpRequestException so every existing "the AI failed" path already
    /// handles it - and refunds the credit.
    /// </summary>
    public class AiIncompleteException : HttpRequestException
    {
        public AiIncompleteException()
            : base("The AI's answer was too long and got cut off, so it was not used and "
                + "no credit was taken. Try asking for less at once - fewer cards or "
                + "questions, or a shorter document.")
        {
        }
    }
}
