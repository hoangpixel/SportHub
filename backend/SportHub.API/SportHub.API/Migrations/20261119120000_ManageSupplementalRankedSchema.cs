using System.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore.Migrations;

namespace SportHub.API.Migrations;

// Forward-only, fresh supplemental schema only. Never silently adopt external V003-V005.
public partial class ManageSupplementalRankedSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Admission has no persistent schema/data writes. Existing/partial supplemental
        // schema causes a duplicate PRIMARY KEY before V003; operator must review, not replay.
        migrationBuilder.Sql("CREATE TEMPORARY TABLE `__SportHubSupplementalAdmission` (GuardId int NOT NULL PRIMARY KEY);");
        migrationBuilder.Sql("INSERT INTO `__SportHubSupplementalAdmission` VALUES(1);");
        migrationBuilder.Sql("""
            INSERT INTO `__SportHubSupplementalAdmission`
            SELECT 1 FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()
            AND TABLE_NAME IN ('tournaments','tournament_rounds','tournament_teams','tournament_team_members','matches','match_participants','tournament_roster_nominations') LIMIT 1;
            """);
        migrationBuilder.Sql("DROP TEMPORARY TABLE `__SportHubSupplementalAdmission`;");
        var sources = new Dictionary<string,string>
        {
            ["V003__ranked_match_provenance.sql"] = "483997A11E5A28624EA433776477FBCED2B6B4CB94F720BA8DC5C46A66CA43A1",
            ["V004__team_elo_registration.sql"] = "C6C7CEBA17D54728CB1931C8BC57751A615BC1514B6D316D7A33EDA7DCA0C80B",
            ["V005__season_receipt_sequence.sql"] = "1233EB99E6F0AC337DCE508C8BC3D951941D5EDDE57A1E015A265A6A192961DB"
        };
        foreach (var (file, hash) in sources)
        {
            using var stream = typeof(ManageSupplementalRankedSchema).Assembly.GetManifestResourceStream("SportHub.Supplemental." + file)
                ?? throw new InvalidOperationException("Missing versioned supplemental resource.");
            using var reader = new StreamReader(stream);
            var sql = reader.ReadToEnd().Replace("\r\n", "\n").Replace('\r','\n');
            if (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))) != hash)
                throw new InvalidOperationException("Versioned supplemental source changed; add a new migration instead.");
            foreach (var statement in Statements(sql)) migrationBuilder.Sql(statement);
        }
    }

    public static IReadOnlyList<string> Statements(string sql)
    {
        var delimiter = ";"; var buffer = new StringBuilder(); var statements = new List<string>();
        foreach (var line in sql.Split('\n'))
        {
            var text = line.Trim();
            if (text.Length == 0 || text.StartsWith("--")) continue;
            if (text.StartsWith("DELIMITER ", StringComparison.Ordinal))
            {
                if (buffer.Length != 0) throw new InvalidOperationException("Delimiter inside statement.");
                delimiter = text[10..].Trim(); continue;
            }
            buffer.AppendLine(line);
            if (!text.EndsWith(delimiter, StringComparison.Ordinal)) continue;
            statements.Add(buffer.ToString().Trim()[..^delimiter.Length]); buffer.Clear();
        }
        if (buffer.Length != 0 || delimiter != ";") throw new InvalidOperationException("Incomplete supplemental SQL.");
        return statements;
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Supplemental ranked evidence is forward-only; no automatic destructive rollback.");
}
