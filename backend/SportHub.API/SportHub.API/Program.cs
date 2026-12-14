using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using System.Text;
using SportHub.API.Services.Assistant;

// Strip the standalone command before ASP.NET command-line configuration parsing.
var builder = WebApplication.CreateBuilder(args.Where(a => a != DevelopmentDemo2026Command.Flag &&
    a != DevelopmentDemoAccountsCommand.Flag && a != DevelopmentQaSeedCommand.Flag).ToArray());
var environmentSettings = $"appsettings.{builder.Environment.EnvironmentName}.json";
foreach (var source in builder.Configuration.Sources.OfType<JsonConfigurationSource>()
    .Where(source => string.Equals(source.Path, environmentSettings, StringComparison.OrdinalIgnoreCase))
    .ToArray())
{
    builder.Configuration.Sources.Remove(source);
}
LocalDotEnvConfiguration.AddDefaults(builder.Configuration, builder.Environment.ContentRootPath,
    builder.Environment.EnvironmentName);
if (args.Contains(DevelopmentQaSeedCommand.Flag))
{
    Environment.ExitCode = await DevelopmentQaSeedCommand.RunAsync(builder.Configuration, builder.Environment, args);
    return;
}
// Pure validation before either legacy command or any startup database work.
var autoFreshDemoAccounts = FreshDevelopmentAccountsInitializer.ValidateStartup(
    builder.Configuration,
    builder.Environment,
    args);
// Explicit accounts-only workflow always exits; never an ordinary startup/hosted seeder.
if (args.Contains(DevelopmentDemoAccountsCommand.Flag))
{
    Environment.ExitCode = await DevelopmentDemoAccountsCommand.RunAsync(
        builder.Configuration,
        builder.Environment,
        args);
    return;
}
var explicitDemoCommand = args.Contains(DevelopmentDemo2026Command.Flag);
var autoDemoSeedEnabled = builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("DemoSeed2026:AutoSeedOnStartup");
if (explicitDemoCommand || autoDemoSeedEnabled)
{
    var seedArgs = explicitDemoCommand ? args : args.Append(DevelopmentDemo2026Command.Flag).ToArray();
    Environment.ExitCode = await DevelopmentDemo2026Command.RunAsync(
        builder.Configuration,
        builder.Environment,
        seedArgs);
    if (explicitDemoCommand || Environment.ExitCode != 0)
    {
        return;
    }
}
builder.Services.AddScoped<SportHub.API.Services.CourtUsageReader>();
builder.Services.AddSportHubAssistant(builder.Configuration);
builder.Services.AddScoped<CourtBookingStore>();
builder.Services.AddScoped<PrivateBookingWriter>();
builder.Services.AddScoped<BookingPaymentReader>();
builder.Services.AddScoped<OpenPlayService>();
builder.Services.AddScoped<AdminBookingOperationsService>();
builder.Services.AddScoped<OpenPlayCutoffService>();
builder.Services.AddHostedService<OpenPlayCutoffWorker>();
builder.Services.AddScoped<INotificationMailTransport, SmtpNotificationMailTransport>();
builder.Services.AddScoped<NotificationOutboxDispatcher>();
builder.Services.AddHostedService<NotificationOutboxWorker>();
builder.Services.AddScoped<BookingAttendanceService>();
builder.Services.AddScoped<BookingCheckInCode>();
builder.Services.AddSingleton(PayOSPaymentOptions.Load(builder.Configuration, builder.Environment));
builder.Services.AddScoped<IPayOSGateway, PayOSGateway>();
builder.Services.AddScoped<PayOSPaymentService>();
builder.Services.AddHostedService<PayOSReconciliationWorker>();
builder.Services.AddScoped<BookingCancellationService>();
builder.Services.AddScoped<VoucherAdminService>();
builder.Services.AddScoped<ReviewDirectoryService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<VenueClock>();
builder.Services.AddSingleton(new BookingHoldOptions(builder.Configuration.GetValue<int?>("Booking:HoldMinutes") ?? 15,
    builder.Configuration.GetValue<int?>("Booking:SweepSeconds") ?? 30));
builder.Services.AddSingleton<PendingBookingPolicy>();
builder.Services.AddScoped<PendingBookingService>();
builder.Services.AddHostedService<PendingBookingWorker>();
builder.Services.AddScoped<BookingLifecycleService>();
builder.Services.AddScoped<PrivateBookingReviewService>();
builder.Services.AddScoped<RecurringBookingService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddHostedService<RecurringBookingWorker>();
builder.Services.AddScoped<TournamentBracketStore>();
builder.Services.AddScoped<TournamentRegistrationService>();
JwtConfiguration.Configure(builder.Configuration, builder.Environment);

// ==============================
// 1. REGISTER SERVICES
// ==============================

builder.Services.AddControllers();
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
    ReverseProxyConfiguration.Configure(options, builder.Configuration));
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient("VenueGeocoding", client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SportHub/1.0 (venue-location)");
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false
});
builder.Services.AddSingleton<IVenueGeocoder, VenueGeocoder>();
builder.Services.AddScoped<ApiExceptionFilter>();
builder.Services.AddScoped<CurrentAccountJwtEvents>();
builder.Services.AddScoped<TeamExceptionFilter>();
builder.Services.AddScoped<ITeamRepository, TeamRepository>();
builder.Services.AddScoped<ITeamService, TeamService>();
builder.Services.AddScoped<ITeamInvitationRepository, TeamInvitationRepository>();
builder.Services.AddScoped<ITeamInvitationService, TeamInvitationService>();

// Repositories (Async)
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IPermissionRepository, PermissionRepository>();
builder.Services.AddScoped<ISportRepository, SportRepository>();
builder.Services.AddScoped<IBookingRepository, BookingRepository>();
builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();
builder.Services.AddScoped<IUserSportRankRepository, UserSportRankRepository>();
builder.Services.AddScoped<IRankSeasonRepository, RankSeasonRepository>();
builder.Services.AddRankSeasonFinalization();

// Services (Async)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<GoogleAuthService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<VenueClock>();
builder.Services.AddScoped<PasswordResetCrypto>();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddScoped<IPasswordResetMail, SmtpPasswordResetMail>();
builder.Services.AddSingleton<PasswordResetQueue>();
builder.Services.AddSingleton<IPasswordResetQueue>(sp => sp.GetRequiredService<PasswordResetQueue>());
builder.Services.AddHostedService<PasswordResetMailWorker>();
builder.Services.AddHostedService<StaffContractWorker>();
builder.Services.AddScoped<IContractVenueScope, ContractVenueScope>();
builder.Services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();
builder.Services.AddHttpClient("GoogleIdentityMetadata", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<Microsoft.IdentityModel.Protocols.IConfigurationManager<Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration>>(services =>
    new Microsoft.IdentityModel.Protocols.ConfigurationManager<Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration>(
        "https://accounts.google.com/.well-known/openid-configuration",
        new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfigurationRetriever(),
        new Microsoft.IdentityModel.Protocols.HttpDocumentRetriever(services.GetRequiredService<IHttpClientFactory>().CreateClient("GoogleIdentityMetadata"))
        {
            RequireHttps = true
        }));
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<ISportService, SportService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
// N3.3.1 infrastructure only. Existing Support controllers/workflows are not switched here.
builder.Services.AddSupportInfrastructure();
builder.Services.AddSupportReads();
builder.Services.AddSupportCreation();
builder.Services.AddSupportReplies();
builder.Services.AddSupportAdministration();
builder.Services.AddSupportNotifications();
builder.Services.AddScoped<IEloRatingService, EloRatingService>();
builder.Services.AddScoped<IUserSportRankService, UserSportRankService>();

// Image Storage (Dùng LocalStorageService khi không có cấu hình Azure)
if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureStorage:ConnectionString"]))
{
    builder.Services.AddScoped<IImageStorageService, AzureBlobStorageService>();
}
else
{
    builder.Services.AddScoped<IImageStorageService, LocalStorageService>();
}

// Password Hasher
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// JWT Helper
builder.Services.AddScoped<JwtHelper>();

// OpenAPI
builder.Services.AddOpenApi();

// CORS for Frontend
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ??
            (builder.Environment.IsDevelopment() ? new[] { "http://localhost:5173" } : Array.Empty<string>());
        if (origins.Length > 0)
        {
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Retry-After");
        }
    });
});

// Swagger
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Description = "Nhập access token JWT."
    });

    options.AddSecurityRequirement(document =>
        new Microsoft.OpenApi.OpenApiSecurityRequirement
        {
            [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] =
                new List<string>()
        });
});


// ==============================
// 2. DATABASE
// ==============================

var connectionString = DatabaseConfiguration.Require(builder.Configuration);

// Refuse unsafe activation before startup seeders or hosted workers can write.
RankSeasonRuntimePolicy.ValidateStartup(builder.Configuration, builder.Environment);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseMySQL(connectionString);
});

// ==============================
// 3. JWT AUTHENTICATION & POLICY AUTHORIZATION
// ==============================

var jwtKey = builder.Configuration["Jwt:Key"]!;

var issuer = builder.Configuration["Jwt:Issuer"]
    ?? "SportHub.API";

var audience = builder.Configuration["Jwt:Audience"]
    ?? "SportHub.Client";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.EventsType = typeof(CurrentAccountJwtEvents);
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddPermissionPolicies();
builder.Services.AddAuthorization(options => options.AddPolicy(
    SportHub.API.Controllers.PaymentManagementController.AccessPolicy,
    policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        SportHub.API.Controllers.PaymentManagementController.CanRead(context.User))));

// ==================================================
// BUILD APP
// ==================================================

var app = builder.Build();
app.UseForwardedHeaders();
app.UseMiddleware<DatabaseConflictMiddleware>();
// Inside the global conflict handler, outside authentication/MVC. Path matching needs no route metadata.
app.UseMiddleware<SupportExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ==============================
// 4. SEED DATA
// ==============================

async Task SeedPermissionsAsync()
{
    await PermissionBootstrap.RunAsync(async () =>
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var seedTransaction = await dbContext.Database.BeginTransactionAsync();
        var newRoleIds = await RoleSeeder.SeedAsync(dbContext);
        await PermissionSeeder.SeedAsync(dbContext, newRoleIds);
        await seedTransaction.CommitAsync();
    }, app.Logger);
}

await StartupDatabaseInitializer.InitializeAsync(
    autoFreshDemoAccounts,
    async token =>
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await StartupMigrationVerifier.VerifyAsync(dbContext.Database, token);
    },
    token => FreshDevelopmentAccountsInitializer.InitializeAsync(builder.Configuration, builder.Environment, token),
    _ => SeedPermissionsAsync());

// ==============================
// 5. MIDDLEWARE
// ==============================

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("SportHub API Documentation")
               .WithTheme(ScalarTheme.Moon)
               .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);
    });
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseCors("Frontend");

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health/live");
app.MapHub<SupportHub>("/hubs/support", options =>
{
    options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
    options.CloseOnAuthenticationExpiration = true;
}).RequireAuthorization();

app.Run();
