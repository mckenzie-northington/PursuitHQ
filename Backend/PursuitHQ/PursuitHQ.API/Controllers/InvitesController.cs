using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Students;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Opening and using a group invite link.
    ///
    /// The link is the permission: holding it is what lets somebody in without
    /// being connected to anybody in the group. That is the whole point of a
    /// link, and why admins can turn one off at any time and every link
    /// expires.
    ///
    /// A link that does not exist, has expired or has been turned off all get
    /// the same answer, so the endpoint never says which.
    /// </summary>
    [Route("api/invites")]
    [EnableRateLimiting("invite")]
    public class InvitesController : ApiControllerBase
    {
        private readonly ApplicationDbContext _db;

        public InvitesController(ApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// What the invite page shows. Anonymous, because the link is often
        /// opened by somebody who has not signed up yet and is deciding whether
        /// to.
        /// </summary>
        [HttpGet("{token}")]
        [AllowAnonymous]
        public async Task<ActionResult<InvitePreviewDto>> Preview(string token, CancellationToken ct)
        {
            var link = await WorkingLinkAsync(token, ct);
            if (link is null) return NotFound(InvalidLink());

            var conversation = link.Conversation!;
            var activeMembers = conversation.Members.Where(m => m.Status == MembershipStatus.Active);

            // Only an authenticated caller can be told they are already in.
            // The claim is read directly: CurrentUserId throws when anonymous.
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            return Ok(new InvitePreviewDto
            {
                GroupName = conversation.Name ?? "Group chat",
                Description = conversation.Description,
                MemberCount = activeMembers.Count(),
                ExpiresAtUtc = DateTime.SpecifyKind(link.ExpiresAtUtc, DateTimeKind.Utc),
                ConversationId = userId is not null && activeMembers.Any(m => m.UserId == userId)
                    ? conversation.Id
                    : null
            });
        }

        [HttpPost("{token}/join")]
        public async Task<ActionResult<JoinedGroupDto>> Join(string token, CancellationToken ct)
        {
            var link = await WorkingLinkAsync(token, ct);
            if (link is null) return NotFound(InvalidLink());

            var conversation = link.Conversation!;
            var me = CurrentUserId;
            var mine = conversation.Members.FirstOrDefault(m => m.UserId == me);

            // Joining twice is not an error: the page just takes them to the chat.
            if (mine?.Status == MembershipStatus.Active)
            {
                return Ok(new JoinedGroupDto { ConversationId = conversation.Id, AlreadyMember = true });
            }

            var others = conversation.Members
                .Where(m => m.Status == MembershipStatus.Active)
                .Select(m => m.UserId)
                .ToList();

            // A block works across groups too. Without this, a link posted
            // somewhere public is a way back in front of somebody who blocked
            // you. Which member it was is not said.
            var blocked = await _db.Connections.AnyAsync(
                c => c.Status == ConnectionStatus.Blocked
                     && ((c.RequesterId == me && others.Contains(c.AddresseeId))
                         || (c.AddresseeId == me && others.Contains(c.RequesterId))), ct);

            if (blocked)
            {
                return StatusCode(403, new ApiErrorDto("CannotJoin", "You can't join this group."));
            }

            if (others.Count >= ConversationsController.MaxGroupMembers)
            {
                return BadRequest(new ApiErrorDto(
                    "TooManyMembers",
                    $"This group is full. A group can hold {ConversationsController.MaxGroupMembers} people."));
            }

            var now = DateTime.UtcNow;

            if (mine is null)
            {
                conversation.Members.Add(new ConversationMember
                {
                    UserId = me,
                    Status = MembershipStatus.Active,
                    Role = ConversationRole.Member,
                    InvitedById = link.CreatedByUserId,
                    JoinedAt = now,
                    LastReadAt = now
                });
            }
            else
            {
                // Somebody who had an invitation by name, or who left before.
                // Back in as a plain member, like a re-invitation.
                mine.Status = MembershipStatus.Active;
                mine.Role = ConversationRole.Member;
                mine.InvitedById ??= link.CreatedByUserId;
                mine.JoinedAt = now;
                mine.LeftAt = null;
                mine.LastReadAt = now;
            }

            link.UseCount++;

            var user = await _db.Users
                .Where(u => u.Id == me)
                .Select(u => new { u.FirstName, u.LastName })
                .FirstOrDefaultAsync(ct);
            var name = user is null ? "Someone" : $"{user.FirstName} {user.LastName}".Trim();

            _db.Messages.Add(new Message
            {
                ConversationId = conversation.Id,
                SenderId = me,
                Body = $"{name} joined with an invite link",
                Kind = MessageKind.System,
                SentAt = now
            });
            conversation.LastMessageAt = now;

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Two taps at once: the unique (conversation, user) index
                // refused the second row. The first one got them in.
                return Ok(new JoinedGroupDto { ConversationId = conversation.Id, AlreadyMember = true });
            }

            return Ok(new JoinedGroupDto { ConversationId = conversation.Id, AlreadyMember = false });
        }

        /// <summary>The link if it works right now, with its group and members.</summary>
        private async Task<GroupInvite?> WorkingLinkAsync(string token, CancellationToken ct)
        {
            if (!InviteTokens.LooksValid(token)) return null;

            var hash = InviteTokens.Hash(token);
            var now = DateTime.UtcNow;

            return await _db.GroupInvites
                .Include(i => i.Conversation!).ThenInclude(c => c.Members)
                .FirstOrDefaultAsync(
                    i => i.TokenHash == hash
                         && i.RevokedAtUtc == null
                         && i.ExpiresAtUtc > now
                         && i.Conversation!.IsGroup, ct);
        }

        private static ApiErrorDto InvalidLink() =>
            new("InviteNotFound", "This invite link doesn't work any more. Ask the group for a new one.");
    }
}
