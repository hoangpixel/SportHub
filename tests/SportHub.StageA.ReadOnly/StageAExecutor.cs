using System.Data;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using SportHub.API.Data;

namespace SportHub.StageA.ReadOnly;

// Dedicated inspector: no legacy dispatcher, cleanup adapter, app host, mutation SQL or Stage B capability.
internal sealed class StageAExecutor
{
    private const string Db=StageAReadOnlyPolicy.Database;
    private readonly Dictionary<string,object?> result=new(){["Stage"]="STAGE_A_READ_ONLY",["StageB"]="NOT_AUTHORIZED"};
    private readonly List<object> queries=[];
    private MySqlConnection? connection;
    private string stage="CONFIGURATION",output="";
    private int attemptedConnections;
    private static string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string ContentHash(Dictionary<string,string?> row)=>Digest(JsonSerializer.Serialize(row.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray()));
    private static string Q(string value)=>"`"+value.Replace("`","``")+"`";
    private static string Table(string value)=>Q(Db)+"."+Q(value);
    private sealed record Key(string Table,string Id,string Schema=Db);
    private sealed record Observation(Key Key,string Hash);
    private static readonly JsonSerializerOptions Pretty=new(){WriteIndented=true};
    private void Save(string name,object value)
    {
        var path=Path.Combine(output,name);
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        JsonSerializer.Serialize(stream,value,Pretty);stream.Flush(true);
    }
    private async Task Session(string id,string sql)
    {
        // Only these session/transaction controls are permitted. No generic command or SQL CLI exists.
        if(sql is not ("SET SESSION TRANSACTION READ ONLY" or "SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ" or "START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY" or "COMMIT"))throw new UnauthorizedAccessException("Unapproved session statement.");
        queries.Add(new{Id=id,Sql=sql});await using var command=new MySqlCommand(sql,connection){CommandTimeout=30};await command.ExecuteNonQueryAsync();
    }
    private async Task<List<Dictionary<string,string?>>> Read(string id,string sql,bool normalize=true)
    {
        if(!(sql.StartsWith("SELECT ",StringComparison.Ordinal)||sql=="SHOW GRANTS FOR CURRENT_USER()"||sql.StartsWith("SHOW CREATE TABLE ",StringComparison.Ordinal)||sql.StartsWith("SHOW CREATE TRIGGER ",StringComparison.Ordinal))||sql.Contains(';'))throw new UnauthorizedAccessException("Unapproved read statement.");
        queries.Add(new{Id=id,Sql=sql});
        var rows=new List<Dictionary<string,string?>>();await using var command=new MySqlCommand(sql,connection){CommandTimeout=30};await using var reader=await command.ExecuteReaderAsync();
        while(await reader.ReadAsync())
        {
            var row=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);
            for(var i=0;i<reader.FieldCount;i++)row[normalize?reader.GetName(i).ToLowerInvariant():reader.GetName(i)]=reader.IsDBNull(i)?null:reader.GetValue(i) switch
            {DateTime d=>d.ToString("O",CultureInfo.InvariantCulture),byte[] bytes=>Convert.ToBase64String(bytes),IFormattable f=>f.ToString(null,CultureInfo.InvariantCulture),var value=>value.ToString()};
            rows.Add(row);
        }
        return rows;
    }
    private async Task<int> Execute(string[] args)
    {
        if(args.Length!=3||args[0]!="--read-only-stage-a"||args[1]!="--evidence")throw new UnauthorizedAccessException("Explicit read-only Stage A invocation required.");
        var root=Path.GetFullPath(".local-database/rank-seasons-stage-a-read-only")+Path.DirectorySeparatorChar;
        output=Path.GetFullPath(args[2]);
        if(!output.StartsWith(root,StringComparison.OrdinalIgnoreCase)||Directory.Exists(output)||File.Exists(output))throw new UnauthorizedAccessException("A new workspace-owned evidence directory is required.");
        Directory.CreateDirectory(output);
        try
        {
            // Only the explicitly approved user-secret section; no env/JSON/default DB or historical fallback.
            var secrets=new ConfigurationBuilder().AddUserSecrets(typeof(AppDbContext).Assembly,false).Build();
            var values=new[]{"Host","Port","Database","Username","Password"}.ToDictionary(k=>k,k=>secrets["StageA:MySql:"+k]);
            StageAReadOnlyPolicy.ValidateConfiguration(values);result["ConfigurationTargetValidatedBeforeOpen"]=true;
            var settings=new MySqlConnectionStringBuilder{Server=values["Host"],Port=3306,Database=Db,UserID=values["Username"],Password=values["Password"],
                ConnectionProtocol=MySqlConnectionProtocol.Sockets,Pooling=false,PersistSecurityInfo=false,ConnectionTimeout=5,AllowBatch=false,AllowLoadLocalInfile=false};
            stage="CONNECT";connection=new MySqlConnection(settings.ConnectionString);
            await StageAReadOnlyPolicy.AdmitAsync(values,async()=>{attemptedConnections++;await connection.OpenAsync();});
            stage="PRINCIPAL_ADMISSION";
            await Session("set-read-only","SET SESSION TRANSACTION READ ONLY");
            await Session("set-isolation","SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ");
            await Session("start-read-only-snapshot","START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY");
            var identity=(await Read("effective-identity","SELECT DATABASE() AS db,CURRENT_USER() AS principal,CURRENT_ROLE() AS roles,@@mandatory_roles AS mandatory_roles,@@port AS port,@@transaction_read_only AS tx_read_only,@@transaction_isolation AS isolation_level,@@lower_case_table_names AS case_mode,VERSION() AS version,@@hostname AS hostname")).Single();
            StageAReadOnlyPolicy.ValidateIdentity(identity["db"],identity["principal"],identity["roles"],identity["mandatory_roles"],identity["tx_read_only"]=="1");
            if(identity["port"]!="3306")throw new UnauthorizedAccessException("Effective port mismatch.");
            var grantRows=await Read("current-account-grants","SHOW GRANTS FOR CURRENT_USER()");var grants=grantRows.SelectMany(r=>r.Values).Select(v=>v??"").ToArray();
            // Persist only a digest and disposition, never raw grant/authentication data.
            result["GrantStatementCount"]=grants.Length;result["GrantFingerprint"]=Digest(JsonSerializer.Serialize(grants));
            StageAReadOnlyPolicy.ValidateGrants(grants);
            result["PrincipalAdmission"]="PASS";result["Identity"]=new{Database=Db,Host="localhost",Port=3306,Account=StageAReadOnlyPolicy.Username,PrincipalFingerprint=Digest(identity["principal"]!),ActiveRoles=identity["roles"],MandatoryRolesAbsent=true,TransactionReadOnly=true,Isolation=identity["isolation_level"],ServerVersion=identity["version"],ServerFingerprint=Digest(identity["hostname"]!),LowerCaseTableNames=identity["case_mode"],Transport="TCP",Pooling=false};
            stage="SCHEMA_AND_BASELINE";
            await Inspect(settings.ConnectionString);
            await Session("end-read-only-snapshot","COMMIT");
            result["Execution"]="COMPLETED_READ_ONLY";return 0;
        }
        catch(Exception e)
        {
            result["Execution"]="BLOCKED";result["BlockedAt"]=stage;result["ErrorType"]=e.GetType().Name;
            if(stage=="PRINCIPAL_ADMISSION"&&e is UnauthorizedAccessException)result["AdmissionFailureReason"]=e.Message;
            if(e is MySqlException mysql)result["MySqlErrorNumber"]=mysql.Number;
            // No exception message/stack/connection string/secret values.
            return 2;
        }
        finally
        {
            if(connection is not null)await connection.DisposeAsync();
            result["ConnectionsAttempted"]=attemptedConnections;result["ProtectedDatabaseConnections"]=0;result["WriteStatementsExecuted"]=0;
            Save("queries.json",queries);Save("result.json",result);
            Console.WriteLine("Stage A evidence saved. "+result.GetValueOrDefault("Execution","BLOCKED")+"; Stage B not authorized.");
        }
    }
    private async Task Inspect(string cs)
    {
        var assembly=typeof(AppDbContext).Assembly;
        var migrations=assembly.GetTypes().Select(t=>new{Type=t,Attribute=t.GetCustomAttribute<MigrationAttribute>()}).Where(t=>t.Attribute is not null).OrderBy(t=>t.Attribute!.Id,StringComparer.Ordinal).ToArray();
        var expectedMigrations=migrations.Select(m=>m.Attribute!.Id).ToArray();
        var applied=await Read("migration-history","SELECT MigrationId,ProductVersion FROM "+Table("__EFMigrationsHistory")+" ORDER BY MigrationId");
        var migrationMatch=expectedMigrations.Length==17&&expectedMigrations.SequenceEqual(applied.Select(r=>r["migrationid"]));
        result["Migrations"]=new{Expected=expectedMigrations.Length,Actual=applied.Count,ExactMatch=migrationMatch,Fingerprint=Digest(JsonSerializer.Serialize(applied)),Ids=applied.Select(r=>r["migrationid"]).ToArray()};
        var before=await Metadata();Save("metadata.json",before);
        var tables=before["tables"];var columns=before["columns"];var pk=before["primary_keys"];var fk=before["foreign_keys"];var triggers=before["triggers"];
        var names=tables.Select(t=>t["table_name"]!).ToArray();var collision=names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Length;
        var engines=tables.All(t=>t["engine"]=="InnoDB"&&t["table_type"]=="BASE TABLE");
        result["Inventory"]=new{ExpectedTables=34,ActualTables=tables.Count,AllInnoDB=engines,CaseCollisions=collision,Tables=names};
        if(collision||!engines||tables.Count!=34||!migrationMatch)throw new InvalidDataException("Unsupported schema inventory.");
        var declarations=new SortedDictionary<string,string>();
        foreach(var name in names)
        {
            var ddl=(await Read("table-definition:"+name,"SHOW CREATE TABLE "+Table(name))).Single().Values.Last()!;
            declarations[name]=Regex.Replace(ddl,@"AUTO_INCREMENT=\d+","AUTO_INCREMENT=<sequence>").Replace("\r\n","\n");
        }
        result["VisibleSchemaFingerprint"]=Digest(JsonSerializer.Serialize(new{Metadata=before,Definitions=declarations}));
        result["TableDefinitionHashes"]=declarations.ToDictionary(p=>p.Key,p=>Digest(p.Value));
        var unsupportedFk=fk.Where(f=>f["table_schema"]!=Db||f["referenced_table_schema"]!=Db).Select(f=>f["constraint_name"]).ToArray();
        var groups=fk.GroupBy(f=>(f["table_schema"],f["table_name"],f["constraint_name"])).ToArray();
        var invalidOrdinals=groups.Any(g=>!g.Select(v=>int.Parse(v["ordinal_position"]!,CultureInfo.InvariantCulture)).SequenceEqual(Enumerable.Range(1,g.Count())));
        var integerTypes=new[]{"int","bigint","smallint","tinyint","mediumint"};
        var unsupportedTypes=fk.Where(f=>!integerTypes.Contains(columns.SingleOrDefault(c=>c["table_name"]==f["table_name"]&&c["column_name"]==f["column_name"])?["data_type"])).Select(f=>f["constraint_name"]).Distinct().ToArray();
        result["ForeignKeys"]=new{Count=groups.Length,CompositeCount=groups.Count(g=>g.Count()>1),CrossSchema=unsupportedFk,InvalidOrdinals=invalidOrdinals,UnsupportedValueTypes=unsupportedTypes,InboundVisibilityOutsideTarget="NOT_VERIFIED_WITH_TARGET_ONLY_PRINCIPAL"};
        using(var context=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).Options))
        {
            var modelIssues=new List<string>();var efTables=context.Model.GetEntityTypes().Select(e=>e.GetTableName()).Where(n=>n is not null).Distinct().ToArray();
            foreach(var entity in context.Model.GetEntityTypes())
            {
                var name=entity.GetTableName();if(name is null)continue;var store=StoreObjectIdentifier.Table(name,entity.GetSchema());
                var actual=names.SingleOrDefault(n=>n.Equals(name,StringComparison.OrdinalIgnoreCase));if(actual is null){modelIssues.Add(name+":missing-table");continue;}
                foreach(var property in entity.GetProperties())
                {
                    var column=property.GetColumnName(store);var physical=columns.SingleOrDefault(c=>c["table_name"]==actual&&string.Equals(c["column_name"],column,StringComparison.OrdinalIgnoreCase));
                    if(physical is null){modelIssues.Add(name+"."+column+":missing");continue;}
                    var expected=property.GetColumnType();var observed=physical["column_type"];
                    string Normalize(string? v)=>Regex.Replace(v??"",@"\b(int|bigint|smallint|mediumint|tinyint)\(\d+\)","$1").ToLowerInvariant();
                    if(Normalize(expected)!=Normalize(observed))modelIssues.Add(name+"."+column+":type-mismatch");
                    if((physical["is_nullable"]=="YES")!=property.IsNullable)modelIssues.Add(name+"."+column+":nullability-mismatch");
                }
            }
            result["EfModel"]=new{MappedTableCount=efTables.Length,Issues=modelIssues,ModelConnectionStayedClosed=context.Database.GetDbConnection().State==ConnectionState.Closed,Scope="COLUMNS_TYPES_NULLABILITY_ONLY"};
        }
        var sqlPaths=new[]{"V003__ranked_match_provenance.sql","V004__team_elo_registration.sql","V005__season_receipt_sequence.sql"}.Select(n=>Path.Combine("docs/database/versions",n)).ToArray();
        var sqlTexts=sqlPaths.Select(File.ReadAllText).ToArray();
        var supplementalMissing=new List<string>();
        var createRegex=new Regex(@"CREATE TABLE `(?<table>\w+)` \((?<body>[\s\S]+?)\) ENGINE=",RegexOptions.IgnoreCase);
        foreach(var match in createRegex.Matches(sqlTexts[0]).Cast<Match>())
            foreach(var col in Regex.Matches(match.Groups["body"].Value,@"^\s*`(?<column>\w+)`",RegexOptions.Multiline).Cast<Match>())
                if(!columns.Any(c=>c["table_name"]==match.Groups["table"].Value&&c["column_name"]==col.Groups["column"].Value))supplementalMissing.Add(match.Groups["table"].Value+"."+col.Groups["column"].Value);
        foreach(var text in sqlTexts.Skip(1))foreach(var alter in Regex.Matches(text,@"ALTER TABLE (?<table>\w+)(?<body>[^;]+);",RegexOptions.IgnoreCase).Cast<Match>())
            foreach(var col in Regex.Matches(alter.Groups["body"].Value,@"ADD COLUMN (?<column>\w+)",RegexOptions.IgnoreCase).Cast<Match>())
                if(!columns.Any(c=>c["table_name"]==alter.Groups["table"].Value&&c["column_name"]==col.Groups["column"].Value))supplementalMissing.Add(alter.Groups["table"].Value+"."+col.Groups["column"].Value);
        var expectedTriggerSql=migrations.SelectMany(m=>((Migration)Activator.CreateInstance(m.Type)!).UpOperations.OfType<SqlOperation>().Select(o=>o.Sql)).Concat(sqlTexts).ToArray();
        var triggerNames=expectedTriggerSql.SelectMany(s=>Regex.Matches(s,@"CREATE TRIGGER\s+`?(?<name>\w+)`?",RegexOptions.IgnoreCase).Cast<Match>().Select(m=>m.Groups["name"].Value)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray();
        var triggerHashes=triggers.ToDictionary(t=>t["trigger_name"]!,ContentHash);var missingTriggers=triggerNames.Where(n=>!triggerHashes.Keys.Contains(n,StringComparer.OrdinalIgnoreCase)).ToArray();
        result["Supplemental"]=new{SourceHashes=sqlPaths.Select((p,i)=>new{File=Path.GetFileName(p),Hash=Digest(sqlTexts[i])}).ToArray(),MissingColumns=supplementalMissing,NominationTablePresent=names.Contains("tournament_roster_nominations"),Scope="STRUCTURAL_COLUMN_PRESENCE_NOT_FULL_SQL_SEMANTIC_APPROVAL"};
        result["Triggers"]=new{ExpectedNames=triggerNames,VisibleCount=triggers.Count,VisibleHashes=triggerHashes,NotVisibleOrMissing=missingTriggers,DefinitionVisibility=missingTriggers.Length==0?"VISIBLE_NOT_OWNER_APPROVED":"NOT_VERIFIED",PolicyApproval="NOT_GRANTED",SideEffects="NOT_VERIFIED_WITHOUT_COMPLETE_APPROVED_DEFINITIONS"};
        if(missingTriggers.Length>0)
        {
            // One source-known, target-qualified metadata probe; never acquire TRIGGER privilege to obtain a result.
            try{var probe=await Read("source-known-trigger-definition","SHOW CREATE TRIGGER "+Q(Db)+"."+Q(missingTriggers[0]));result["TriggerDefinitionProbe"]=new{Visible=true,Fingerprint=Digest(JsonSerializer.Serialize(probe))};}
            catch(MySqlException e){result["TriggerDefinitionProbe"]=new{Visible=false,MySqlErrorNumber=e.Number};}
        }
        var observations=new List<Observation>();var idSets=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);var counts=new Dictionary<string,int>();var allData=new Dictionary<string,List<Dictionary<string,string?>>>();
        foreach(var name in names)
        {
            var keyColumns=pk.Where(p=>p["table_name"]==name).Select(p=>p["column_name"]!).ToArray();if(keyColumns.Length==0)throw new InvalidDataException("Missing primary key.");
            var rows=await Read("canonical-content:"+name,"SELECT * FROM "+Table(name)+" ORDER BY "+string.Join(',',keyColumns.Select(Q)),false);allData[name]=rows;counts[name]=rows.Count;
            foreach(var row in rows)observations.Add(new(new(name,JsonSerializer.Serialize(keyColumns.Select(k=>row[k]).ToArray())),ContentHash(row)));
            if(keyColumns.Length==1&&keyColumns[0].Equals("id",StringComparison.OrdinalIgnoreCase))idSets[name]=rows.Select(r=>r[keyColumns[0]]!).ToArray();
        }
        var baseline=observations.OrderBy(r=>r.Key.Schema,StringComparer.Ordinal).ThenBy(r=>r.Key.Table,StringComparer.Ordinal).ThenBy(r=>r.Key.Id,StringComparer.Ordinal).ToArray();
        Save("observed-baseline-hashes.json",new{Disposition="OBSERVED_NOT_APPROVED",Records=baseline,ObservationSeal=Digest(JsonSerializer.Serialize(baseline))});
        var reference=".local-database/rank-seasons-phase11/20261118-082526_23806c393e644105bd2f2afacce8223f";
        using var startup=JsonDocument.Parse(File.ReadAllText(Path.Combine(reference,"startup-baseline.json")));var oldIds=startup.RootElement.GetProperty("Rows");var idMismatches=new List<string>();
        foreach(var old in oldIds.EnumerateObject())if(!idSets.TryGetValue(old.Name,out var ids)||!old.Value.EnumerateArray().Select(v=>v.ToString()).Order(StringComparer.Ordinal).SequenceEqual(ids.Order(StringComparer.Ordinal)))idMismatches.Add(old.Name);
        var expectedCounts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){{"users",4},{"userprofiles",4},{"sports",6},{"roles",4},{"permissions",43},{"rolepermissions",85},{"userroles",7},{"__efmigrationshistory",17}};
        var unexpectedCounts=counts.Where(p=>p.Value!=expectedCounts.GetValueOrDefault(p.Key)).Select(p=>p.Key).ToArray();
        var foreignReferences=0;
        foreach(var group in groups)
        {
            if(group.Any(f=>f["referenced_table_schema"]!=Db))continue;var entries=group.ToArray();if(!allData.TryGetValue(entries[0]["table_name"]!,out var children)||!allData.TryGetValue(entries[0]["referenced_table_name"]!,out var parents))continue;
            foreach(var row in children)
            {
                if(entries.Any(f=>row[f["column_name"]!] is null))continue;
                if(!parents.Any(parent=>entries.All(f=>row[f["column_name"]!]==parent[f["referenced_column_name"]!])))foreignReferences++;
            }
        }
        using var legacy=JsonDocument.Parse(File.ReadAllText(Path.Combine(reference,"scenario-registry.json")));
        result["LegacyRegisteredIdPresence"]=legacy.RootElement.GetProperty("Rows").EnumerateObject().Select(p=>new
        {Table=p.Name,HistoricalIdCount=p.Value.GetArrayLength(),IdsStillPresent=p.Value.EnumerateArray().Select(v=>v.ToString()).Intersect(idSets.GetValueOrDefault(p.Name)??[]).ToArray(),Ownership="NOT_ADOPTED"}).ToArray();
        result["Baseline"]=new{TableCounts=counts,LegacyIdComparisonTables=oldIds.EnumerateObject().Count(),IdMismatches=idMismatches,UnexpectedPopulationTables=unexpectedCounts,CurrentObservationSeal=Digest(JsonSerializer.Serialize(baseline)),HistoricalContentEquality="NOT_VERIFIED_NO_GOLDEN_CONTENT_HASHES",OwnerApproval="NOT_GRANTED",UnresolvedForeignReferencesVisible=foreignReferences,ResidualFixtureObservation=unexpectedCounts.Length==0?"NO_POPULATION_OUTSIDE_EXPECTED_STARTUP_BASELINE":"UNEXPLAINED_POPULATION_REQUIRES_REVIEW",LegacyRegistryFormat=legacy.RootElement.EnumerateObject().Select(p=>p.Name).ToArray(),LegacyIdsAdopted=false};
        var after=await Metadata();var stable=JsonSerializer.Serialize(before)==JsonSerializer.Serialize(after);result["MetadataStableDuringSnapshot"]=stable;
        result["Datetime6Columns"]=columns.Count(c=>c["data_type"]=="datetime"&&c["datetime_precision"]=="6");
        result["CleanupAdapterCompatibility"]=new{LocalInventoryIntegerFkChecks=!collision&&engines&&unsupportedFk.Length==0&&!invalidOrdinals&&unsupportedTypes.Length==0,GlobalSelectAndTriggerGuard="NOT_SATISFIED_BY_TARGET_ONLY_READ_ONLY_PRINCIPAL",WholeServerInboundVisibility="NOT_VERIFIED",DestructiveOrLockingTests="NOT_EXECUTED",JournalV3MutationOrAdoption="NOT_EXECUTED",StageB="BLOCKED_PENDING_OWNER_BASELINE_TRIGGER_POLICY_AND_SEPARATE_AUTHORIZATION"};
        if(!stable)throw new InvalidDataException("Metadata drift observed.");
    }
    private async Task<Dictionary<string,List<Dictionary<string,string?>>>> Metadata()=>new()
    {
        ["tables"]=await Read("tables-engines","SELECT TABLE_SCHEMA,TABLE_NAME,TABLE_TYPE,ENGINE,TABLE_COLLATION FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME"),
        ["columns"]=await Read("columns","SELECT TABLE_SCHEMA,TABLE_NAME,COLUMN_NAME,DATA_TYPE,COLUMN_TYPE,IS_NULLABLE,ORDINAL_POSITION,DATETIME_PRECISION,COLLATION_NAME,COLUMN_DEFAULT,EXTRA FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME,ORDINAL_POSITION"),
        ["primary_keys"]=await Read("primary-keys","SELECT TABLE_SCHEMA,TABLE_NAME,COLUMN_NAME,ORDINAL_POSITION FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA=DATABASE() AND CONSTRAINT_NAME='PRIMARY' ORDER BY TABLE_NAME,ORDINAL_POSITION"),
        ["foreign_keys"]=await Read("foreign-keys","SELECT TABLE_SCHEMA,TABLE_NAME,CONSTRAINT_NAME,COLUMN_NAME,REFERENCED_TABLE_SCHEMA,REFERENCED_TABLE_NAME,REFERENCED_COLUMN_NAME,ORDINAL_POSITION FROM information_schema.KEY_COLUMN_USAGE WHERE REFERENCED_TABLE_NAME IS NOT NULL AND (TABLE_SCHEMA=DATABASE() OR REFERENCED_TABLE_SCHEMA=DATABASE()) ORDER BY TABLE_SCHEMA,TABLE_NAME,CONSTRAINT_NAME,ORDINAL_POSITION"),
        ["indexes"]=await Read("indexes","SELECT TABLE_SCHEMA,TABLE_NAME,INDEX_NAME,NON_UNIQUE,SEQ_IN_INDEX,COLUMN_NAME FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME,INDEX_NAME,SEQ_IN_INDEX"),
        ["checks"]=await Read("checks","SELECT CONSTRAINT_SCHEMA,CONSTRAINT_NAME,CHECK_CLAUSE FROM information_schema.CHECK_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() ORDER BY CONSTRAINT_NAME"),
        ["referential_rules"]=await Read("referential-rules","SELECT CONSTRAINT_SCHEMA,TABLE_NAME,CONSTRAINT_NAME,UNIQUE_CONSTRAINT_SCHEMA,REFERENCED_TABLE_NAME,UPDATE_RULE,DELETE_RULE FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() OR UNIQUE_CONSTRAINT_SCHEMA=DATABASE() ORDER BY CONSTRAINT_SCHEMA,TABLE_NAME,CONSTRAINT_NAME"),
        ["triggers"]=await Read("visible-triggers","SELECT TRIGGER_NAME,ACTION_TIMING,EVENT_MANIPULATION,EVENT_OBJECT_SCHEMA,EVENT_OBJECT_TABLE,ACTION_STATEMENT,SQL_MODE,DEFINER FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() ORDER BY TRIGGER_NAME")
    };
    public static async Task<int> RunAsync(string[] args)
    {
        try{return await new StageAExecutor().Execute(args);}
        catch(Exception e){Console.Error.WriteLine("Stage A blocked: "+e.GetType().Name+". No exception values logged.");return 2;}
    }
}
