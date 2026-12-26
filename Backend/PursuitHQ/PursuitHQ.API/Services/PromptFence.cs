using System.Security.Cryptography;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Per-request delimiters for text that came from a student.
    ///
    /// Why a random delimiter rather than a fixed one like "---":
    ///
    /// A fixed delimiter is public. Anyone can read this source, and anyone can
    /// guess "---" without reading it. If the fence is a string the student
    /// knows, they can type it into their notes to close the fence early -
    /// everything after it then reads as prompt rather than as data, which is
    /// the attack. A tag generated per request cannot be written into material
    /// that was uploaded before the request existed.
    ///
    /// Three things make it hold:
    ///   1. The tag is 64 random bits, so it cannot be guessed.
    ///   2. Any sequence that looks like a fence is defanged inside the
    ///      content, so even a correct guess cannot close one.
    ///   3. Each turn of a transcript gets its own fence, so a student who
    ///      types "Tutor:" into a message cannot forge a turn the tutor never
    ///      took.
    ///
    /// The markers the model is asked to emit use the same tag, for a separate
    /// reason: those markers are parsed. With a fixed "===TEST===", a student
    /// could get that string into the output - by asking for it, or by having
    /// it in their notes - and whatever followed would be parsed as a saved
    /// artifact. A marker they cannot predict cannot be used that way.
    ///
    /// This is defence in depth, not a proof. The real guarantee is that the
    /// instructions live in the system position and student content never
    /// does, so a successful injection argues with the instructions instead of
    /// replacing them. The fence makes that argument harder to start.
    /// </summary>
    public sealed class PromptFence
    {
        private readonly string _tag;

        public PromptFence()
            : this(Convert.ToHexString(RandomNumberGenerator.GetBytes(8)))
        {
        }

        /// <summary>Fixed tag, for tests that need a predictable prompt.</summary>
        public PromptFence(string tag) => _tag = tag;

        /// <summary>The tag for this request. Useful when parsing the reply.</summary>
        public string Tag => _tag;

        /// <summary>
        /// Fences untrusted content under a label, e.g. "COURSE MATERIAL".
        /// The label is for the model to read; the tag is the boundary.
        /// </summary>
        public string Wrap(string label, string content) =>
            $"<<<{label} {_tag}>>>{Environment.NewLine}{Defang(content)}{Environment.NewLine}<<<END {label} {_tag}>>>";

        /// <summary>
        /// An opening marker the model is asked to emit, e.g. Marker("TEST")
        /// gives "===TEST a1b2c3===". Paired with <see cref="EndMarker"/>.
        /// </summary>
        public string Marker(string name) => $"==={name} {_tag}===";

        /// <summary>The closing half of <see cref="Marker"/>.</summary>
        public string EndMarker(string name) => $"===END {name} {_tag}===";

        /// <summary>
        /// Removes anything that could pass for a delimiter.
        ///
        /// The characters stay visible, so a student who legitimately wrote
        /// "&lt;&lt;&lt;" in their notes still sees their text discussed rather
        /// than silently altered beyond recognition.
        /// </summary>
        public static string Defang(string content) =>
            content
                .Replace("<<<", "< < <")
                .Replace(">>>", "> > >")
                .Replace("===", "= = =");
    }
}
