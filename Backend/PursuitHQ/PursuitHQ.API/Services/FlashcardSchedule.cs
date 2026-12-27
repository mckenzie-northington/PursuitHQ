using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// When a flashcard comes back.
    ///
    /// Each correct answer on a due day sends the card further away; a miss
    /// brings it back tomorrow and starts it over. Days rather than hours, and
    /// the student's own days, so "due today" means what it says.
    /// </summary>
    public static class FlashcardSchedule
    {
        /// <summary>Days until the next review, by how many times in a row it was right.</summary>
        private static readonly int[] IntervalDays = { 1, 3, 7, 14, 30, 60 };

        public static bool IsDue(Flashcard card, DateOnly today) =>
            card.NextReviewDate is null || card.NextReviewDate <= today;

        public static void Record(Flashcard card, bool correct, DateOnly today)
        {
            // Read before anything changes: going through the deck again the
            // same evening is good practice, but it is not proof the card will
            // be remembered next week, so it never pushes the date further out.
            var wasDue = IsDue(card, today);

            card.TimesReviewed++;

            if (!correct)
            {
                card.CorrectStreak = 0;
                card.NextReviewDate = today.AddDays(1);
                return;
            }

            card.TimesCorrect++;
            if (!wasDue) return;

            card.NextReviewDate = today.AddDays(
                IntervalDays[Math.Min(card.CorrectStreak, IntervalDays.Length - 1)]);
            card.CorrectStreak++;
        }
    }
}
