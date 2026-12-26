using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Controllers;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Syllabus;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// Syllabus import: what the AI says is checked before anyone sees it,
    /// dates are never invented, only the owner's course can be read or
    /// written, failures cost no credit, and duplicates are caught.
    /// </summary>
    public class SyllabusImportTests
    {
        private const string Alice = "user-alice";
        private const string Bob = "user-bob";

        private static readonly SyllabusContext Fall2026 = new(
            "Calculus II", "Fall 2026", new DateOnly(2026, 8, 24), new DateOnly(2026, 12, 11));

        private static readonly SyllabusContext NoDates = new("Calculus II", "", null, null);

        private static string Item(
            string title, int month, int day, int year = 0, string type = "assignment",
            string time = "", bool ambiguous = false, string dateText = "", string source = "") =>
            $$"""
            {"title":"{{title}}","type":"{{type}}","month":{{month}},"day":{{day}},"year":{{year}},
             "time":"{{time}}","dateText":"{{dateText}}","sourceText":"{{source}}","ambiguous":{{(ambiguous ? "true" : "false")}}}
            """;

        private static string Answer(params string[] items) => $$"""{"items":[{{string.Join(",", items)}}]}""";

        // ---------- invalid AI output ----------

        [Theory]
        [InlineData("not json at all")]
        [InlineData("[1,2,3]")]
        [InlineData("{\"rows\":[]}")]
        [InlineData("{\"items\":\"none\"}")]
        public void Output_that_is_not_the_agreed_shape_is_refused(string raw)
        {
            Assert.Throws<StudyToolException>(() => SyllabusAiService.Parse(raw, Fall2026));
        }

        [Fact]
        public void Unusable_rows_are_dropped_and_odd_values_are_cleaned()
        {
            var items = SyllabusAiService.Parse(Answer(
                Item("", 10, 14),                                   // no title: dropped
                "\"just a string\"",                                // not an object: dropped
                Item("Midterm", 10, 20, type: "EXAM", time: "14:30"),
                Item("Essay 1", 9, 30, type: "made-up-type", time: "half past"),
                $$"""{"title":"Lab 3","type":"assignment","month":"ten","day":null}"""
            ), Fall2026);

            Assert.Equal(3, items.Count);

            Assert.Equal(AssignmentType.Exam, items[0].Type);
            Assert.Equal(new TimeOnly(14, 30), items[0].DueTime);

            Assert.Equal(AssignmentType.Assignment, items[1].Type); // unknown type falls back
            Assert.Null(items[1].DueTime);                          // unreadable time is no time

            Assert.Null(items[2].DueDate);                          // wrong types are 0, not crashes
            Assert.Contains(SyllabusFlags.NoDate, items[2].Flags);
        }

        [Fact]
        public void A_huge_answer_is_capped_and_long_text_is_clipped()
        {
            var many = Enumerable.Range(1, 400).Select(i => Item($"HW {i}", 9, 1)).ToArray();
            var items = SyllabusAiService.Parse(Answer(many), Fall2026);
            Assert.Equal(SyllabusAiService.MaxItems, items.Count);

            var longTitle = new string('x', 1000);
            var one = SyllabusAiService.Parse(Answer(Item(longTitle, 9, 1)), Fall2026).Single();
            Assert.Equal(SyllabusAiService.MaxTitleLength, one.Title.Length);
        }

        // ---------- dates ----------

        [Fact]
        public void Missing_dates_are_flagged_never_invented()
        {
            var items = SyllabusAiService.Parse(Answer(
                Item("Final project", 0, 0, dateText: "Week 15"),
                Item("Quiz 2", 0, 0, dateText: "TBA")
            ), Fall2026);

            Assert.All(items, i =>
            {
                Assert.Null(i.DueDate);
                Assert.Null(i.DueTime);
                Assert.Contains(SyllabusFlags.NoDate, i.Flags);
            });
            Assert.Equal("Week 15", items[0].DateText);
        }

        [Fact]
        public void A_date_that_does_not_exist_is_flagged()
        {
            var item = SyllabusAiService.Parse(Answer(Item("HW", 2, 30, year: 2027, dateText: "Feb 30 2027")), Fall2026).Single();

            Assert.Null(item.DueDate);
            Assert.Contains(SyllabusFlags.InvalidDate, item.Flags);
        }

        [Fact]
        public void Ambiguous_dates_keep_the_date_but_are_flagged()
        {
            var item = SyllabusAiService.Parse(
                Answer(Item("Presentations", 11, 16, ambiguous: true, dateText: "Nov 16-18")), Fall2026).Single();

            Assert.Equal(new DateOnly(2026, 11, 16), item.DueDate);
            Assert.Contains(SyllabusFlags.Ambiguous, item.Flags);
        }

        [Fact]
        public void The_year_comes_from_the_course_dates_across_new_year()
        {
            var winter = new SyllabusContext("Stats", "Winter", new DateOnly(2026, 11, 2), new DateOnly(2027, 2, 20));

            var items = SyllabusAiService.Parse(Answer(
                Item("Problem set 1", 12, 3),
                Item("Problem set 4", 1, 12),
                Item("Final", 2, 27)               // a week after the last class still counts
            ), winter);

            Assert.Equal(new DateOnly(2026, 12, 3), items[0].DueDate);
            Assert.Equal(new DateOnly(2027, 1, 12), items[1].DueDate);
            Assert.Equal(new DateOnly(2027, 2, 27), items[2].DueDate);
            Assert.All(items, i => Assert.Contains(SyllabusFlags.YearFromCourse, i.Flags));
            Assert.All(items, i => Assert.DoesNotContain(SyllabusFlags.OutsideTerm, i.Flags));
        }

        [Theory]
        [InlineData("Fall 2026", 10, 2026)]
        [InlineData("Spring 2027", 3, 2027)]
        [InlineData("Winter 2026-27", 12, 2026)]
        [InlineData("Winter 2026-27", 1, 2027)]
        [InlineData("Winter 2026/2027", 1, 2027)]
        [InlineData("Section 01, Fall 2026", 10, 2026)] // "01" is not a year
        public void The_year_comes_from_the_semester_name(string semester, int month, int expected)
        {
            Assert.Equal(expected,
                SyllabusAiService.YearFromCourse(month, 5, new SyllabusContext("C", semester, null, null)));
        }

        [Fact]
        public void With_no_year_anywhere_the_date_is_left_for_the_student()
        {
            var item = SyllabusAiService.Parse(Answer(Item("Essay", 10, 14, dateText: "Oct 14")), NoDates).Single();

            Assert.Null(item.DueDate);
            Assert.Contains(SyllabusFlags.YearUnknown, item.Flags);
        }

        [Fact]
        public void A_year_stated_in_the_syllabus_wins_and_outside_term_is_flagged()
        {
            var item = SyllabusAiService.Parse(Answer(Item("Old exam", 3, 4, year: 2025, dateText: "March 4, 2025")), Fall2026).Single();

            Assert.Equal(new DateOnly(2025, 3, 4), item.DueDate);
            Assert.DoesNotContain(SyllabusFlags.YearFromCourse, item.Flags);
            Assert.Contains(SyllabusFlags.OutsideTerm, item.Flags);
        }

        [Fact]
        public void A_year_the_syllabus_never_wrote_is_ignored()
        {
            // What the model actually did: "Oct 14" in the syllabus, 2024 in the answer.
            var invented = SyllabusAiService.Parse(Answer(
                Item("Essay 1", 10, 14, year: 2024, dateText: "Oct 14", source: "Essay 1 due Oct 14.")), Fall2026).Single();

            Assert.Equal(new DateOnly(2026, 10, 14), invented.DueDate);
            Assert.Contains(SyllabusFlags.YearFromCourse, invented.Flags);

            // Written in the syllabus, so kept.
            var written = SyllabusAiService.Parse(Answer(
                Item("Final", 12, 9, year: 2026, dateText: "Dec 9, 2026")), Fall2026).Single();
            Assert.DoesNotContain(SyllabusFlags.YearFromCourse, written.Flags);
            Assert.Equal(2026, SyllabusAiService.StatedYear(2026, "Dec 9 '26", ""));
        }

        [Theory]
        [InlineData("14:00", 14, 0)]
        [InlineData("9:05", 9, 5)]
        [InlineData("2:00 PM", 14, 0)]
        [InlineData("2pm", 14, 0)]
        [InlineData("11:59 p.m.", 23, 59)]
        [InlineData("12:30 am", 0, 30)]
        public void Times_in_the_forms_the_model_actually_sends(string raw, int hour, int minute)
        {
            Assert.Equal(new TimeOnly(hour, minute), SyllabusAiService.ParseTime(raw));
        }

        [Theory]
        [InlineData("")]
        [InlineData("before class")]
        [InlineData("25:00")]
        public void Not_a_time(string raw)
        {
            Assert.Null(SyllabusAiService.ParseTime(raw));
        }

        // ---------- the schedule filter ----------

        private static readonly string Policies = string.Join("\n", Enumerable.Repeat(
            "Academic integrity is expected of every student. Collaboration is encouraged but each "
            + "student writes up their own work. Late work loses ten percent per day.", 120));

        private const string Schedule = """
            Course Schedule
            Week 1 - Aug 24: Introduction
            Week 2 - Aug 31: Limits
            Problem Set 1
            due 9/4
            Week 3 - Sept 7: Derivatives
            Midterm exam - October 14, in class
            Final project
            Dec 9 at 11:59 PM
            """;

        private static int Count(string text, string word) =>
            (text.Length - text.Replace(word, "").Length) / word.Length;

        private static string Syllabus() =>
            "Calculus II - Syllabus\nOffice hours: Tuesdays\n\n" + Policies + "\n\n" + Schedule + "\n" + Policies;

        [Fact]
        public void The_filter_keeps_the_schedule_and_drops_the_policies()
        {
            var text = Syllabus();
            var schedule = SyllabusAiService.FindSchedule(text);

            Assert.NotNull(schedule);
            Assert.True(schedule!.Length < text.Length / 5, $"kept {schedule.Length} of {text.Length}");

            foreach (var line in new[] { "Problem Set 1", "due 9/4", "Midterm exam - October 14", "Final project", "Dec 9 at 11:59 PM" })
            {
                Assert.Contains(line, schedule);
            }

            // 240 policy lines in; only the couple touching the schedule stay, as context.
            Assert.True(Count(schedule, "Academic integrity") <= 2 * 2);
            Assert.Contains("[...]", schedule);
        }

        [Fact]
        public void A_title_on_the_line_before_its_date_is_kept()
        {
            // How PDF tables often come out: the title on one line, the date on the next.
            var schedule = SyllabusAiService.FindSchedule(Syllabus())!;
            var title = schedule.IndexOf("Final project", StringComparison.Ordinal);
            var date = schedule.IndexOf("Dec 9", StringComparison.Ordinal);

            Assert.True(title >= 0 && date > title);
        }

        [Fact]
        public void With_too_few_dates_the_whole_syllabus_is_read()
        {
            Assert.Null(SyllabusAiService.FindSchedule(Policies + "\nThe midterm is on Oct 14.\n" + Policies));
        }

        [Fact]
        public void When_filtering_would_save_little_the_whole_syllabus_is_read()
        {
            Assert.Null(SyllabusAiService.FindSchedule(Schedule));
        }

        [Fact]
        public async Task Only_the_schedule_is_sent_unless_the_whole_syllabus_is_asked_for()
        {
            using var s = new Setup();
            string? sent = null;
            var ai = new CannedSyllabusAi((text, course) =>
            {
                sent = text;
                return SyllabusAiService.Parse(Answer(Item("Midterm", 10, 14)), course);
            });

            var quick = await s.Controller(Alice, ai).Extract(
                s.AliceCourse, new ExtractSyllabusDto { Text = Syllabus() }, default);
            var quickPreview = (SyllabusPreviewDto)((OkObjectResult)quick.Result!).Value!;

            Assert.True(quickPreview.ScheduleOnly);
            Assert.True(Count(sent!, "Academic integrity") <= 4);
            Assert.True(quickPreview.CharactersRead < quickPreview.CharactersTotal);

            var whole = await s.Controller(Alice, ai).Extract(
                s.AliceCourse, new ExtractSyllabusDto { Text = Syllabus(), WholeDocument = true }, default);
            var wholePreview = (SyllabusPreviewDto)((OkObjectResult)whole.Result!).Value!;

            Assert.False(wholePreview.ScheduleOnly);
            Assert.Equal(240, Count(sent!, "Academic integrity"));

            // Each read is one import.
            Assert.Equal(2, s.CreditsUsed(Alice));
        }

        // ---------- long syllabi ----------

        [Fact]
        public void Parts_split_at_line_breaks_and_lose_nothing()
        {
            var lines = Enumerable.Range(1, 3000).Select(i => $"Week {i % 15}: Problem set {i} due Oct {i % 28 + 1}");
            var text = string.Join("\n", lines);

            var parts = SyllabusAiService.SplitIntoParts(text, SyllabusAiService.PartCharacters);

            Assert.True(parts.Count > 1);
            Assert.All(parts, p => Assert.True(p.Length <= SyllabusAiService.PartCharacters));
            Assert.All(parts.SkipLast(1), p => Assert.EndsWith("\n", p)); // no row cut in half
            Assert.Equal(text, string.Concat(parts));
        }

        [Fact]
        public void A_part_with_no_line_breaks_is_still_split()
        {
            var text = new string('x', 60_000);
            var parts = SyllabusAiService.SplitIntoParts(text, 25_000);

            Assert.Equal(new[] { 25_000, 25_000, 10_000 }, parts.Select(p => p.Length));
        }

        [Fact]
        public void Merging_parts_drops_repeats_across_them()
        {
            SyllabusDraftItem Row(string title, DateOnly? date) => new() { Title = title, DueDate = date };
            var oct20 = new DateOnly(2026, 10, 20);

            var merged = SyllabusAiService.Merge(new[]
            {
                Row("Midterm exam", oct20),    // from the summary table
                Row("Final project", null),
                Row("Midterm", oct20),         // the schedule, later part
                Row("final project", null),
                Row("Midterm", new DateOnly(2026, 12, 9))
            });

            Assert.Equal(new[] { "Midterm exam", "Final project", "Midterm" }, merged.Select(m => m.Title));
        }

        /// <summary>Answers per part; "cut off" for any part longer than the given size.</summary>
        private sealed class PartReader : IAiService
        {
            private readonly int _cutOffAbove;
            public List<int> PartLengths { get; } = new();

            public PartReader(int cutOffAbove) => _cutOffAbove = cutOffAbove;

            public bool IsConfigured => true;

            public Task<string> CompleteAsync(AiPrompt prompt, AiCallSettings settings, CancellationToken ct = default)
            {
                // The syllabus part sits between its fence markers.
                var start = prompt.Input.IndexOf("<<<SYLLABUS ", StringComparison.Ordinal);
                var length = prompt.Input.Length - start;
                PartLengths.Add(length);

                if (length > _cutOffAbove) throw new AiIncompleteException();

                var n = PartLengths.Count;
                return Task.FromResult(Answer(Item($"Problem set {n}", 9, n % 28 + 1, source: $"part {n}")));
            }
        }

        private static SyllabusAiService Reader(IAiService ai) =>
            new(ai, Options.Create(new PlanOptions
            {
                Calls = { ["SyllabusImport"] = new AiCallSettings { Model = "m", MaxOutputTokens = 8000 } }
            }), NullLogger<SyllabusAiService>.Instance);

        [Fact]
        public async Task A_long_syllabus_is_read_in_parts()
        {
            var ai = new PartReader(cutOffAbove: int.MaxValue);
            var text = string.Join("\n", Enumerable.Repeat(new string('a', 99), 700)); // ~70k chars

            var items = await Reader(ai).ExtractAsync(text, Fall2026);

            Assert.Equal(3, ai.PartLengths.Count);
            Assert.Equal(3, items.Count);
        }

        [Fact]
        public async Task A_part_whose_answer_is_cut_off_is_split_and_read_again()
        {
            // Anything over ~13k characters "runs out of room".
            var ai = new PartReader(cutOffAbove: 13_000);
            var text = string.Join("\n", Enumerable.Repeat(new string('a', 99), 250)); // ~25k chars, one part

            var items = await Reader(ai).ExtractAsync(text, Fall2026);

            Assert.Equal(3, ai.PartLengths.Count);  // the whole part (cut off), then its two halves
            Assert.Equal(2, items.Count);
        }

        [Fact]
        public async Task There_is_a_hard_stop_on_calls_per_import()
        {
            // Every part is "cut off" until it is too small to split again.
            var ai = new PartReader(cutOffAbove: 0);
            var text = string.Join("\n", Enumerable.Repeat(new string('a', 99), 1200)); // ~120k chars

            await Assert.ThrowsAsync<StudyToolException>(() => Reader(ai).ExtractAsync(text, Fall2026));
            Assert.True(ai.PartLengths.Count <= SyllabusAiService.MaxCallsPerImport);
        }

        // ---------- duplicates ----------

        [Theory]
        [InlineData("HW 3", "hw3", true)]
        [InlineData("Midterm", "Midterm Exam", true)]
        [InlineData("Essay 2", "Essay 2: Argument analysis", true)]
        [InlineData("HW 3", "HW 4", false)]
        [InlineData("Quiz", "Quiz 7 review", false)] // too short to match inside another title
        public void Duplicate_detection(string a, string b, bool same)
        {
            var day = new DateOnly(2026, 10, 14);
            Assert.Equal(same, SyllabusAiService.LooksLikeSame(a, day, b, day));
        }

        [Fact]
        public void Same_title_on_a_different_day_is_not_a_duplicate()
        {
            Assert.False(SyllabusAiService.LooksLikeSame(
                "Quiz 1", new DateOnly(2026, 9, 1), "Quiz 1", new DateOnly(2026, 9, 2)));
        }

        // ---------- the controller ----------

        private sealed class CannedSyllabusAi : ISyllabusAiService
        {
            private readonly Func<string, SyllabusContext, List<SyllabusDraftItem>> _answer;
            public int Calls { get; private set; }

            public CannedSyllabusAi(Func<string, SyllabusContext, List<SyllabusDraftItem>> answer) =>
                _answer = answer;

            public bool IsConfigured => true;

            public Task<List<SyllabusDraftItem>> ExtractAsync(
                string syllabusText, SyllabusContext course, CancellationToken ct = default)
            {
                Calls++;
                return Task.FromResult(_answer(syllabusText, course));
            }
        }

        private sealed class OneFileStorage : IFileStorageService
        {
            public Task<string> SaveAsync(Stream content, string originalFileName, CancellationToken ct = default) =>
                throw new InvalidOperationException();

            public Task<Stream> OpenAsync(string storedPath, CancellationToken ct = default) =>
                Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes("file")));

            public Task DeleteAsync(string storedPath, CancellationToken ct = default) => Task.CompletedTask;

            public Task<string?> CheckAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        }

        /// <summary>Reads every file as the given text; "" behaves like a scan.</summary>
        private sealed class FixedText : ITextExtractionService
        {
            private readonly string _text;
            public FixedText(string text) => _text = text;

            public bool CanExtract(string fileName, string contentType) => true;

            public Task<TextExtractionResult> ExtractAsync(
                Stream file, string fileName, string contentType, int maxCharacters = 100_000,
                CancellationToken ct = default) =>
                Task.FromResult(new TextExtractionResult(_text, false, 1));
        }

        private sealed class NoNotifications : ICreationNotifier
        {
            public int Calls { get; private set; }

            public Task ItemCreatedAsync(
                string userId, string kind, string title, string? detail, CancellationToken ct = default)
            {
                Calls++;
                return Task.CompletedTask;
            }
        }

        private sealed class Setup : IDisposable
        {
            public TestDb Fixture { get; } = new();
            public int AliceCourse { get; }
            public int BobCourse { get; }
            public int AliceMaterial { get; }

            public Setup()
            {
                foreach (var (id, name) in new[] { (Alice, "Alice"), (Bob, "Bob") })
                {
                    var user = Fixture.AddUser(id, name);
                    user.EmailConfirmed = true;
                }

                var aliceCourse = new Course
                {
                    UserId = Alice, Name = "Calculus II", Semester = "Fall 2026",
                    StartDate = new DateOnly(2026, 8, 24), EndDate = new DateOnly(2026, 12, 11)
                };
                var bobCourse = new Course { UserId = Bob, Name = "Biology", Semester = "Fall 2026" };
                Fixture.Db.Courses.AddRange(aliceCourse, bobCourse);
                Fixture.Db.SaveChanges();

                var material = new StudyMaterial
                {
                    UserId = Alice, CourseId = aliceCourse.Id, FileName = "syllabus.pdf",
                    StoredPath = "x", ContentType = "application/pdf", SizeBytes = 10
                };
                Fixture.Db.StudyMaterials.Add(material);
                Fixture.Db.SaveChanges();

                AliceCourse = aliceCourse.Id;
                BobCourse = bobCourse.Id;
                AliceMaterial = material.Id;
            }

            public SyllabusController Controller(
                string userId, ISyllabusAiService ai, string fileText = "Syllabus text",
                ICreationNotifier? notifier = null) =>
                new SyllabusController(
                    Fixture.Db,
                    new OneFileStorage(),
                    new FixedText(fileText),
                    ai,
                    new EntitlementService(
                        Fixture.Db, Options.Create(EntitlementTests.Plans()), new AiCallGate(),
                        TimeProvider.System, NullLogger<EntitlementService>.Instance),
                    notifier ?? new NoNotifications(),
                    NullLogger<SyllabusController>.Instance).AsUser(userId);

            public int CreditsUsed(string userId)
            {
                Fixture.Db.ChangeTracker.Clear();
                return Fixture.Db.AiUsageCounters.Where(c => c.UserId == userId).Sum(c => (int?)c.Used) ?? 0;
            }

            public void Dispose() => Fixture.Dispose();
        }

        private static CannedSyllabusAi TwoItems() => new((_, course) => SyllabusAiService.Parse(Answer(
            Item("Midterm", 10, 20, type: "exam", time: "14:00"),
            Item("Essay 1", 9, 30)), course));

        private static ApiErrorDto ErrorOf(IActionResult result) =>
            Assert.IsType<ApiErrorDto>(Assert.IsAssignableFrom<ObjectResult>(result).Value);

        [Fact]
        public async Task Extract_returns_a_preview_and_saves_nothing()
        {
            using var s = new Setup();
            var ai = TwoItems();

            var result = await s.Controller(Alice, ai).Extract(
                s.AliceCourse, new ExtractSyllabusDto { SourceMaterialId = s.AliceMaterial }, default);

            var preview = Assert.IsType<SyllabusPreviewDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
            Assert.Equal(2, preview.Items.Count);
            Assert.Equal(new DateOnly(2026, 10, 20), preview.Items[0].DueDate);
            Assert.Empty(s.Fixture.Db.Assignments);
            Assert.Equal(1, s.CreditsUsed(Alice));
        }

        [Fact]
        public async Task Another_students_course_is_a_404_and_costs_nothing()
        {
            using var s = new Setup();
            var ai = TwoItems();

            var extract = await s.Controller(Alice, ai).Extract(
                s.BobCourse, new ExtractSyllabusDto { Text = "Bob's syllabus with dates" }, default);
            Assert.IsType<NotFoundObjectResult>(extract.Result);

            var confirm = await s.Controller(Alice, ai).Confirm(s.BobCourse, new ConfirmSyllabusDto
            {
                Items = { new ConfirmSyllabusItemDto { Title = "Planted", DueDate = new DateOnly(2026, 10, 1) } }
            }, default);
            Assert.IsType<NotFoundObjectResult>(confirm.Result);

            Assert.Equal(0, ai.Calls);
            Assert.Equal(0, s.CreditsUsed(Alice));
            Assert.Empty(s.Fixture.Db.Assignments);
        }

        [Fact]
        public async Task Another_students_file_cannot_be_read_through_your_course()
        {
            using var s = new Setup();
            var ai = TwoItems();

            // Alice's material id, asked for by Bob against Bob's own course.
            var result = await s.Controller(Bob, ai).Extract(
                s.BobCourse, new ExtractSyllabusDto { SourceMaterialId = s.AliceMaterial }, default);

            Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal("MaterialNotFound", ErrorOf(result.Result!).Error);
            Assert.Equal(0, ai.Calls);
        }

        [Fact]
        public async Task A_scanned_file_gets_a_clear_message_and_uses_no_credit()
        {
            using var s = new Setup();
            var ai = TwoItems();

            var result = await s.Controller(Alice, ai, fileText: "   ").Extract(
                s.AliceCourse, new ExtractSyllabusDto { SourceMaterialId = s.AliceMaterial }, default);

            Assert.Equal(422, Assert.IsAssignableFrom<ObjectResult>(result.Result).StatusCode);
            Assert.Equal("NoTextFound", ErrorOf(result.Result!).Error);
            Assert.Equal(0, ai.Calls);
            Assert.Equal(0, s.CreditsUsed(Alice));
        }

        [Fact]
        public async Task Bad_ai_output_is_a_502_and_the_credit_comes_back()
        {
            using var s = new Setup();
            var ai = new CannedSyllabusAi((_, course) => SyllabusAiService.Parse("garbage", course));

            var result = await s.Controller(Alice, ai).Extract(
                s.AliceCourse, new ExtractSyllabusDto { Text = "A syllabus with some dates in it" }, default);

            Assert.Equal(502, Assert.IsAssignableFrom<ObjectResult>(result.Result).StatusCode);
            Assert.Equal(0, s.CreditsUsed(Alice));
        }

        [Fact]
        public async Task Exactly_one_source_is_required()
        {
            using var s = new Setup();

            var both = await s.Controller(Alice, TwoItems()).Extract(s.AliceCourse,
                new ExtractSyllabusDto { Text = "text", SourceMaterialId = s.AliceMaterial }, default);
            var neither = await s.Controller(Alice, TwoItems()).Extract(s.AliceCourse,
                new ExtractSyllabusDto(), default);

            Assert.IsType<BadRequestObjectResult>(both.Result);
            Assert.IsType<BadRequestObjectResult>(neither.Result);
            Assert.Equal(0, s.CreditsUsed(Alice));
        }

        [Fact]
        public async Task Confirm_saves_dated_items_with_and_without_times()
        {
            using var s = new Setup();
            var notifier = new NoNotifications();

            var result = await s.Controller(Alice, TwoItems(), notifier: notifier).Confirm(s.AliceCourse,
                new ConfirmSyllabusDto
                {
                    Items =
                    {
                        new ConfirmSyllabusItemDto
                        {
                            Title = " Midterm ", Type = AssignmentType.Exam,
                            DueDate = new DateOnly(2026, 10, 20), DueTime = new TimeOnly(14, 0)
                        },
                        new ConfirmSyllabusItemDto { Title = "Essay 1", DueDate = new DateOnly(2026, 9, 30) }
                    }
                }, default);

            var saved = Assert.IsType<ConfirmSyllabusResultDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
            Assert.Equal(2, saved.Created);
            Assert.Empty(saved.LikelyDuplicates);

            s.Fixture.Db.ChangeTracker.Clear();
            var rows = s.Fixture.Db.Assignments.OrderBy(a => a.DueDate).ToList();

            var essay = rows[0];
            Assert.False(essay.HasDueTime);
            Assert.Equal(new DateTime(2026, 9, 30, 23, 59, 0), essay.DueDate); // end of that day, wall-clock

            var midterm = rows[1];
            Assert.Equal("Midterm", midterm.Title);
            Assert.True(midterm.HasDueTime);
            Assert.Equal(AssignmentType.Exam, midterm.Type);
            Assert.Equal(new DateTime(2026, 10, 20, 14, 0, 0), midterm.DueDate);

            // No CalendarEvent rows: the calendar draws assignments itself.
            Assert.Empty(s.Fixture.Db.CalendarEvents);

            // One email for the batch, not one per row.
            Assert.Equal(1, notifier.Calls);
        }

        [Fact]
        public async Task Duplicates_are_marked_in_the_preview_and_reported_on_confirm()
        {
            using var s = new Setup();
            s.Fixture.Db.Assignments.Add(new Assignment
            {
                CourseId = s.AliceCourse, Title = "Midterm exam", DueDate = new DateTime(2026, 10, 20, 9, 0, 0)
            });
            s.Fixture.Db.SaveChanges();

            var preview = (SyllabusPreviewDto)((OkObjectResult)(await s.Controller(Alice, TwoItems())
                .Extract(s.AliceCourse, new ExtractSyllabusDto { Text = "Midterm Oct 20" }, default)).Result!).Value!;

            Assert.Equal("Midterm exam", preview.Items[0].DuplicateOfTitle);
            Assert.Null(preview.Items[1].DuplicateOfTitle);

            // Kept anyway, plus the same thing twice in one batch.
            var result = await s.Controller(Alice, TwoItems()).Confirm(s.AliceCourse, new ConfirmSyllabusDto
            {
                Items =
                {
                    new ConfirmSyllabusItemDto { Title = "Midterm", DueDate = new DateOnly(2026, 10, 20) },
                    new ConfirmSyllabusItemDto { Title = "Quiz 3", DueDate = new DateOnly(2026, 11, 2) },
                    new ConfirmSyllabusItemDto { Title = "quiz 3", DueDate = new DateOnly(2026, 11, 2) }
                }
            }, default);

            var saved = (ConfirmSyllabusResultDto)((OkObjectResult)result.Result!).Value!;
            Assert.Equal(3, saved.Created);
            Assert.Equal(new[] { "Midterm", "quiz 3" }, saved.LikelyDuplicates);
        }

        [Fact]
        public async Task A_bad_row_saves_nothing_at_all()
        {
            using var s = new Setup();

            var result = await s.Controller(Alice, TwoItems()).Confirm(s.AliceCourse, new ConfirmSyllabusDto
            {
                Items =
                {
                    new ConfirmSyllabusItemDto { Title = "Fine", DueDate = new DateOnly(2026, 10, 1) },
                    new ConfirmSyllabusItemDto { Title = "Bad year", DueDate = new DateOnly(1999, 10, 1) }
                }
            }, default);

            Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Empty(s.Fixture.Db.Assignments);
        }

        // ---------- date-only deadlines on hand-entered assignments ----------

        [Fact]
        public void End_of_day_is_2359_wall_clock()
        {
            var end = AssignmentsController.EndOfDay(new DateTime(2026, 10, 14, 8, 30, 0));

            Assert.Equal(new DateTime(2026, 10, 14, 23, 59, 0), end);
            Assert.Equal(DateTimeKind.Unspecified, end.Kind);
        }
    }
}
