using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.DTOs.Sport;
using SportHub.API.DTOs.User;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;

internal sealed class ModuleSuite(HttpClient http, DbContextOptions<AppDbContext> options, string key, string runPath)
{
    private string admin = "", token = "", editor = "";
    private int userId, sportId, roleId, adminId, editorId;
    private string avatar = "";
    private const string Password = "Password123!";
    private const string NewPassword = "ChangedPassword123!";
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
    private AppDbContext Db() => new(options);
    private static void Check(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private static async Task Throws<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private async Task<JsonElement> Send(string method, string path, int expected, object? body = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        Check((int)response.StatusCode == expected, $"{method} {path}: expected {expected}, actual {(int)response.StatusCode}");
        var text = await response.Content.ReadAsStringAsync();
        var result = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        // Capture only public registration fields; no request body, password or JWT.
        if (path == "auth/register" && expected == 201 && result.GetProperty("username").GetString() == "audit_user")
            await File.WriteAllTextAsync(Path.Combine(runPath, "register-response.json"), result.GetRawText());
        return result;
    }
    private async Task<JsonElement> Upload(string path, byte[] bytes, string name, int expected, string? bearer = null, string mime = "image/png")
    {
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mime);
        form.Add(content, "file", name);
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? token);
        using var response = await http.SendAsync(request);
        Check((int)response.StatusCode == expected, $"Upload {path}: expected {expected}, actual {(int)response.StatusCode}");
        var text = await response.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }
    private async Task<string> Login(string name, string password = Password)
    {
        var response = await Send("POST", "auth/login", 200, new { usernameOrEmail = name, password });
        return response.GetProperty("accessToken").GetString()!;
    }
    private static object Registration(string name, string? email = null) => new { username = name, email = email ?? name + "@example.test", password = Password, fullName = "Test Person" };
    private string ImagePath(string url) => Path.Combine(runPath, "wwwroot", new Uri(url).AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    public IEnumerable<(string Name, Func<Task> Test)> Cases()
    {
        yield return ("DBML scoped mapping contract", () =>
        {
            using var db = Db();
            ModelContractChecks.AssertScopedModel(db.Model);
            return Task.CompletedTask;
        });
        yield return ("fresh database passes role and auth-length preflights", async () =>
        {
            await using var db = Db();
            await db.Database.OpenConnectionAsync();
            foreach (var file in new[] { "tests/preflight-role-name.sql", "tests/preflight-auth-string-lengths.sql" })
            {
                using var command=db.Database.GetDbConnection().CreateCommand();
                command.CommandText=await File.ReadAllTextAsync(file);
                await using var reader=await command.ExecuteReaderAsync();
                do { Check(!await reader.ReadAsync(), $"Fresh fixture failed {file}"); }
                while (await reader.NextResultAsync());
            }
        });
        yield return ("seed roles and permissions / no ORGANIZER", async () =>
        {
            await using var db = Db();
            Check(await db.Roles.CountAsync() == 4 && !await db.Roles.AnyAsync(r => r.Name == "ORGANIZER"), "Unexpected seed roles.");
            Check(!db.Database.HasPendingModelChanges(), "Migration snapshot differs from model.");
        });
        yield return ("admin login and JWT claims", async () =>
        {
            admin = await Login("audit_admin", "AdminPassword123!");
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(admin);
            Check(jwt.Claims.Any(c => c.Type == "permission" && c.Value == Permissions.ManageRolePermissions), "Permission missing.");
            Check(jwt.ValidTo > DateTime.UtcNow.AddMinutes(119) && jwt.ValidTo <= DateTime.UtcNow.AddHours(2), "Unexpected expiration.");
            var me = await Send("GET", "users/me", 200, bearer: admin);
            adminId = me.GetProperty("id").GetInt32();
        });
        yield return ("register creates hash, profile and USER atomically", async () =>
        {
            var result = await Send("POST", "auth/register", 201, Registration("  audit_user  ", "  AUDIT_USER@example.test  "));
            userId = result.GetProperty("id").GetInt32();
            Check(result.GetProperty("username").GetString() == "audit_user", "Username not normalized.");
            await using var db = Db();
            var user = await db.Users.Include(u => u.Profile).Include(u => u.UserRoles).ThenInclude(r => r.Role).SingleAsync(u => u.Id == userId);
            Check(user.Email == "audit_user@example.test" && user.Profile?.FullName == "Test Person", "Profile/email missing.");
            Check(user.UserRoles.Single().Role.Name == "USER", "Default role incorrect.");
            Check(new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, Password) != PasswordVerificationResult.Failed, "Password was not hashed correctly.");
        });
        yield return ("register duplicate username case-insensitive 409", async () => { await Send("POST", "auth/register", 409, Registration("AUDIT_USER", "other@example.test")); });
        yield return ("register duplicate email case-insensitive 409", async () => { await Send("POST", "auth/register", 409, Registration("other_user", "AUDIT_USER@example.test")); });
        foreach (var (label, body) in new (string, object)[]
        {
            ("missing fields", new { }), ("null fields", new { username = (string?)null, email = (string?)null, password = (string?)null }),
            ("whitespace", new { username = "   ", email = " ", password = "        " }),
            ("trimmed short username", new { username = " a ", email = "a@example.test", password = Password }),
            ("invalid email", new { username = "abc", email = "invalid", password = Password }),
            ("short password", new { username = "abc", email = "abc@example.test", password = "1234567" }),
            ("oversized password", new { username = "abc", email = "abc@example.test", password = new string('x', 101) })
        }) yield return ($"register invalid {label} 400", async () => { await Send("POST", "auth/register", 400, body); });
        yield return ("concurrent duplicate registration: one 201, one 409, no orphan", async () =>
        {
            var name = "race_" + Guid.NewGuid().ToString("N");
            async Task<int> Register() { using var r = await http.PostAsJsonAsync("auth/register", Registration(name)); return (int)r.StatusCode; }
            var statuses = await Task.WhenAll(Register(), Register());
            Check(statuses.Order().SequenceEqual(new[] { 201, 409 }), "Duplicate race not handled.");
            await using var db = Db();
            Check(await db.Users.CountAsync(u => u.Username == name) == 1 && await db.UserProfiles.CountAsync(p => p.User.Username == name) == 1, "Partial/duplicate registration.");
        });
        yield return ("login by username", async () => { token = await Login("audit_user"); });
        yield return ("login by normalized email", async () => { await Login(" AUDIT_USER@EXAMPLE.TEST "); });
        yield return ("login wrong password 401", async () => { await Send("POST", "auth/login", 401, new { usernameOrEmail = "audit_user", password = "wrong" }); });
        yield return ("login nonexistent account 401", async () => { await Send("POST", "auth/login", 401, new { usernameOrEmail = "nonexistent", password = Password }); });
        yield return ("login null input 400", async () => { await Send("POST", "auth/login", 400, new { usernameOrEmail = (string?)null, password = (string?)null }); });
        yield return ("missing token 401", async () => { await Send("GET", "users/me", 401); });
        yield return ("malformed token 401", async () => { await Send("GET", "users/me", 401, bearer: "invalid-token"); });
        foreach (var variant in new[] { "expired", "future", "wrong-key", "issuer", "audience", "missing-user", "legacy" })
            yield return ($"JWT {variant} 401", async () =>
            {
                var claims = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.Where(c => c.Type is not ("exp" or "nbf" or "iat" or "iss" or "aud")).ToList();
                if (variant == "missing-user") claims.RemoveAll(c => c.Type is "nameid" || c.Type == ClaimTypes.NameIdentifier);
                if (variant == "legacy") claims.RemoveAll(c => c.Type == "credential_version");
                var now = DateTime.UtcNow;
                var jwt = new JwtSecurityToken(variant == "issuer" ? "bad" : "SportHub.API", variant == "audience" ? "bad" : "SportHub.Client", claims,
                    notBefore: variant == "future" ? now.AddHours(1) : now.AddHours(-2),
                    expires: variant == "expired" ? now.AddSeconds(-1) : now.AddHours(2),
                    signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(variant == "wrong-key" ? new string('z', 64) : key)), SecurityAlgorithms.HmacSha256));
                await Send("GET", "users/me", 401, bearer: new JwtSecurityTokenHandler().WriteToken(jwt));
            });
        yield return ("USER cannot access admin user API 403", async () => { await Send("GET", "admin/users", 403, bearer: token); });
        foreach (var status in new[] { "INACTIVE", "BANNED" })
            yield return (($"{status}: login denied and existing JWT rejected"), async () =>
            {
                try
                {
                    await Send("PUT", $"admin/users/{userId}/status", 200, new { status }, admin);
                    await Send("POST", "auth/login", 401, new { usernameOrEmail = "audit_user", password = Password });
                    await Send("GET", "users/me", 401, bearer: token);
                }
                finally { await Send("PUT", $"admin/users/{userId}/status", 200, new { status = "ACTIVE" }, admin); }
            });
        yield return ("get/update own profile and safe response", async () =>
        {
            var me = await Send("PUT", "users/me", 200, new { fullName = " Updated Person ", phone = "0912345678", city = "Hanoi", address = "Address", gender = "Nam" }, token);
            Check(me.GetProperty("fullName").GetString() == "Updated Person" && !me.TryGetProperty("passwordHash", out _), "Profile contract incorrect.");
            await Send("GET", "users/me", 200, bearer: token);
        });
        yield return ("profile rejects javascript image URL", async () => { await Send("PUT", "users/me", 400, new { avatarUrl = "javascript:alert(1)" }, token); });
        yield return ("password wrong old password 400", async () => { await Send("PUT", "users/me/password", 400, new { oldPassword = "wrong", newPassword = NewPassword, confirmPassword = NewPassword }, token); });
        yield return ("password missing confirmation 400", async () => { await Send("PUT", "users/me/password", 400, new { oldPassword = Password, newPassword = NewPassword }, token); });
        yield return ("password mismatched confirmation 400", async () => { await Send("PUT", "users/me/password", 400, new { oldPassword = Password, newPassword = NewPassword, confirmPassword = "wrong" }, token); });
        yield return ("password conflicting aliases 400", async () => { await Send("PUT", "users/me/password", 400, new { oldPassword = Password, newPassword = NewPassword, confirmPassword = NewPassword, confirmNewPassword = "wrong" }, token); });
        yield return ("password too short 400", async () => { await Send("PUT", "users/me/password", 400, new { oldPassword = Password, newPassword = "1234567", confirmPassword = "1234567" }, token); });
        yield return ("password unchanged 400", async () => { await Send("PUT", "users/me/password", 400, new { oldPassword = Password, newPassword = Password, confirmPassword = Password }, token); });
        yield return ("password alias succeeds, revokes old JWT and old password", async () =>
        {
            await Send("PUT", "users/me/password", 200, new { oldPassword = Password, newPassword = NewPassword, confirmNewPassword = NewPassword }, token);
            await Send("GET", "users/me", 401, bearer: token);
            await Send("POST", "auth/login", 401, new { usernameOrEmail = "audit_user", password = Password });
            token = await Login("audit_user", NewPassword);
        });
        yield return ("avatar PNG accepted with server MIME / persisted", async () =>
        {
            var result = await Upload("users/me/avatar", Png, "avatar.png", 200, mime: "text/html");
            avatar = result.GetProperty("avatarUrl").GetString()!;
            Check(File.Exists(ImagePath(avatar)), "Uploaded image missing.");
            using var image = await http.GetAsync(avatar);
            Check(image.Content.Headers.ContentType?.MediaType == "image/png", "Client MIME was trusted.");
        });
        yield return ("avatar replacement deletes owned old image", async () =>
        {
            var old = avatar;
            var result = await Upload("users/me/avatar", Png, "avatar.png", 200);
            avatar = result.GetProperty("avatarUrl").GetString()!;
            Check(!File.Exists(ImagePath(old)) && File.Exists(ImagePath(avatar)), "Image replacement cleanup incorrect.");
        });
        foreach (var (label, bytes, name) in new[]
        {
            ("HTML disguised as PNG", Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>"), "fake.png"),
            ("SVG", Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'></svg>"), "fake.svg"),
            ("extension mismatch", Png, "fake.jpg"), ("empty", Array.Empty<byte>(), "empty.png"),
            ("truncated", Png[..30], "truncated.png"), ("oversized", new byte[ImageUpload.MaxBytes + 1], "big.png")
        }) yield return ($"avatar rejects {label} 400", async () => { await Upload("users/me/avatar", bytes, name, 400); });
        yield return ("admin avatar updates target user only", async () =>
        {
            var result = await Upload($"admin/users/{userId}/avatar", Png, "target.png", 200, admin);
            Check(result.GetProperty("id").GetInt32() == userId, "Wrong target.");
            var me = await Send("GET", "users/me", 200, bearer: admin);
            Check(me.GetProperty("avatarUrl").ValueKind == JsonValueKind.Null, "Admin own avatar was changed.");
        });
        yield return ("admin user pagination/filter/search", async () =>
        {
            var page = await Send("GET", "admin/users?page=1&size=1&keyword=audit_user&role=USER&status=active", 200, bearer: admin);
            Check(page.GetProperty("totalItems").GetInt32() == 1 && page.GetProperty("items").GetArrayLength() == 1, "Filter/page incorrect.");
        });
        foreach (var query in new[] { "page=0", "size=0", "size=101", "status=999", "status=INVALID", "page=2147483647&size=100" })
            yield return ($"user list invalid {query} 400", async () => { await Send("GET", "admin/users?" + query, 400, bearer: admin); });
        yield return ("admin create unknown role rejects entire request", async () => { await Send("POST", "admin/users", 400, new { username = "bad_role_user", email = "bad_role_user@example.test", password = Password, roles = new[] { "USER", "NO_SUCH_ROLE" } }, admin); });
        yield return ("admin create invalid status 400", async () => { await Send("POST", "admin/users", 400, new { username = "bad_status_user", email = "bad_status_user@example.test", password = Password, status = "999" }, admin); });
        yield return ("admin create short password 400", async () => { await Send("POST", "admin/users", 400, new { username = "shortpass_user", email = "shortpass_user@example.test", password = "1234567" }, admin); });
        yield return ("role creation normalizes duplicate permission names", async () =>
        {
            var role = await Send("POST", "admin/roles", 201, new { name = "  AUDIT_EDITOR  ", permissions = new[] { Permissions.ViewUsers, Permissions.CreateUser, Permissions.UpdateUser, " view_users " } }, admin);
            roleId = role.GetProperty("id").GetInt32();
            Check(role.GetProperty("permissions").GetArrayLength() == 3, "Permissions not deduplicated.");
        });
        yield return ("role duplicate name 409", async () => { await Send("POST", "admin/roles", 409, new { name = "audit_editor" }, admin); });
        yield return ("role unknown permission: no partial role", async () =>
        {
            await Send("POST", "admin/roles", 400, new { name = "SHOULD_NOT_EXIST", permissions = new[] { Permissions.ViewUsers, "NO_SUCH_PERMISSION" } }, admin);
            await using var db = Db();
            Check(!await db.Roles.AnyAsync(r => r.Name == "SHOULD_NOT_EXIST"), "Role saved before validation.");
        });
        yield return ("role update unknown permission preserves old grants", async () =>
        {
            await Send("PUT", $"admin/roles/{roleId}/permissions", 400, new { permissions = new[] { "NO_SUCH_PERMISSION" } }, admin);
            await using var db = Db();
            Check(await db.RolePermissions.CountAsync(p => p.RoleId == roleId) == 3, "Permissions lost on invalid request.");
        });
        yield return ("role null permission list 400", async () => { await Send("PUT", $"admin/roles/{roleId}/permissions", 400, new { permissions = (string[]?)null }, admin); });
        yield return ("role null permission entry 400", async () => { await Send("PUT", $"admin/roles/{roleId}/permissions", 400, new { permissions = new string?[] { null } }, admin); });
        yield return ("admin creates editor account", async () =>
        {
            var result = await Send("POST", "admin/users", 201, new { username = "audit_editor_user", email = "audit_editor@example.test", password = Password, roles = new[] { "AUDIT_EDITOR" } }, admin);
            editorId = result.GetProperty("id").GetInt32();
            editor = await Login("audit_editor_user");
        });
        yield return ("CREATE_USER may create default USER", async () => { await Send("POST", "admin/users", 201, new { username = "editor_created", email = "editor_created@example.test", password = Password }, editor); });
        yield return ("CREATE_USER cannot assign ADMIN 403", async () => { await Send("POST", "admin/users", 403, new { username = "escalation", email = "escalation@example.test", password = Password, roles = new[] { "ADMIN" } }, editor); });
        yield return ("CREATE_USER cannot ban new account 403", async () => { await Send("POST", "admin/users", 403, new { username = "escalation", email = "escalation@example.test", password = Password, status = "BANNED" }, editor); });
        yield return ("UPDATE_USER cannot inject roles 403", async () => { await Send("PUT", $"admin/users/{editorId}", 403, new { roles = new[] { "ADMIN" } }, editor); });
        yield return ("UPDATE_USER cannot inject status 403", async () => { await Send("PUT", $"admin/users/{userId}", 403, new { status = "BANNED" }, editor); });
        yield return ("UPDATE_USER may edit profile", async () => { await Send("PUT", $"admin/users/{userId}", 200, new { fullName = "Admin Edited" }, editor); });
        yield return ("invalid combined update leaves profile and roles unchanged", async () =>
        {
            await Send("PUT", $"admin/users/{userId}", 400, new { fullName = "MUST_NOT_SAVE", roles = new[] { "NO_ROLE" } }, admin);
            var user = await Send("GET", $"admin/users/{userId}", 200, bearer: admin);
            Check(user.GetProperty("fullName").GetString() == "Admin Edited", "Partial profile update.");
        });
        yield return ("user role replacement repeated/deduplicated", async () =>
        {
            for (var i = 0; i < 2; i++) await Send("PUT", $"admin/users/{userId}/roles", 200, new { roles = new[] { "USER", "STAFF", "user" } }, admin);
            await Send("GET", "admin/users", 200, bearer: token);
            await Send("PUT", $"admin/users/{userId}/roles", 200, new { roles = new[] { "USER" } }, admin);
            await Send("GET", "admin/users", 403, bearer: token);
        });
        yield return ("invalid user roles null/empty/null entry 400", async () =>
        {
            foreach (var roles in new string?[]?[] { null, Array.Empty<string?>(), new string?[] { null } })
                await Send("PUT", $"admin/users/{userId}/roles", 400, new { roles }, admin);
        });
        yield return ("permission revocation affects old JWT immediately", async () =>
        {
            await Send("PUT", $"admin/roles/{roleId}/permissions", 200, new { permissions = Array.Empty<string>() }, admin);
            await Send("GET", "admin/users", 403, bearer: editor);
            await Send("GET", "users/me", 200, bearer: editor);
        });
        yield return ("seed twice preserves cleared role permissions", async () =>
        {
            await using var db = Db();
            var count = await db.Permissions.CountAsync();
            var userRole = await db.Roles.SingleAsync(r => r.Name == "USER");
            db.RolePermissions.RemoveRange(await db.RolePermissions.Where(p => p.RoleId == userRole.Id).ToListAsync());
            await db.SaveChangesAsync();
            for (var i = 0; i < 2; i++) await PermissionSeeder.SeedAsync(db, await RoleSeeder.SeedAsync(db));
            Check(await db.Permissions.CountAsync() == count && !await db.RolePermissions.AnyAsync(p => p.RoleId == userRole.Id), "Seed overwrote admin grants.");
        });
        yield return ("sport create inactive and duration contract", async () =>
        {
            var result = await Send("POST", "admin/sports", 201, new { name = " Audit Sport ", defaultMatchDurationMinutes = 15, status = "INACTIVE", iconUrl = "/images/test.png" }, admin);
            sportId = result.GetProperty("id").GetInt32();
            Check(result.GetProperty("status").GetString() == "INACTIVE", "Create status ignored.");
            await using var db = Db();
            var dto = await new SportService(new SportRepository(db)).GetSportDtoByIdAsync(sportId);
            Check(dto?.DefaultMatchDurationMinutes == 15 && dto.Name == "Audit Sport", "Integration DTO incorrect.");
        });
        yield return ("sport duplicate name 409", async () => { await Send("POST", "admin/sports", 409, new { name = "AUDIT SPORT" }, admin); });
        foreach (var duration in new[] { 0, -1 })
            yield return ($"sport invalid duration {duration} 400", async () => { await Send("POST", "admin/sports", 400, new { name = "Bad Duration", defaultMatchDurationMinutes = duration }, admin); });
        yield return ("sport invalid status/URL/blank name 400", async () =>
        {
            await Send("POST", "admin/sports", 400, new { name = "Bad Status", status = "BANNED" }, admin);
            await Send("POST", "admin/sports", 400, new { name = "Bad URL", iconUrl = "data:text/html,evil" }, admin);
            await Send("POST", "admin/sports", 400, new { name = "   " }, admin);
        });
        yield return ("sport update valid and preserves omitted status", async () =>
        {
            var result = await Send("PUT", $"admin/sports/{sportId}", 200, new { name = "Audit Sport Updated", defaultMatchDurationMinutes = 30 }, admin);
            Check(result.GetProperty("status").GetString() == "INACTIVE" && result.GetProperty("defaultMatchDurationMinutes").GetInt32() == 30, "Update contract incorrect.");
        });
        yield return ("sport update invalid duration/status 400", async () =>
        {
            await Send("PUT", $"admin/sports/{sportId}", 400, new { name = "Bad", defaultMatchDurationMinutes = 0 }, admin);
            await Send("PUT", $"admin/sports/{sportId}", 400, new { name = "Bad", status = "BANNED" }, admin);
        });
        yield return ("public sports list and detail retain existing visibility", async () =>
        {
            var list = await Send("GET", "sports", 200);
            Check(list.EnumerateArray().Any(s => s.GetProperty("id").GetInt32() == sportId), "Public visibility changed.");
            await Send("GET", $"sports/{sportId}", 200);
        });
        yield return ("sport search/status/page", async () =>
        {
            var result = await Send("GET", "admin/sports?page=1&size=1&keyword=Updated&status=inactive", 200, bearer: admin);
            Check(result.GetProperty("totalItems").GetInt32() == 1, "Sport filter incorrect.");
            await Send("GET", "admin/sports?status=bad", 400, bearer: admin);
            await Send("GET", "admin/sports?page=2147483647&size=100", 400, bearer: admin);
        });
        yield return ("sport icon upload and spoof rejection", async () =>
        {
            var result = await Upload($"admin/sports/{sportId}/image", Png, "sport.png", 200, admin);
            Check(File.Exists(ImagePath(result.GetProperty("iconUrl").GetString()!)), "Sport icon missing.");
            await Upload($"admin/sports/{sportId}/image", Encoding.UTF8.GetBytes("evil"), "sport.png", 400, admin);
        });
        yield return ("delete referenced user/sport returns 409 and preserves data", async () =>
        {
            await using (var db = Db()) { db.UserSportRanks.Add(new UserSportRank(userId, sportId)); await db.SaveChangesAsync(); }
            await Send("DELETE", $"admin/users/{userId}", 409, bearer: admin);
            await Send("DELETE", $"admin/sports/{sportId}", 409, bearer: admin);
            await using (var db = Db()) { Check(await db.UserSportRanks.AnyAsync(r => r.UserId == userId && r.SportId == sportId), "Reference lost."); }
        });
        yield return ("delete message sender preserves chat history", async () =>
        {
            int id;
            await using (var db = Db())
            {
                var sender = new User { Username = "message_sender", Email = "sender@example.test", PasswordHash = "unused" };
                var conversation = new Conversation { CustomerId = userId };
                db.Messages.Add(new Message { Sender = sender, Conversation = conversation, Content = "Preserve history" });
                await db.SaveChangesAsync(); id = sender.Id;
            }
            await Send("DELETE", $"admin/users/{id}", 409, bearer: admin);
            await using var verify = Db(); Check(await verify.Messages.AnyAsync(m => m.SenderId == id), "Cascading delete erased history.");
        });
        yield return ("delete unreferenced user and reject its existing JWT", async () =>
        {
            var result = await Send("POST", "auth/register", 201, Registration("delete_user"));
            var id = result.GetProperty("id").GetInt32(); var jwt = await Login("delete_user");
            await Send("DELETE", $"admin/users/{id}", 200, bearer: admin);
            await Send("GET", "users/me", 401, bearer: jwt);
            await Send("DELETE", $"admin/users/{id}", 404, bearer: admin);
        });
        yield return ("delete unreferenced sport", async () =>
        {
            var result = await Send("POST", "admin/sports", 201, new { name = "Delete sport" }, admin);
            var id = result.GetProperty("id").GetInt32();
            await Send("DELETE", $"admin/sports/{id}", 200, bearer: admin);
            await Send("GET", $"sports/{id}", 404);
        });
        yield return ("CORS only configured origin", async () =>
        {
            foreach (var allowed in new[] { true, false })
            {
                using var request = new HttpRequestMessage(HttpMethod.Options, "sports");
                request.Headers.Add("Origin", allowed ? "https://allowed.example.test" : "https://evil.example.test");
                request.Headers.Add("Access-Control-Request-Method", "GET");
                using var response = await http.SendAsync(request);
                Check(response.Headers.Contains("Access-Control-Allow-Origin") == allowed, "CORS origin leaked.");
            }
        });
        yield return ("JWT config rejects missing/weak/default production key", () =>
        {
            foreach (var value in new string?[] { null, "short", "SportHub_Super_Secret_JWT_Key_2026_For_Development_Only!" })
            {
                var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = value }).Build();
                try { JwtConfiguration.Configure(config, new TestEnvironment()); }
                catch (InvalidOperationException) { continue; }
                throw new InvalidOperationException("Unsafe key accepted.");
            }
            return Task.CompletedTask;
        });
        yield return ("development key generated once and shared", () =>
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
            var env = new TestEnvironment { EnvironmentName = Environments.Development };
            JwtConfiguration.Configure(config, env); var generated = config["Jwt:Key"];
            JwtConfiguration.Configure(config, env);
            Check(generated == config["Jwt:Key"] && generated?.Length >= 32, "Dev key not shared.");
            return Task.CompletedTask;
        });
        yield return ("image DB failure compensates new upload only", async () =>
        {
            var storage = new FakeStorage();
            await Throws<InvalidOperationException>(() => ImageReplacement.ReplaceAsync<object>(storage, Form(Png), "avatars/1", "old",
                _ => throw new InvalidOperationException("DB failure"), NullLogger.Instance));
            Check(storage.Deleted.SequenceEqual(new[] { "new" }), "Wrong image deleted on failure.");
        });
        yield return ("image null update compensates new upload", async () =>
        {
            var storage = new FakeStorage();
            var result = await ImageReplacement.ReplaceAsync<object>(storage, Form(Png), "avatars/1", "old", _ => Task.FromResult<object?>(null), NullLogger.Instance);
            Check(result == null && storage.Deleted.SequenceEqual(new[] { "new" }), "Missing-record cleanup failed.");
        });
        yield return ("old image cleanup failure does not undo successful update", async () =>
        {
            var storage = new FakeStorage { FailDelete = true };
            var result = await ImageReplacement.ReplaceAsync<object>(storage, Form(Png), "avatars/1", "old", _ => Task.FromResult<object?>(new object()), NullLogger.Instance);
            Check(result != null, "Cleanup reported successful DB write as failure.");
        });
        yield return ("local image deletion rejects other owner/origin/traversal", async () =>
        {
            var context = new DefaultHttpContext(); context.Request.Scheme = "http"; context.Request.Host = new HostString("localhost", 5000);
            var env = new TestEnvironment { ContentRootPath = runPath, WebRootPath = Path.Combine(runPath, "wwwroot") };
            var storage = new LocalStorageService(env, new HttpContextAccessor { HttpContext = context });
            var url = await storage.UploadAsync(Form(Png), "avatars/999");
            var path = Path.Combine(env.WebRootPath, new Uri(url).AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            await storage.DeleteAsync(url, "avatars/1"); Check(File.Exists(path), "Deleted other owner image.");
            await storage.DeleteAsync(url.Replace("localhost:5000", "evil.example.test"), "avatars/999"); Check(File.Exists(path), "Accepted foreign origin.");
            await storage.DeleteAsync("http://localhost:5000/uploads/avatars/999/%2e%2e/config.json", "avatars/999");
            await storage.DeleteAsync(url, "avatars/999"); Check(!File.Exists(path), "Owned image not deleted.");
        });
        yield return ("concurrent role duplicate guarded by unique index", async () =>
        {
            async Task<int> Create() { using var req = new HttpRequestMessage(HttpMethod.Post, "admin/roles") { Content = JsonContent.Create(new { name = "ROLE_RACE" }) }; req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin); using var r = await http.SendAsync(req); return (int)r.StatusCode; }
            var results = await Task.WhenAll(Create(), Create());
            Check(results.Order().SequenceEqual(new[] { 201, 409 }), "Role race not protected.");
        });
    }

    private static IFormFile Form(byte[] bytes) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "image.png");
    private sealed class FakeStorage : IImageStorageService
    {
        public List<string?> Deleted { get; } = new();
        public bool FailDelete { get; init; }
        public Task<string> UploadAsync(IFormFile file, string folder) => Task.FromResult("new");
        public Task DeleteAsync(string? url, string folder) { Deleted.Add(url); if (FailDelete) throw new IOException("Cleanup failure"); return Task.CompletedTask; }
    }
    private sealed class TestEnvironment : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "ModuleTests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = ".";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
