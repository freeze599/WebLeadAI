
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Net;
using WebLeadAI.Data;
using WebLeadAI.Security;
using WebLeadAI.Services;

// YUMEXO — isolated member email throttle tests (no SMTP or database).
if (args.Contains("--test-member-email-throttle", StringComparer.OrdinalIgnoreCase))
{
    MemberEmailThrottle CreateThrottle(int? limit = null, TimeProvider? clock = null)
    {
        var config = new ConfigurationBuilder();
        if (limit.HasValue)
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MemberEmail:GlobalHourlyLimit"] = limit.Value.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
            });
        }
        return new MemberEmailThrottle(config.Build(), clock);
    }

    // White-box inspection of isolated test instances only.
    System.Collections.IDictionary GetEntries(MemberEmailThrottle throttle)
    {
        var field = typeof(MemberEmailThrottle).GetField("_entries",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Throttle entries field not found.");
        return (System.Collections.IDictionary)(field.GetValue(throttle)
            ?? throw new InvalidOperationException("Throttle entries unavailable."));
    }

    var tests = new (string Name, Func<bool> Run)[]
    {
        ("First request allowed", () =>
            CreateThrottle().TryAcquire("first@example.com")),
        ("Immediate repeat blocked", () =>
        {
            var throttle = CreateThrottle();
            return throttle.TryAcquire("repeat@example.com") &&
                   !throttle.TryAcquire("repeat@example.com");
        }),
        ("Address case and whitespace normalization", () =>
        {
            var throttle = CreateThrottle();
            return throttle.TryAcquire("Mixed@Example.com") &&
                   !throttle.TryAcquire("  mixed@example.com  ");
        }),
        ("Empty values rejected without consuming quota", () =>
        {
            var throttle = CreateThrottle(1);
            return !throttle.TryAcquire("") &&
                   !throttle.TryAcquire("   ") &&
                   throttle.TryAcquire("valid@example.com");
        }),
        ("Default global limit: 100 allowed, 101st blocked", () =>
        {
            var throttle = CreateThrottle();
            var allowed = Enumerable.Range(1, 100)
                .Count(i => throttle.TryAcquire($"user{i}@example.com"));
            return allowed == 100 &&
                   !throttle.TryAcquire("user101@example.com");
        }),
        ("Concurrent requests respect global and address limits", () =>
        {
            var throttle = CreateThrottle();
            int accepted = 0;
            Parallel.For(0, 200, i =>
            {
                if (throttle.TryAcquire($"parallel{i}@example.com"))
                    Interlocked.Increment(ref accepted);
            });
            var sameAddress = CreateThrottle();
            int sameAccepted = 0;
            Parallel.For(0, 50, i =>
            {
                if (sameAddress.TryAcquire("same@example.com"))
                    Interlocked.Increment(ref sameAccepted);
            });
            return accepted == 100 && sameAccepted == 1;
        }),
        ("Configured global limit and rejected repeats do not consume quota", () =>
        {
            var throttle = CreateThrottle(3);
            return throttle.TryAcquire("one@example.com") &&
                   !throttle.TryAcquire("one@example.com") &&
                   throttle.TryAcquire("two@example.com") &&
                   throttle.TryAcquire("three@example.com") &&
                   !throttle.TryAcquire("four@example.com");
        }),
        ("Repeat after 59 seconds blocked", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            if (!throttle.TryAcquire("interval@example.com")) return false;
            clock.Advance(TimeSpan.FromSeconds(59));
            return !throttle.TryAcquire("interval@example.com");
        }),
        ("Repeat after 60 seconds allowed", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            if (!throttle.TryAcquire("interval@example.com")) return false;
            clock.Advance(TimeSpan.FromSeconds(59));
            if (throttle.TryAcquire("interval@example.com")) return false;
            clock.Advance(TimeSpan.FromSeconds(1));
            return throttle.TryAcquire("interval@example.com");
        }),
        ("Sixth request to same address within an hour blocked", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            for (int i = 0; i < 5; i++)
            {
                if (!throttle.TryAcquire("hourly@example.com")) return false;
                clock.Advance(TimeSpan.FromMinutes(1));
            }
            return !throttle.TryAcquire("hourly@example.com");
        }),
        ("Per-address hourly window resets at 60 minutes", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            for (int i = 0; i < 5; i++)
            {
                if (!throttle.TryAcquire("hourly@example.com")) return false;
                clock.Advance(TimeSpan.FromMinutes(1));
            }
            clock.Advance(TimeSpan.FromMinutes(55) - TimeSpan.FromSeconds(1));
            if (throttle.TryAcquire("hourly@example.com")) return false;
            clock.Advance(TimeSpan.FromSeconds(1));
            return throttle.TryAcquire("hourly@example.com");
        }),
        ("Global rolling hourly quota recovers as requests expire", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            for (int i = 0; i < 50; i++)
                if (!throttle.TryAcquire($"early{i}@example.com")) return false;
            clock.Advance(TimeSpan.FromMinutes(30));
            for (int i = 0; i < 50; i++)
                if (!throttle.TryAcquire($"late{i}@example.com")) return false;
            clock.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1));
            if (throttle.TryAcquire("blocked@example.com")) return false;
            clock.Advance(TimeSpan.FromSeconds(1));
            for (int i = 0; i < 50; i++)
                if (!throttle.TryAcquire($"new{i}@example.com")) return false;
            if (throttle.TryAcquire("blocked@example.com")) return false;
            clock.Advance(TimeSpan.FromMinutes(30));
            return throttle.TryAcquire("recovered@example.com");
        }),
        ("Cleanup removes expired entries but retains recent ones", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            if (!throttle.TryAcquire("stale@example.com")) return false;
            clock.Advance(TimeSpan.FromMinutes(59));
            if (!throttle.TryAcquire("active@example.com")) return false;
            var entries = GetEntries(throttle);
            if (!entries.Contains("stale@example.com")) return false;
            clock.Advance(TimeSpan.FromMinutes(15));
            if (!throttle.TryAcquire("trigger@example.com")) return false;
            return !entries.Contains("stale@example.com") &&
                   entries.Contains("active@example.com") && entries.Count == 2;
        }),
        ("Cleanup preserves active address quota", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            if (!throttle.TryAcquire("stale@example.com")) return false;
            clock.Advance(TimeSpan.FromMinutes(30));
            for (int i = 0; i < 5; i++)
            {
                if (!throttle.TryAcquire("active@example.com")) return false;
                clock.Advance(TimeSpan.FromMinutes(1));
            }
            clock.Advance(TimeSpan.FromMinutes(25));
            if (!throttle.TryAcquire("trigger@example.com")) return false;
            var entries = GetEntries(throttle);
            return !entries.Contains("stale@example.com") &&
                   entries.Contains("active@example.com") &&
                   !throttle.TryAcquire("active@example.com");
        }),
        ("Expired address can acquire a new entry after cleanup", () =>
        {
            var clock = new MemberEmailTestClock();
            var throttle = CreateThrottle(clock: clock);
            if (!throttle.TryAcquire("expired@example.com")) return false;
            var entries = GetEntries(throttle);
            var original = entries["expired@example.com"];
            clock.Advance(TimeSpan.FromHours(1));
            if (!throttle.TryAcquire("trigger@example.com")) return false;
            if (entries.Contains("expired@example.com")) return false;
            return throttle.TryAcquire("expired@example.com") &&
                   entries.Contains("expired@example.com") &&
                   !ReferenceEquals(original, entries["expired@example.com"]) &&
                   !throttle.TryAcquire("expired@example.com");
        })
    };

    int passed = 0;
    Console.WriteLine("YUMEXO - member email throttle tests");
    foreach (var test in tests)
    {
        try
        {
            bool success = test.Run();
            if (success) passed++;
            Console.WriteLine($"[{(success ? "PASS" : "FAIL")}] {test.Name}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FAIL] {test.Name}: {ex.GetType().Name}");
        }
    }
    Console.WriteLine($"Tests passed: {passed}/{tests.Length}");
    Environment.ExitCode = passed == tests.Length ? 0 : 1;
    return;
}

var builder = WebApplication.CreateBuilder(args);
// Trust forwarded headers only from local Nginx.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor |
        ForwardedHeaders.XForwardedProto;

    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.KnownProxies.Add(IPAddress.Parse("127.0.0.1"));
    options.ForwardLimit = 1;
});

// Keep authentication cookies readable across service restarts and deployments.
// In production set DataProtection__KeysPath to a persistent, private directory.
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    if (!Path.IsPathFullyQualified(dataProtectionKeysPath))
        throw new InvalidOperationException("DataProtection:KeysPath must be an absolute path.");

    builder.Services.AddDataProtection()
        .SetApplicationName("WebLeadAI")
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}
else if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "Production requires DataProtection__KeysPath pointing to a persistent, private directory.");
}

// MVC
builder.Services.AddControllersWithViews(options =>
{
    // Protect state-changing MVC requests automatically, including future actions.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.Cookie.Name = "WebLeadAI.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            // APIs should receive 401 rather than an HTML sign-in page.
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization(options =>
{
    // Protect existing endpoints by default.
    options.FallbackPolicy = new AuthorizationPolicyBuilder(
        CookieAuthenticationDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .RequireRole("Administrator")
        .Build();

    // Existing administrator and agent panel.
    options.AddPolicy("AdminOnly", policy =>
    {
        policy.AddAuthenticationSchemes(
            CookieAuthenticationDefaults.AuthenticationScheme);

        policy.RequireAuthenticatedUser();
        policy.RequireRole("Administrator");
    });

    // Registered YUMEXO platform users.
    options.AddPolicy("MemberOnly", policy =>
    {
        policy.AddAuthenticationSchemes(
            Microsoft.AspNetCore.Identity
                .IdentityConstants.ApplicationScheme);

        policy.RequireAuthenticatedUser();
    });
});

// YUMEXO — per-IP limits for member authentication POST actions.
// Named policies must be attached to the corresponding controller actions.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Friendly browser response without redirecting or changing the HTTP status.
    options.OnRejected = async (context, cancellationToken) =>
    {
        var response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;
        response.Headers["Cache-Control"] = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            response.Headers["Retry-After"] = Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds))
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var request = context.HttpContext.Request;
        bool wantsHtml = request.GetTypedHeaders().Accept?.Any(value =>
            value.Quality.GetValueOrDefault(1) > 0 &&
            string.Equals(value.MediaType.Value, "text/html", StringComparison.OrdinalIgnoreCase)) == true;

        if (request.Path.StartsWithSegments("/api") || !wantsHtml)
        {
            await response.WriteAsJsonAsync(new
            {
                status = 429,
                title = "Too many requests",
                detail = "Please wait before trying again."
            }, cancellationToken: cancellationToken);
            return;
        }

        response.ContentType = "text/html; charset=utf-8";
        await response.WriteAsync("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <meta name="referrer" content="no-referrer">
                <title>Too many requests — YUMEXO</title>
                <style>
                    * { box-sizing: border-box; }
                    body { margin: 0; padding: 48px 16px; background: #F5F7FA; color: #111E2C; font: 16px system-ui, sans-serif; text-align: center; }
                    main { max-width: 440px; margin: auto; }
                    h1 { margin: 0; font-size: 32px; }
                    .tagline { color: #64748b; margin: 8px 0 24px; }
                    section { background: white; border-radius: 12px; padding: 32px; box-shadow: 0 4px 20px #111E2C12; }
                    h2 { font-size: 24px; margin: 12px 0; }
                    p { line-height: 1.6; }
                    .symbol { font-size: 40px; color: #D8BB80; }
                    .status { color: #64748b; font-size: 13px; }
                    a { display: block; padding: 12px; margin-top: 24px; background: #111E2C; color: #D8BB80; border-radius: 6px; text-decoration: none; font-weight: 600; }
                </style>
            </head>
            <body>
                <main>
                    <h1>YUMEXO</h1>
                    <p class="tagline">Create. Connect. Grow.</p>
                    <section>
                        <div class="symbol" aria-hidden="true">&#9201;</div>
                        <h2>Too many requests</h2>
                        <p>You have reached the request limit. For your security, please wait before trying again.</p>
                        <p class="status">HTTP 429 — Too Many Requests</p>
                        <a href="/Member/Login">Back to sign in</a>
                    </section>
                </main>
            </body>
            </html>
            """, cancellationToken);
    };

    // Shared per-IP budget across all five member authentication POST actions.
    // Endpoint metadata keeps this independent of URL spelling and route aliases.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var policyName = context.GetEndpoint()?.Metadata
            .GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        if (!HttpMethods.IsPost(context.Request.Method) ||
            policyName is not ("MemberRegister" or "MemberLogin" or
                "MemberResendConfirmation" or "MemberForgotPassword" or
                "MemberResetPassword"))
        {
            return RateLimitPartition.GetNoLimiter("unrestricted");
        }

        var ip = context.Connection.RemoteIpAddress;
        if (ip is not null && ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: "member-auth:" + (ip?.ToString() ?? "unknown"),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    void AddIpPolicy(string name, int permitLimit, TimeSpan window)
    {
        options.AddPolicy(name, context =>
        {
            var ip = context.Connection.RemoteIpAddress;
            if (ip is not null && ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: ip?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = window,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });
    }

    AddIpPolicy("MemberRegister", 5, TimeSpan.FromHours(1));
    AddIpPolicy("MemberLogin", 20, TimeSpan.FromMinutes(15));
    AddIpPolicy("MemberResendConfirmation", 5, TimeSpan.FromHours(1));
    AddIpPolicy("MemberForgotPassword", 5, TimeSpan.FromHours(1));
    AddIpPolicy("MemberResetPassword", 10, TimeSpan.FromMinutes(15));
});

builder.Services.AddSingleton<AdminLoginThrottle>();


builder.Services.AddScoped<
    WebLeadAI.Services.LeadDiscoveryService>();



// SQLite
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString(
            "DefaultConnection")));

// YUMEXO 2.0 — public user identity
builder.Services
    .AddIdentityCore<WebLeadAI.Models.ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);

        options.SignIn.RequireConfirmedEmail = true;

        options.Tokens.PasswordResetTokenProvider =
            "YumexoPasswordReset";
    })
    .AddRoles<Microsoft.AspNetCore.Identity.IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders()
    .AddTokenProvider<PasswordResetTokenProvider>(
        "YumexoPasswordReset");

// YUMEXO — explicit token and session security settings.
builder.Services.Configure<DataProtectionTokenProviderOptions>(
    options =>
    {
        options.TokenLifespan = TimeSpan.FromHours(24);
    });

builder.Services.Configure<SecurityStampValidatorOptions>(
    options =>
    {
        options.ValidationInterval = TimeSpan.FromMinutes(5);
    });

// Separate authentication cookie for public users.
// Keep the existing administrator scheme as default.
builder.Services.AddAuthentication()
    .AddCookie(
        Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme,
        options =>
        {
            options.Cookie.Name = "Yumexo.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;

            options.Cookie.SecurePolicy =
                builder.Environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;

            options.LoginPath = "/Member/Login";
            options.AccessDeniedPath = "/Member/AccessDenied";

            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            options.Events.OnValidatePrincipal =
                Microsoft.AspNetCore.Identity.SecurityStampValidator
                                        .ValidatePrincipalAsync;
        })
    .AddTwoFactorRememberMeCookie();


builder.Services.AddHttpClient<
    WebLeadAI.Services.RssLeadSourceService>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(20);
        client.MaxResponseContentBufferSize = 5 * 1024 * 1024;
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "WebLeadAI/1.0");
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services.AddScoped<
    WebLeadAI.Services.LeadQualificationService>();

builder.Services.AddScoped<
    WebLeadAI.Services.LeadDescriptionCleanupService>();


// IUB atvērtie dati (bez API atslēgas).
builder.Services.AddHttpClient<IubLeadSourceService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WebLeadAI/1.0");
    client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
});

builder.Services.AddHttpClient<JobicyLeadSourceService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.MaxResponseContentBufferSize = 10 * 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WebLeadAI/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<FreelancehuntLeadSourceService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.MaxResponseContentBufferSize = 5 * 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WebLeadAI/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
  .RedactLoggedHeaders(new[] { "Authorization" });

// Single-process gate and background Freelancehunt-only discovery.
builder.Services.AddSingleton<DiscoveryRunState>();
builder.Services.AddSingleton<NewLeadEmailNotifier>();
builder.Services.AddScoped<MemberEmailService>();
builder.Services.AddSingleton<MemberEmailThrottle>();
builder.Services.AddScoped<ExternalProjectStatusService>();
builder.Services.AddHostedService<AutomaticFreelancehuntService>();
builder.Services.AddHostedService<LeadEmailOutboxWorker>();


var app = builder.Build();

// YUMEXO — verify resolved Identity security settings without database access.
if (args.Contains("--test-identity-security", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var identity = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityOptions>>().Value;
    var defaultTokens = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionTokenProviderOptions>>().Value;
    var resetTokens = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PasswordResetTokenProviderOptions>>().Value;
    var stamp = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<SecurityStampValidatorOptions>>().Value;

    var tests = new (string Name, Func<bool> Run)[]
    {
        ("Email confirmation token lifetime: 24 hours", () =>
            identity.Tokens.EmailConfirmationTokenProvider == TokenOptions.DefaultProvider &&
            defaultTokens.TokenLifespan == TimeSpan.FromHours(24)),
        ("Password reset token lifetime: 30 minutes", () =>
            resetTokens.TokenLifespan == TimeSpan.FromMinutes(30)),
        ("Password reset provider registered and resolvable", () =>
            identity.Tokens.PasswordResetTokenProvider == "YumexoPasswordReset" &&
            identity.Tokens.ProviderMap.TryGetValue("YumexoPasswordReset", out var descriptor) &&
            descriptor.ProviderType == typeof(PasswordResetTokenProvider) &&
            services.GetRequiredService<PasswordResetTokenProvider>() is not null &&
            resetTokens.Name == "YumexoPasswordReset" &&
            resetTokens.Name != defaultTokens.Name),
        ("Security stamp validation interval: 5 minutes", () =>
            stamp.ValidationInterval == TimeSpan.FromMinutes(5)),
        ("Confirmed email required", () => identity.SignIn.RequireConfirmedEmail),
        ("Account lockout: 5 attempts, 15 minutes", () =>
            identity.Lockout.AllowedForNewUsers &&
            identity.Lockout.MaxFailedAccessAttempts == 5 &&
            identity.Lockout.DefaultLockoutTimeSpan == TimeSpan.FromMinutes(15))
    };

    int passed = 0;
    Console.WriteLine("YUMEXO - Identity security configuration tests");
    foreach (var test in tests)
    {
        try
        {
            bool success = test.Run();
            if (success) passed++;
            Console.WriteLine($"[{(success ? "PASS" : "FAIL")}] {test.Name}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FAIL] {test.Name}: {ex.GetType().Name}");
        }
    }
    Console.WriteLine($"Tests passed: {passed}/{tests.Length}");
    Environment.ExitCode = passed == tests.Length ? 0 : 1;
    return;
}

// YUMEXO — token lifetime tests with ephemeral keys and synthetic users.
// No database writes, SMTP, system clock changes or production key usage.
if (args.Contains("--test-identity-token-lifetime", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var manager = services.GetRequiredService<UserManager<WebLeadAI.Models.ApplicationUser>>();
    var keys = new EphemeralDataProtectionProvider();
    var logger = services.GetRequiredService<ILogger<DataProtectorTokenProvider<WebLeadAI.Models.ApplicationUser>>>();
    var reset = new PasswordResetTokenProvider(keys,
        services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PasswordResetTokenProviderOptions>>(), logger);
    var email = new DataProtectorTokenProvider<WebLeadAI.Models.ApplicationUser>(keys,
        services.GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionTokenProviderOptions>>(), logger);
    var user = new WebLeadAI.Models.ApplicationUser
    {
        Id = Guid.NewGuid().ToString(),
        SecurityStamp = Guid.NewGuid().ToString()
    };

    async Task<bool> CheckAgeAsync(
        DataProtectorTokenProvider<WebLeadAI.Models.ApplicationUser> provider,
        string purpose, TimeSpan age, bool expected)
    {
        // Generate a genuine token first and verify it as a positive control.
        var fresh = await provider.GenerateAsync(purpose, manager, user);
        if (!await provider.ValidateAsync(purpose, fresh, manager, user))
            return false;

        // Identity serializes creation time as UTC ticks in the first 8 bytes.
        // Change only that field and protect it again using isolated test keys.
        var protector = keys.CreateProtector(provider.Name);
        var payload = protector.Unprotect(Convert.FromBase64String(fresh));
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(
            payload.AsSpan(0, 8), DateTimeOffset.UtcNow.Subtract(age).UtcTicks);
        var aged = Convert.ToBase64String(protector.Protect(payload));
        return await provider.ValidateAsync(purpose, aged, manager, user) == expected;
    }

    var tests = new (string Name, Func<Task<bool>> Run)[]
    {
        ("Password reset token at 29 minutes accepted", () =>
            CheckAgeAsync(reset, UserManager<WebLeadAI.Models.ApplicationUser>.ResetPasswordTokenPurpose,
                TimeSpan.FromMinutes(29), true)),
        ("Password reset token at 31 minutes rejected", () =>
            CheckAgeAsync(reset, UserManager<WebLeadAI.Models.ApplicationUser>.ResetPasswordTokenPurpose,
                TimeSpan.FromMinutes(31), false)),
        ("Email confirmation token at 23 hours accepted", () =>
            CheckAgeAsync(email, UserManager<WebLeadAI.Models.ApplicationUser>.ConfirmEmailTokenPurpose,
                TimeSpan.FromHours(23), true)),
        ("Email confirmation token at 25 hours rejected", () =>
            CheckAgeAsync(email, UserManager<WebLeadAI.Models.ApplicationUser>.ConfirmEmailTokenPurpose,
                TimeSpan.FromHours(25), false))
    };

    int passed = 0;
    Console.WriteLine("YUMEXO - Identity token lifetime tests");
    foreach (var test in tests)
    {
        try
        {
            bool success = await test.Run();
            if (success) passed++;
            Console.WriteLine($"[{(success ? "PASS" : "FAIL")}] {test.Name}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FAIL] {test.Name}: {ex.GetType().Name}");
        }
    }
    Console.WriteLine($"Tests passed: {passed}/{tests.Length}");
    Environment.ExitCode = passed == tests.Length ? 0 : 1;
    return;
}

// YUMEXO — member email delivery test
if (args.Contains("--test-member-email",
    StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();

    var emailService = scope.ServiceProvider
        .GetRequiredService<MemberEmailService>();

    var recipient =
        builder.Configuration["LeadNotifications:To"];

    if (string.IsNullOrWhiteSpace(recipient))
    {
        Console.WriteLine("Test recipient is missing.");
        Environment.ExitCode = 1;
        return;
    }

    try
    {
        await emailService.SendAsync(
            recipient,
            "YUMEXO — Email service test",
            "YUMEXO member email service is working.\n\n" +
            "Create. Connect. Grow.");

        Console.WriteLine(
            "PASS: YUMEXO member email sent successfully.");
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"FAIL: {ex.GetType().Name}");

        Environment.ExitCode = 1;
    }

    return;
}



if (args.Contains("--test-project-status",
    StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();

    var service = scope.ServiceProvider
        .GetRequiredService<FreelancehuntLeadSourceService>();

    const long projectId = 1667453;

    Console.WriteLine("YUMEXO — projekta statusa pārbaude");
    Console.WriteLine($"Projekta ID: {projectId}");

    var result = await service.CheckProjectStatusAsync(projectId);

    Console.WriteLine($"Pārbaude veiksmīga: {result.Success}");
    Console.WriteLine($"API statuss: {result.StatusId?.ToString() ?? "Nav zināms"}");
    Console.WriteLine($"Projekts slēgts: {result.IsClosed?.ToString() ?? "Nav zināms"}");
    Console.WriteLine($"Pamatojums: {result.Reason}");

    Environment.ExitCode = result.Success ? 0 : 1;

    return;
}

if (args.Contains("--test-notification-policy",
    StringComparer.OrdinalIgnoreCase))
{
    var now = DateTime.UtcNow;
    const int minimumScore = 60;

    var scenarios = new[]
    {
        (
            Name: "Svaigs projekts ar mazu konkurenci",
            Lead: new WebLeadAI.Models.Lead
            {
                AILeadScore = 55,
                PublishedAt = now.AddHours(-2),
                BidCount = 5
            },
            Expected: true
        ),
        (
            Name: "Vecs projekts ar lielu konkurenci",
            Lead: new WebLeadAI.Models.Lead
            {
                AILeadScore = 67,
                PublishedAt = now.AddDays(-20),
                BidCount = 200
            },
            Expected: false
        ),
        (
            Name: "Reģionāli ierobežots projekts",
            Lead: new WebLeadAI.Models.Lead
            {
                AILeadScore = 90,
                PublishedAt = now.AddHours(-1),
                BidCount = 3,
                IsRegionRestricted = true
            },
            Expected: false
        ),
        (
            Name: "Projekts ar beigušos termiņu",
            Lead: new WebLeadAI.Models.Lead
            {
                AILeadScore = 90,
                PublishedAt = now.AddHours(-2),
                BidCount = 5,
                SubmissionDeadlineUtc = now.AddHours(-1)
            },
            Expected: false
        ),

(
    Name: "Manuāli atzīmēts nepieejams projekts",
    Lead: new WebLeadAI.Models.Lead
    {
        AILeadScore = 90,
        PublishedAt = now.AddHours(-1),
        BidCount = 5,
        ApplicationAccessStatus = "Unavailable"
    },
    Expected: false
),
(
    Name: "API apstiprināts slēgts projekts",
    Lead: new WebLeadAI.Models.Lead
    {
        AILeadScore = 90,
        PublishedAt = now.AddHours(-1),
        BidCount = 5,
        ExternalStatusId = 14,
        IsExternallyClosed = true,
        ExternalStatusCheckedAtUtc = now,
        ExternalStatusReason = "Projekts slēgts pieteikumiem.",
        ApplicationAccessStatus = "Available"
    },
    Expected: false
)

    };

    int passed = 0;

    Console.WriteLine("YUMEXO — e-pasta atlases tests");
    Console.WriteLine($"Minimālā prioritāte: {minimumScore}");
    Console.WriteLine();

    foreach (var scenario in scenarios)
    {
        var result = LeadNotificationPolicy.Evaluate(
            scenario.Lead, minimumScore);

        bool success =
            result.ShouldNotify == scenario.Expected;

        if (success)
            passed++;

        Console.WriteLine(
            $"[{(success ? "PASS" : "FAIL")}] {scenario.Name}");

        Console.WriteLine(
            $"  Prioritāte: {result.Priority}/100");

        Console.WriteLine(
            $"  Pamatojums: {result.Reason}");

        Console.WriteLine();
    }

    Console.WriteLine(
        $"Testu rezultāts: {passed}/{scenarios.Length}");

    Environment.ExitCode =
        passed == scenarios.Length ? 0 : 1;

    return;
}


// One-time password-hash generation. Never saves or logs the plaintext password.
// This exits before any hosted services start or database is accessed.
if (args.Contains("--generate-admin-hash", StringComparer.OrdinalIgnoreCase))
{
    await AdminPasswordSetup.RunAsync();
    return;
}

// One-off notification pipeline test. No web server, discovery, or database writes.
// Run only on explicit request: dotnet run -- --test-email
if (args.Contains("--test-email", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        var notifier = app.Services.GetRequiredService<NewLeadEmailNotifier>();
        var sample = new[]
        {
            new NewLeadNotification(
                "TESTS — WebLeadAI v7 e-pasta paziņojumu pārbaude (nav jauns projekts)",
                "https://freelancehunt.com/project/development-landing-page-for/1666567.html",
                100,
                null)
        };
        var result = await notifier.SendAsync(sample, CancellationToken.None);
        Console.WriteLine(result ?? "Testa e-pasts netika nosūtīts (pārbaudi filtrus un konfigurāciju).");
    }
    catch (Exception ex)
    {
        // Do not display exception internals that might include SMTP connection details.
        Console.Error.WriteLine($"Testa nosūtīšana neizdevās: {ex.GetType().Name}. Pārbaudi lietotnes žurnālu un Gmail SMTP iestatījumus.");
    }
    return;
}
// Controlled SMTP failure and automatic-recovery test (no real SMTP credentials used on failure).
// Commands: --test-outbox-retry-prepare / --test-outbox-retry-fail / --test-outbox-retry-status
const string retryTestUrl = "https://freelancehunt.com/project/development-landing-page-for/1666567.html?webleadai_outbox_retry_test=v8";
if (args.Any(a => a is "--test-outbox-retry-prepare" or "--test-outbox-retry-fail" or "--test-outbox-retry-status"))
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.LeadEmailOutbox.SingleOrDefaultAsync(x => x.SourceUrl == retryTestUrl);
        if (args.Contains("--test-outbox-retry-prepare"))
        {
            if (!builder.Configuration.GetValue("LeadNotifications:Enabled", false))
            {
                Console.WriteLine("Paziņojumi nav ieslēgti. Tests netika sākts.");
                return;
            }
            if (row is null)
            {
                if (await db.LeadEmailOutbox.AnyAsync(x => x.SentAtUtc == null))
                {
                    Console.WriteLine("Rindā jau ir īsti nenosūtīti ziņojumi. Testu neveidojam, vispirms apstrādā tos.");
                    return;
                }
                row = new WebLeadAI.Models.LeadEmailOutbox
                {
                    SourceUrl = retryTestUrl,
                    Title = "TESTS — WebLeadAI SMTP kļūmes atkopšana (NAV jauns projekts)",
                    Score = 100,
                    CreatedAtUtc = DateTime.UtcNow,
                    NextAttemptUtc = DateTime.UtcNow
                };
                db.LeadEmailOutbox.Add(row);
                await db.SaveChangesAsync();
                Console.WriteLine($"Izveidots tikai testa paziņojums ID {row.Id}. Izpildi --test-outbox-retry-fail.");
            }
            else Console.WriteLine($"Testa ieraksts jau eksistē (ID {row.Id}); dublikāts netika izveidots.");
        }
        else if (args.Contains("--test-outbox-retry-fail"))
        {
            if (row is null || row.Attempts != 0 || row.SentAtUtc is not null)
            {
                Console.WriteLine("Nav svaiga testa ieraksta. Vispirms izpildi --test-outbox-retry-prepare; vecos ierakstus nepārrakstām.");
                return;
            }
            // Intentionally unreachable localhost SMTP. No real Gmail secret is read or changed.
            var simulatedFailureConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["LeadNotifications:Enabled"] = "true",
                    ["LeadNotifications:MinimumScore"] = "60",
                    ["LeadNotifications:To"] = "test@example.com",
                    ["LeadNotifications:From"] = "test@example.com",
                    ["LeadNotifications:Smtp:Host"] = "127.0.0.1",
                    ["LeadNotifications:Smtp:Port"] = "1",
                    ["LeadNotifications:Smtp:Username"] = "test",
                    ["LeadNotifications:Smtp:Password"] = "test-only-invalid"
                }).Build();
            var fakeSender = new NewLeadEmailNotifier(simulatedFailureConfig,
                app.Services.GetRequiredService<ILogger<NewLeadEmailNotifier>>());
            var testWorker = new LeadEmailOutboxWorker(
                app.Services.GetRequiredService<IServiceScopeFactory>(), fakeSender,
                builder.Configuration, app.Services.GetRequiredService<ILogger<LeadEmailOutboxWorker>>());
            await testWorker.ProcessTestItemOnceAsync(row.Id, fakeSender, CancellationToken.None);
            // Reload DB-tracked row after the worker's separate scope updated it.
            db.Entry(row).State = EntityState.Detached;
            row = await db.LeadEmailOutbox.SingleAsync(x => x.SourceUrl == retryTestUrl);
            Console.WriteLine(row.Attempts == 1 && row.SentAtUtc is null
                ? $"SIMULĒTĀ KĻŪME REĢISTRĒTA. ID {row.Id}; nākamais mēģinājums UTC: {row.NextAttemptUtc:yyyy-MM-dd HH:mm:ss}. Palaid parasto dotnet run."
                : "Negaidīts statuss. Pārbaudi --test-outbox-retry-status.");
        }
        if (args.Contains("--test-outbox-retry-status"))
        {
            if (row is null) Console.WriteLine("Testa ieraksta nav.");
            else Console.WriteLine($"ID {row.Id}; nosūtīts: {row.SentAtUtc.HasValue}; kļūmes: {row.Attempts}; kļūdas veids: {row.LastError ?? "nav"}; nākamais mēģinājums UTC: {row.NextAttemptUtc:yyyy-MM-dd HH:mm:ss}");
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Atkopšanas testa kļūda: {ex.GetType().Name}.");
        Environment.ExitCode = 1;
    }
    return;
}

// One-off, opt-in outbox integration test. Does not create a Lead or run discovery.
// Enqueue once: dotnet run -- --test-outbox-enqueue
// Inspect:      dotnet run -- --test-outbox-status
// Then run normally so the existing background worker delivers the queued message.
const string outboxTestUrl = "https://freelancehunt.com/project/development-landing-page-for/1666567.html?webleadai_outbox_test=v8";
if (args.Contains("--test-outbox-enqueue", StringComparer.OrdinalIgnoreCase) ||
    args.Contains("--test-outbox-status", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var testItem = await db.LeadEmailOutbox.SingleOrDefaultAsync(x => x.SourceUrl == outboxTestUrl);
        if (args.Contains("--test-outbox-enqueue", StringComparer.OrdinalIgnoreCase))
        {
            if (!builder.Configuration.GetValue("LeadNotifications:Enabled", false))
            {
                Console.WriteLine("Paziņojumi nav ieslēgti. Nekas netika pievienots.");
                return;
            }
            if (testItem is null)
            {
                testItem = new WebLeadAI.Models.LeadEmailOutbox
                {
                    SourceUrl = outboxTestUrl,
                    Title = "TESTS — WebLeadAI v8 paziņojumu rindas pārbaude (NAV klienta projekts)",
                    Score = 100,
                    CreatedAtUtc = DateTime.UtcNow,
                    NextAttemptUtc = DateTime.UtcNow
                };
                db.LeadEmailOutbox.Add(testItem);
                await db.SaveChangesAsync();
                Console.WriteLine($"Testa ziņojums pievienots rindā (ID {testItem.Id}). Tagad palaid dotnet run.");
            }
            else
            {
                Console.WriteLine($"Testa ziņojums jau ir rindā (ID {testItem.Id}); jauns netika veidots.");
            }
        }
        if (testItem is null)
        {
            Console.WriteLine("Testa ziņojums rindā vēl nav izveidots.");
        }
        else
        {
            string status = testItem.SentAtUtc.HasValue ? "NOSŪTĪTS" :
                testItem.NextAttemptUtc > DateTime.UtcNow ? "GAIDA ATKĀRTOTU MĒĢINĀJUMU" : "GAIDA NOSŪTĪŠANU";
            Console.WriteLine($"ID: {testItem.Id}; statuss: {status}; mēģinājumi ar kļūdu: {testItem.Attempts}.");
            if (testItem.SentAtUtc.HasValue)
                Console.WriteLine($"Nosūtīts (UTC): {testItem.SentAtUtc.Value:yyyy-MM-dd HH:mm:ss}");
            else if (testItem.Attempts > 0)
                Console.WriteLine($"Nākamais mēģinājums (UTC): {testItem.NextAttemptUtc:yyyy-MM-dd HH:mm:ss}; kļūdas veids: {testItem.LastError}");
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Rindas testa kļūda: {ex.GetType().Name}. Pārbaudi, vai v8 migrācija ir izpildīta.");
        Environment.ExitCode = 1;
    }
    return;
}

// Read-only inspection of the latest 15 outbox messages. No server starts, no DB writes.
// Usage: dotnet run -- --outbox-list
if (args.Contains("--outbox-list", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var messages = await db.LeadEmailOutbox
            .AsNoTracking()
            .OrderByDescending(x => x.Id)
            .Take(15)
            .ToListAsync();

        Console.WriteLine($"LeadEmailOutbox: pēdējie {messages.Count} ieraksti (tikai lasīšana)");
        if (messages.Count == 0)
            Console.WriteLine("Paziņojumu rinda ir tukša.");

        foreach (var item in messages)
        {
            var isTest = item.Title.StartsWith("TESTS", StringComparison.OrdinalIgnoreCase) ||
                         item.SourceUrl.Contains("webleadai_outbox_test=", StringComparison.OrdinalIgnoreCase) ||
                         item.SourceUrl.Contains("webleadai_outbox_retry_test=", StringComparison.OrdinalIgnoreCase);
            var status = item.SentAtUtc.HasValue ? "NOSŪTĪTS" :
                item.NextAttemptUtc > DateTime.UtcNow ? "GAIDA ATKĀRTOŠANU" : "GAIDA NOSŪTĪŠANU";
            Console.WriteLine($"ID {item.Id} | {(isTest ? "TESTS" : "PROJEKTS")} | {status} | punkti {item.Score} | kļūmes {item.Attempts}");
            Console.WriteLine($"  Nosaukums: {item.Title}");
            Console.WriteLine($"  Avots: {item.SourceUrl}");
            Console.WriteLine($"  Izveidots UTC: {item.CreatedAtUtc:yyyy-MM-dd HH:mm:ss}; nosūtīts UTC: {(item.SentAtUtc.HasValue ? item.SentAtUtc.Value.ToString("yyyy-MM-dd HH:mm:ss") : "nav")}");
            if (!item.SentAtUtc.HasValue)
                Console.WriteLine($"  Nākamais mēģinājums UTC: {item.NextAttemptUtc:yyyy-MM-dd HH:mm:ss}; kļūda: {item.LastError ?? "nav"}");
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Paziņojumu rindas nolasīšana neizdevās: {ex.GetType().Name}.");
        Environment.ExitCode = 1;
    }
    return;
}

// Vienreizēja esošo IUB ierakstu strukturēšana pēc migrācijas.
if (args.Contains("--backfill-procurements"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var leads = await db.Leads.Where(l => l.SourceType == "Procurement").ToListAsync();
    foreach (var lead in leads)
        ProcurementFields.FillMissing(lead, lead.Description);
    await db.SaveChangesAsync();
    Console.WriteLine($"IUB metadatu pārnese pabeigta. Pārskatīti {leads.Count} iepirkumi.");
    return;
}

if (args.Contains("--cleanup-descriptions-preview") ||
    args.Contains("--cleanup-descriptions-apply"))
{
    bool apply = args.Contains("--cleanup-descriptions-apply");

    using var scope = app.Services.CreateScope();

    var cleanup = scope.ServiceProvider
        .GetRequiredService<
            WebLeadAI.Services.LeadDescriptionCleanupService>();

    var result = await cleanup.CleanAsync(apply);

    Console.WriteLine("WebLeadAI aprakstu tīrīšana");
    Console.WriteLine($"Kopā: {result.Total}");
    Console.WriteLine($"Atpazīti: {result.Matched}");
    Console.WriteLine($"Iztīrīti: {result.Cleaned}");
    Console.WriteLine($"Izlaisti (tukšs oriģināls): {result.Skipped}");
    Console.WriteLine(
        apply
            ? "Izmaiņas saglabātas."
            : "Priekšskatījums — datubāze nav mainīta.");

    return;
}



// Process trusted Nginx headers before HTTPS and authentication.
app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();



// Deterministic clock used only by the isolated throttle tests above.
file sealed class MemberEmailTestClock : TimeProvider
{
    private DateTimeOffset _utcNow = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan interval) => _utcNow = _utcNow.Add(interval);
}
