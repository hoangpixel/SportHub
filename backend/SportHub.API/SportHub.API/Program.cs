using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Data.Seed;

using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;

using Microsoft.AspNetCore.Identity;
using SportHub.API.Entities;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();

builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<
    IPasswordHasher<User>,
    PasswordHasher<User>
>();

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseMySQL(connectionString!);
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext =
        scope.ServiceProvider.GetRequiredService<AppDbContext>();

    await RoleSeeder.SeedAsync(dbContext);
}

app.UseHttpsRedirection();

app.MapControllers();

app.Run();