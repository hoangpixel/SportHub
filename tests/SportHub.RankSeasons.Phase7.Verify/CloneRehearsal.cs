using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase6.Verify;

namespace SportHub.RankSeasons.Phase7.Verify;

internal static class CloneRehearsal
{
    public static string Hash(string file)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
    public static async Task Run(string source,string folder)
    {
        TargetEvidence.Guard(source,false);var before=await TargetEvidence.Read(source,false);
        if(before.Migrations.Length!=14)throw new InvalidOperationException("This rehearsal requires the actual pre-Phase7 baseline; no downgrade is attempted.");
        await using var connection=new MySqlConnection(source);await connection.OpenAsync();
        async Task<bool> CloneExists()
        {await using var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME=@name",connection);q.Parameters.AddWithValue("@name",TargetEvidence.CloneDatabase);return Convert.ToInt32(await q.ExecuteScalarAsync())!=0;}
        if(await CloneExists())throw new InvalidOperationException("Approved clone already exists: restore stopped, no overwrite/drop.");
        // A live writer cannot be coordinated by guessing a cutoff. Hold rather than claim content equivalence.
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE DB='sporthub' AND ID<>CONNECTION_ID() AND COMMAND<>'Sleep'",connection))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("Active source sessions require a coordinated cut-off before rehearsal.");
        await SupplementalSchema.Backup(source,folder);
        var backup=Path.Combine(folder,"sporthub-before.sql");var original=await File.ReadAllTextAsync(backup);
        var unwrapped=Regex.Replace(original,@"/\*!\d*\s*([\s\S]*?)\*/","$1");
        var executable=Regex.Replace(Regex.Replace(unwrapped,@"/\*(?!\!)[\s\S]*?\*/",""),@"(?m)^\s*--.*$","");
        if(Regex.IsMatch(executable,@"\b(?:CREATE|DROP)\s+DATABASE\b|\bUSE\s+[`a-zA-Z_]",RegexOptions.IgnoreCase) ||
            Regex.IsMatch(executable,@"`[^`]+`\s*\.\s*`[^`]+`|\b(?:sporthub|sporthub_db|sporthub_integrated)\s*\.",RegexOptions.IgnoreCase) ||
            Regex.IsMatch(executable,@"\b(?:CREATE|ALTER)\s+EVENT\b|\b(?:PROCEDURE|FUNCTION)\s+`",RegexOptions.IgnoreCase))
            throw new InvalidOperationException("Dump context/qualified target/routine/event requires separate review; clone not created.");
        var transformed=Regex.Replace(original,@"\bDEFINER\s*=\s*`[^`]+`\s*@\s*`[^`]+`","",RegexOptions.IgnoreCase);
        if(Regex.IsMatch(transformed,@"\bDEFINER\s*=",RegexOptions.IgnoreCase))throw new InvalidOperationException("Unreviewed DEFINER syntax.");
        var reviewed=Path.Combine(folder,"clone-reviewed-restore.sql");await File.WriteAllTextAsync(reviewed,transformed,new UTF8Encoding(false));
        var afterDump=await TargetEvidence.Read(source,false);
        if(!TargetEvidence.SameContent(before,afterDump) || before.SchemaHash!=afterDump.SchemaHash)throw new InvalidOperationException("Source changed during dump; coordinate cut-off.");
        await File.WriteAllTextAsync(Path.Combine(folder,"dump-review.json"),JsonSerializer.Serialize(new{
            Source=TargetEvidence.Source,Clone=TargetEvidence.CloneDatabase,CapturedAtUtc=DateTime.UtcNow,OriginalSha256=Hash(backup),RestoreSha256=Hash(reviewed),Bytes=new FileInfo(backup).Length,
            CreateDatabaseInDump=false,UseStatement=false,QualifiedDatabaseNames=false,UnqualifiedDropTableStatements=Regex.Matches(executable,@"\bDROP\s+TABLE\b",RegexOptions.IgnoreCase).Count,
            Transformation="Remove dump DEFINER clauses only; original unchanged. All restored tables/triggers remain unqualified in explicit clone connection.",
            BackupExitCode=0,SourceCutoff=before},FixtureRegistry.Json));
        if(await CloneExists())throw new InvalidOperationException("Clone appeared concurrently; no overwrite.");
        // Literal name, no IF NOT EXISTS: another creator must cause an error, never reuse their database.
        await using(var q=new MySqlCommand("CREATE DATABASE `sporthub_rs_phase7_clone` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci",connection))await q.ExecuteNonQueryAsync();
        await File.WriteAllTextAsync(Path.Combine(folder,"clone-created.json"),JsonSerializer.Serialize(new{Database=TargetEvidence.CloneDatabase,CreatedAtUtc=DateTime.UtcNow,Source=TargetEvidence.Source,DropAuthorized=false},FixtureRegistry.Json));
        var clone=TargetEvidence.CloneConnection(source);
        await using(var c=new MySqlConnection(clone)){await c.OpenAsync();await using var q=new MySqlCommand("SELECT DATABASE()",c);if(Convert.ToString(await q.ExecuteScalarAsync())!=TargetEvidence.CloneDatabase)throw new InvalidOperationException("Restore target mismatch.");}
        var target=new MySqlConnectionStringBuilder(clone);
        var start=new ProcessStartInfo("mysql"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false)};
        foreach(var arg in new[]{"--protocol=TCP","--host="+target.Server,"--port=3306","--user="+target.UserID,"--database=sporthub_rs_phase7_clone","--default-character-set=utf8mb4","--binary-mode=1"})start.ArgumentList.Add(arg);
        start.Environment["MYSQL_PWD"]=target.Password;
        using(var p=Process.Start(start)!)
        {
            var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();
            await using(var stream=File.OpenRead(reviewed))await stream.CopyToAsync(p.StandardInput.BaseStream);
            p.StandardInput.Close();await p.WaitForExitAsync();await output;await errors;
            await File.WriteAllTextAsync(Path.Combine(folder,"restore-process.json"),JsonSerializer.Serialize(new{Database=TargetEvidence.CloneDatabase,ExitCode=p.ExitCode,Command="mysql --protocol=TCP --host=<validated-loopback> --port=3306 --user=<redacted> --database=sporthub_rs_phase7_clone --default-character-set=utf8mb4 --binary-mode=1 < clone-reviewed-restore.sql",RestoreSha256=Hash(reviewed)},FixtureRegistry.Json));
            if(p.ExitCode!=0)throw new InvalidOperationException("Clone restore failed; clone retained, no overwrite/retry/drop.");
        }
        var restored=await TargetEvidence.Read(clone,true);
        if(!TargetEvidence.SameContent(before,restored) || before.SchemaCanonicalHash!=restored.SchemaCanonicalHash)throw new InvalidOperationException("Restored baseline schema/content differs.");
        await File.WriteAllTextAsync(Path.Combine(folder,"restored-baseline-verified.json"),JsonSerializer.Serialize(restored,FixtureRegistry.Json));
        await Phase7Schema.Upgrade(clone,true,folder);
        await Complete(source,folder,before,restored);
    }
    public static async Task ResumeVerification(string source,string folder)
    {
        TargetEvidence.Guard(source,false);
        if(!File.Exists(Path.Combine(folder,"clone-created.json")))throw new InvalidOperationException("No owned clone creation evidence; resume refused.");
        using var restore=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder,"restore-process.json")));
        using var review=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(folder,"dump-review.json")));
        if(restore.RootElement.GetProperty("ExitCode").GetInt32()!=0 || restore.RootElement.GetProperty("Database").GetString()!=TargetEvidence.CloneDatabase ||
            Hash(Path.Combine(folder,"clone-reviewed-restore.sql"))!=restore.RootElement.GetProperty("RestoreSha256").GetString() ||
            Hash(Path.Combine(folder,"sporthub-before.sql"))!=review.RootElement.GetProperty("OriginalSha256").GetString())throw new InvalidOperationException("Restore/dump evidence mismatch.");
        var before=review.RootElement.GetProperty("SourceCutoff").Deserialize<TargetEvidence>()!;
        var current=await TargetEvidence.Read(source,false);
        if(!TargetEvidence.SameContent(before,current) || before.SchemaHash!=current.SchemaHash)throw new InvalidOperationException("Source cut-off changed before resume.");
        var clone=TargetEvidence.CloneConnection(source);
        TargetEvidence restored;
        if(!File.Exists(Path.Combine(folder,"restored-baseline-verified.json")))
        {
            restored=await TargetEvidence.Read(clone,true);
            if(!TargetEvidence.SameContent(before,restored) || current.SchemaCanonicalHash!=restored.SchemaCanonicalHash)throw new InvalidOperationException("Existing restored baseline is not equivalent to source cut-off.");
            await File.WriteAllTextAsync(Path.Combine(folder,"restored-baseline-verified.json"),JsonSerializer.Serialize(restored,FixtureRegistry.Json));
            await Phase7Schema.Upgrade(clone,true,folder);
        }
        else restored=JsonSerializer.Deserialize<TargetEvidence>(await File.ReadAllTextAsync(Path.Combine(folder,"restored-baseline-verified.json")))!;
        await Phase7Schema.Verify(TargetEvidence.CloneConnection(source),true);
        await Complete(source,folder,before,restored);
    }
    private static async Task Complete(string source,string folder,TargetEvidence before,TargetEvidence restored)
    {
        var clone=TargetEvidence.CloneConnection(source);var backup=Path.Combine(folder,"sporthub-before.sql");var reviewed=Path.Combine(folder,"clone-reviewed-restore.sql");
        // Fixture suite is run only after schema/content comparison and upgrade succeed.
        await Phase7Runner.Verify(clone,true,Path.Combine(folder,"clone-fixtures-"+Guid.NewGuid().ToString("N")));
        var upgraded=await TargetEvidence.Read(clone,true);var after=await TargetEvidence.Read(source,false);
        if(!TargetEvidence.SameContent(before,after) || before.SchemaHash!=after.SchemaHash)throw new InvalidOperationException("Clone operations changed source.");
        var diagnosticsFolder=Path.Combine(folder,"clone-dry-run");await using(var c=Phase7Schema.Context(clone))
            await DiagnosticArtifacts.SaveAsync(diagnosticsFolder,await new SportHub.API.Services.RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync());
        await File.WriteAllTextAsync(Path.Combine(folder,"clone-rehearsal-verified.json"),JsonSerializer.Serialize(new{
            Clone=TargetEvidence.CloneDatabase,CloneCreated=true,RestoreExecuted=true,RestoreExitCode=0,RestoreVerified=true,MigrationRehearsed=true,SyntheticLegacyRehearsalVerified=true,
            RealLegacyRehearsalVerified=false,SourceUnchanged=true,OriginalDumpSha256=Hash(backup),TransformedDumpSha256=Hash(reviewed),
            SourceBefore=before,RestoredBaseline=restored,CloneAfterUpgrade=upgraded,SourceAfter=after,CloneRetained=true,ProductionFinalizeEnabled=false},FixtureRegistry.Json));
        Console.WriteLine("PASS Clone restore, content/schema comparison, migration rehearsal, fixtures and source unchanged. Clone retained.");
    }
}
