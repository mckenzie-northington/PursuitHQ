namespace PursuitHQ.API.Models
{
    /// <summary>One card in a deck.</summary>
    public class Flashcard
    {
        public int Id { get; set; }

        public int DeckId { get; set; }
        public FlashcardDeck? Deck { get; set; }

        /// <summary>Question or term.</summary>
        public string Front { get; set; } = string.Empty;

        /// <summary>Answer or definition.</summary>
        public string Back { get; set; } = string.Empty;

        public int Order { get; set; }

        /// <summary>Review counters, so a student can drill the cards they keep missing.</summary>
        public int TimesReviewed { get; set; }
        public int TimesCorrect { get; set; }

        /// <summary>
        /// How many times in a row this card was right on a day it was due.
        /// Decides how long it stays away. See FlashcardSchedule.
        /// </summary>
        public int CorrectStreak { get; set; }

        /// <summary>
        /// The day this card comes back, in the student's own time zone. Null
        /// until it is first reviewed, which counts as due.
        /// </summary>
        public DateOnly? NextReviewDate { get; set; }
    }
}
