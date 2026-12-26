using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Making and checking group invite tokens.
    ///
    /// 32 random bytes, URL-safe base64: 256 bits, so guessing one is not a
    /// thing rate limiting needs to stop. A plain SHA-256 is the right hash
    /// here, not a slow password hash - the input is random, not something a
    /// person chose, so there is no dictionary to work through.
    /// </summary>
    public static class InviteTokens
    {
        /// <summary>Longer than this is not one of ours; refused before hashing.</summary>
        public const int MaxLength = 64;

        public static string NewToken() =>
            Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        public static string Hash(string token) =>
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        public static bool LooksValid(string? token) =>
            !string.IsNullOrEmpty(token)
            && token.Length <= MaxLength
            && token.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
    }
}
