
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebLeadAI.Models;

namespace WebLeadAI.Security;

public sealed class PasswordResetTokenProviderOptions
    : DataProtectionTokenProviderOptions
{
    public PasswordResetTokenProviderOptions()
    {
        Name = "YumexoPasswordReset";
        TokenLifespan = TimeSpan.FromMinutes(30);
    }
}

public sealed class PasswordResetTokenProvider
    : DataProtectorTokenProvider<ApplicationUser>
{
    public PasswordResetTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<PasswordResetTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}
