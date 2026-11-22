using System.Security.Cryptography;
using System.Text.Json;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase6.Verify;

internal static class SourceBackup
{
    public static async Task CaptureAsync(string cs,DatabaseInspection before,string folder)
    {
        var backupFolder=Path.Combine(folder,"source-backup");Directory.CreateDirectory(backupFolder);
        var schema=await SchemaEvidence.FingerprintAsync(cs);
        await SupplementalSchema.Backup(cs,backupFolder); // Target was validated as exact loopback/sporthub.
        var path=Path.Combine(backupFolder,"sporthub-before.sql");var file=new FileInfo(path);
        var sql=await File.ReadAllTextAsync(path);
        var structural=file.Length>0 && sql.Contains("CREATE TABLE",StringComparison.Ordinal) &&
            new[]{"RankSeasons","UserSeasonEnrollments","UserSeasonRankResults","TR_UserSeasonEnrollments_Immutable","TR_match_result_sequence_immutable"}
                .All(name=>sql.Contains(name,StringComparison.OrdinalIgnoreCase));
        if(!structural)throw new InvalidOperationException("Source dump structural verification failed.");
        var after=await DatabaseInspection.ReadAsync(cs);
        var unchanged=before.Migrations.SequenceEqual(after.Migrations) && before.RowCounts.OrderBy(p=>p.Key).SequenceEqual(after.RowCounts.OrderBy(p=>p.Key)) && schema==await SchemaEvidence.FingerprintAsync(cs);
        if(!unchanged)throw new InvalidOperationException("Source changed during backup; require a quiescent snapshot/review before restore rehearsal.");
        await File.WriteAllTextAsync(Path.Combine(backupFolder,"backup-manifest.json"),JsonSerializer.Serialize(new{
            Mode="SOURCE_BACKUP_ONLY",Database="sporthub",before.Host,before.Port,Bytes=file.Length,
            Sha256=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path))),SchemaFingerprint=schema,
            Rows=before.RowCounts,Migrations=before.Migrations,StructuralVerification=structural,SourceUnchanged=unchanged,
            DataScope=before.RowCounts.Any(p=>p.Key!="__efmigrationshistory" && p.Value>0)?"LOCAL_DATA_OBSERVED_NOT_A_REHEARSAL":"EMPTY_LOCAL_DEVELOPMENT_DATABASE",
            CloneName=(string?)null,CloneAuthorized=false,RestoreExecuted=false,BackupRestoreRehearsalVerified=false,
            Status="NOT_EXECUTED_NO_AUTHORIZED_CLONE",
            Commands=new[]{"mysqldump --protocol=TCP --host=<validated-loopback> --port=3306 --user=<redacted> --single-transaction --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF --result-file=<private-artifact> sporthub",
                "NOT EXECUTED: restore to an explicitly approved isolated clone; never use sporthub as restore destination"}},FixtureRegistry.Json));
        Console.WriteLine("PASS Source-only backup checksum/structure/unchanged checks; clone restore NOT EXECUTED.");
    }
}
