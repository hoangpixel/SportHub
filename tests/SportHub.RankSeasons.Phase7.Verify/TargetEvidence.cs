using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MySql.Data.MySqlClient;
using SportHub.RankSeasons.Phase6.Verify;

namespace SportHub.RankSeasons.Phase7.Verify;

internal sealed record TargetEvidence(string Database, string Version, Dictionary<string,long> Rows, string[] Migrations, string SchemaHash, Dictionary<string,string> ContentHashes)
{
    public string SchemaCanonicalHash {get;init;}="";
    public const string Source = "sporthub", CloneDatabase = "sporthub_rs_phase7_clone";
    public static void Guard(string cs, bool clone)
    {
        var b=new MySqlConnectionStringBuilder(cs);
        if(b.Database!=(clone?CloneDatabase:Source) || b.Port!=3306 || !new[]{"localhost","127.0.0.1","::1"}.Contains(b.Server,StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Exact Phase 7 loopback target guard refused.");
    }
    public static string CloneConnection(string source)
    {Guard(source,false);var b=new MySqlConnectionStringBuilder(source){Database=CloneDatabase};Guard(b.ConnectionString,true);return b.ConnectionString;}
    public static async Task<TargetEvidence> Read(string cs,bool clone)
    {
        Guard(cs,clone);await using var c=new MySqlConnection(cs);await c.OpenAsync();
        async Task<string> Scalar(string sql){await using var q=new MySqlCommand(sql,c);return Convert.ToString(await q.ExecuteScalarAsync(),CultureInfo.InvariantCulture)??"";}
        var name=await Scalar("SELECT DATABASE()");if(name!=(clone?CloneDatabase:Source))throw new InvalidOperationException("Effective database mismatch.");
        var version=await Scalar("SELECT VERSION()");var tables=new List<string>();
        await using(var q=new MySqlCommand("SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_NAME",c))
        await using(var r=await q.ExecuteReaderAsync())while(await r.ReadAsync())tables.Add(r.GetString(0));
        await using(var ro=new MySqlCommand("SET TRANSACTION READ ONLY",c))await ro.ExecuteNonQueryAsync();
        await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var rows=new Dictionary<string,long>();var hashes=new Dictionary<string,string>();var migrations=new List<string>();
        foreach(var table in tables)
        {
            var rowHashes=new List<string>();
            await using var q=new MySqlCommand("SELECT * FROM `"+table.Replace("`","``")+"`",c,tx);
            await using var r=await q.ExecuteReaderAsync();
            while(await r.ReadAsync())
            {
                var row=new StringBuilder();
                for(var i=0;i<r.FieldCount;i++)
                {
                    var value=r.IsDBNull(i)?"NULL":r.GetValue(i) switch{byte[] bytes=>Convert.ToHexString(bytes),DateTime date=>date.ToString("O",CultureInfo.InvariantCulture),var v=>Convert.ToString(v,CultureInfo.InvariantCulture)??""};
                    row.Append(r.GetDataTypeName(i)).Append(':').Append(value.Length).Append(':').Append(value);
                }
                rowHashes.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(row.ToString()))));
                if(table.Equals("__efmigrationshistory",StringComparison.OrdinalIgnoreCase))migrations.Add(r.GetString(r.GetOrdinal("MigrationId")));
            }
            rows[table]=rowHashes.Count;rowHashes.Sort(StringComparer.Ordinal);
            hashes[table]=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join("\n",rowHashes))));
        }
        await tx.RollbackAsync();migrations.Sort(StringComparer.Ordinal);
        return new(name,version,rows,migrations.ToArray(),await SchemaEvidence.FingerprintAsync(cs),hashes){SchemaCanonicalHash=await SchemaEvidence.FingerprintAsync(cs,true)};
    }
    public static bool SameContent(TargetEvidence a,TargetEvidence b)=>a.Rows.OrderBy(p=>p.Key).SequenceEqual(b.Rows.OrderBy(p=>p.Key)) &&
        a.Migrations.SequenceEqual(b.Migrations) && a.ContentHashes.OrderBy(p=>p.Key).SequenceEqual(b.ContentHashes.OrderBy(p=>p.Key));
}
