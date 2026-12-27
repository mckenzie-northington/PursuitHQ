namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The age rules, in one place: who may hold an account, and who needs a
    /// parent or guardian's permission to pay.
    ///
    /// Sixteen rather than thirteen: the rules protecting children are strict,
    /// vary by country and state, and are a poor fit for a project maintained
    /// by one person. Setting the line above where most of them begin is the
    /// proportionate answer for an app aimed at college students in the first
    /// place. Eighteen is when a purchase stops being one a minor can undo.
    ///
    /// A date of birth is a calendar date, not an instant, so it is a DateOnly
    /// and compared with today's date in UTC. At worst that puts somebody's
    /// birthday a few hours early or late, which no rule here turns on.
    /// </summary>
    public static class AgePolicy
    {
        public const int MinimumAge = 16;
        public const int AdultAge = 18;

        public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

        /// <summary>
        /// Age in whole years on the given day, or null for a date that cannot
        /// be a real birthday: one in the future, or older than anyone alive.
        /// Those are typos or probes, not answers.
        /// </summary>
        public static int? AgeOn(DateOnly birthday, DateOnly today)
        {
            if (birthday > today || birthday.Year < today.Year - 120) return null;

            // Whether this year's birthday has happened yet, rather than simply
            // subtracting the years. In a year without 29 February, a leap-day
            // birthday counts from 1 March: a day late rather than a day early,
            // which is the cautious side for an age limit.
            var age = today.Year - birthday.Year;
            if (birthday > today.AddYears(-age)) age--;

            return age;
        }

        public static bool IsOldEnough(DateOnly birthday, DateOnly today) =>
            AgeOn(birthday, today) is int age && age >= MinimumAge;

        /// <summary>
        /// Whether a student with this date of birth needs a parent or
        /// guardian's permission to buy. Unknown counts as yes: the page then
        /// says so, which costs an adult nothing to read.
        /// </summary>
        public static bool NeedsGuardianPermission(DateOnly? birthday, DateOnly today) =>
            birthday is not DateOnly b || AgeOn(b, today) is not int age || age < AdultAge;

        /// <summary>
        /// An account whose date of birth says it is under the minimum age. It
        /// cannot sign in or be used. Unknown is not blocked: accounts made
        /// before the check have no date yet, and are asked for one.
        /// </summary>
        public static bool IsBlocked(DateOnly? birthday, DateOnly today) =>
            birthday is DateOnly b && !IsOldEnough(b, today);
    }
}
