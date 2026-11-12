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
builder.Services.AddScoped<SportHub.API.Services.CourtUsageReader>();
builder.Services.AddScoped<CourtBookingStore>();
builder.Services.AddScoped<TournamentBracketStore>();

// ==============================
// 1. REGISTER SERVICES
// ==============================

builder.Services.AddControllers();

// Repositories (Async)
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IPermissionRepository, PermissionRepository>();
builder.Services.AddScoped<ISportRepository, SportRepository>();
builder.Services.AddScoped<IConversationRepository, ConversationRepository>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();
builder.Services.AddScoped<IUserSportRankRepository, UserSportRankRepository>();

// Services (Async)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<ISportService, SportService>();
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
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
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

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=localhost;Port=3306;Database=sporthub_db;User=root;Password=;";

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseMySQL(connectionString);
});

// ==============================
// 3. JWT AUTHENTICATION & POLICY AUTHORIZATION
// ==============================

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? "SportHub_Super_Secret_JWT_Key_2026_For_Development_Only!";

var issuer = builder.Configuration["Jwt:Issuer"]
    ?? "SportHub.API";

var audience = builder.Configuration["Jwt:Audience"]
    ?? "SportHub.Client";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Permissions.All)
    {
        options.AddPolicy(permission, policy =>
        {
            policy.RequireAssertion(ctx => ctx.User.HasClaim("permission", permission) || SportHub.API.Helpers.VenueAccess.IsAdmin(ctx.User) || SportHub.API.Helpers.VenueAccess.HasRole(ctx.User, "OWNER"));
        });
    }
});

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
    await RoleSeeder.SeedAsync(dbContext);
    await PermissionSeeder.SeedAsync(dbContext);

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
    Console.WriteLine($"[Seed Data Warning]: {ex.Message}");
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

app.UseCors("AllowAll");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

