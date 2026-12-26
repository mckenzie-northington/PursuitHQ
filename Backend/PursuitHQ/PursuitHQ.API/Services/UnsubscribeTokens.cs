using System.Security.Cryptography;
using System.Text;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Signed, no-login tokens for the unsubscribe link in every email.
    ///
    /// The link has to work without signing in. A one-click unsubscribe that
    /// first asks for a password is not one-click, and the whole reason mail
    /// providers want the header is so somebody can stop mail they did not
    /// want without negotiating with the sender. That means the link itself
    /// has to carry proof of who it is for.
    ///
    /// So it is an HMAC over the user id, which gives three properties:
    ///   - nobody can unsubscribe somebody else, because they cannot produce
    ///     the signature for an id that is not in a link they were sent;
    ///   - the token carries no secret - losing it costs the recipient their
    ///     reminder emails and nothing else. It cannot sign in, read
    ///     coursework, or change an address;
    ///   - no database table and no expiry to manage. A link from an old email
    ///     still works, which is correct: somebody unsubscribing from a
    ///     six-month-old email means it just as much.
    ///
    /// The key is derived from Jwt:Key with a label mixed in, rather than being
    /// a new secret to deploy and rotate. The label matters: it means this HMAC
    /// and a session token can never be mistaken for one another even though
    /// both ultimately come from the same configured string.
    /// </summary>
    public class UnsubscribeTokens
    {
        private const string Purpose = "PursuitHQ.unsubscribe.v1";

        private readonly IConfiguration _config;

        public UnsubscribeTokens(IConfiguration config) => _config = config;

        /// <summary>The token to put in a link for this student.</summary>
        public string Create(string userId) =>
            $"{Base64Url(Encoding.UTF8.GetBytes(userId))}.{Base64Url(Sign(userId))}";

        /// <summary>
        /// The user id a token is for, or null if it was tampered with.
        /// </summary>
        public string? Validate(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            var dot = token.IndexOf('.');
            if (dot <= 0 || dot == token.Length - 1) return null;

            string userId;
            byte[] presented;

            try
            {
                userId = Encoding.UTF8.GetString(FromBase64Url(token[..dot]));
                presented = FromBase64Url(token[(dot + 1)..]);
            }
            catch (FormatException)
            {
                return null;
            }

            if (userId.Length == 0) return null;

            // Fixed-time comparison. A length check first is safe to do early:
            // the length of a signature is public.
            var expected = Sign(userId);

            return presented.Length == expected.Length
                   && CryptographicOperations.FixedTimeEquals(presented, expected)
                ? userId
                : null;
        }

        private byte[] Sign(string userId)
        {
            var key = _config["Jwt:Key"]
                ?? throw new InvalidOperationException(
                    "Jwt:Key is not configured, so unsubscribe links cannot be signed.");

            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));

            return hmac.ComputeHash(Encoding.UTF8.GetBytes($"{Purpose}:{userId}"));
        }

        private static string Base64Url(byte[] value) =>
            Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] FromBase64Url(string value)
        {
            var padded = value.Replace('-', '+').Replace('_', '/');

            return Convert.FromBase64String(
                padded + new string('=', (4 - padded.Length % 4) % 4));
        }
    }
}
