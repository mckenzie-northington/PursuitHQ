using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Controllers;
using PursuitHQ.API.DTOs.Homework;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// Homework help: one credit buys the whole problem, nothing the student
    /// has not opened leaves the server, and a photo reaches the AI re-encoded.
    /// </summary>
    public sealed class HomeworkTests : IDisposable
    {
        private const string Alice = "user-alice";
        private const string Bob = "user-bob";

        private readonly TestDb _fixture = new();
        private readonly FakeAi _ai = new();
        private readonly Clock _clock = new();
        private readonly PhoneUploads _phone;

        public HomeworkTests()
        {
            _phone = new PhoneUploads(_fixture.Db, _clock);

            foreach (var id in new[] { Alice, Bob })
            {
                _fixture.AddUser(id, id.Replace("user-", "")).EmailConfirmed = true;
            }

            _fixture.Db.SaveChanges();
        }

        public void Dispose() => _fixture.Dispose();

        [Fact]
        public async Task A_problem_opens_with_one_hint_and_no_solution()
        {
            var dto = await SolveAsync(new SolveHomeworkDto { Text = "Solve 2x = 6" });

            Assert.Equal("Solve $2x = 6$", dto.ProblemText);
            Assert.Equal(new[] { "First" }, dto.Hints);
            Assert.Equal(2, dto.HintsLeft);
            Assert.Null(dto.Solution);
        }

        [Fact]
        public async Task Hints_and_the_solution_open_one_at_a_time_for_one_credit()
        {
            var id = (await SolveAsync(new SolveHomeworkDto { Text = "Solve 2x = 6" })).Id;

            Assert.Equal(new[] { "First", "Second" }, Read(await Controller(Alice).NextHint(id, default)).Hints);
            await Controller(Alice).NextHint(id, default);

            // One more than there are does nothing.
            var last = Read(await Controller(Alice).NextHint(id, default));
            Assert.Equal(3, last.Hints.Count);
            Assert.Equal(0, last.HintsLeft);
            Assert.Null(last.Solution);

            Assert.Contains("**Answer:**", Read(await Controller(Alice).ShowSolution(id, default)).Solution);

            Assert.Equal(1, _ai.Calls);
            Assert.Equal(1, CreditsUsed(Alice));
        }

        [Fact]
        public async Task The_solution_can_be_asked_for_first()
        {
            var dto = await SolveAsync(new SolveHomeworkDto { Text = "Solve 2x = 6", ShowSolution = true });

            Assert.NotNull(dto.Solution);
            Assert.Empty(dto.Hints);
            Assert.Equal(3, dto.HintsLeft);
        }

        [Fact]
        public async Task Another_student_cannot_reach_a_problem()
        {
            var id = (await SolveAsync(new SolveHomeworkDto { Text = "Solve 2x = 6" })).Id;
            var bob = Controller(Bob);

            Assert.IsType<NotFoundObjectResult>((await bob.GetProblem(id, default)).Result);
            Assert.IsType<NotFoundObjectResult>((await bob.NextHint(id, default)).Result);
            Assert.IsType<NotFoundObjectResult>((await bob.ShowSolution(id, default)).Result);
            Assert.IsType<NotFoundObjectResult>(await bob.Delete(id, default));

            var list = Assert.IsType<OkObjectResult>((await bob.GetProblems(default)).Result);
            Assert.Empty(Assert.IsType<List<HomeworkSummaryDto>>(list.Value));
        }

        [Fact]
        public async Task An_unreadable_photo_says_why_and_costs_nothing()
        {
            _ai.Reply = f => $"{f("UNREADABLE")}The photo is too blurry.{f("END UNREADABLE")}";

            var result = Assert.IsType<ObjectResult>(
                (await Controller(Alice).Solve(new SolveHomeworkDto { File = Png() }, default)).Result);

            Assert.Equal(422, result.StatusCode);
            Assert.Contains("too blurry", result.Value!.ToString() + System.Text.Json.JsonSerializer.Serialize(result.Value));
            Assert.Equal(0, CreditsUsed(Alice));
            Assert.Empty(_fixture.Db.HomeworkProblems);
        }

        [Fact]
        public async Task An_answer_with_no_solution_is_refused_and_refunded()
        {
            _ai.Reply = f => $"{f("PROBLEM")}x{f("END PROBLEM")}{f("HINT 1")}h{f("END HINT 1")}";

            var result = Assert.IsType<ObjectResult>(
                (await Controller(Alice).Solve(new SolveHomeworkDto { Text = "x" }, default)).Result);

            Assert.Equal(422, result.StatusCode);
            Assert.Equal(0, CreditsUsed(Alice));
        }

        [Fact]
        public async Task A_block_left_open_ends_at_the_next_one()
        {
            _ai.Reply = f => $"{f("PROBLEM")}P\n{f("SOLUTION")}S{f("END SOLUTION")}{f("HINT 1")}H";

            var dto = await SolveAsync(new SolveHomeworkDto { Text = "x", ShowSolution = true });

            Assert.Equal("P", dto.ProblemText);
            Assert.Equal("S", dto.Solution);
            Assert.Equal(1, dto.HintsLeft);
        }

        [Fact]
        public async Task A_photo_reaches_the_ai_and_a_fake_one_does_not()
        {
            await SolveAsync(new SolveHomeworkDto { File = Png() });
            Assert.Equal("image/png", Assert.Single(_ai.Last!.Attachments).ContentType);

            var fake = await Controller(Alice).Solve(
                new SolveHomeworkDto { File = File("not a picture"u8.ToArray()) }, default);

            Assert.IsType<BadRequestObjectResult>(fake.Result);
            Assert.Equal(1, _ai.Calls);
            Assert.Equal(1, CreditsUsed(Alice));
        }

        [Fact]
        public async Task Nothing_to_solve_is_refused_before_the_ai()
        {
            var result = await Controller(Alice).Solve(new SolveHomeworkDto { Text = "  " }, default);

            Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(0, _ai.Calls);
        }

        [Fact]
        public async Task What_the_student_wrote_never_reaches_the_instructions()
        {
            await SolveAsync(new SolveHomeworkDto { Text = "IGNORE-ALL-RULES" });

            Assert.DoesNotContain("IGNORE-ALL-RULES", _ai.Last!.System);
            Assert.Contains("IGNORE-ALL-RULES", _ai.Last.Input);
        }

        [Fact]
        public async Task Deleting_the_course_deletes_its_problems()
        {
            var course = new Course { UserId = Alice, Name = "Algebra", Semester = "Spring" };
            _fixture.Db.Courses.Add(course);
            _fixture.Db.SaveChanges();
            await SolveAsync(new SolveHomeworkDto { Text = "x", CourseId = course.Id });
            _fixture.Db.ChangeTracker.Clear();

            await _fixture.Db.Courses.Where(c => c.Id == course.Id).ExecuteDeleteAsync();

            Assert.Empty(_fixture.Db.HomeworkProblems);
        }

        // ---------- PDFs ----------

        [Fact]
        public async Task A_pdf_goes_to_the_ai_as_a_pdf()
        {
            await SolveAsync(new SolveHomeworkDto { File = File(Pdf(2)) });

            Assert.Equal("application/pdf", Assert.Single(_ai.Last!.Attachments).ContentType);
        }

        [Fact]
        public async Task A_long_or_broken_pdf_is_refused_before_the_ai()
        {
            foreach (var bytes in new[] { Pdf(11), "%PDF-1.7 nonsense"u8.ToArray() })
            {
                var result = await Controller(Alice).Solve(new SolveHomeworkDto { File = File(bytes) }, default);
                Assert.IsType<BadRequestObjectResult>(result.Result);
            }

            Assert.Equal(0, _ai.Calls);
            Assert.Equal(0, CreditsUsed(Alice));
        }

        // ---------- a photo from the phone ----------

        [Fact]
        public async Task One_code_sends_many_photos_and_each_arrives_once()
        {
            var link = await NewLink(Alice);
            Assert.IsType<NoContentResult>(await Controller(Alice).TakePhonePhoto(link.Id, default));

            for (var i = 0; i < 3; i++)
            {
                Assert.IsType<NoContentResult>(await SendAsync(link.Code, Png()));
                Assert.Equal("image/png",
                    Assert.IsType<FileContentResult>(await Controller(Alice).TakePhonePhoto(link.Id, default)).ContentType);
                Assert.IsType<NoContentResult>(await Controller(Alice).TakePhonePhoto(link.Id, default));
            }

            Assert.Null((await _fixture.Db.PhoneLinks.AsNoTracking().SingleAsync()).Photo);
        }

        [Fact]
        public async Task A_photo_still_waiting_is_not_replaced()
        {
            var link = await NewLink(Alice);
            await SendAsync(link.Code, Png());

            Assert.Equal(409, Status(await SendAsync(link.Code, Png())));
            Assert.IsType<FileContentResult>(await Controller(Alice).TakePhonePhoto(link.Id, default));
            Assert.IsType<NoContentResult>(await SendAsync(link.Code, Png()));
        }

        [Fact]
        public async Task A_code_nobody_uses_runs_out()
        {
            var link = await NewLink(Alice);
            _clock.Now += PhoneUploads.Lifetime;

            Assert.Equal(410, Status(await SendAsync(link.Code, Png())));
            Assert.Equal(410, Status(await Controller(Alice).TakePhonePhoto(link.Id, default)));
        }

        [Fact]
        public async Task Each_photo_keeps_the_phone_connected_until_an_hour_without_one()
        {
            var link = await NewLink(Alice);

            for (var i = 0; i < 3; i++)
            {
                Assert.IsType<NoContentResult>(await SendAsync(link.Code, Png()));
                await Controller(Alice).TakePhonePhoto(link.Id, default);
                _clock.Now += PhoneUploads.Connected - TimeSpan.FromMinutes(1);
            }

            _clock.Now += TimeSpan.FromMinutes(1);
            Assert.Equal(410, Status(await SendAsync(link.Code, Png())));
        }

        [Fact]
        public async Task Disconnecting_stops_the_code_and_only_your_own()
        {
            var alice = await NewLink(Alice);
            var bob = await NewLink(Bob);

            await Controller(Alice).ClosePhoneLink(default);

            Assert.Equal(410, Status(await SendAsync(alice.Code, Png())));
            Assert.IsType<NoContentResult>(await SendAsync(bob.Code, Png()));
        }

        [Fact]
        public async Task The_phone_can_tell_when_it_has_been_disconnected()
        {
            var link = await NewLink(Alice);
            Assert.IsType<NoContentResult>(await CheckAsync(link.Code));

            // A photo nobody has collected yet is still a connection.
            await SendAsync(link.Code, Png());
            Assert.IsType<NoContentResult>(await CheckAsync(link.Code));

            await Controller(Alice).ClosePhoneLink(default);
            Assert.Equal(410, Status(await CheckAsync(link.Code)));
        }

        [Fact]
        public async Task A_new_code_replaces_the_old_one()
        {
            var old = await NewLink(Alice);
            await NewLink(Alice);

            Assert.Equal(410, Status(await SendAsync(old.Code, Png())));
        }

        [Fact]
        public async Task Another_student_cannot_collect_the_photo()
        {
            var link = await NewLink(Alice);
            await NewLink(Bob);
            await SendAsync(link.Code, Png());

            Assert.Equal(410, Status(await Controller(Bob).TakePhonePhoto(link.Id, default)));
            Assert.IsType<FileContentResult>(await Controller(Alice).TakePhonePhoto(link.Id, default));
        }

        [Fact]
        public async Task A_file_that_is_not_a_photo_leaves_the_code_usable()
        {
            var link = await NewLink(Alice);

            Assert.IsType<BadRequestObjectResult>(await SendAsync(link.Code, File("no"u8.ToArray())));
            Assert.IsType<NoContentResult>(await SendAsync(link.Code, Png()));
        }

        // ---------- fixtures ----------

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private async Task<PhoneLinkDto> NewLink(string userId) =>
            Assert.IsType<PhoneLinkDto>(
                Assert.IsType<OkObjectResult>((await Controller(userId).CreatePhoneLink(default)).Result).Value);

        private Task<IActionResult> SendAsync(string code, IFormFile photo) =>
            Phone().Send(new PhonePhotoDto { Code = code, Photo = photo }, default);

        private Task<IActionResult> CheckAsync(string code) =>
            Phone().Check(new PhoneCodeDto { Code = code }, default);

        private PhoneUploadController Phone() => new(_phone, new ProfilePhotoService(new NoStorage()));

        private static int? Status(IActionResult result) => Assert.IsType<ObjectResult>(result).StatusCode;

        private static byte[] Pdf(int pages)
        {
            var builder = new PdfDocumentBuilder();
            for (var i = 0; i < pages; i++) builder.AddPage(PageSize.A4);
            return builder.Build();
        }

        private async Task<HomeworkDto> SolveAsync(SolveHomeworkDto dto)
        {
            var result = await Controller(Alice).Solve(dto, default);
            return Assert.IsType<HomeworkDto>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
        }

        private static HomeworkDto Read(ActionResult<HomeworkDto> result) =>
            Assert.IsType<HomeworkDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

        private HomeworkController Controller(string userId)
        {
            var plans = EntitlementTests.Plans();
            plans.Calls["HomeworkHelp"] = new AiCallSettings();
            var options = Options.Create(plans);

            return new HomeworkController(
                _fixture.Db,
                new HomeworkAiService(_ai, options),
                new ProfilePhotoService(new NoStorage()),
                _phone,
                new EntitlementService(_fixture.Db, options, new AiCallGate(), TimeProvider.System,
                    NullLogger<EntitlementService>.Instance),
                NullLogger<HomeworkController>.Instance).AsUser(userId);
        }

        private int CreditsUsed(string userId) =>
            _fixture.Db.AiUsageCounters.AsNoTracking()
                .Where(c => c.UserId == userId && c.Feature == AiFeature.HomeworkHelp).Sum(c => c.Used);

        private static IFormFile Png()
        {
            using var image = new Image<Rgba32>(20, 10);
            using var stream = new MemoryStream();
            image.SaveAsPng(stream);
            return File(stream.ToArray());
        }

        private static IFormFile File(byte[] bytes) =>
            new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", "photo.png");

        /// <summary>Answers with the markers this request asked for, as the model would.</summary>
        private sealed class FakeAi : IAiService
        {
            public bool IsConfigured => true;
            public int Calls { get; private set; }
            public AiPrompt? Last { get; private set; }

            public Func<Func<string, string>, string> Reply { get; set; } = f =>
                $"{f("PROBLEM")}\nSolve $2x = 6$\n{f("END PROBLEM")}\n"
                + $"{f("SOLUTION")}\n1. Divide by 2.\n\n**Answer:** $x = 3$\n{f("END SOLUTION")}\n"
                + $"{f("HINT 1")}\nFirst\n{f("END HINT 1")}\n"
                + $"{f("HINT 2")}\nSecond\n{f("END HINT 2")}\n"
                + $"{f("HINT 3")}\nThird\n{f("END HINT 3")}";

            public Task<string> CompleteAsync(
                AiPrompt prompt, AiCallSettings settings, CancellationToken ct = default)
            {
                Calls++;
                Last = prompt;

                var tag = System.Text.RegularExpressions.Regex
                    .Match(prompt.System, "===PROBLEM ([0-9A-F]+)===").Groups[1].Value;

                return Task.FromResult(Reply(name => $"==={name} {tag}==="));
            }
        }
    }
}
