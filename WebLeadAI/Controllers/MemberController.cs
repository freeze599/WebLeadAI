
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<MemberController> _logger;

    public MemberController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        MemberEmailService emailService,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<MemberController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _emailService = emailService;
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

                return RedirectToAction(nameof(RegistrationComplete));
            }
            catch (Exception ex) when (ex is not OperationCanceledException
                || !HttpContext.RequestAborted.IsCancellationRequested)
            {
                // Do not log email addresses, tokens or SMTP credentials.
                _logger.LogWarning(
                    "Member confirmation email failed: {ErrorType}",
                    ex.GetType().Name);

                // Keep the unconfirmed account. A resend flow will be added.
                return StatusCode(503,
                    "Account created, but the confirmation email could not be sent. " +
                    "Please contact support. Your account is not yet confirmed.");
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