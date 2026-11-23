using SportHub.StageA.ReadOnly;
using Xunit;

namespace SportHub.API.Tests;

public sealed class StageAReadOnlyAdmissionTests
{
    private static Dictionary<string,string?> Config()=>new(){{"Host","localhost"},{"Port","3306"},{"Database",StageAReadOnlyPolicy.Database},{"Username",StageAReadOnlyPolicy.Username},{"Password","synthetic-only"}};
    private static string Grant(string privilege,string scope="`sporthub_rs_e2e_phase143b`.*")=>$"GRANT {privilege} ON {scope} TO `sporthub_stagea_ro`@`localhost`";
    [Fact] public async Task OnlyExactOwnerApprovedTargetCanInvokeConnectionFactory()
    {
        var opens=0;await StageAReadOnlyPolicy.AdmitAsync(Config(),()=>{opens++;return Task.CompletedTask;});Assert.Equal(1,opens);
        foreach(var pair in new[]{("Host","remote"),("Port","3307"),("Database","sporthub"),("Database","sporthub_rs_e2e"),("Username","root"),("Password","")})
        {var config=Config();config[pair.Item1]=pair.Item2;await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.AdmitAsync(config,()=>{opens++;return Task.CompletedTask;}));}
        Assert.Equal(1,opens);
    }
    [Fact] public void ExactReadOnlyGrantsAndNoRolesAreAccepted()
    {
        StageAReadOnlyPolicy.ValidateGrants([Grant("USAGE","*.*"),Grant("SELECT, SHOW VIEW")]);
        StageAReadOnlyPolicy.ValidateIdentity(StageAReadOnlyPolicy.Database,"sporthub_stagea_ro@localhost","NONE","",true);
    }
    [Theory][InlineData("INSERT")][InlineData("UPDATE")][InlineData("DELETE")][InlineData("TRIGGER")][InlineData("CREATE")][InlineData("EXECUTE")][InlineData("ALL PRIVILEGES")][InlineData("LOCK TABLES")]
    public void WriteAdminOrUnknownPrivilegesAreRejected(string privilege)=>Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateGrants([Grant("SELECT"),Grant(privilege)]));
    [Fact] public void GlobalSelectOtherSchemaRoleAndGrantOptionAreRejected()
    {
        foreach(var grant in new[]{Grant("SELECT","*.*"),Grant("SELECT","`sporthub`.*"),"GRANT `writer`@`localhost` TO `sporthub_stagea_ro`@`localhost`",Grant("SELECT")+" WITH GRANT OPTION"})
            Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateGrants([Grant("SELECT"),grant]));
        Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateGrants([]));
    }
    [Fact] public void ReadOnlySessionCannotSubstituteForPrincipalOrRoleProof()
    {
        Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateIdentity(StageAReadOnlyPolicy.Database,"root@localhost","NONE","",true));
        Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateIdentity(StageAReadOnlyPolicy.Database,"sporthub_stagea_ro@localhost","writer@localhost","",true));
        Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateIdentity(StageAReadOnlyPolicy.Database,"sporthub_stagea_ro@localhost","NONE","writer@localhost",true));
        Assert.Throws<UnauthorizedAccessException>(()=>StageAReadOnlyPolicy.ValidateIdentity(StageAReadOnlyPolicy.Database,"sporthub_stagea_ro@localhost","NONE","",false));
    }
}
