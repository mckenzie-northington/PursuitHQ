using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Controllers;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Auth;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// The age rules: 16 to hold an account, 18 to buy without a parent or
    /// guardian, refusals that never name the age, and a one-time question for
    /// accounts made before sign-up asked.
    /// </summary>
    public sealed class AgeCheckTests : IDisposable
    {
        private static readonly DateOnly Today = new(2026, 12, 26);

        // ---------------------------------------------------- the rules

        [Theory]
        [InlineData("2010-12-26", 16)] // birthday today
        [InlineData("2010-12-27", 15)] // birthday tomorrow
        [InlineData("2008-12-26", 18)]
        [InlineData("2008-12-27", 17)]
        [InlineData("1990-01-01", 36)]
        public void Age_counts_whether_this_years_birthday_has_happened(string birthday, int age) =>
            Assert.Equal(age, AgePolicy.AgeOn(DateOnly.Parse(birthday), Today));

        [Fact]
        public void A_leap_day_birthday_counts_from_1_March_in_other_years()
        {
            var birthday = new DateOnly(2008, 2, 29);

            Assert.Equal(15, AgePolicy.AgeOn(birthday, new DateOnly(2024, 2, 28)));
            Assert.Equal(16, AgePolicy.AgeOn(birthday, new DateOnly(2024, 2, 29)));
            Assert.Equal(16, AgePolicy.AgeOn(birthday, new DateOnly(2025, 2, 28)));
            Assert.Equal(17, AgePolicy.AgeOn(birthday, new DateOnly(2025, 3, 1)));
        }

        [Theory]
        [InlineData("2026-12-27")] // the future
        [InlineData("1890-01-01")] // older than anyone alive
        public void An_impossible_date_is_not_an_age(string birthday)
        {
            Assert.Null(AgePolicy.AgeOn(DateOnly.Parse(birthday), Today));
            Assert.False(AgePolicy.IsOldEnough(DateOnly.Parse(birthday), Today));
        }

        [Fact]
        public void Sixteen_is_old_enough_and_fifteen_is_not()
        {
            Assert.True(AgePolicy.IsOldEnough(new DateOnly(2010, 12, 26), Today));
            Assert.False(AgePolicy.IsOldEnough(new DateOnly(2010, 12, 27), Today));
        }

        [Fact]
        public void Under_18_or_unknown_needs_a_guardians_permission()
        {
            Assert.True(AgePolicy.NeedsGuardianPermission(new DateOnly(2008, 12, 27), Today));
            Assert.True(AgePolicy.NeedsGuardianPermission(null, Today));
            Assert.False(AgePolicy.NeedsGuardianPermission(new DateOnly(2008, 12, 26), Today));
        }

        [Fact]
        public void Only_a_known_underage_date_blocks_an_account()
        {
            Assert.True(AgePolicy.IsBlocked(new DateOnly(2012, 1, 1), Today));
            Assert.False(AgePolicy.IsBlocked(null, Today));
            Assert.False(AgePolicy.IsBlocked(new DateOnly(2000, 1, 1), Today));
        }

        // ------------------------------------------------- the endpoints
        //
        // These use the real date, so ages are written relative to it.

        private static DateOnly YearsAgo(int years) => AgePolicy.Today.AddYears(-years);

        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _services;

        public AgeCheckTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(_connection));
            services.AddIdentityCore<ApplicationUser>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();

            _services = services.BuildServiceProvider();

            using var scope = _services.CreateScope();
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
        }

        /// <summary>
        /// The controller with only what these actions touch. Sign-in, tokens
        /// and email are not reached by them; null makes that loud if it changes.
        /// </summary>
        private static AuthController Controller(IServiceScope scope, string? userId = null)
        {
            var controller = new AuthController(
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                null!, null!,
                scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(),
                null!, null!, null!, null!,
                Options.Create(new EmailOptions()),
                NullLogger<AuthController>.Instance);

            return userId is null ? controller : controller.AsUser(userId);
        }

        private static async Task<ApplicationUser> AddUserAsync(IServiceScope scope, DateOnly? birthday)
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = "alice@example.edu",
                Email = "alice@example.edu",
                FirstName = "Alice",
                LastName = "Test",
                DateOfBirth = birthday
            };

            Assert.True((await users.CreateAsync(user)).Succeeded);
            return user;
        }

        private static RegisterDto Registration(DateOnly? birthday) => new()
        {
            FirstName = "Sam",
            LastName = "Test",
            Email = "sam@example.edu",
            Password = "Password1",
            DateOfBirth = birthday,
            AcceptedTerms = true
        };

        private static ApiErrorDto Error(ActionResult result) =>
            Assert.IsType<ApiErrorDto>(((ObjectResult)result).Value);

        [Theory]
        [InlineData(15)]
        [InlineData(10)]
        public async Task Sign_up_under_16_is_refused_without_naming_the_age(int age)
        {
            using var scope = _services.CreateScope();

            var result = await Controller(scope).Register(Registration(YearsAgo(age)));

            var error = Error(Assert.IsType<BadRequestObjectResult>(result.Result));
            Assert.Equal("AgeRequirement", error.Error);
            Assert.DoesNotContain("16", error.Message);
            Assert.Empty(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users);
        }

        [Fact]
        public async Task An_impossible_date_gets_the_same_refusal_as_too_young()
        {
            using var scope = _services.CreateScope();

            var tooYoung = Error((ActionResult)(await Controller(scope).Register(Registration(YearsAgo(12)))).Result!);
            var future = Error((ActionResult)(await Controller(scope).Register(Registration(AgePolicy.Today.AddDays(3)))).Result!);

            Assert.Equal(tooYoung.Message, future.Message);
        }

        [Fact]
        public async Task An_old_account_is_asked_for_its_date_of_birth()
        {
            using var scope = _services.CreateScope();
            var alice = await AddUserAsync(scope, birthday: null);

            var me = Assert.IsType<UserProfileDto>(((OkObjectResult)(await Controller(scope, alice.Id).Me()).Result!).Value);

            Assert.True(me.NeedsDateOfBirth);
            Assert.True(me.NeedsGuardianPermission);
        }

        [Fact]
        public async Task Answering_saves_the_date_and_stops_the_question()
        {
            using var scope = _services.CreateScope();
            var alice = await AddUserAsync(scope, birthday: null);

            var result = await Controller(scope, alice.Id).SetDateOfBirth(new SetDateOfBirthDto { DateOfBirth = YearsAgo(20) });

            var me = Assert.IsType<UserProfileDto>(((OkObjectResult)result.Result!).Value);
            Assert.False(me.NeedsDateOfBirth);
            Assert.False(me.NeedsGuardianPermission);
        }

        [Fact]
        public async Task The_date_can_be_given_once_and_not_changed_afterwards()
        {
            using var scope = _services.CreateScope();
            var alice = await AddUserAsync(scope, birthday: YearsAgo(15));

            var result = await Controller(scope, alice.Id).SetDateOfBirth(new SetDateOfBirthDto { DateOfBirth = YearsAgo(30) });

            Assert.IsType<ConflictObjectResult>(result.Result);
        }

        [Fact]
        public async Task An_underage_answer_blocks_the_account_but_deletes_nothing()
        {
            using var scope = _services.CreateScope();
            var alice = await AddUserAsync(scope, birthday: null);
            var controller = Controller(scope, alice.Id);

            var answer = await controller.SetDateOfBirth(new SetDateOfBirthDto { DateOfBirth = YearsAgo(14) });

            Assert.Equal(403, ((ObjectResult)answer.Result!).StatusCode);
            Assert.DoesNotContain("16", Error((ObjectResult)answer.Result!).Message);

            // Still there, and still shut on the next request.
            Assert.Single(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users);
            Assert.Equal(403, ((ObjectResult)(await controller.Me()).Result!).StatusCode);
        }

        [Fact]
        public async Task An_impossible_answer_is_not_saved()
        {
            using var scope = _services.CreateScope();
            var alice = await AddUserAsync(scope, birthday: null);

            var result = await Controller(scope, alice.Id).SetDateOfBirth(
                new SetDateOfBirthDto { DateOfBirth = AgePolicy.Today.AddDays(1) });

            Assert.IsType<BadRequestObjectResult>(result.Result);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Null((await users.FindByIdAsync(alice.Id))!.DateOfBirth);
        }

        [Fact]
        public async Task A_17_year_old_needs_a_guardians_permission()
        {
            using var scope = _services.CreateScope();
            var alice = await AddUserAsync(scope, birthday: YearsAgo(17));

            var me = Assert.IsType<UserProfileDto>(((OkObjectResult)(await Controller(scope, alice.Id).Me()).Result!).Value);

            Assert.False(me.NeedsDateOfBirth);
            Assert.True(me.NeedsGuardianPermission);
        }

        public void Dispose()
        {
            _services.Dispose();
            _connection.Dispose();
        }
    }
}
