using System.Globalization;
using System.IO.Compression;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = 64 * 1024);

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

        // Tests set Logging:DisableFileSink so running them never writes into the repository logs folder.
        if (!loggingOptions.DisableFileSink)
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
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlServer(connectionString, sql =>
            sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(15), errorNumbersToAdd: null)
        )
    );
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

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

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Auth/Login";
    options.AccessDeniedPath = "/Auth/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder
    .Services.AddAuthorizationBuilder()
    .AddPolicy(AppPolicies.RequireStudent, policy => policy.RequireRole(AppRoles.Student))
    .AddPolicy(AppPolicies.RequireOrganization, policy => policy.RequireRole(AppRoles.Organization))
    .AddPolicy(AppPolicies.RequireAdministrator, policy => policy.RequireRole(AppRoles.Administrator))
    .AddPolicy(AppPolicies.RequireOrganizerOrAdmin, policy =>
        policy.RequireRole(AppRoles.Organization, AppRoles.Administrator)
    );

// 4. Standard ASP.NET Core MVC, compression & operational health checks
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat([
        "image/svg+xml",
        "text/css",
        "application/javascript",
    ]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);

builder.Services.AddProblemDetails();
builder.Services.AddControllersWithViews();

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");
builder.Services.AddHostedService<DatabaseInitializer>();

builder.Services.AddSingleton(TimeProvider.System);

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
app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.Use(
    (context, next) =>
    {
        var path = context.Request.Path;
        if (
            HttpMethods.IsGet(context.Request.Method)
            && (
                path.StartsWithSegments("/css", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/js", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/lib", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/img", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/fonts", StringComparison.OrdinalIgnoreCase)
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

app.MapStaticAssets();
app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponseWriter.WriteAsync });
app.MapControllerRoute(name: "default", pattern: "{controller=Events}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

public partial class Program;
