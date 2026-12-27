using System.ComponentModel.DataAnnotations;

namespace PursuitHQ.API.DTOs.Auth
{
    /// <summary>
    /// The one-time question for accounts made before sign-up asked for a date
    /// of birth. It can be answered once; changing it afterwards goes through
    /// support, or the question would be a door to try another year.
    /// </summary>
    public class SetDateOfBirthDto
    {
        [Required(ErrorMessage = "Enter your date of birth.")]
        public DateOnly? DateOfBirth { get; set; }
    }
}
