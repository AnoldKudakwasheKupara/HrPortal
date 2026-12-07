using HrPortal.Data;
using HrPortal.DbContexts;
using HrPortal.Entities;
using HrPortal.Services;
using HrPortal.Services.Reporting;
using HrPortal.Services.Notifications;
using HrPortal.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Npgsql;
using System.IO.Compression;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

var (brands, mainBrand) = Brand.LoadAll(builder.Configuration, builder.Environment.ContentRootPath);
Brand.UseAll(brands, mainBrand);

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection")
    ?? PostgresUrl.ToConnectionString(
        builder.Configuration["DATABASE_URL"]);

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "No database was configured. Set a PostgreSQL connection " +
        "string in user secrets (dotnet user-secrets set " +
        "\"ConnectionStrings:DefaultConnection\" \"Host=...;" +
        "Database=...;Username=...;Password=...\"), in the " +
        "ConnectionStrings__DefaultConnection environment variable, " +
        "or as a postgres:// address in DATABASE_URL.");
}

builder.Configuration.AddDatabaseSettings(connectionString);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(
        connectionString,
        npgsql => npgsql.EnableRetryOnFailure()
    ));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<int>>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 8;

        options.User.RequireUniqueEmail = true;

        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;

        options.SignIn.RequireConfirmedAccount = true;

        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultUI()
    .AddDefaultTokenProviders()
    .AddSignInManager<EmployeeSignInManager>()
    .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>();

builder.Services.Configure<IdentityPasskeyOptions>(options =>
{
    options.ValidateOrigin = context =>
    {
        var request = context.HttpContext.Request;

        return ValueTask.FromResult(
            !context.CrossOrigin &&
            string.Equals(context.Origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase));
    };
});

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(5);
});

/// <summary>
/// Cookies that carry a sign-in or a form token are only ever sent
/// over HTTPS. Running locally under Development they follow the
/// request, so the plain http profile still works.
/// </summary>
var cookieSecurity = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

/// <summary>
/// Render ends HTTPS at its own proxy and passes the request on over
/// plain http, saying in X-Forwarded-Proto and X-Forwarded-For how it
/// arrived and from where. Reading those lets the portal know the
/// visitor came in over HTTPS and see their real address, which the
/// sign-in limits count by. Only the last hop is taken, which is the
/// one Render adds, so a visitor cannot pass off an address of their
/// own choosing.
/// </summary>
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddAntiforgery(options =>
    options.Cookie.SecurePolicy = cookieSecurity);

builder.Services.Configure<CookieTempDataProviderOptions>(options =>
    options.Cookie.SecurePolicy = cookieSecurity);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.LogoutPath = "/Identity/Account/Logout";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";

    options.Cookie.SecurePolicy = cookieSecurity;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;

    options.ExpireTimeSpan = SessionTimeout.CookieLifetime;
    options.SlidingExpiration = true;

    var validate = options.Events.OnValidatePrincipal;

    options.Events.OnValidatePrincipal = async context =>
    {
        await validate(context);

        if (context.Principal != null)
            context.ShouldRenew = true;
    };
});

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddHttpContextAccessor();

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(
        builder.Environment.ContentRootPath, "App_Data", "keys")))
    .SetApplicationName("HrPortal");

builder.Services.AddScoped<FileStorageService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<LeaveBalanceService>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<NotificationBadgeService>();

builder.Services.AddScoped<SupportContactsService>();

builder.Services.AddScoped<ApproverDirectory>();
builder.Services.AddScoped<TrainingAssignmentService>();
builder.Services.AddScoped<TrainingReminderService>();
builder.Services.AddScoped<ExpiryReminderService>();
builder.Services.AddScoped<PrivacyNoticeService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddSingleton<VaultCipher>();
builder.Services.AddSingleton<VaultLock>();
builder.Services.AddScoped<HrPortal.Services.Sanctions.SanctionsService>();
builder.Services.AddScoped<CourseCaptureAccess>();
builder.Services.AddSingleton<HrPortal.Services.Sanctions.SanctionsReportPdfService>();
builder.Services.AddMemoryCache();
if (PortalSwitches.RunsBackgroundJobs(builder.Configuration))
    builder.Services.AddHostedService<DailyReminderWorker>();
builder.Services.AddScoped<SupervisorService>();
builder.Services.AddScoped<CompanyService>();
builder.Services.AddScoped<PortalHandoffService>();

builder.Services.AddScoped<SupervisorQueueService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<WorkingCalendar>();
builder.Services.AddScoped<PolicyService>();
builder.Services.AddScoped<EmployeeRecordService>();
builder.Services.AddScoped<LeaveReportService>();
builder.Services.AddScoped<TrainingReportService>();
builder.Services.AddScoped<PeopleReportService>();
builder.Services.AddScoped<AssetReportService>();
builder.Services.AddScoped<OperationsReportService>();
builder.Services.AddScoped<ReportsOverviewService>();
builder.Services.AddScoped<LeaveWorkflowService>();
builder.Services.AddScoped<LoanWorkflowService>();
builder.Services.AddScoped<HrPortal.Services.ProviderForms.ProviderFormService>();
builder.Services.AddScoped<HrPortal.Services.Push.PushKeys>();
builder.Services.AddScoped<HrPortal.Services.Push.PushSender>();
builder.Services.AddHttpClient(HrPortal.Services.Push.PushSender.ClientName, client =>
    client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<CourseApplicationWorkflowService>();
builder.Services.AddScoped<RecordScope>();
builder.Services.AddScoped<WeeklyReportBuilder>();
builder.Services.AddScoped<TodoService>();


builder.Services.AddHttpClient();
builder.Services.AddSingleton<EmailService>();

builder.Services.AddScoped<INotificationChannel, EmailNotificationChannel>();

builder.Services.Configure<EmailOptions>(
    builder.Configuration.GetSection(EmailOptions.Section));

builder.Services.AddSingleton<BrandAssets>();
builder.Services.AddSingleton<WeeklyReportPdfService>();
builder.Services.AddSingleton<RecordDocumentPdfService>();
builder.Services.AddSingleton<ListDocumentPdfService>();

builder.Services.AddSingleton<NextOfKinPdfService>();
builder.Services.AddScoped<LeaveApplicationPdfService>();
builder.Services.AddSingleton<LoanApplicationPdfService>();
builder.Services.AddSingleton<HrPortal.Services.ProviderForms.ProviderFormPdfService>();
builder.Services.AddSingleton<CourseApplicationPdfService>();

builder.Services.Configure<WeeklyReportBranding>(
    builder.Configuration.GetSection(WeeklyReportBranding.Section));

builder.Services.AddScoped<
    IAuthorizationHandler,
    EmployeeOwnedHandler>();

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;

    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();

    options.MimeTypes = new[]
    {
        "text/css",
        "text/javascript",
        "application/javascript",
        "image/svg+xml",
        "font/woff",
        "font/woff2"
    };
});

builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

builder.Services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

builder.Services.AddRateLimiter(SignInLimits.Configure);

builder.Services.AddScoped<PageUsageFilter>();
builder.Services.AddControllersWithViews(options =>
    options.Filters.AddService<PageUsageFilter>());

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AllowAnonymousToAreaFolder(
        "Identity",
        "/Account");

    options.Conventions.AllowAnonymousToAreaPage(
        "Identity",
        "/Error");

    options.Conventions.AuthorizeAreaFolder(
        "Identity",
        "/Account/Manage");
});

var app = builder.Build();

HrPortal.Services.DocumentFonts.Register(
    app.Environment,
    app.Services
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger(nameof(HrPortal.Services.DocumentFonts)));

if (DatabaseConfigurationProvider.LastLoadError != null)
{
    app.Services
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("Settings")
        .LogWarning(
            DatabaseConfigurationProvider.LastLoadError,
            "Settings could not be read from the database, so the " +
            "values in appsettings.json are being used instead. " +
            "Anything an administrator changed on the settings page " +
            "is not in effect.");
}

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var db =
        services.GetRequiredService<ApplicationDbContext>();

    try
    {
        await db.Database.MigrateAsync();

        await CompanyService.EnsureForBrandsAsync(db, Brand.All);

        CompanyScope.Learn(await db.Companies.AsNoTracking().ToListAsync());

        var userManager =
            services.GetRequiredService<UserManager<ApplicationUser>>();

        var roleManager =
            services.GetRequiredService<RoleManager<IdentityRole<int>>>();

        var adminSeed = AdminSeed.From(
            app.Configuration,
            app.Environment.IsDevelopment());

        await DbSeeder.SeedAdministratorAsync(
            userManager,
            roleManager,
            adminSeed,
            app.Services
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger(nameof(DbSeeder)));

        await DbSeeder.SeedAdministratorEmployeeAsync(
            userManager,
            db,
            adminSeed.Email);

        await DbSeeder.BackfillEmployeeRoleAsync(
            userManager,
            db);

        var storage = services.GetRequiredService<FileStorageService>();

        storage.MoveLegacyUploads(
            services
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("Uploads"));
    }
    catch (NpgsqlException ex)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);

        var logger = services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Startup");

        logger.LogError(
            ex,
            "Could not prepare the database '{Database}' on '{Host}'. " +
            "Check that PostgreSQL is running and that the login in the " +
            "connection string can reach it and create databases. See " +
            "README.md for first-run setup.",
            target.Database,
            target.Host);

        throw;
    }
}

app.UseForwardedHeaders();

/// <summary>
/// Each request takes the brand and the company of the address it came
/// in on. A company the portal cannot find, which would only happen if
/// the database was out of reach when it started, sees nothing rather
/// than every company's records.
/// </summary>
app.Use(async (context, next) =>
{
    var brand = Brand.ForHost(context.Request.Host.Host);

    Brand.Enter(brand);

    if (CompanyScope.IdFor(brand.Key) == null)
    {
        try
        {
            CompanyScope.Learn(await context.RequestServices
                .GetRequiredService<ApplicationDbContext>()
                .Companies
                .AsNoTracking()
                .ToListAsync());
        }
        catch (NpgsqlException)
        {
        }
    }

    CompanyScope.Enter(CompanyScope.IdFor(brand.Key) ?? -1);

    await next();
});

app.Use(HrPortal.Security.SecurityHeaders.AddAsync);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseResponseCompression();

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var oneWeek = TimeSpan.FromDays(7);

        ctx.Context.Response.GetTypedHeaders().CacheControl =
            new CacheControlHeaderValue
            {
                Public = true,
                MaxAge = oneWeek
            };
    }
});

app.Use(SignInLimits.ReadEmailAsync);

app.UseRateLimiter();

app.UseRouting();

app.UseAuthentication();

app.Use(async (context, next) =>
{
    CompanyScope.EnterUser(int.TryParse(
        context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId)
            ? userId
            : null);

    await next();
});

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();
