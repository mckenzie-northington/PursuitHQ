using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Controllers;
using PursuitHQ.API.DTOs.Students;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// The one invariant whose failure would be serious rather than
    /// embarrassing: a student can only reach conversations they are a member
    /// of.
    ///
    /// Every controller in this app derives the acting user from the JWT rather
    /// than from the request, and filters every query by it. That is a
    /// convention, held in place by nothing but care, and conventions are what
    /// quietly stop being true during a refactor six months from now. These
    /// tests are what notices.
    ///
    /// Note what an outsider gets: 404, never 403. "You are not allowed to see
    /// this" confirms the thing exists, which is a smaller leak than the content
    /// but a leak all the same. The assertions check for NotFound on purpose -
    /// if somebody ever "helpfully" changes these to Forbid, a test fails and
    /// the reason is written here.
    /// </summary>
    public class ConversationIsolationTests
    {
        private const string Alice = "user-alice";
        private const string Bob = "user-bob";
        private const string Mallory = "user-mallory";

        private static ConversationsController ControllerFor(TestDb fixture, string userId) =>
            new ConversationsController(fixture.Db, new NoConnections(), new NoStorage())
                .AsUser(userId);

        private static TestDb SeedAliceAndBobTalking(out int conversationId, out int messageId)
        {
            var fixture = new TestDb();

            fixture.AddUser(Alice, "Alice");
            fixture.AddUser(Bob, "Bob");
            fixture.AddUser(Mallory, "Mallory");

            (conversationId, messageId) = fixture.AddConversation(
                Alice, "meet me at the library at six", Alice, Bob);

            return fixture;
        }

        [Fact]
        public async Task A_member_can_read_the_conversation()
        {
            // The control. Without this, every test below could be passing
            // because the seed data is broken rather than because the check works.
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out _);

            var result = await ControllerFor(fixture, Bob)
                .GetMessages(conversationId, before: null, CancellationToken.None);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var messages = Assert.IsType<List<MessageDto>>(ok.Value);

            Assert.Single(messages);
            Assert.Equal("meet me at the library at six", messages[0].Body);
        }

        [Fact]
        public async Task An_outsider_cannot_read_the_messages()
        {
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out _);

            var result = await ControllerFor(fixture, Mallory)
                .GetMessages(conversationId, before: null, CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result.Result);
        }

        [Fact]
        public async Task An_outsider_cannot_edit_a_message()
        {
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out var messageId);

            var result = await ControllerFor(fixture, Mallory).EditMessage(
                conversationId,
                messageId,
                new EditMessageDto { Body = "meet me at the docks at midnight" },
                CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result.Result);

            // Refused is not the same as unchanged. Check the row.
            var message = await fixture.Db.Messages.AsNoTracking()
                .FirstAsync(m => m.Id == messageId);

            Assert.Equal("meet me at the library at six", message.Body);
            Assert.Null(message.EditedAt);
        }

        [Fact]
        public async Task An_outsider_cannot_delete_a_message()
        {
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out var messageId);

            var result = await ControllerFor(fixture, Mallory)
                .DeleteMessage(conversationId, messageId, CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result);

            var message = await fixture.Db.Messages.AsNoTracking()
                .FirstAsync(m => m.Id == messageId);

            Assert.Null(message.DeletedAt);
            Assert.Equal("meet me at the library at six", message.Body);
        }

        [Fact]
        public async Task A_member_cannot_edit_somebody_elses_message()
        {
            // Being in the room is not the same as owning what was said in it.
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out var messageId);

            var result = await ControllerFor(fixture, Bob).EditMessage(
                conversationId,
                messageId,
                new EditMessageDto { Body = "Alice said something she did not say" },
                CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result.Result);

            var message = await fixture.Db.Messages.AsNoTracking()
                .FirstAsync(m => m.Id == messageId);

            Assert.Equal("meet me at the library at six", message.Body);
        }

        [Fact]
        public async Task A_member_who_left_cannot_read_the_conversation()
        {
            // Membership is a row with a status, not a row that gets removed, so
            // "left" and "never joined" are different states in the database and
            // only one of them is obvious to check for.
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out _);

            var membership = await fixture.Db.ConversationMembers
                .FirstAsync(m => m.ConversationId == conversationId && m.UserId == Bob);

            membership.Status = MembershipStatus.Left;
            membership.LeftAt = DateTime.UtcNow;
            await fixture.Db.SaveChangesAsync();

            var result = await ControllerFor(fixture, Bob)
                .GetMessages(conversationId, before: null, CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result.Result);
        }

        [Fact]
        public async Task An_invited_but_not_joined_user_cannot_read_the_conversation()
        {
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out _);

            fixture.Db.ConversationMembers.Add(new ConversationMember
            {
                ConversationId = conversationId,
                UserId = Mallory,
                Status = MembershipStatus.Invited,
                InvitedById = Alice
            });

            await fixture.Db.SaveChangesAsync();

            var result = await ControllerFor(fixture, Mallory)
                .GetMessages(conversationId, before: null, CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result.Result);
        }

        // ------------------------------------------------------------------
        // Group invite links. The link is a way into a group without being
        // connected to anybody, so the same rules apply as above: outsiders
        // and plain members get 404, and nothing about the group leaks
        // beyond its name and head count.
        // ------------------------------------------------------------------

        private const string Carol = "user-carol";

        /// <summary>Alice owns a group with Bob in it; Mallory and Carol are outside.</summary>
        private static TestDb SeedGroup(out int groupId)
        {
            var fixture = new TestDb();

            fixture.AddUser(Alice, "Alice");
            fixture.AddUser(Bob, "Bob");
            fixture.AddUser(Mallory, "Mallory");
            fixture.AddUser(Carol, "Carol");

            // AddConversation makes 3+ members a group; Carol is added then
            // removed so the group starts with Alice and Bob only.
            (groupId, _) = fixture.AddConversation(Alice, "study group tonight", Alice, Bob, Carol);

            var id = groupId;
            var conversation = fixture.Db.Conversations.Single(c => c.Id == id);
            conversation.Name = "Calc II study group";

            foreach (var m in fixture.Db.ConversationMembers.Where(m => m.ConversationId == id).ToList())
            {
                if (m.UserId == Alice) m.Role = ConversationRole.Owner;
                if (m.UserId == Carol) fixture.Db.ConversationMembers.Remove(m);
            }

            fixture.Db.SaveChanges();
            return fixture;
        }

        private static InvitesController InvitesFor(TestDb fixture, string? userId)
        {
            var controller = new InvitesController(fixture.Db);
            if (userId is not null) return controller.AsUser(userId);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext()
            };
            return controller;
        }

        private static async Task<CreatedInviteLinkDto> CreateLinkAsync(TestDb fixture, int groupId, int days = 7)
        {
            var result = await ControllerFor(fixture, Alice)
                .CreateInviteLink(groupId, new CreateInviteLinkDto { Days = days }, CancellationToken.None);

            return Assert.IsType<CreatedInviteLinkDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        }

        private static bool IsActiveMember(TestDb fixture, int groupId, string userId) =>
            fixture.Db.ConversationMembers.Any(
                m => m.ConversationId == groupId && m.UserId == userId && m.Status == MembershipStatus.Active);

        [Fact]
        public async Task Only_a_hash_of_the_invite_token_is_stored()
        {
            using var fixture = SeedGroup(out var groupId);

            var link = await CreateLinkAsync(fixture, groupId);
            var stored = fixture.Db.GroupInvites.Single();

            Assert.False(string.IsNullOrEmpty(link.Token));
            Assert.NotEqual(link.Token, stored.TokenHash);
            Assert.Equal(InviteTokens.Hash(link.Token), stored.TokenHash);
            Assert.DoesNotContain(link.Token, stored.TokenHash);
        }

        [Theory]
        [InlineData(Bob)]      // a member, but not an admin
        [InlineData(Mallory)]  // not in the group at all
        public async Task Only_admins_can_make_list_or_turn_off_links(string userId)
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            var controller = ControllerFor(fixture, userId);

            var create = await controller.CreateInviteLink(groupId, new CreateInviteLinkDto(), CancellationToken.None);
            var list = await controller.InviteLinks(groupId, CancellationToken.None);
            var revoke = await controller.RevokeInviteLink(groupId, link.Id, CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(create.Result);
            Assert.IsType<NotFoundObjectResult>(list.Result);
            Assert.IsType<NotFoundObjectResult>(revoke);
            Assert.Null(fixture.Db.GroupInvites.Single().RevokedAtUtc);
        }

        [Fact]
        public async Task An_admin_of_another_group_cannot_turn_off_this_groups_link()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            // Mallory owns a group of her own, and guesses the link's id.
            var (otherGroup, _) = fixture.AddConversation(Mallory, "hi", Mallory, Carol, Bob);
            fixture.Db.ConversationMembers.Single(m => m.ConversationId == otherGroup && m.UserId == Mallory)
                .Role = ConversationRole.Owner;
            fixture.Db.SaveChanges();

            var result = await ControllerFor(fixture, Mallory)
                .RevokeInviteLink(otherGroup, link.Id, CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result);
            Assert.Null(fixture.Db.GroupInvites.Single().RevokedAtUtc);
        }

        [Fact]
        public async Task A_direct_chat_cannot_have_an_invite_link()
        {
            using var fixture = SeedAliceAndBobTalking(out var conversationId, out _);

            var result = await ControllerFor(fixture, Alice)
                .CreateInviteLink(conversationId, new CreateInviteLinkDto(), CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Empty(fixture.Db.GroupInvites);
        }

        [Fact]
        public async Task The_signed_out_preview_shows_the_name_and_count_only()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            var result = await InvitesFor(fixture, null).Preview(link.Token, CancellationToken.None);
            var preview = Assert.IsType<InvitePreviewDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

            Assert.Equal("Calc II study group", preview.GroupName);
            Assert.Equal(2, preview.MemberCount);
            Assert.Null(preview.ConversationId);

            // The DTO has no members, no messages: nothing else to check, and
            // this fails if somebody adds them.
            Assert.Equal(
                new[] { "ConversationId", "Description", "ExpiresAtUtc", "GroupName", "MemberCount" },
                typeof(InvitePreviewDto).GetProperties().Select(p => p.Name).OrderBy(n => n));
        }

        [Fact]
        public async Task Joining_with_a_link_lets_an_outsider_read_the_group()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            var join = await InvitesFor(fixture, Mallory).Join(link.Token, CancellationToken.None);
            var joined = Assert.IsType<JoinedGroupDto>(Assert.IsType<OkObjectResult>(join.Result).Value);

            Assert.Equal(groupId, joined.ConversationId);
            Assert.False(joined.AlreadyMember);
            Assert.True(IsActiveMember(fixture, groupId, Mallory));
            Assert.Equal(ConversationRole.Member,
                fixture.Db.ConversationMembers.Single(m => m.ConversationId == groupId && m.UserId == Mallory).Role);
            Assert.Equal(1, fixture.Db.GroupInvites.Single().UseCount);
            Assert.Contains(fixture.Db.Messages, m => m.Kind == MessageKind.System && m.Body.Contains("invite link"));

            var read = await ControllerFor(fixture, Mallory)
                .GetMessages(groupId, before: null, CancellationToken.None);
            Assert.IsType<OkObjectResult>(read.Result);
        }

        [Fact]
        public async Task Joining_twice_adds_nobody_twice()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            await InvitesFor(fixture, Mallory).Join(link.Token, CancellationToken.None);
            var again = await InvitesFor(fixture, Mallory).Join(link.Token, CancellationToken.None);

            Assert.True(Assert.IsType<JoinedGroupDto>(Assert.IsType<OkObjectResult>(again.Result).Value).AlreadyMember);
            Assert.Single(fixture.Db.ConversationMembers, m => m.ConversationId == groupId && m.UserId == Mallory);
            Assert.Equal(1, fixture.Db.GroupInvites.Single().UseCount);
        }

        [Fact]
        public async Task A_turned_off_link_stops_working()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            Assert.IsType<NoContentResult>(
                await ControllerFor(fixture, Alice).RevokeInviteLink(groupId, link.Id, CancellationToken.None));

            Assert.IsType<NotFoundObjectResult>((await InvitesFor(fixture, null).Preview(link.Token, default)).Result);
            Assert.IsType<NotFoundObjectResult>((await InvitesFor(fixture, Mallory).Join(link.Token, default)).Result);
            Assert.False(IsActiveMember(fixture, groupId, Mallory));
        }

        [Fact]
        public async Task An_expired_link_stops_working()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            fixture.Db.GroupInvites.Single().ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
            fixture.Db.SaveChanges();

            Assert.IsType<NotFoundObjectResult>((await InvitesFor(fixture, Mallory).Join(link.Token, default)).Result);
            Assert.False(IsActiveMember(fixture, groupId, Mallory));
        }

        [Theory]
        [InlineData("not-a-real-token")]
        [InlineData("../../api/conversations")]
        [InlineData("")]
        public async Task A_made_up_link_gets_the_same_404(string token)
        {
            using var fixture = SeedGroup(out var groupId);
            await CreateLinkAsync(fixture, groupId);

            var preview = await InvitesFor(fixture, null).Preview(token, default);
            var error = Assert.IsType<ApiErrorDto>(Assert.IsType<NotFoundObjectResult>(preview.Result).Value);

            Assert.Equal("InviteNotFound", error.Error);
        }

        [Fact]
        public async Task Somebody_blocked_by_a_member_cannot_join()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            fixture.Db.Connections.Add(new Connection
            {
                RequesterId = Mallory,
                AddresseeId = Bob,
                Status = ConnectionStatus.Blocked,
                BlockedById = Bob
            });
            fixture.Db.SaveChanges();

            var join = await InvitesFor(fixture, Mallory).Join(link.Token, CancellationToken.None);

            Assert.Equal(403, Assert.IsType<ObjectResult>(join.Result).StatusCode);
            Assert.False(IsActiveMember(fixture, groupId, Mallory));
        }

        [Fact]
        public async Task Somebody_who_left_comes_back_as_a_plain_member()
        {
            using var fixture = SeedGroup(out var groupId);
            var link = await CreateLinkAsync(fixture, groupId);

            var bob = fixture.Db.ConversationMembers.Single(m => m.ConversationId == groupId && m.UserId == Bob);
            bob.Role = ConversationRole.Admin;
            fixture.Db.SaveChanges();

            await ControllerFor(fixture, Bob).RemoveMember(groupId, "me", CancellationToken.None);
            await InvitesFor(fixture, Bob).Join(link.Token, CancellationToken.None);

            var row = fixture.Db.ConversationMembers.Single(m => m.ConversationId == groupId && m.UserId == Bob);
            Assert.Equal(MembershipStatus.Active, row.Status);
            Assert.Equal(ConversationRole.Member, row.Role);
            Assert.Null(row.LeftAt);
        }

        [Fact]
        public async Task A_group_can_have_only_a_few_working_links()
        {
            using var fixture = SeedGroup(out var groupId);

            for (var i = 0; i < ConversationsController.MaxActiveInviteLinks; i++)
            {
                await CreateLinkAsync(fixture, groupId);
            }

            var extra = await ControllerFor(fixture, Alice)
                .CreateInviteLink(groupId, new CreateInviteLinkDto(), CancellationToken.None);

            Assert.IsType<BadRequestObjectResult>(extra.Result);
        }
    }
}
