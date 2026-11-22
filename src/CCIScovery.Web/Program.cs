using System.Globalization;
using CCIScovery.Web.Domain.Entities;
using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Features.Events;
using CCIScovery.Web.Infrastructure.Data;
using CCIScovery.Web.Infrastructure.Health;
using CCIScovery.Web.Infrastructure.Logging;
using CCIScovery.Web.Infrastructure.Mvc;
using CCIScovery.Web.Infrastructure.Options;
using CCIScovery.Web.Infrastructure.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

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
    builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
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

// 4. Vertical-slice MVC, operational health checks, and feature handlers
builder.Services.AddProblemDetails();
builder.Services.AddControllersWithViews();
builder.Services.Configure<RazorViewEngineOptions>(options =>
    options.ViewLocationExpanders.Add(new FeatureViewLocationExpander())
);

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");
builder.Services.AddHostedService<DatabaseInitializer>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ListEventsQuery>();
builder.Services.AddScoped<EventDetailsQuery>();

var app = builder.Build();

// 5. HTTP pipeline & endpoints
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseStatusCodePagesWithReExecute("/Error/{0}");
app.UseSerilogRequestLogging();
app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponseWriter.WriteAsync });
app.MapControllerRoute(name: "default", pattern: "{controller=Events}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

public partial class Program;
