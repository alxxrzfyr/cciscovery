using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Azure App Service exposes the assigned hostname as WEBSITE_HOSTNAME. Allow that host automatically so a deployed
// app still serves requests when AllowedHosts was not overridden in the App Service environment variables.
builder
    .Services.AddOptions<HostFilteringOptions>()
    .PostConfigure<IConfiguration>(
        (options, config) =>
        {
            var assignedHost = config["WEBSITE_HOSTNAME"]?.Trim();
            if (string.IsNullOrWhiteSpace(assignedHost))
            {
                return;
            }

            var hosts = new List<string>(options.AllowedHosts);
            foreach (
                var configuredHost in (config["AllowedHosts"] ?? string.Empty).Split(
                    ';',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                )
            )
            {
                if (!hosts.Contains(configuredHost, StringComparer.OrdinalIgnoreCase))
                {
                    hosts.Add(configuredHost);
                }
            }

            if (hosts.Count == 0)
            {
                hosts.Add("*");
            }
            else if (
                !hosts.Contains("*", StringComparer.Ordinal)
                && !hosts.Contains(assignedHost, StringComparer.OrdinalIgnoreCase)
            )
            {
                hosts.Add(assignedHost);
            }

            options.AllowedHosts = hosts;
        }
    );

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 64 * 1024;
});

// 1. Logging (console + 14-day rolling file in logs/, disabled in tests)
builder.Host.UseSerilog(
    (context, _, logger) =>
    {
        var loggingOptions = context.Configuration.GetSection(FileLoggingOptions.SectionName).Get<FileLoggingOptions>()
            ?? new FileLoggingOptions();

        logger
            .ReadFrom.Configuration(context.Configuration)
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture);

        // Tests set Logging:DisableFileSink, and Azure App Service sets WEBSITE_INSTANCE_ID;
        // disable local disk file logging in both cases so logs stream cleanly to stdout/Azure Monitor.
        var isAzureAppService = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID"));
        if (!loggingOptions.DisableFileSink && !isAzureAppService)
        {
            var directory = LogDirectoryResolver.Resolve(
                context.Configuration,
                context.HostingEnvironment.ContentRootPath
            );
            logger.WriteTo.File(
                Path.Combine(directory, "cciscovery-.log"),
                formatProvider: CultureInfo.InvariantCulture,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true
            );
        }
    }
);

// 2. Strongly-typed options & EF Core persistence
builder.Services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName).ValidateOnStart();
builder.Services.AddOptions<FileLoggingOptions>().BindConfiguration(FileLoggingOptions.SectionName).ValidateOnStart();

// The "Testing" environment supplies its own relational provider (in-memory SQLite), so SQL Server is not registered there.
if (!builder.Environment.IsEnvironment("Testing"))
{
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
    builder.Services.AddDbContextPool<AppDbContext>(
        options =>
            options.UseSqlServer(connectionString, sql =>
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(15),
                    errorNumbersToAdd: null
                )
            ),
        poolSize: 128
    );
}

var isAzureAppService = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID"));

builder
    .Services.AddOptions<ForwardedHeadersOptions>()
    .Configure<IConfiguration>(
        (options, config) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // Azure App Service Linux sits behind a dynamic platform reverse proxy whose internal IPs rotate;
            // ForwardLimit = 1 restricts trust to the immediate upstream Azure platform hop.
            options.ForwardLimit = 1;
            if (isAzureAppService || config.GetValue("Security:TrustAllForwardedHeaders", false))
            {
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            }
        }
    );

var isStrictHttpsEnv = !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing");

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<RoleRevocationTracker>();
builder.Services.AddSingleton<UnknownAccountLockoutTracker>();
builder.Services.AddSingleton<LiveUpdateTracker>();
builder.Services.AddSingleton<CheckInControlTracker>();
var keyDir = builder.Configuration["DataProtection:KeyDirectory"];
if (
    string.IsNullOrWhiteSpace(keyDir)
    && isAzureAppService
    && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home
)
{
    keyDir = Path.Combine(home, "ASP.NET", "DataProtection-Keys");
}

var dp = builder.Services.AddDataProtection().SetApplicationName("CCIScovery");
if (!string.IsNullOrWhiteSpace(keyDir))
{
    Directory.CreateDirectory(keyDir);
    dp.PersistKeysToFileSystem(new DirectoryInfo(keyDir));
}

// 3. ASP.NET Core Identity & Role-Based Access Control (Student, Organization, Administrator)
builder
    .Services.AddIdentity<ApplicationUser, IdentityRole<int>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.FromMinutes(1)
);

static bool IsStaticAssetPath(PathString path) =>
    path.StartsWithSegments("/css", StringComparison.OrdinalIgnoreCase)
    || path.StartsWithSegments("/js", StringComparison.OrdinalIgnoreCase)
    || path.StartsWithSegments("/img", StringComparison.OrdinalIgnoreCase)
    || path.StartsWithSegments("/fonts", StringComparison.OrdinalIgnoreCase)
    || path.StartsWithSegments("/lib", StringComparison.OrdinalIgnoreCase)
    || path.StartsWithSegments(PosterStorage.RequestPath, StringComparison.OrdinalIgnoreCase)
    || path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase)
    || path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase);

builder.Services.ConfigureApplicationCookie(options =>
{
    const string sessionStartKey = "SessionStartUtc";

    options.LoginPath = "/Auth/Login";
    options.AccessDeniedPath = "/Auth/AccessDenied";
    options.Cookie.Name = isStrictHttpsEnv ? "__Host-CCIScovery.Auth" : ".CCIScovery.Auth";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = isStrictHttpsEnv ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Events.OnSigningIn = context =>
    {
        var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
        context.Properties.Items[sessionStartKey] = clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
        return Task.CompletedTask;
    };
    options.Events.OnValidatePrincipal = async context =>
    {
        var isStaticAsset = IsStaticAssetPath(context.HttpContext.Request.Path);
        var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
        var nowUtc = clock.GetUtcNow();
        DateTimeOffset? sessionStart = null;
        if (
            context.Properties.Items.TryGetValue(sessionStartKey, out var rawSessionStart)
            && DateTimeOffset.TryParse(
                rawSessionStart,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsedSessionStart
            )
        )
        {
            sessionStart = parsedSessionStart;
        }
        else if (context.Properties.IssuedUtc is { } issuedUtc)
        {
            sessionStart = issuedUtc;
            if (!isStaticAsset)
            {
                context.Properties.Items[sessionStartKey] = issuedUtc.ToString("O", CultureInfo.InvariantCulture);
                context.ShouldRenew = true;
            }
        }

        if (sessionStart is { } start && nowUtc - start > TimeSpan.FromHours(24))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        if (isStaticAsset)
        {
            return;
        }

        var tracker = context.HttpContext.RequestServices.GetRequiredService<RoleRevocationTracker>();
        var rawUserId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var identityOptions = context.HttpContext.RequestServices.GetRequiredService<IOptions<IdentityOptions>>();
        var cookieStamp = context.Principal?.FindFirstValue(
            identityOptions.Value.ClaimsIdentity.SecurityStampClaimType
        );
        if (
            int.TryParse(rawUserId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId)
            && tracker.IsStampRevoked(userId, cookieStamp)
        )
        {
            var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
            var currentStamp = user is null ? null : await userManager.GetSecurityStampAsync(user);
            if (user is null || !string.Equals(cookieStamp, currentStamp, StringComparison.Ordinal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }
        }

        await SecurityStampValidator.ValidatePrincipalAsync(context);
    };
});

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = isStrictHttpsEnv ? "__Host-CCIScovery.Antiforgery" : ".CCIScovery.Antiforgery";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = isStrictHttpsEnv ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = builder.Configuration.GetValue("Security:HstsIncludeSubDomains", false);
    options.Preload = builder.Configuration.GetValue("Security:HstsPreload", false);
});

// Behind TLS-terminating proxies (such as Azure App Service Linux), Kestrel binds HTTP only;
// explicitly set port 443 so plain http:// links redirect to https:// instead of hitting __Host- cookie 500s.
builder
    .Services.AddOptions<HttpsRedirectionOptions>()
    .Configure<IHostEnvironment, IConfiguration>(
        (options, env, config) =>
        {
            var strictHttps =
                (!env.IsDevelopment() && !env.IsEnvironment("Testing"))
                || config.GetValue("Security:ForceHttpsRedirection", false);
            if (
                strictHttps
                && string.IsNullOrEmpty(config["HTTPS_PORTS"])
                && string.IsNullOrEmpty(config["ASPNETCORE_HTTPS_PORT"])
                && config.GetValue<int?>("HttpsRedirection:HttpsPort") is null
            )
            {
                options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
                options.HttpsPort = 443;
            }
        }
    );

builder
    .Services.AddAuthorizationBuilder()
    .AddPolicy(AppPolicies.RequireStudent, policy => policy.RequireRole(AppRoles.Student))
    .AddPolicy(AppPolicies.RequireOrganization, policy => policy.RequireRole(AppRoles.Organization))
    .AddPolicy(AppPolicies.RequireAdministrator, policy => policy.RequireRole(AppRoles.Administrator));

// 4. Standard ASP.NET Core MVC, compression, rate limiting & operational health checks
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ["text/css", "application/javascript", "text/javascript", "image/svg+xml"];
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        var isConcurrencyWrite =
            (
                HttpMethods.IsPost(context.HttpContext.Request.Method)
                && (
                    context.HttpContext.Request.Path.StartsWithSegments(
                        "/Registrations",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || context.HttpContext.Request.Path.StartsWithSegments(
                        "/Bookmarks",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            ) || context.HttpContext.Request.Path.Equals("/live/stream", StringComparison.OrdinalIgnoreCase);
        var fallbackRetrySeconds = isConcurrencyWrite ? 2 : 60;
        var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : fallbackRetrySeconds;
        context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        context.HttpContext.Items["RateLimitRetryAfterSeconds"] = retryAfterSeconds;

        var accept = context.HttpContext.Request.Headers.Accept.ToString();
        var wantsHtml =
            !context.HttpContext.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
            && accept.Contains("text/html", StringComparison.OrdinalIgnoreCase);

        if (!wantsHtml)
        {
            context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
            await context.HttpContext.Response.WriteAsync(
                $"Too many requests. Please wait {retryAfterSeconds} seconds and try again.",
                cancellationToken
            );
        }
    };

    static string GetClientIp(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    static string GetActorPartition(HttpContext ctx)
    {
        var userId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return !string.IsNullOrEmpty(userId) ? $"user:{userId}" : $"ip:{GetClientIp(ctx)}";
    }

    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        {
            if (
                (HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method))
                && IsStaticAssetPath(ctx.Request.Path)
            )
            {
                return RateLimitPartition.GetSlidingWindowLimiter(
                    $"static:{GetClientIp(ctx)}",
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 1000,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 4,
                    }
                );
            }

            var isAuthenticated = ctx.User.Identity?.IsAuthenticated == true;
            return RateLimitPartition.GetSlidingWindowLimiter(
                GetActorPartition(ctx),
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = isAuthenticated ? 300 : 600,
                    Window = TimeSpan.FromMinutes(1),
                    SegmentsPerWindow = 4,
                }
            );
        }),
        PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        {
            if (
                HttpMethods.IsPost(ctx.Request.Method)
                && ctx.Request.Path.StartsWithSegments("/Auth/Login", StringComparison.OrdinalIgnoreCase)
            )
            {
                return RateLimitPartition.GetFixedWindowLimiter(
                    $"login-ip:{GetClientIp(ctx)}",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }
                );
            }
            return RateLimitPartition.GetNoLimiter("not-login");
        }),
        PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        {
            if (ctx.Request.Path.Equals("/live/stream", StringComparison.OrdinalIgnoreCase))
            {
                return RateLimitPartition.GetConcurrencyLimiter("live-stream-global", _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = 500,
                    QueueLimit = 0,
                });
            }
            return RateLimitPartition.GetNoLimiter("not-live-stream");
        })
    );

    options.AddPolicy("search", ctx =>
    {
        var isAuthenticated = ctx.User.Identity?.IsAuthenticated == true;
        return RateLimitPartition.GetSlidingWindowLimiter(
            GetActorPartition(ctx),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = isAuthenticated ? 90 : 120,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 4,
            }
        );
    });

    options.AddPolicy("auth-login", ctx =>
    {
        var ip = GetClientIp(ctx);
        var emailHash = ctx.Items.TryGetValue("AuthLoginEmailHash", out var raw) && raw is string h ? h : string.Empty;
        return RateLimitPartition.GetFixedWindowLimiter(
            $"login:{ip}:{emailHash}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }
        );
    });

    options.AddPolicy("auth-register", ctx =>
        RateLimitPartition.GetFixedWindowLimiter($"register:{GetClientIp(ctx)}", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 15,
            Window = TimeSpan.FromMinutes(10),
        })
    );

    options.AddPolicy("registration-write", ctx =>
        RateLimitPartition.GetConcurrencyLimiter(GetActorPartition(ctx), _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = 2,
            QueueLimit = 0,
        })
    );

    options.AddPolicy("checkin", ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(GetActorPartition(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 180,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
        })
    );

    // Photo and logo uploads (up to 5 MB each) are the heaviest writes a signed-in user can trigger.
    options.AddPolicy("profile-image", ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(GetActorPartition(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
        })
    );

    options.AddPolicy("health", ctx =>
        RateLimitPartition.GetFixedWindowLimiter($"health:{GetClientIp(ctx)}", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
        })
    );

    options.AddPolicy("live-stream", ctx =>
        RateLimitPartition.GetConcurrencyLimiter(GetActorPartition(ctx), _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = 6,
            QueueLimit = 0,
        })
    );

    options.AddPolicy("live-version", ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(GetActorPartition(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 4,
        })
    );
});

builder.Services.AddOutputCache(options =>
{
    options.SizeLimit = 16 * 1024 * 1024;
    options.MaximumBodySize = 256 * 1024;
    options.AddPolicy("PublicAnonymous", new AnonymousPublicOutputCachePolicy());
});
builder.Services.AddProblemDetails();
builder.Services.AddControllersWithViews(options => options.Filters.Add<NoStoreAuthenticatedFilter>());

builder.Services.AddHealthChecks().AddCheck<CachedDatabaseHealthCheck>("database");
builder.Services.AddHostedService<DatabaseInitializer>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<BlobUploadStore>();
builder.Services.AddSingleton<PosterStorage>();
builder.Services.AddSingleton<ProfileImages>();

var app = builder.Build();

// 5. HTTP pipeline & endpoints
app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseResponseCompression();
app.UseStatusCodePagesWithReExecute("/Error/{0}");
app.UseSerilogRequestLogging();
app.UseWhen(
    context =>
        !string.Equals(context.Request.Host.Host, "localhost", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(context.Request.Host.Host, "127.0.0.1", StringComparison.Ordinal)
        && !string.Equals(context.Request.Host.Host, "[::1]", StringComparison.Ordinal),
    branch => branch.UseHttpsRedirection()
);
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.Use(
    async (ctx, next) =>
    {
        if (
            HttpMethods.IsPost(ctx.Request.Method)
            && ctx.Request.Path.StartsWithSegments("/Auth/Login", StringComparison.OrdinalIgnoreCase)
            && ctx.Request.HasFormContentType
        )
        {
            if (ctx.Request.ContentLength is > 16_384)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var maxBodyFeature = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (maxBodyFeature is { IsReadOnly: false })
            {
                maxBodyFeature.MaxRequestBodySize = 16_384;
            }

            IFormCollection form;
            try
            {
                form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var email = form["Email"].ToString().Trim().ToUpperInvariant();
            ctx.Items["AuthLoginEmailHash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email)));
        }

        await next();
    }
);
app.UseRateLimiter();
app.UseOutputCache();

app.Use(
    (context, next) =>
    {
        var path = context.Request.Path;
        if (
            (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            && (
                path.StartsWithSegments("/css", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/js", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/lib", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/img", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/fonts", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            context.Response.OnStarting(() =>
            {
                if (context.Response.StatusCode == StatusCodes.Status200OK)
                {
                    context.Response.Headers.CacheControl = context.Request.Query.ContainsKey("v")
                        ? "public, max-age=31536000, immutable"
                        : "public, max-age=2592000";
                }
                return Task.CompletedTask;
            });
        }
        return next();
    }
);

// Organizer posters are written at runtime, so they are served from Azure Blob Storage (when configured)
// or local disk rather than the build-time asset manifest. GUID file names never change, so responses are immutable.
var posterStorage = app.Services.GetRequiredService<PosterStorage>();
if (posterStorage.UseBlobStorage)
{
    app.MapMethods(
            $"{PosterStorage.RequestPath}/{{fileName}}",
            ["GET", "HEAD"],
            async (string fileName, PosterStorage storage, HttpContext context, CancellationToken cancellationToken) =>
            {
                var blob = await storage.ReadBlobAsync(fileName, cancellationToken);
                if (blob is null)
                {
                    return Results.NotFound();
                }

                var modified = new DateTimeOffset(
                    blob.RawLastWriteUtcTicks - (blob.RawLastWriteUtcTicks % TimeSpan.TicksPerSecond),
                    TimeSpan.Zero
                );
                var etag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue(
                    $"\"poster-{fileName}-{blob.Bytes.Length:x}\""
                );
                context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";

                var requestHeaders = context.Request.GetTypedHeaders();
                if (
                    requestHeaders.IfNoneMatch is { Count: > 0 } ifNoneMatch
                    && ifNoneMatch.Any(tag =>
                        tag.Equals(Microsoft.Net.Http.Headers.EntityTagHeaderValue.Any) || tag.Equals(etag)
                    )
                )
                {
                    var responseHeaders = context.Response.GetTypedHeaders();
                    responseHeaders.ETag = etag;
                    responseHeaders.LastModified = modified;
                    return Results.StatusCode(StatusCodes.Status304NotModified);
                }

                return Results.File(blob.Bytes, contentType: blob.ContentType, lastModified: modified, entityTag: etag);
            }
        )
        .AllowAnonymous();
}
else
{
    Directory.CreateDirectory(posterStorage.DirectoryPath);
    var posterContentTypes = new FileExtensionContentTypeProvider();
    posterContentTypes.Mappings.Clear();
    posterContentTypes.Mappings[".png"] = "image/png";
    posterContentTypes.Mappings[".jpg"] = "image/jpeg";
    posterContentTypes.Mappings[".webp"] = "image/webp";
    app.UseStaticFiles(
        new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(posterStorage.DirectoryPath),
            RequestPath = PosterStorage.RequestPath,
            ContentTypeProvider = posterContentTypes,
            OnPrepareResponse = context =>
                context.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
        }
    );
}

app.MapStaticAssets();
app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponseWriter.WriteAsync })
    .RequireRateLimiting("health");
app.MapControllerRoute(name: "default", pattern: "{controller=Events}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

public partial class Program;
