using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace SportHub.RankSeasons.Phase11.Verify;

internal sealed class E2EFixtureStore:IFixtureCleanupTransaction
{
    private readonly MySqlConnection connection;
    private readonly MySqlTransaction transaction;
    private readonly bool write;
    private readonly Dictionary<SchemaTable,string[]> keys=[];
    private ReviewedSchemaPolicy? policy;
    private bool destructiveReady;
    public bool RequiresDurablePhaseJournal=>true;
    private string? schema;
    public string SchemaHash=>schema??throw new InvalidOperationException("Capture schema first.");
    private E2EFixtureStore(MySqlConnection connection,MySqlTransaction transaction,bool write){this.connection=connection;this.transaction=transaction;this.write=write;}
    private static string Q(string name)=>"`"+name.Replace("`","``")+"`";
    internal static async Task<E2EFixtureStore> OpenAsync(string cs,bool write=false,ReviewedSchemaPolicy? approvedPolicy=null)
    {
        if(write&&approvedPolicy is null)throw new InvalidOperationException("Explicit reviewed schema/trigger policy required before write connection.");
        var target=new MySqlConnectionStringBuilder(cs){Pooling=false};
        if(target.Database!=E2EFixtureOwnership.Database||target.Port!=3306||target.ConnectionProtocol!=MySqlConnectionProtocol.Sockets||!new[]{"localhost","127.0.0.1","::1"}.Contains(target.Server,StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Exact isolated TCP target required for fixture ownership.");
        var c=new MySqlConnection(target.ConnectionString);
        try
        {
            await c.OpenAsync();await using(var q=new MySqlCommand("SELECT DATABASE()",c))
                if(Convert.ToString(await q.ExecuteScalarAsync())!=E2EFixtureOwnership.Database)throw new InvalidOperationException("Effective cleanup target refused.");
            if(!write){await using var q=new MySqlCommand("SET SESSION TRANSACTION READ ONLY",c);await q.ExecuteNonQueryAsync();}
            return new(c,await c.BeginTransactionAsync(write?IsolationLevel.Serializable:IsolationLevel.RepeatableRead),write){policy=approvedPolicy};
        }
        catch{await c.DisposeAsync();throw;}
    }
    private async Task<List<Dictionary<string,string?>>> Query(string sql,bool normalize=true)
    {
        var rows=new List<Dictionary<string,string?>>();await using var q=new MySqlCommand(sql,connection,transaction){CommandTimeout=30};
        await using var r=await q.ExecuteReaderAsync();
        while(await r.ReadAsync())
        {
            var row=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);
            for(var i=0;i<r.FieldCount;i++)row[normalize?r.GetName(i).ToLowerInvariant():r.GetName(i)]=r.IsDBNull(i)?null:r.GetValue(i) switch
            {DateTime d=>d.ToString("O",CultureInfo.InvariantCulture),byte[] b=>Convert.ToBase64String(b),IFormattable f=>f.ToString(null,CultureInfo.InvariantCulture),var v=>v.ToString()};
            rows.Add(row);
        }
        return rows;
    }
    public async Task<IReadOnlyList<FixtureRow>> ReadLockedAsync()
    {
        destructiveReady=false;
        // Full metadata visibility is a precondition, never inferred from a partial TABLES listing.
        var grants=await Query("SHOW GRANTS FOR CURRENT_USER()");
        if(grants.SelectMany(r=>r.Values).Any(v=>v is not null&&Regex.IsMatch(v,@"\bREVOKE\b",RegexOptions.IgnoreCase)))throw new InvalidDataException("Partial privilege revocation requires separate visibility review.");
        var global=grants.SelectMany(r=>r.Values).Where(v=>v is not null&&Regex.IsMatch(v,@"^GRANT .* ON \*\.\* TO ",RegexOptions.IgnoreCase)).ToArray();
        bool Has(string privilege)=>global.Any(g=>Regex.IsMatch(g!,@"^GRANT ALL PRIVILEGES ON ",RegexOptions.IgnoreCase)||Regex.IsMatch(g!,@"^GRANT (?:.*?, )?"+privilege+@"(?:, .*?)? ON ",RegexOptions.IgnoreCase));
        if(!Has("SELECT")||!Has("TRIGGER"))throw new InvalidDataException("Insufficient global metadata visibility; no cleanup authorized.");
        var tables=await Query("SELECT TABLE_SCHEMA,TABLE_NAME,ENGINE FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_SCHEMA,TABLE_NAME");
        var columns=await Query("SELECT TABLE_SCHEMA,TABLE_NAME,COLUMN_NAME,DATA_TYPE,ORDINAL_POSITION FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_SCHEMA,TABLE_NAME,ORDINAL_POSITION");
        var pk=await Query("SELECT TABLE_SCHEMA,TABLE_NAME,COLUMN_NAME,ORDINAL_POSITION FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA=DATABASE() AND CONSTRAINT_NAME='PRIMARY' ORDER BY TABLE_SCHEMA,TABLE_NAME,ORDINAL_POSITION");
        const string fkSql="SELECT TABLE_SCHEMA,TABLE_NAME,CONSTRAINT_NAME,COLUMN_NAME,REFERENCED_TABLE_SCHEMA,REFERENCED_TABLE_NAME,REFERENCED_COLUMN_NAME,ORDINAL_POSITION FROM information_schema.KEY_COLUMN_USAGE WHERE REFERENCED_TABLE_NAME IS NOT NULL AND (TABLE_SCHEMA=DATABASE() OR REFERENCED_TABLE_SCHEMA=DATABASE()) ORDER BY TABLE_SCHEMA,TABLE_NAME,CONSTRAINT_NAME,ORDINAL_POSITION";
        var foreign=await Query(fkSql);
        const string triggerSql="SELECT TRIGGER_NAME,ACTION_TIMING,EVENT_MANIPULATION,EVENT_OBJECT_SCHEMA,EVENT_OBJECT_TABLE,ACTION_STATEMENT,SQL_MODE,DEFINER FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() ORDER BY TRIGGER_NAME";
        var triggers=await Query(triggerSql);
        SchemaTable Table(Dictionary<string,string?> r)=>new(r["table_schema"]!,r["table_name"]!);
        var tableInfos=tables.Select(t=>new SchemaTableInfo(Table(t),t["engine"]!,pk.Where(p=>Table(p)==Table(t)).Select(p=>p["column_name"]!).ToArray(),
            columns.Where(c=>Table(c)==Table(t)).Select(c=>new SchemaColumn(c["column_name"]!,c["data_type"]!)).ToArray())).ToArray();
        var fks=foreign.GroupBy(r=>(Table(r),r["constraint_name"])).Select(g=>new SchemaForeignKey(g.Key.Item2!,g.Key.Item1,
            new(g.First()["referenced_table_schema"]!,g.First()["referenced_table_name"]!),g.Select(r=>r["column_name"]!).ToArray(),g.Select(r=>r["referenced_column_name"]!).ToArray(),g.Select(r=>int.Parse(r["ordinal_position"]!,CultureInfo.InvariantCulture)).ToArray())).ToArray();
        var evidence=new SchemaEvidence(tableInfos,fks,triggers.Select(t=>new SchemaTrigger(t["trigger_name"]!,new(t["event_object_schema"]!,t["event_object_table"]!),FixtureRow.Hash(t))).ToArray(),true);
        HarnessSchema.Validate(evidence); // Engines, exact schema identities, complete columns and supported FK semantics.
        keys.Clear();foreach(var t in tableInfos)keys[t.Key]=t.PrimaryKey;
        var declarations=new Dictionary<string,string?>{{"metadata:tables",JsonSerializer.Serialize(tables)},{"metadata:columns",JsonSerializer.Serialize(columns)},
            {"metadata:pk",JsonSerializer.Serialize(pk)},{"metadata:fk",JsonSerializer.Serialize(foreign)},{"metadata:triggers",JsonSerializer.Serialize(triggers)}};
        var data=new Dictionary<SchemaTable,List<Dictionary<string,string?>>>();
        foreach(var table in tableInfos)
        {
            var create=(await Query("SHOW CREATE TABLE "+Q(table.Key.Schema)+"."+Q(table.Key.Name))).Single().Values.Last()!;
            declarations[table.Key.Schema+"."+table.Key.Name]=Regex.Replace(create,@"AUTO_INCREMENT=\d+","AUTO_INCREMENT=<sequence>");
            data[table.Key]=await Query("SELECT * FROM "+Q(table.Key.Schema)+"."+Q(table.Key.Name)+(write?" FOR UPDATE":""),false);
        }
        foreach(var table in tableInfos)
        {
            var after=(await Query("SHOW CREATE TABLE "+Q(table.Key.Schema)+"."+Q(table.Key.Name))).Single().Values.Last()!;
            if(declarations[table.Key.Schema+"."+table.Key.Name]!=Regex.Replace(after,@"AUTO_INCREMENT=\d+","AUTO_INCREMENT=<sequence>"))throw new InvalidDataException("Schema changed while acquiring locks.");
        }
        var afterTables=await Query("SELECT TABLE_SCHEMA,TABLE_NAME,ENGINE FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_SCHEMA,TABLE_NAME");
        if(JsonSerializer.Serialize(tables)!=JsonSerializer.Serialize(afterTables)||JsonSerializer.Serialize(foreign)!=JsonSerializer.Serialize(await Query(fkSql))||JsonSerializer.Serialize(triggers)!=JsonSerializer.Serialize(await Query(triggerSql)))throw new InvalidDataException("Schema/dependencies changed during capture.");
        var currentHash=FixtureRow.Hash(declarations);
        if(schema is not null&&schema!=currentHash)throw new InvalidDataException("Schema changed during cleanup.");
        schema=currentHash;if(write)policy!.Validate(evidence,currentHash);
        var result=HarnessSchema.Rows(evidence,data);destructiveReady=write;return result;
    }
    public async Task DeleteExactAsync(FixtureKey key)
    {
        if(!write||!destructiveReady||key.Schema!=E2EFixtureOwnership.Database||!keys.TryGetValue(new(key.Schema,key.Table),out var columns))throw new InvalidOperationException("No verified cleanup transaction.");
        var values=JsonSerializer.Deserialize<string?[]>(key.Id)!;
        if(values.Length!=columns.Length)throw new InvalidOperationException("Invalid exact primary key.");
        await using var q=new MySqlCommand("DELETE FROM "+Q(key.Schema)+"."+Q(key.Table)+" WHERE "+string.Join(" AND ",columns.Select((c,i)=>Q(c)+"=@p"+i)),connection,transaction);
        for(var i=0;i<values.Length;i++)q.Parameters.AddWithValue("@p"+i,values[i]);
        if(await q.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Cleanup target changed; rollback required.");
    }
    public Task CommitAsync()=>transaction.CommitAsync();
    public Task RollbackAsync()=>transaction.RollbackAsync();
    public async ValueTask DisposeAsync(){await transaction.DisposeAsync();await connection.DisposeAsync();}
}
