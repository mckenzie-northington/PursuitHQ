using System.ComponentModel.DataAnnotations;

namespace PursuitHQ.API.DTOs.Students
{
    public class CreateInviteLinkDto
    {
        /// <summary>How long the link works. The page offers 1, 7 or 30.</summary>
        [Range(1, 30, ErrorMessage = "A link can last between 1 and 30 days.")]
        public int Days { get; set; } = 7;
    }

    /// <summary>A link as admins see it in the group's settings. No token.</summary>
    public class InviteLinkDto
    {
        public int Id { get; set; }
        public string CreatedByName { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public int UseCount { get; set; }
    }

    /// <summary>
    /// Returned once, when the link is made. The token is in here and nowhere
    /// else: only its hash is stored.
    /// </summary>
    public class CreatedInviteLinkDto : InviteLinkDto
    {
        public string Token { get; set; } = string.Empty;
    }

    /// <summary>
    /// What somebody holding the link may see before joining. Deliberately
    /// little: the name, the head count, the picture's presence - never who is
    /// in it or what has been said.
    /// </summary>
    public class InvitePreviewDto
    {
        public string GroupName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int MemberCount { get; set; }
        public DateTime ExpiresAtUtc { get; set; }

        /// <summary>Set when the caller is signed in and already in the group.</summary>
        public int? ConversationId { get; set; }
    }

    public class JoinedGroupDto
    {
        public int ConversationId { get; set; }
        public bool AlreadyMember { get; set; }
    }
}
