using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SportHub.API.Data;

namespace SportHub.StageA.ReadOnly;

// Offline only: compare the captured metadata to the EF model/supplemental source, never connect.
internal static class StageACapturedReview
{
    public static int Run(string directory)
    {
        try
        {
            directory=Path.GetFullPath(directory);var root=Path.GetFullPath(".local-database/rank-seasons-stage-a-read-only")+Path.DirectorySeparatorChar;
            if(!directory.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new UnauthorizedAccessException();
            using var result=JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"result.json")));
            if(result.RootElement.GetProperty("PrincipalAdmission").GetString()!="PASS"||result.RootElement.GetProperty("Identity").GetProperty("Database").GetString()!=StageAReadOnlyPolicy.Database)throw new UnauthorizedAccessException();
            var metadata=JsonSerializer.Deserialize<Dictionary<string,List<Dictionary<string,string?>>>>(File.ReadAllText(Path.Combine(directory,"metadata.json")))!;
            var columns=metadata["columns"];var keys=metadata["primary_keys"];var fks=metadata["foreign_keys"].GroupBy(f=>(f["table_name"],f["constraint_name"])).ToArray();var indexes=metadata["indexes"].GroupBy(f=>(f["table_name"],f["index_name"])).ToArray();
            static bool Same(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
            static string[] Cols(string text)=>text.Split(',').Select(c=>c.Trim().Trim('`',' ','\r','\n')).ToArray();
            static bool Sequence(IEnumerable<string?> a,IEnumerable<string?> b)=>a.SequenceEqual(b,StringComparer.OrdinalIgnoreCase);
            static string Rule(string? rule)=>rule is null or "NO ACTION"?"RESTRICT":rule;
            bool HasFk(string table,string[] child,string parent,string[] principal,string deleteRule)=>fks.Any(g=>Same(g.Key.Item1,table)&&Sequence(g.Select(c=>c["column_name"]),child)&&g.All(c=>Same(c["referenced_table_name"],parent))&&Sequence(g.Select(c=>c["referenced_column_name"]),principal)&&metadata["referential_rules"].Any(r=>Same(r["table_name"],table)&&Same(r["constraint_name"],g.Key.Item2)&&Rule(r["delete_rule"])==Rule(deleteRule)));
            bool HasUnique(string table,string[] cols)=>indexes.Any(g=>Same(g.Key.Item1,table)&&g.All(c=>c["non_unique"]=="0")&&Sequence(g.Select(c=>c["column_name"]),cols));
            var modelIssues=new List<string>();var supplementalIssues=new List<string>();var efPk=0;var efFk=0;var efUnique=0;
            using var context=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL("Server=127.0.0.1;Database=offline_model_only;User=unused;Password=unused;").Options);
            foreach(var entity in context.Model.GetEntityTypes())
            {
                var table=entity.GetTableName();if(table is null)continue;var store=StoreObjectIdentifier.Table(table,entity.GetSchema());
                var primary=entity.FindPrimaryKey();if(primary is not null){efPk++;if(!Sequence(keys.Where(k=>Same(k["table_name"],table)).Select(k=>k["column_name"]),primary.Properties.Select(p=>p.GetColumnName(store))))modelIssues.Add(table+":primary-key");}
                foreach(var fk in entity.GetForeignKeys())
                {
                    var parent=fk.PrincipalEntityType.GetTableName();if(parent is null)continue;efFk++;var parentStore=StoreObjectIdentifier.Table(parent,fk.PrincipalEntityType.GetSchema());
                    var deletion=fk.DeleteBehavior switch{DeleteBehavior.Cascade=>"CASCADE",DeleteBehavior.SetNull=>"SET NULL",_=>"RESTRICT"};
                    if(!HasFk(table,fk.Properties.Select(p=>p.GetColumnName(store)!).ToArray(),parent,fk.PrincipalKey.Properties.Select(p=>p.GetColumnName(parentStore)!).ToArray(),deletion))modelIssues.Add(table+":foreign-key:"+string.Join(',',fk.Properties.Select(p=>p.GetColumnName(store))));
                }
                foreach(var index in entity.GetIndexes().Where(i=>i.IsUnique)){efUnique++;if(!HasUnique(table,index.Properties.Select(p=>p.GetColumnName(store)!).ToArray()))modelIssues.Add(table+":unique-index");}
            }
            if(context.Database.GetDbConnection().State!=ConnectionState.Closed)throw new InvalidOperationException("Offline model unexpectedly opened a connection.");
            var expectedColumns=new Dictionary<string,(string Table,string Column,string Type,bool Nullable)>();var supplementalFk=0;var supplementalUnique=0;
            void Column(string table,string column,string type,string suffix)=>expectedColumns[table+"."+column]=(table,column,type,!suffix.Contains("NOT NULL",StringComparison.OrdinalIgnoreCase));
            string Normalize(string? type)=>Regex.Replace(type??"",@"\b(int|bigint|smallint|mediumint|tinyint)\(\d+\)","$1",RegexOptions.IgnoreCase).ToLowerInvariant();
            foreach(var file in new[]{"V003__ranked_match_provenance.sql","V004__team_elo_registration.sql","V005__season_receipt_sequence.sql"})
            {
                var sql=File.ReadAllText(Path.Combine("docs/database/versions",file));
                foreach(var create in Regex.Matches(sql,@"CREATE TABLE `?(?<table>\w+)`?\s*\((?<body>[\s\S]+?)\) ENGINE=",RegexOptions.IgnoreCase).Cast<Match>())
                    foreach(var col in Regex.Matches(create.Groups["body"].Value,@"^\s*`?(?<name>\w+)`?\s+(?<type>int|bigint|tinyint|smallint|varchar|datetime|date|text|longtext|decimal|char)(?<size>\([^\r\n]*?\))?(?<suffix>[^\r\n]*)",RegexOptions.Multiline|RegexOptions.IgnoreCase).Cast<Match>())
                        Column(create.Groups["table"].Value,col.Groups["name"].Value,col.Groups["type"].Value+col.Groups["size"].Value,col.Groups["suffix"].Value);
                foreach(var alter in Regex.Matches(sql,@"ALTER TABLE (?<table>\w+)(?<body>[^;]+);",RegexOptions.IgnoreCase).Cast<Match>())
                    foreach(var col in Regex.Matches(alter.Groups["body"].Value,@"(?:ADD COLUMN|MODIFY COLUMN) `?(?<name>\w+)`?\s+(?<type>\w+(?:\([^)]*\))?)(?<suffix>[^,\r\n]*)",RegexOptions.IgnoreCase).Cast<Match>())Column(alter.Groups["table"].Value,col.Groups["name"].Value,col.Groups["type"].Value,col.Groups["suffix"].Value);
                // Scope FK/unique clauses to their CREATE/ALTER table statement.
                foreach(var statement in Regex.Matches(sql,@"(?:CREATE TABLE|ALTER TABLE) `?(?<table>\w+)`?(?<body>[^;]+);",RegexOptions.IgnoreCase).Cast<Match>())
                {
                    var table=statement.Groups["table"].Value;var body=statement.Groups["body"].Value;
                    foreach(var fk in Regex.Matches(body,@"FOREIGN KEY\s*\((?<child>[^)]+)\)\s*REFERENCES `?(?<parent>\w+)`?\s*\((?<principal>[^)]+)\)(?:\s+ON DELETE (?<deletion>CASCADE|RESTRICT|SET NULL|NO ACTION))?",RegexOptions.IgnoreCase).Cast<Match>())
                    {supplementalFk++;var deletion=fk.Groups["deletion"].Success?fk.Groups["deletion"].Value.ToUpperInvariant():"RESTRICT";if(!HasFk(table,Cols(fk.Groups["child"].Value),fk.Groups["parent"].Value,Cols(fk.Groups["principal"].Value),deletion))supplementalIssues.Add(file+":"+table+":foreign-key");}
                    foreach(var index in Regex.Matches(body,@"UNIQUE KEY\s+`?\w+`?\s*\((?<columns>[^)]+)\)",RegexOptions.IgnoreCase).Cast<Match>())
                    {supplementalUnique++;if(!HasUnique(table,Cols(index.Groups["columns"].Value)))supplementalIssues.Add(file+":"+table+":unique-key");}
                }
            }
            foreach(var e in expectedColumns.Values)
            {
                var actual=columns.SingleOrDefault(c=>Same(c["table_name"],e.Table)&&Same(c["column_name"],e.Column));
                if(actual is null)supplementalIssues.Add(e.Table+"."+e.Column+":missing");
                else if(Normalize(actual["column_type"])!=Normalize(e.Type)||(actual["is_nullable"]=="YES")!=e.Nullable)supplementalIssues.Add(e.Table+"."+e.Column+":type-or-nullability");
            }
            var review=new{Scope="OFFLINE_REVIEW_OF_CAPTURED_METADATA_NO_DATABASE_CONNECTION",EfPrimaryKeysCompared=efPk,EfForeignKeysCompared=efFk,EfUniqueIndexesCompared=efUnique,EfIssues=modelIssues,SupplementalColumnsCompared=expectedColumns.Count,SupplementalForeignKeysCompared=supplementalFk,SupplementalUniqueKeysCompared=supplementalUnique,SupplementalIssues=supplementalIssues,TriggerDefinitions="NOT_VERIFIED",ModelConnectionStayedClosed=true,DatabaseConnectionsAttempted=0};
            using var stream=new FileStream(Path.Combine(directory,"captured-source-review.json"),FileMode.CreateNew,FileAccess.Write,FileShare.None);JsonSerializer.Serialize(stream,review,new JsonSerializerOptions{WriteIndented=true});stream.Flush(true);
            Console.WriteLine("Captured source review saved; no database connection.");return modelIssues.Count+supplementalIssues.Count==0?0:3;
        }
        catch(Exception e){Console.Error.WriteLine("Captured review blocked: "+e.GetType().Name);return 2;}
    }
}
