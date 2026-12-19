using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Migrations;
using SportHub.SchemaUpgrade;

if (args.Length < 4 || args[0] is not ("inspect" or "upgrade")) throw new ArgumentException("inspect|upgrade DATABASE CLEAN_REFERENCE OUTPUT_DIRECTORY [BEFORE_SHA256 BACKUP_SQL BACKUP_SHA256 REFERENCE_SHA256]");
var mode = args[0]; var targetName = args[1]; var referenceName = args[2]; var output = Path.GetFullPath(args[3]);
foreach (var name in new[] { targetName, referenceName }) if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^sporthub_[a-z0-9_]+$")) throw new ArgumentException("Invalid local schema name");
if (targetName == referenceName || !referenceName.StartsWith("sporthub_ref_")) throw new ArgumentException("Separate clean reference required");
Directory.CreateDirectory(output);
var json = new JsonSerializerOptions { WriteIndented = true };
using var config = AppDbContextFactory.BuildConfiguration(Path.GetFullPath("backend/SportHub.API/SportHub.API"), "Development", []);
var cs = new MySqlConnectionStringBuilder(config.GetConnectionString("DefaultConnection"));
if (cs.Server != "localhost" || cs.Port != 3306) throw new InvalidOperationException("This deployment tool only accepts localhost:3306");
cs.Database = targetName;
await using var connection = new MySqlConnection(cs.ConnectionString); await connection.OpenAsync();
var referenceCs = new MySqlConnectionStringBuilder(cs.ConnectionString) { Database = referenceName };
await using var reference = new MySqlConnection(referenceCs.ConnectionString); await reference.OpenAsync();
var expected = await SchemaSnapshot.ReadAsync(reference);
var actual = await SchemaSnapshot.ReadAsync(connection);
await using var ordinary = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs.ConnectionString).Options);
await using var referenceDb = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(referenceCs.ConnectionString).Options);
if ((await referenceDb.Database.GetPendingMigrationsAsync()).Any(id => string.CompareOrdinal(id, SchemaProof.MigrationId) <= 0) || expected.Parts[0].Rows.Count != 7 || expected.Parts[4].Rows.Count != 9)
    throw new InvalidOperationException("Reference must include the full V003-V005 baseline and all nine protective triggers");
foreach (var table in SchemaSnapshot.Tables)
    if ((await SchemaSnapshot.ReadRows(reference, $"SELECT COUNT(*) AS n FROM `{table}`"))[0]["n"] != "0") throw new InvalidOperationException("Reference supplemental seed data must be empty");
File.WriteAllText(Path.Combine(output, "schema-before.json"), JsonSerializer.Serialize(actual, json));
File.WriteAllText(Path.Combine(output, "schema-reference.json"), JsonSerializer.Serialize(expected, json));
Console.WriteLine(JsonSerializer.Serialize(new { targetName, referenceName, before = actual.Fingerprint, expected = expected.Fingerprint }));
if (mode == "inspect") return;
if (args.Length != 8 || args[4] != actual.Fingerprint) throw new InvalidOperationException("Explicit reviewed before-schema SHA256 required; drift or unreviewed target refused");
if (args[7] != expected.Fingerprint) throw new InvalidOperationException("Reference changed since clone verification");
var backup = Path.GetFullPath(args[5]);
if (!File.Exists(backup) || Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(backup))) != args[6]
    || !File.ReadLines(backup).Any(line => line.StartsWith("-- Dump completed on")))
    throw new InvalidOperationException("Completed backup and reviewed SHA256 required before any DDL");
var pending = (await ordinary.Database.GetPendingMigrationsAsync()).ToArray();
string[] allowed = [SchemaProof.MigrationId, "20261121120000_AddCourtBookingSchema", "20261127064707_AddPayOSPayments", "20261127093647_AddReviewEditTimestamp"];
string[] integrated = [SchemaProof.MigrationId, "20261121120000_AddCourtBookingSchema", "20261122120000_AddTournamentFormats",
    "20261123082459_AddGoogleAuthentication", "20261123130131_AddPasswordReset", "20261124120000_AllowVoidExpiredUpcomingRankSeason",
    "20261124123000_AddTournamentCancellationReason", "20261126085235_AddSupportPolicyB", "20261127064707_AddPayOSPayments",
    "20261127093647_AddReviewEditTimestamp", "20261128023345_AddSupportNotificationOutbox"];
if (!pending.SequenceEqual(allowed) && !pending.SequenceEqual(integrated))
    throw new InvalidOperationException("Pending migrations differ from the reviewed baseline or integrated chain");
var historyBefore = (await ordinary.Database.GetAppliedMigrationsAsync()).ToArray();
var before = await DataSnapshot.ReadAsync(connection);
File.WriteAllText(Path.Combine(output, "data-before.json"), JsonSerializer.Serialize(before, json));
using (var cmd = new MySqlCommand("SELECT GET_LOCK('SportHub.VerifiedSupplementalUpgrade',0)", connection))
    if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) != 1) throw new InvalidOperationException("Another schema upgrade is active");
try
{
    if (actual.Fingerprint != expected.Fingerprint) await LegacySupplementalRepair.ApplyAsync(connection, actual, expected);
    var repaired = await SchemaSnapshot.ReadAsync(connection);
    var proof = SchemaProof.Verify(expected, repaired);
    var afterRepair = await DataSnapshot.ReadAsync(connection, before);
    DataSnapshot.RequirePreserved(before, afterRepair);
    File.WriteAllText(Path.Combine(output, "schema-verified.json"), JsonSerializer.Serialize(repaired, json));
    File.WriteAllText(Path.Combine(output, "adoption-verification.sql"), string.Join(";\n", proof.Guards) + ";\n");
    var options = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs.ConnectionString)
        .ReplaceService<IMigrationsAssembly, VerifiedMigrationsAssembly>().Options;
    await using var verified = new VerifiedUpgradeContext(options, proof);
    // No direct history statements: EF executes the verified adoption migration,
    // writes its own history, then executes the other three actual Up migrations.
    await verified.Database.MigrateAsync();
    var after = await DataSnapshot.ReadAsync(connection, before);
    DataSnapshot.RequirePreserved(before, after);
    var historyAfter = (await ordinary.Database.GetAppliedMigrationsAsync()).ToArray();
    var remaining = (await ordinary.Database.GetPendingMigrationsAsync()).ToArray();
    if (historyBefore.Except(historyAfter).Any() || remaining.Length != 0) throw new InvalidOperationException("Unexpected history after EF upgrade");
    var report = new { database = targetName, reference = referenceName, backup, backupSha256 = args[6], verifiedSchema = repaired.Fingerprint, originalDataPreserved = true,
        before, after, historyBefore, historyAfter, pendingBefore = pending, pendingAfter = remaining,
        legacyApprovedRoster = "Preserved as unknown; no frozen roster or audit evidence invented" };
    File.WriteAllText(Path.Combine(output, "upgrade-result.json"), JsonSerializer.Serialize(report, json));
    Console.WriteLine(JsonSerializer.Serialize(new { database = targetName, originalDataPreserved = true, pending = remaining.Length, migrationsExecuted = pending, report = Path.Combine(output, "upgrade-result.json") }));
}
finally { using var release = new MySqlCommand("SELECT RELEASE_LOCK('SportHub.VerifiedSupplementalUpgrade')", connection); await release.ExecuteScalarAsync(); }

internal sealed record TableData(string[] Columns, int Count, string Sha256);
internal static class DataSnapshot
{
    internal static async Task<Dictionary<string, TableData>> ReadAsync(MySqlConnection c, Dictionary<string, TableData>? previous = null)
    {
        var tables = previous?.Keys.ToArray() ?? (await SchemaSnapshot.ReadRows(c, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_TYPE='BASE TABLE' AND TABLE_NAME<>'__efmigrationshistory' ORDER BY TABLE_NAME"))
            .Select(r => r["TABLE_NAME"]!).ToArray();
        var result = new Dictionary<string, TableData>();
        foreach (var table in tables)
        {
            var columns = previous == null ? "*" : string.Join(',', previous[table].Columns.Select(n => "`" + n + "`"));
            var rows = await SchemaSnapshot.ReadRows(c, $"SELECT {columns} FROM `{table}`");
            var names = previous?.GetValueOrDefault(table)?.Columns ?? (await SchemaSnapshot.ReadRows(c, $"SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='{table}' ORDER BY ORDINAL_POSITION")).Select(r => r["COLUMN_NAME"]!).ToArray();
            var normalized = rows.Select(r => JsonSerializer.Serialize(r)).Order(StringComparer.Ordinal);
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', normalized))));
            result[table] = new(names, rows.Count, hash);
        }
        return result;
    }
    internal static void RequirePreserved(Dictionary<string, TableData> before, Dictionary<string, TableData> after)
    {
        foreach (var pair in before) if (pair.Value.Count != after[pair.Key].Count || pair.Value.Sha256 != after[pair.Key].Sha256)
            throw new InvalidOperationException("Original data changed in " + pair.Key + "; stop, no automatic rollback");
    }
}
