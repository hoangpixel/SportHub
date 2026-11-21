using System.Security.Cryptography;
using System.Text;
using MySql.Data.MySqlClient;

namespace SportHub.RankSeasons.Phase6.Verify;

internal static class SchemaEvidence
{
    public static async Task<string> FingerprintAsync(string cs,bool normalizeLineEndings=false)
    {
        await using var c=new MySqlConnection(cs);await c.OpenAsync();var b=new StringBuilder();
        foreach(var query in new[]{
            "SELECT MigrationId,ProductVersion FROM __EFMigrationsHistory ORDER BY MigrationId",
            "SELECT TABLE_NAME,COLUMN_NAME,COLUMN_TYPE,IS_NULLABLE,COALESCE(COLUMN_DEFAULT,'<NULL>'),EXTRA FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME,ORDINAL_POSITION",
            "SELECT TABLE_NAME,INDEX_NAME,NON_UNIQUE,SEQ_IN_INDEX,COLUMN_NAME FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME,INDEX_NAME,SEQ_IN_INDEX",
            "SELECT TABLE_NAME,CONSTRAINT_NAME,COLUMN_NAME,REFERENCED_TABLE_NAME,REFERENCED_COLUMN_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() ORDER BY TABLE_NAME,CONSTRAINT_NAME,ORDINAL_POSITION",
            "SELECT TABLE_NAME,CONSTRAINT_NAME,UPDATE_RULE,DELETE_RULE FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() ORDER BY TABLE_NAME,CONSTRAINT_NAME",
            "SELECT CONSTRAINT_NAME,CHECK_CLAUSE FROM information_schema.CHECK_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() ORDER BY CONSTRAINT_NAME",
            "SELECT TRIGGER_NAME,EVENT_OBJECT_TABLE,ACTION_TIMING,EVENT_MANIPULATION,ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() ORDER BY TRIGGER_NAME"})
        {
            await using var q=new MySqlCommand(query,c);await using var r=await q.ExecuteReaderAsync();
            while(await r.ReadAsync())
            {
                for(var i=0;i<r.FieldCount;i++){var value=r.IsDBNull(i)?"<NULL>":Convert.ToString(r.GetValue(i),System.Globalization.CultureInfo.InvariantCulture)??"";if(normalizeLineEndings)value=value.Replace("\r\n","\n").Replace("\r","\n");b.Append(value.Length).Append(':').Append(value);}
                b.AppendLine();
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
    }
}
