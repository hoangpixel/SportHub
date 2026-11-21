namespace SportHub.RankSeasons.Phase11.Verify;

public sealed record SchemaTable(string Schema,string Name);
public sealed record SchemaColumn(string Name,string Type);
public sealed record SchemaTableInfo(SchemaTable Key,string Engine,string[] PrimaryKey,SchemaColumn[] Columns);
public sealed record SchemaForeignKey(string Name,SchemaTable Child,SchemaTable Parent,string[] Columns,string[] ReferencedColumns,int[] Ordinals);
public sealed record SchemaTrigger(string Name,SchemaTable Table,string Hash);
public sealed record ReviewedTrigger(string Name,SchemaTable Table,string Hash,SchemaTable[] SideEffectScope);
public sealed record SchemaEvidence(SchemaTableInfo[] Tables,SchemaForeignKey[] ForeignKeys,SchemaTrigger[] Triggers,bool MetadataComplete);
public sealed record ReviewedSchemaPolicy(string ReviewId,string SchemaHash,SchemaTable[] Tables,ReviewedTrigger[] Triggers)
{
    public void Validate(SchemaEvidence evidence,string actualHash)
    {
        HarnessSchema.Validate(evidence);
        if(string.IsNullOrWhiteSpace(ReviewId)||!HarnessJournalState.Hex(SchemaHash)||SchemaHash!=actualHash||Tables is null||Triggers is null||
           !Tables.OrderBy(t=>t.Name,StringComparer.Ordinal).SequenceEqual(evidence.Tables.Select(t=>t.Key).OrderBy(t=>t.Name,StringComparer.Ordinal))||Tables.Distinct().Count()!=Tables.Length)
            throw new InvalidDataException("Reviewed schema inventory/hash required before cleanup.");
        if(Triggers.Length!=evidence.Triggers.Length||Triggers.Select(t=>t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Triggers.Length||
            Triggers.Any(t=>t.SideEffectScope is null||t.SideEffectScope.Any(k=>!Tables.Contains(k))||!evidence.Triggers.Contains(new(t.Name,t.Table,t.Hash))))
            throw new InvalidDataException("Unknown trigger or unreviewed side-effect scope.");
    }
}
public static class HarnessSchema
{
    public static void Validate(SchemaEvidence e)
    {
        if(!e.MetadataComplete||e.Tables is null||e.Tables.Length==0||e.ForeignKeys is null||e.Triggers is null)throw new InvalidDataException("Incomplete schema visibility.");
        if(e.Tables.Any(t=>t.Key.Schema!=E2EFixtureOwnership.Database||string.IsNullOrWhiteSpace(t.Key.Name)||t.Engine!="InnoDB"||t.PrimaryKey is null||t.PrimaryKey.Length==0||t.Columns is null||t.PrimaryKey.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=t.PrimaryKey.Length||t.Columns.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=t.Columns.Length||t.PrimaryKey.Any(c=>!t.Columns.Any(v=>v.Name==c)))||
            e.Tables.Select(t=>t.Key.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=e.Tables.Length)
            throw new InvalidDataException("Nontransactional, cross-schema, ambiguous or incomplete table identity.");
        foreach(var fk in e.ForeignKeys)
        {
            var child=e.Tables.SingleOrDefault(t=>t.Key==fk.Child);var parent=e.Tables.SingleOrDefault(t=>t.Key==fk.Parent);
            if(child is null||parent is null||fk.Columns.Length==0||fk.Columns.Length!=fk.ReferencedColumns.Length||fk.Columns.Length!=fk.Ordinals.Length||
                !fk.Ordinals.SequenceEqual(Enumerable.Range(1,fk.Columns.Length))||fk.Columns.Distinct().Count()!=fk.Columns.Length||fk.ReferencedColumns.Distinct().Count()!=fk.ReferencedColumns.Length)
                throw new InvalidDataException("Unsupported/missing schema-qualified FK metadata.");
            for(var i=0;i<fk.Columns.Length;i++)
            {
                var c=child.Columns.SingleOrDefault(c=>c.Name==fk.Columns[i]);var p=parent.Columns.SingleOrDefault(c=>c.Name==fk.ReferencedColumns[i]);
                // Integer FKs only until actual collation-aware value resolution is reviewed/tested.
                if(c is null||p is null||c.Type!=p.Type||c.Type is not ("int" or "bigint" or "smallint" or "tinyint" or "mediumint"))throw new InvalidDataException("Unsupported FK value/collation semantics.");
            }
        }
        if(e.ForeignKeys.Select(f=>(f.Child,f.Name)).Distinct().Count()!=e.ForeignKeys.Length||e.Triggers.Any(t=>!e.Tables.Any(v=>v.Key==t.Table)||!HarnessJournalState.Hex(t.Hash)))throw new InvalidDataException("Incomplete trigger/FK identity.");
    }
    public static IReadOnlyList<FixtureRow> Rows(SchemaEvidence e,IReadOnlyDictionary<SchemaTable,List<Dictionary<string,string?>>> data)
    {
        Validate(e);
        if(data.Count!=e.Tables.Length||e.Tables.Any(t=>!data.ContainsKey(t.Key)))throw new InvalidDataException("Missing dependency table data.");
        FixtureKey Key(SchemaTable table,Dictionary<string,string?> v)
        {
            var pk=e.Tables.Single(t=>t.Key==table).PrimaryKey;
            if(pk.Any(c=>!v.ContainsKey(c)||v[c] is null))throw new InvalidDataException("Incomplete exact primary key.");
            return new(table.Name,System.Text.Json.JsonSerializer.Serialize(pk.Select(c=>v[c]).ToArray()),table.Schema);
        }
        var rows=new List<FixtureRow>();
        foreach(var table in e.Tables)foreach(var v in data[table.Key])
        {
            var parents=new List<FixtureKey>();
            foreach(var fk in e.ForeignKeys.Where(f=>f.Child==table.Key))
            {
                if(fk.Columns.Any(c=>!v.ContainsKey(c)))throw new InvalidDataException("Missing FK value.");
                if(fk.Columns.Any(c=>v[c] is null))continue;
                var matches=data[fk.Parent].Where(p=>fk.ReferencedColumns.All(p.ContainsKey)&&fk.Columns.Select((c,i)=>v[c]==p[fk.ReferencedColumns[i]]).All(b=>b)).ToArray();
                if(matches.Length!=1)throw new InvalidDataException("Unresolved or ambiguous qualified foreign parent.");
                parents.Add(Key(fk.Parent,matches[0]));
            }
            rows.Add(new(Key(table.Key,v),v,parents.Distinct().ToArray()));
        }
        if(rows.Select(r=>r.Key).Distinct().Count()!=rows.Count)throw new InvalidDataException("Duplicate row identity.");
        return rows;
    }
}
