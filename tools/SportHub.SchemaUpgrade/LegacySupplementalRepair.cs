using System.Security.Cryptography;
using System.Text;
using MySql.Data.MySqlClient;
using SportHub.API.Migrations;

namespace SportHub.SchemaUpgrade;

internal static class LegacySupplementalRepair
{
    internal static async Task ApplyAsync(MySqlConnection c, SchemaSnapshot actual, SchemaSnapshot expected)
    {
        var names = actual.Parts[0].Rows.Select(r => r["TABLE_NAME"]).Order().ToArray();
        if (!names.SequenceEqual(new[] { "tournament_teams", "tournaments" }) || actual.Parts[4].Rows.Count != 0 || actual.Parts[5].Rows.Count != 0)
            throw new InvalidOperationException("Only the reviewed two-table legacy shape can be repaired. Partial V003-V005 requires a separate review.");
        var counts = actual.Parts[1].Rows.GroupBy(r => r["TABLE_NAME"]).ToDictionary(g => g.Key!, g => g.Count());
        if (counts["tournaments"] != 23 || counts["tournament_teams"] != 6 || actual.Parts[3].Rows.Count != 5)
            throw new InvalidOperationException("Unexpected legacy columns/foreign keys");
        string[] mutable = ["max_teams", "entry_fee", "bracket_type", "auto_generate_bracket", "break_duration_minutes", "is_ranked", "rank_eligibility_rule", "status", "created_at", "updated_at", "registration_status", "registered_at"];
        foreach (var old in actual.Parts[1].Rows)
        {
            var target = expected.Parts[1].Rows.Single(r => r["TABLE_NAME"] == old["TABLE_NAME"] && r["COLUMN_NAME"] == old["COLUMN_NAME"]);
            foreach (var field in old.Keys)
            {
                if (old[field] == target[field]) continue;
                if (!mutable.Contains(old["COLUMN_NAME"]) || field is not ("IS_NULLABLE" or "COLUMN_DEFAULT" or "COLUMN_TYPE"))
                    throw new InvalidOperationException("Unreviewed column difference: " + old["COLUMN_NAME"] + "/" + field);
                if (field == "COLUMN_TYPE" && !(old[field] == "datetime" && target[field] == "datetime(6)"))
                    throw new InvalidOperationException("Type conversion could lose data; stop before DDL");
            }
        }
        async Task Exec(string sql) { using var command = new MySqlCommand(sql, c); await command.ExecuteNonQueryAsync(); }
        await Exec("""
            ALTER TABLE tournaments
              MODIFY max_teams int NULL,
              MODIFY entry_fee decimal(12,2) NULL DEFAULT '0.00',
              MODIFY bracket_type varchar(30) NOT NULL DEFAULT 'SINGLE_ELIMINATION',
              MODIFY auto_generate_bracket tinyint(1) NOT NULL DEFAULT '1',
              MODIFY break_duration_minutes int NOT NULL DEFAULT '5',
              MODIFY is_ranked tinyint(1) NOT NULL DEFAULT '1',
              MODIFY rank_eligibility_rule varchar(30) NOT NULL DEFAULT 'ALL_MEMBERS',
              MODIFY status varchar(30) NULL DEFAULT 'UPCOMING',
              MODIFY created_at datetime(6) NULL DEFAULT NULL,
              MODIFY updated_at datetime(6) NULL DEFAULT NULL,
              RENAME INDEX IX_tournaments_sport_id TO ix_tournaments_1,
              RENAME INDEX IX_tournaments_venue_id TO ix_tournaments_2,
              RENAME INDEX IX_tournaments_status TO ix_tournaments_3,
              RENAME INDEX IX_tournaments_created_by TO fk_tournaments_created_by,
              DROP FOREIGN KEY FK_tournaments_Sports_sport_id,
              DROP FOREIGN KEY FK_tournaments_Users_created_by,
              DROP FOREIGN KEY FK_tournaments_venues_venue_id,
              ADD CONSTRAINT fk_tournaments_sport_id FOREIGN KEY(sport_id) REFERENCES sports(Id),
              ADD CONSTRAINT fk_tournaments_created_by FOREIGN KEY(created_by) REFERENCES users(Id),
              ADD CONSTRAINT fk_tournaments_venue_id FOREIGN KEY(venue_id) REFERENCES venues(id)
            """);
        await Exec("""
            ALTER TABLE tournament_teams
              MODIFY registration_status varchar(30) NULL DEFAULT 'PENDING',
              MODIFY registered_at datetime(6) NULL DEFAULT NULL,
              RENAME INDEX IX_tournament_teams_team_id TO fk_tournament_teams_team_id,
              RENAME INDEX IX_tournament_teams_tournament_id_team_id TO uq_tournament_teams_1,
              DROP FOREIGN KEY FK_tournament_teams_Teams_team_id,
              DROP FOREIGN KEY FK_tournament_teams_tournaments_tournament_id,
              ADD CONSTRAINT fk_tournament_teams_team_id FOREIGN KEY(team_id) REFERENCES teams(Id),
              ADD CONSTRAINT fk_tournament_teams_tournament_id FOREIGN KEY(tournament_id) REFERENCES tournaments(id)
            """);
        foreach (var (file, hash) in new[] {
            ("V003__ranked_match_provenance.sql", "483997A11E5A28624EA433776477FBCED2B6B4CB94F720BA8DC5C46A66CA43A1"),
            ("V004__team_elo_registration.sql", "C6C7CEBA17D54728CB1931C8BC57751A615BC1514B6D316D7A33EDA7DCA0C80B"),
            ("V005__season_receipt_sequence.sql", "1233EB99E6F0AC337DCE508C8BC3D951941D5EDDE57A1E015A265A6A192961DB") })
        {
            using var stream = typeof(ManageSupplementalRankedSchema).Assembly.GetManifestResourceStream("SportHub.Supplemental." + file)!;
            using var reader = new StreamReader(stream); var text = (await reader.ReadToEndAsync()).Replace("\r\n", "\n").Replace('\r', '\n');
            if (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))) != hash) throw new InvalidOperationException("Pinned resource changed");
            foreach (var sql in ManageSupplementalRankedSchema.Statements(text))
            {
                // Existing tables are retained and widened above. V003 supplies only
                // missing tables/triggers; V004/V005 add their exact versioned objects.
                if (sql.StartsWith("CREATE TABLE `tournaments` (") || sql.StartsWith("CREATE TABLE `tournament_teams` (")) continue;
                await Exec(sql);
            }
        }
    }
}
