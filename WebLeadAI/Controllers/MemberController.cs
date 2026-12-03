
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WebLeadAI.Models;
using WebLeadAI.Services;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;


namespace WebLeadAI.Controllers;

[Authorize(Policy = "MemberOnly")]
public class MemberController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;

    private readonly MemberEmailService _emailService;
    private readonly MemberEmailThrottle _emailThrottle;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<MemberController> _logger;

    public MemberController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        MemberEmailService emailService,
        MemberEmailThrottle emailThrottle,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<MemberController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _emailService = emailService;
        _emailThrottle = emailThrottle;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register()
    {
        return View(new RegisterViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting("MemberRegister")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(
        RegisterViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var baseUrl = GetTrustedBaseUrl();
        if (baseUrl is null)
        {
            _logger.LogError("YUMEXO base URL is missing or invalid.");
            ModelState.AddModelError(string.Empty,
                "Registration is temporarily unavailable.");
            return View(model);
        }

        var email = model.Email.Trim();

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            CreatedAtUtc = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(
            user, model.Password);

        if (result.Succeeded)
        {
            try
            {
                if (_emailThrottle.TryAcquire(email))
                    await SendConfirmationEmailAsync(user, email, baseUrl);

                return RedirectToAction(nameof(RegistrationComplete));
            }
            catch (Exception ex) when (ex is not OperationCanceledException
                || !HttpContext.RequestAborted.IsCancellationRequested)
            {
                // Do not log email addresses, tokens or SMTP credentials.
                _logger.LogWarning(
                    "Member confirmation email failed: {ErrorType}",
                    ex.GetType().Name);

                // Keep the unconfirmed account for the resend flow.
                return StatusCode(503,
                    "Account created, but the confirmation email could not be sent. " +
                    "Request a new verification email. Your account is not yet confirmed.");
            }
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(
                string.Empty, error.Description);
        }

        return View(model);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult RegistrationComplete()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResendConfirmation()
    {
        return View(new ResendConfirmationViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting("MemberResendConfirmation")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendConfirmation(
        ResendConfirmationViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var email = model.Email.Trim();
        var user = await _userManager.FindByEmailAsync(email);

        // Only track existing unconfirmed accounts in the in-memory limiter.
        if (user is not null &&
            !await _userManager.IsEmailConfirmedAsync(user) &&
            user.Email is string recipient &&
            !string.IsNullOrWhiteSpace(recipient) &&
            _emailThrottle.TryAcquire(recipient))
        {
            try
            {
                var baseUrl = GetTrustedBaseUrl()
                    ?? throw new InvalidOperationException(
                        "YUMEXO base URL is missing or invalid.");

                await SendConfirmationEmailAsync(user, recipient, baseUrl);
            }
            catch (Exception ex) when (ex is not OperationCanceledException
                || !HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "Member confirmation resend failed: {ErrorType}",
                    ex.GetType().Name);
            }
        }

        // Same response for unknown, confirmed, throttled and eligible accounts.
        return RedirectToAction(nameof(ResendConfirmationComplete));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResendConfirmationComplete()
    {
        return View();
    }

    private async Task SendConfirmationEmailAsync(
        ApplicationUser user, string email, string baseUrl)
    {
        var token = await _userManager
            .GenerateEmailConfirmationTokenAsync(user);

        var code = WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(token));

        var path = Url.Action(nameof(ConfirmEmail), "Member")
            ?? throw new InvalidOperationException(
                "Confirmation route is unavailable.");

        var confirmationUrl = QueryHelpers.AddQueryString(
            baseUrl + path,
            new Dictionary<string, string?>
            {
                ["userId"] = user.Id,
                ["code"] = code
            });

        await _emailService.SendAsync(
            email,
            "YUMEXO — Confirm your email",
            "Welcome to YUMEXO!\n\n" +
            "Confirm your email address using this link:\n" +
            confirmationUrl + "\n\n" +
            "If you did not create this account, ignore this email.\n\n" +
            "Create. Connect. Grow.",
            HttpContext.RequestAborted);
    }

    private string? GetTrustedBaseUrl()
    {
        var value = _configuration["Yumexo:BaseUrl"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/")
            return null;

        if (uri.Scheme != Uri.UriSchemeHttps &&
            !(_environment.IsDevelopment() && uri.IsLoopback &&
              uri.Scheme == Uri.UriSchemeHttp))
            return null;

        return uri.GetLeftPart(UriPartial.Authority);
    }

    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ConfirmEmail(
        string? userId, string? code)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";

        if (string.IsNullOrWhiteSpace(userId) || userId.Length > 256 ||
            string.IsNullOrWhiteSpace(code) || code.Length > 4096)
            return View("ConfirmEmail", false);

        string token;
        try
        {
            token = Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return View("ConfirmEmail", false);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return View("ConfirmEmail", false);

        var result = await _userManager.ConfirmEmailAsync(user, token);
        return View("ConfirmEmail", result.Succeeded);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPassword()
    {
        return View(new ForgotPasswordViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting("MemberForgotPassword")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email.Trim());

        if (user is not null &&
            await _userManager.IsEmailConfirmedAsync(user) &&
            user.Email is string recipient &&
            !string.IsNullOrWhiteSpace(recipient) &&
            _emailThrottle.TryAcquire(recipient))
        {
            try
            {
                var baseUrl = GetTrustedBaseUrl()
                    ?? throw new InvalidOperationException(
                        "YUMEXO base URL is missing or invalid.");

                var token = await _userManager
                    .GeneratePasswordResetTokenAsync(user);

                var code = WebEncoders.Base64UrlEncode(
                    Encoding.UTF8.GetBytes(token));

                var path = Url.Action(nameof(ResetPassword), "Member")
                    ?? throw new InvalidOperationException(
                        "Password reset route is unavailable.");

                var resetUrl = QueryHelpers.AddQueryString(
                    baseUrl + path,
                    new Dictionary<string, string?>
                    {
                        ["userId"] = user.Id,
                        ["code"] = code
                    });

                await _emailService.SendAsync(
                    recipient,
                    "YUMEXO — Reset your password",
                    "A password reset was requested for your YUMEXO account.\n\n" +
                    "Use this link to create a new password:\n" +
                    resetUrl + "\n\n" +
                    "If you did not request this, ignore this email.\n\n" +
                    "Create. Connect. Grow.",
                    HttpContext.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException
                || !HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "Member password reset email failed: {ErrorType}",
                    ex.GetType().Name);
            }
        }

        return RedirectToAction(nameof(ForgotPasswordComplete));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPasswordComplete()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ResetPassword(string? userId, string? code)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";

        var user = await FindResetUserAsync(userId, code);
        if (user is null)
            return View("ResetPasswordInvalid");

        return View(new ResetPasswordViewModel
        {
            UserId = user.Id,
            Code = code!
        });
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting("MemberResetPassword")]
    [ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";

        var user = await FindResetUserAsync(model.UserId, model.Code);
        if (user is null)
            return View("ResetPasswordInvalid");

        if (!ModelState.IsValid)
            return View(model);

        var token = Encoding.UTF8.GetString(
            WebEncoders.Base64UrlDecode(model.Code));

        var result = await _userManager.ResetPasswordAsync(
            user, token, model.Password);

        if (result.Succeeded)
            return RedirectToAction(nameof(ResetPasswordComplete));

        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);

        return View(model);
    }

    private async Task<ApplicationUser?> FindResetUserAsync(
        string? userId, string? code)
    {
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > 256 ||
            string.IsNullOrWhiteSpace(code) || code.Length > 4096)
            return null;

        string token;
        try
        {
            token = Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !await _userManager.IsEmailConfirmedAsync(user))
            return null;

        var valid = await _userManager.VerifyUserTokenAsync(
            user,
            _userManager.Options.Tokens.PasswordResetTokenProvider,
            UserManager<ApplicationUser>.ResetPasswordTokenPurpose,
            token);

        return valid ? user : null;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResetPasswordComplete()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel
        {
            ReturnUrl = Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : null
        });
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting("MemberLogin")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(
        LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var result = await _signInManager.PasswordSignInAsync(
            model.Email.Trim(),
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            if (Url.IsLocalUrl(model.ReturnUrl))
                return LocalRedirect(model.ReturnUrl);

            return RedirectToAction(nameof(Dashboard));
        }

        ModelState.AddModelError(
            string.Empty,
            "Unable to sign in. Check your credentials " +
            "and account status.");

        return View(model);
    }

    [HttpGet]
    public IActionResult Dashboard()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(
            IdentityConstants.ApplicationScheme);

        return RedirectToAction(nameof(Login));
    }
}