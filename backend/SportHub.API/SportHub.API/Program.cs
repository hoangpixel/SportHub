using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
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


// ==============================
// 1. REGISTER SERVICES
// ==============================

builder.Services.AddControllers();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();


// Repository
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<ISportRepository, SportRepository>();
builder.Services.AddScoped<IBookingRepository,BookingRepository>();


// Service
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<ISportService, SportService>();
builder.Services.AddScoped<IBookingService,BookingService>();

// Password Hasher
builder.Services.AddScoped<
    IPasswordHasher<User>,
    PasswordHasher<User>
>();


// JWT Helper
builder.Services.AddScoped<JwtHelper>();


// ==============================
// 2. DATABASE
// ==============================

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseMySQL(connectionString!);
});


// ==============================
// 3. JWT AUTHENTICATION
// ==============================

var jwtKey =
    builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT Key chưa được cấu hình."
    );

var issuer =
    builder.Configuration["Jwt:Issuer"]
    ?? "SportHub.API";

var audience =
    builder.Configuration["Jwt:Audience"]
    ?? "SportHub.Client";


builder.Services
    .AddAuthentication(
        JwtBearerDefaults.AuthenticationScheme
    )
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = issuer,
                ValidAudience = audience,

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)
                    )
            };
    });


builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Permissions.All)
    {
        options.AddPolicy(
            permission,
            policy =>
            {
                policy.RequireClaim(
                    "permission",
                    permission
                );
            }
        );
    }
});


// ==================================================
// TẤT CẢ builder.Services PHẢI NẰM TRÊN DÒNG NÀY
// ==================================================

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();


// ==============================
// 4. SEED DATA
// ==============================

using (var scope = app.Services.CreateScope())
{
    var dbContext =
        scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

    var passwordHasher =
        scope.ServiceProvider
            .GetRequiredService<
                IPasswordHasher<User>
            >();


    // Dữ liệu nền bắt buộc
    await RoleSeeder.SeedAsync(dbContext);

    await PermissionSeeder.SeedAsync(dbContext);


    // Dữ liệu dummy chỉ dùng khi Development
    if (app.Environment.IsDevelopment())
    {
        await DevelopmentSeeder.SeedAsync(
            dbContext,
            passwordHasher
        );
    }
}


// ==============================
// 5. MIDDLEWARE
// ==============================

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();