using SportHub.RankSeasons.Phase11.Verify;
using Xunit;

namespace SportHub.API.Tests;

public sealed class HarnessSchemaSafetyTests
{
    private const string Db=E2EFixtureOwnership.Database;
    private static SchemaTable Table(string name,string schema=Db)=>new(schema,name);
    private static SchemaTableInfo Info(string name,string engine="InnoDB")=>new(Table(name),engine,["id"],[new("id","int"),new("part","int"),new("parentid","int"),new("parentpart","int")]);
    private static SchemaEvidence Evidence()=>new([Info("parents"),Info("children")],[new("fk_child",Table("children"),Table("parents"),["parentid","parentpart"],["id","part"],[1,2])],[],true);
    private static Dictionary<SchemaTable,List<Dictionary<string,string?>>> Data()=>new()
    {
        [Table("parents")]=[new(){{"id","1"},{"part","2"}},new(){{"id","2"},{"part","1"}}],
        [Table("children")]=[new(){{"id","9"},{"parentid","1"},{"parentpart","2"}}]
    };
    [Fact] public void CompositeFkUsesExactQualifiedParentAndColumnOrdinals()
    {
        var rows=HarnessSchema.Rows(Evidence(),Data());var child=Assert.Single(rows,r=>r.Key.Table=="children");var parent=Assert.Single(child.Parents);
        Assert.Equal(Db,parent.Schema);Assert.Equal("parents",parent.Table);Assert.Equal("[\"1\"]",parent.Id);
    }
    [Fact] public void CompositePrimaryKeysPreserveDistinctRowsAndDependencyOrder()
    {
        var e=Evidence() with{Tables=[Info("parents") with{PrimaryKey=["id","part"]},Info("children")]};var data=Data();data[Table("parents")][1]["id"]="1";
        var rows=HarnessSchema.Rows(e,data);var child=rows.Single(r=>r.Key.Table=="children");var parent=rows.Single(r=>r.Key==child.Parents.Single());
        Assert.Equal("[\"1\",\"2\"]",parent.Key.Id);Assert.Equal(3,rows.Select(r=>r.Key).Distinct().Count());
        var owner=new E2EFixtureOwnership();owner.Register(parent,"parent receipt",["id","part"]);owner.Register(child,"child receipt",["id","parentid","parentpart"],parent.Key);
        var plan=owner.Plan(Db,FixtureBaseline.Capture([]),rows);Assert.Equal(new[]{child.Key,parent.Key},plan.DeleteOrder);Assert.Single(plan.ForeignRows);
    }
    [Theory][InlineData("MyISAM")][InlineData("")][InlineData("MEMORY")]
    public void NontransactionalOrUnknownEngineCannotProduceCleanupScope(string engine)
    {var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Rows(e with{Tables=[Info("parents",engine),Info("children")]},Data()));}
    [Fact] public void SameTableInOtherSchemaIsNeverResolvedToLocalParent()
    {
        var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Rows(e with{ForeignKeys=[e.ForeignKeys[0] with{Parent=Table("parents","sporthub")}]},Data()));
    }
    [Fact] public void InboundExternalChildIsRejectedBeforeAnyDeletionPlan()
    {var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{ForeignKeys=[e.ForeignKeys[0] with{Child=Table("children","sporthub_rs_e2e")}]}));}
    [Fact] public void DuplicateTableNamesAcrossSchemasAndCaseDistinctNamesAreRejected()
    {
        var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{Tables=[Info("parents"),Info("Parents"),Info("children")]}));
        Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{Tables=[Info("parents"),Info("parents") with{Key=Table("parents","sporthub")},Info("children")]}));
    }
    [Fact] public void MissingMetadataVisibilityOrKeysFailsClosed()
    {
        var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Rows(e with{MetadataComplete=false},Data()));
        Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{Tables=[Info("parents") with{PrimaryKey=[]},Info("children")]}));
        var data=Data();data.Remove(Table("parents"));Assert.Throws<InvalidDataException>(()=>HarnessSchema.Rows(e,data));
    }
    [Fact] public void IncompleteOrShuffledCompositeFkMetadataIsRefused()
    {
        var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{ForeignKeys=[e.ForeignKeys[0] with{Ordinals=[2,1]}]}));
        Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{ForeignKeys=[e.ForeignKeys[0] with{ReferencedColumns=["id"]}]}));
    }
    [Fact] public void UnresolvedParentOrMissingFkValueCannotDisappearFromDependencyGraph()
    {
        var data=Data();data[Table("parents")].Clear();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Rows(Evidence(),data));
        data=Data();data[Table("children")][0].Remove("parentpart");Assert.Throws<InvalidDataException>(()=>HarnessSchema.Rows(Evidence(),data));
    }
    [Fact] public void UnreviewedStringCollationFkIsUnsupported()
    {
        var e=Evidence();Assert.Throws<InvalidDataException>(()=>HarnessSchema.Validate(e with{Tables=e.Tables.Select(t=>t with{Columns=t.Columns.Select(c=>c with{Type="varchar"}).ToArray()}).ToArray()}));
    }
    [Fact] public void UnknownTriggerAndExternalSideEffectScopeAreNotReviewedByBaselineHash()
    {
        var e=Evidence() with{Triggers=[new("guard",Table("parents"),new string('A',64))]};var policy=new ReviewedSchemaPolicy("synthetic-owner-review",new('B',64),e.Tables.Select(t=>t.Key).ToArray(),[]);
        Assert.Throws<InvalidDataException>(()=>policy.Validate(e,new('B',64)));
        policy=policy with{Triggers=[new("guard",Table("parents"),new('A',64),[Table("elsewhere","sporthub")])]};Assert.Throws<InvalidDataException>(()=>policy.Validate(e,new('B',64)));
        policy=policy with{Triggers=[new("guard",Table("parents"),new('A',64),[Table("parents")])]};policy.Validate(e,new('B',64));
        Assert.Throws<InvalidDataException>(()=>policy.Validate(e,new('C',64)));
    }
    [Fact] public void ForeignChildFromQualifiedMetadataBlocksOwnedParentDeletion()
    {
        var rows=HarnessSchema.Rows(Evidence(),Data());var owner=new E2EFixtureOwnership();var parent=rows.Single(r=>r.Key.Table=="parents"&&r.Key.Id=="[\"1\"]");owner.Register(parent,"acknowledged parent",["id","part"]);
        Assert.Throws<InvalidOperationException>(()=>owner.Plan(Db,FixtureBaseline.Capture([]),rows));Assert.False(owner.Owns(rows.Single(r=>r.Key.Table=="children").Key));
    }
}
