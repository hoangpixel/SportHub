using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

var connectionString =
    builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseMySQL(connectionString!);
});

var app = builder.Build();

app.UseHttpsRedirection();

app.MapControllers();

app.Run();