using System.ComponentModel.DataAnnotations;

namespace PursuitHQ.API.DTOs.Auth
{
    /// <summary>The two values from a verification link.</summary>
    public class ConfirmEmailDto
    {
        [Required, MaxLength(100)]
        public string UserId { get; set; } = string.Empty;

        [Required, MaxLength(2000)]
        public string Token { get; set; } = string.Empty;
    }
}
