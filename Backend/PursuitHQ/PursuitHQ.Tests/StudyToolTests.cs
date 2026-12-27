using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Controllers;
using PursuitHQ.API.DTOs.Quizzes;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// "Fix my mistakes", the flashcard schedule, and reading math out of the
    /// AI's JSON.
    /// </summary>
    public class StudyToolTests
    {
        private const string Alice = "user-alice";
        private const string Bob = "user-bob";

        private static readonly DateOnly Monday = new(2027, 1, 4);

        // ---------- flashcard schedule ----------

        [Fact]
        public void A_new_card_is_due()
        {
            Assert.True(FlashcardSchedule.IsDue(new Flashcard(), Monday));
        }

        [Fact]
        public void Each_correct_answer_on_a_due_day_sends_the_card_further_away()
        {
            var card = new Flashcard();
            var today = Monday;
            var gaps = new List<int>();

            for (var i = 0; i < 7; i++)
            {
                FlashcardSchedule.Record(card, true, today);
                gaps.Add(card.NextReviewDate!.Value.DayNumber - today.DayNumber);
                today = card.NextReviewDate.Value;
            }

            Assert.Equal(new[] { 1, 3, 7, 14, 30, 60, 60 }, gaps);
        }

        [Fact]
        public void A_miss_brings_the_card_back_tomorrow_and_starts_it_over()
        {
            var card = new Flashcard { CorrectStreak = 4, NextReviewDate = Monday };

            FlashcardSchedule.Record(card, false, Monday);
            Assert.Equal(Monday.AddDays(1), card.NextReviewDate);

            FlashcardSchedule.Record(card, true, Monday.AddDays(1));
            Assert.Equal(Monday.AddDays(2), card.NextReviewDate);
        }

        [Fact]
        public void Practicing_again_the_same_day_does_not_push_the_card_away()
        {
            var card = new Flashcard();

            FlashcardSchedule.Record(card, false, Monday);
            FlashcardSchedule.Record(card, true, Monday);
            FlashcardSchedule.Record(card, true, Monday);

            Assert.Equal(Monday.AddDays(1), card.NextReviewDate);
            Assert.Equal(0, card.CorrectStreak);
            Assert.Equal(3, card.TimesReviewed);
            Assert.Equal(2, card.TimesCorrect);
        }

        // ---------- math in JSON ----------

        [Theory]
        [InlineData(@"$\frac{1}{2}$")]
        [InlineData(@"$\sqrt{x} \times \theta \neq \nabla \rho$")]
        [InlineData(@"$\underline{x} \beta \{a, b\}$")]
        public void Single_backslash_math_survives_json(string math)
        {
            var raw = "[{\"q\": \"" + math + "\"}]";

            using var doc = JsonDocument.Parse(StudyToolAiService.RepairLatexEscapes(raw));
            Assert.Equal(math, doc.RootElement[0].GetProperty("q").GetString());
        }

        [Fact]
        public void Correct_json_is_left_alone()
        {
            var value = "Line one\nnext \"quoted\"\ttab é $\\frac{1}{2}$ C:\\temp";
            var raw = JsonSerializer.Serialize(value);

            Assert.Equal(raw, StudyToolAiService.RepairLatexEscapes(raw));
        }

        // ---------- fix my mistakes ----------

        [Fact]
        public async Task Only_marked_mistakes_are_sent_and_the_test_is_saved()
        {
            using var s = new Setup();

            var created = Assert.IsType<CreatedAtActionResult>(
                (await s.Controller(Alice).FixMistakes(s.QuizId, s.AttemptId, default)).Result);
            var quiz = Assert.IsType<QuizDto>(created.Value);

            // The right answer and the ungraded one are both left out.
            var missed = Assert.Single(s.Ai.Missed!);
            Assert.Equal("Missed?", missed.Question);
            Assert.Equal("wrong idea", missed.GivenAnswer);

            Assert.Equal("Fix my mistakes: Cells", quiz.Title);
            Assert.Single(quiz.Questions);
            Assert.Equal(1, s.CreditsUsed(Alice));
        }

        [Fact]
        public async Task Another_students_result_cannot_be_used()
        {
            using var s = new Setup();

            var result = await s.Controller(Bob).FixMistakes(s.QuizId, s.AttemptId, default);

            Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Null(s.Ai.Missed);
            Assert.Equal(0, s.CreditsUsed(Bob));
        }

        [Fact]
        public async Task A_test_with_no_mistakes_costs_nothing()
        {
            using var s = new Setup();
            await s.Fixture.Db.QuizAnswers.ExecuteUpdateAsync(
                a => a.SetProperty(x => x.IsCorrect, true));
            s.Fixture.Db.ChangeTracker.Clear();

            var result = await s.Controller(Alice).FixMistakes(s.QuizId, s.AttemptId, default);

            Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(0, s.CreditsUsed(Alice));
        }

        [Fact]
        public async Task A_failed_generation_gives_the_credit_back()
        {
            using var s = new Setup();
            s.Ai.Fail = true;

            var result = await s.Controller(Alice).FixMistakes(s.QuizId, s.AttemptId, default);

            Assert.Equal(502, Assert.IsType<ObjectResult>(result.Result).StatusCode);
            Assert.Equal(0, s.CreditsUsed(Alice));
            Assert.Equal(1, s.Fixture.Db.Quizzes.Count());
        }

        // ---------- fixtures ----------

        private sealed class Setup : IDisposable
        {
            public TestDb Fixture { get; } = new();
            public FakeStudyTools Ai { get; } = new();
            public int QuizId { get; }
            public int AttemptId { get; }

            public Setup()
            {
                foreach (var id in new[] { Alice, Bob })
                {
                    Fixture.AddUser(id, id.Replace("user-", "")).EmailConfirmed = true;
                }

                static QuizQuestion Q(string text, int order) => new()
                {
                    QuestionText = text,
                    QuestionType = QuestionType.ShortAnswer,
                    CorrectAnswer = "key",
                    Order = order
                };

                var quiz = new Quiz
                {
                    UserId = Alice,
                    Title = "Cells",
                    Questions = { Q("Right?", 0), Q("Missed?", 1), Q("Ungraded?", 2) }
                };
                Fixture.Db.Quizzes.Add(quiz);
                Fixture.Db.SaveChanges();

                var ids = quiz.Questions.OrderBy(q => q.Order).Select(q => q.Id).ToList();
                var attempt = new QuizAttempt
                {
                    QuizId = quiz.Id,
                    UserId = Alice,
                    CompletedAt = DateTime.UtcNow,
                    Answers =
                    {
                        new QuizAnswer { QuestionId = ids[0], GivenAnswer = "key", IsCorrect = true },
                        new QuizAnswer { QuestionId = ids[1], GivenAnswer = "wrong idea" },
                        new QuizAnswer { QuestionId = ids[2], GivenAnswer = "maybe", NotGraded = true }
                    }
                };
                Fixture.Db.QuizAttempts.Add(attempt);
                Fixture.Db.SaveChanges();
                Fixture.Db.ChangeTracker.Clear();

                QuizId = quiz.Id;
                AttemptId = attempt.Id;
            }

            public QuizzesController Controller(string userId)
            {
                var plans = Options.Create(EntitlementTests.Plans());
                var entitlements = new EntitlementService(
                    Fixture.Db, plans, new AiCallGate(), TimeProvider.System,
                    NullLogger<EntitlementService>.Instance);

                return new QuizzesController(
                    Fixture.Db, new NoStorage(),
                    new TextExtractionService(NullLogger<TextExtractionService>.Instance),
                    Ai, entitlements, plans, NullLogger<QuizzesController>.Instance).AsUser(userId);
            }

            public int CreditsUsed(string userId) =>
                Fixture.Db.AiUsageCounters.AsNoTracking()
                    .Where(c => c.UserId == userId).Sum(c => c.Used);

            public void Dispose() => Fixture.Dispose();
        }

        private sealed class FakeStudyTools : IStudyToolAiService
        {
            public bool IsConfigured => true;
            public bool Fail { get; set; }
            public IReadOnlyList<MissedQuestion>? Missed { get; private set; }

            public Task<GeneratedTest> GenerateMistakeTestAsync(
                IReadOnlyList<MissedQuestion> missed, string? sourceText, string title, int count,
                CancellationToken ct = default)
            {
                Missed = missed;
                if (Fail) throw new StudyToolException("No.");

                return Task.FromResult(new GeneratedTest(title, new[]
                {
                    new GeneratedQuestion("true_false", "New?", null, "true", "Because.")
                }));
            }

            public Task<List<GeneratedFlashcard>> GenerateFlashcardsAsync(
                string sourceText, string topic, int count, CancellationToken ct = default) =>
                throw new NotSupportedException();

            public Task<GeneratedTest> GenerateTestAsync(
                string sourceText, string topic, int count, string? styleRequest,
                CancellationToken ct = default) => throw new NotSupportedException();

            public Task<IReadOnlyList<GradedAnswer>> GradeWrittenAnswersAsync(
                IReadOnlyList<AnswerToGrade> answers, CancellationToken ct = default) =>
                throw new NotSupportedException();
        }
    }
}
