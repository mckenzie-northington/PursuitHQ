using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PursuitHQ.API.Data;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// Verification links: one student's link confirms only that student, a
    /// tampered or wrong token fails, and verification links live on their
    /// own three-day provider rather than the one-hour reset clock.
    /// </summary>
    public sealed class EmailVerificationTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _services;

        public EmailVerificationTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(_connection));

            // The same token setup as Program.cs.
            services.AddIdentityCore<ApplicationUser>(options =>
                {
                    options.Tokens.EmailConfirmationTokenProvider =
                        EmailConfirmationTokenProvider<ApplicationUser>.ProviderName;
                })
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders()
                .AddTokenProvider<EmailConfirmationTokenProvider<ApplicationUser>>(
                    EmailConfirmationTokenProvider<ApplicationUser>.ProviderName);

            _services = services.BuildServiceProvider();

            using var scope = _services.CreateScope();
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
        }

        private async Task<(UserManager<ApplicationUser> Users, ApplicationUser Alice, ApplicationUser Bob)> SeedAsync(
            IServiceScope scope)
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var alice = new ApplicationUser { UserName = "alice@example.edu", Email = "alice@example.edu" };
            var bob = new ApplicationUser { UserName = "bob@example.edu", Email = "bob@example.edu" };

            Assert.True((await users.CreateAsync(alice)).Succeeded);
            Assert.True((await users.CreateAsync(bob)).Succeeded);

            return (users, alice, bob);
        }

        [Fact]
        public async Task A_students_own_link_verifies_them()
        {
            using var scope = _services.CreateScope();
            var (users, alice, _) = await SeedAsync(scope);

            Assert.False(alice.EmailConfirmed);

            var token = await users.GenerateEmailConfirmationTokenAsync(alice);
            Assert.True((await users.ConfirmEmailAsync(alice, token)).Succeeded);
            Assert.True((await users.FindByIdAsync(alice.Id))!.EmailConfirmed);
        }

        [Fact]
        public async Task One_students_link_cannot_verify_another()
        {
            using var scope = _services.CreateScope();
            var (users, alice, bob) = await SeedAsync(scope);

            var alicesToken = await users.GenerateEmailConfirmationTokenAsync(alice);

            Assert.False((await users.ConfirmEmailAsync(bob, alicesToken)).Succeeded);
            Assert.False((await users.FindByIdAsync(bob.Id))!.EmailConfirmed);
        }

        [Fact]
        public async Task A_tampered_token_fails()
        {
            using var scope = _services.CreateScope();
            var (users, alice, _) = await SeedAsync(scope);

            var token = await users.GenerateEmailConfirmationTokenAsync(alice);
            var tampered = token[..^4] + (token.EndsWith("AAAA") ? "BBBB" : "AAAA");

            Assert.False((await users.ConfirmEmailAsync(alice, tampered)).Succeeded);
        }

        [Fact]
        public async Task A_password_reset_token_is_not_a_verification_token()
        {
            using var scope = _services.CreateScope();
            var (users, alice, _) = await SeedAsync(scope);

            var resetToken = await users.GeneratePasswordResetTokenAsync(alice);

            Assert.False((await users.ConfirmEmailAsync(alice, resetToken)).Succeeded);
        }

        [Fact]
        public void Verification_links_last_three_days()
        {
            Assert.Equal(TimeSpan.FromDays(3), new EmailConfirmationTokenProviderOptions().TokenLifespan);
        }

        public void Dispose()
        {
            _services.Dispose();
            _connection.Dispose();
        }
    }
}
