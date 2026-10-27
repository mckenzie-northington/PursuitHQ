namespace PursuitHQ.API.Models
{
    public enum AccountEventKind
    {
        Created = 0,
        Deleted = 1
    }

    /// <summary>
    /// A tally mark. An account was created, or an account was destroyed, on
    /// this date.
    ///
    /// It exists because deletion is otherwise unmeasurable: once the row is
    /// gone there is nothing left to count, so "how many people left this
    /// month" is a question the database cannot answer however it is asked.
    ///
    /// Note what is NOT here: no user id, no email, no name, no foreign key,
    /// nothing that could identify who the event was about. That is the whole
    /// design. A record that outlives a deleted account has to be one that says
    /// nothing about them, or "delete my account" is not true. What survives is
    /// a date, a kind, and - for a deletion - how many days the account had
    /// existed, which is enough to see whether people leave in week one or year
    /// two without it being about anybody.
    ///
    /// Append-only. Nothing in the application updates or deletes these rows.
    /// </summary>
    public class AccountEvent
    {
        public int Id { get; set; }

        public AccountEventKind Kind { get; set; }

        public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Days between sign-up and deletion. Null on a Created event.
        ///
        /// Coarse on purpose - days, not a timestamp pair - so it describes a
        /// tenure rather than pinpointing which departure it was.
        /// </summary>
        public int? AccountAgeDays { get; set; }
    }
}
