namespace PursuitHQ.API.Models
{
    /// <summary>
    /// A shareable link that lets anybody holding it join one group chat.
    ///
    /// Only a SHA-256 hash of the token is stored. The token itself is shown
    /// once, to the admin who made the link, and is never readable again: a
    /// copy of this table (a backup, a leaked dump) cannot be turned back into
    /// working links. Losing the link means making a new one.
    ///
    /// The timestamps here are real instants, not wall-clock times, which is
    /// the exception to the app's rule (see ApplicationDbContext): an expiry
    /// has to mean the same moment for a student in Denver and one in Dublin.
    /// They are created from DateTime.UtcNow and named "Utc" so nobody runs
    /// them through IUserClock by mistake.
    /// </summary>
    public class GroupInvite
    {
        public int Id { get; set; }

        public int ConversationId { get; set; }
        public Conversation? Conversation { get; set; }

        /// <summary>Lower-case hex SHA-256 of the token. Unique.</summary>
        public string TokenHash { get; set; } = string.Empty;

        public string CreatedByUserId { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime ExpiresAtUtc { get; set; }

        /// <summary>Set when an admin turns the link off. Null while it works.</summary>
        public DateTime? RevokedAtUtc { get; set; }

        /// <summary>How many people have joined with it. Shown to admins.</summary>
        public int UseCount { get; set; }
    }
}
