using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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

var builder = WebApplication.CreateBuilder(args);
JwtConfiguration.Configure(builder.Configuration, builder.Environment);
builder.Services.AddScoped<SportHub.API.Services.CourtUsageReader>();
builder.Services.AddScoped<CourtBookingStore>();
builder.Services.AddScoped<PrivateBookingWriter>();
builder.Services.AddScoped<MockPaymentService>();
builder.Services.AddScoped<BookingCancellationService>();
builder.Services.AddScoped<VoucherAdminService>();
builder.Services.AddScoped<ReviewDirectoryService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new BookingHoldOptions(builder.Configuration.GetValue<int?>("Booking:HoldMinutes") ?? 15,
    builder.Configuration.GetValue<int?>("Booking:SweepSeconds") ?? 30));
builder.Services.AddSingleton<PendingBookingPolicy>();
builder.Services.AddScoped<PendingBookingService>();
builder.Services.AddHostedService<PendingBookingWorker>();
builder.Services.AddScoped<BookingLifecycleService>();
builder.Services.AddScoped<PrivateBookingReviewService>();
builder.Services.AddSingleton(new MockPaymentOptions(
    builder.Configuration.GetValue<bool?>("Payment:MockEnabled") ?? builder.Environment.IsDevelopment()));
builder.Services.AddScoped<TournamentBracketStore>();

// ==============================
// 1. REGISTER SERVICES
// ==============================

builder.Services.AddControllers();
builder.Services.AddHttpClient("VenueGeocoding", client => {
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SportHub/1.0 (venue-location)");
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
builder.Services.AddScoped<IBookingRepository,BookingRepository>();
builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();
builder.Services.AddScoped<IUserSportRankRepository, UserSportRankRepository>();

// Services (Async)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<ISportService, SportService>();
builder.Services.AddScoped<IBookingService,BookingService>();
builder.Services.AddScoped<ISupportChatService, SupportChatService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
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
        if (origins.Length > 0) policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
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

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection using user-secrets or environment variables.");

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

builder.Services.AddAuthorization(PermissionPolicies.Configure);

// ==================================================
// BUILD APP
// ==================================================

var app = builder.Build();
app.UseMiddleware<DatabaseConflictMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ==============================
// 4. SEED DATA
// ==============================

try
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

    // Dữ liệu nền bắt buộc
    // One transaction: a failed permission seed must not leave new roles without defaults.
    await using var seedTransaction = await dbContext.Database.BeginTransactionAsync();
    var newRoleIds = await RoleSeeder.SeedAsync(dbContext);
    await PermissionSeeder.SeedAsync(dbContext, newRoleIds);
    await seedTransaction.CommitAsync();

    // Dữ liệu dummy chỉ dùng khi Development
    if (app.Environment.IsDevelopment())
    {
        await DevelopmentSeeder.SeedAsync(dbContext, passwordHasher);
        if (builder.Configuration.GetValue<bool>("SeedDemoVenues"))
            await DataSeeder.SeedAsync(dbContext);
    }
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Không thể khởi tạo dữ liệu nền Auth/Role/Permission.");
    if (!app.Environment.IsDevelopment()) throw;
}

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

app.MapControllers();

app.Run();
