using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Email verification links, on a longer clock than password resets.
    ///
    /// Identity's default token provider serves both, and resets are set to one
    /// hour because a reset link can take over an account. A verification link
    /// cannot - the worst it does is confirm an address the account already
    /// uses - and the first one arrives in the welcome email, which people
    /// often open the next day. Three days keeps that from failing for no
    /// reason, without changing the reset link's hour.
    /// </summary>
    public class EmailConfirmationTokenProvider<TUser> : DataProtectorTokenProvider<TUser>
        where TUser : class
    {
        public const string ProviderName = "EmailConfirmation";

        public EmailConfirmationTokenProvider(
            IDataProtectionProvider dataProtectionProvider,
            IOptions<EmailConfirmationTokenProviderOptions> options,
            ILogger<DataProtectorTokenProvider<TUser>> logger)
            : base(dataProtectionProvider, options, logger)
        {
        }
    }

    public class EmailConfirmationTokenProviderOptions : DataProtectionTokenProviderOptions
    {
        public EmailConfirmationTokenProviderOptions()
        {
            Name = EmailConfirmationTokenProvider<object>.ProviderName;
            TokenLifespan = TimeSpan.FromDays(3);
        }
    }
}
