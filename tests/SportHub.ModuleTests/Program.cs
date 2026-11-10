using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Entities;

// Dependency-free integration runner: real Kestrel + JWT + MySQL, nonzero exit on failures.
// Only creates/drops a randomly named test database; never accepts a shared database name.
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !Directory.Exists(Path.Combine(root.FullName, ".git"))) root = root.Parent;
if (root == null) throw new InvalidOperationException("Run inside the SportHub repository.");
// Resolve the API next to this freshly built runner. Never silently run bin/Debug
// when the caller built Release or an isolated output directory.
var apiDll = Path.Combine(AppContext.BaseDirectory, "SportHub.API.dll");
if (!File.Exists(apiDll)) throw new FileNotFoundException("Build the API and runner together before testing.", apiDll);
var loadedApiId = typeof(AppDbContext).Assembly.ManifestModule.ModuleVersionId;
var onDiskApiId = Assembly.LoadFile(apiDll).ManifestModule.ModuleVersionId;
if (loadedApiId != onDiskApiId) throw new InvalidOperationException("Runner/API assembly mismatch.");
Console.WriteLine($"API under test: {apiDll}; MVID={loadedApiId}");
var baseConnection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")
    ?? "Server=127.0.0.1;Port=13307;User=root;Password=;";
var connection = new MySqlConnectionStringBuilder(baseConnection)
{
    Database = "sporthub_audit_" + Guid.NewGuid().ToString("N"),
    SslMode = MySqlSslMode.Disabled
};
var options = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection.ConnectionString).Options;
var runPath = Path.Combine(root.FullName, ".local-database", connection.Database);
Directory.CreateDirectory(Path.Combine(runPath, "wwwroot"));
Process? api = null;
var output = new List<string>();
var passed = 0;
var failed = 0;
var skipped = 0;
try
{
    await using (var db = new AppDbContext(options))
    {
        await db.Database.MigrateAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ids = await RoleSeeder.SeedAsync(db);
        await PermissionSeeder.SeedAsync(db, ids);
        await transaction.CommitAsync();
        var adminRole = await db.Roles.SingleAsync(r => r.Name == "ADMIN");
        var admin = new User { Username = "audit_admin", Email = "audit_admin@example.test", Profile = new UserProfile { FullName = "Audit Admin" } };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, "AdminPassword123!");
        admin.UserRoles.Add(new UserRole { Role = adminRole });
        db.Users.Add(admin);
        await db.SaveChangesAsync();
    }
    var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    listener.Stop();
    var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
    foreach (var arg in new[] { apiDll, "--urls", $"http://127.0.0.1:{port}", "--environment", "Testing", "--contentRoot", runPath }) start.ArgumentList.Add(arg);
    start.Environment["Jwt__Key"] = key;
    start.Environment["Jwt__Issuer"] = "SportHub.API";
    start.Environment["Jwt__Audience"] = "SportHub.Client";
    // Never let an inherited developer Azure secret send fixture uploads to real storage.
    start.Environment["AzureStorage__ConnectionString"] = "";
    start.Environment["ConnectionStrings__DefaultConnection"] = connection.ConnectionString;
    start.Environment["Cors__AllowedOrigins__0"] = "https://allowed.example.test";
    start.Environment["Logging__LogLevel__Default"] = "Warning";
    start.Environment["Logging__EventLog__LogLevel__Default"] = "None";
    api = Process.Start(start)!;
    api.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.Add(e.Data); };
    api.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.Add(e.Data); };
    api.BeginOutputReadLine(); api.BeginErrorReadLine();
    using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/api/"), Timeout = TimeSpan.FromSeconds(15) };
    var ready = false;
    for (var i = 0; i < 100 && !api.HasExited; i++)
    {
        try { using var response = await http.GetAsync("sports"); if (response.IsSuccessStatusCode) { ready = true; break; } }
        catch (HttpRequestException) { }
        await Task.Delay(100);
    }
    if (!ready) throw new InvalidOperationException("API failed to start; inspect api.log.");

    var suite = new ModuleSuite(http, options, key, runPath);
    foreach (var (name, test) in suite.Cases().Concat(new TeamSuite(http, options).Cases()).Concat(new TeamEnhancementSuite(http, options, runPath).Cases()))
    {
        try { await test(); Console.WriteLine($"PASS {name}"); passed++; }
        catch (Exception ex) { Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}"); failed++; }
    }
    if (Environment.GetEnvironmentVariable("SPORTHUB_RUN_FRONTEND_E2E") == "1")
    {
        foreach (var script in new[] { "auth-api.e2e.mjs", "team-api.e2e.mjs" })
        {
        var frontend = new ProcessStartInfo("node") { UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardOutput=true, RedirectStandardError=true, WorkingDirectory=root.FullName };
        frontend.ArgumentList.Add(Path.Combine(root.FullName,"frontend/sporthub-user/tests",script));
        frontend.Environment["SPORTHUB_E2E_API"]=$"http://127.0.0.1:{port}/api";
        using var process=Process.Start(frontend)!;
        var frontendOutput=process.StandardOutput.ReadToEndAsync();
        var frontendErrors=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Console.Write(await frontendOutput);
        Console.Write(await frontendErrors);
        if (process.ExitCode==0) { Console.WriteLine($"PASS live frontend-service/API {script}"); passed++; }
        else { Console.WriteLine($"FAIL live frontend-service/API {script}"); failed++; }
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine($"FAIL setup: {ex.GetType().Name}: {ex.Message}");
    failed++;
}
finally
{
    if (api is { HasExited: false }) { api.Kill(entireProcessTree: true); await api.WaitForExitAsync(); }
    api?.Dispose();
    lock (output) File.WriteAllLines(Path.Combine(runPath, "api.log"), output);
    if (connection.Database.StartsWith("sporthub_audit_", StringComparison.Ordinal) && connection.Database.Length == 47)
    {
        try { await using var db = new AppDbContext(options); await db.Database.EnsureDeletedAsync(); }
        catch (Exception ex) { Console.WriteLine($"FAIL cleanup: {ex.Message}"); failed++; }
    }
}
Console.WriteLine($"RESULT Passed={passed} Failed={failed} Skipped={skipped}");
Console.WriteLine($"API log: {Path.Combine(runPath, "api.log")}");
return failed == 0 ? 0 : 1;
