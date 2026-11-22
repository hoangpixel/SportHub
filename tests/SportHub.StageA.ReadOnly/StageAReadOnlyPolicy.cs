using System.Text.RegularExpressions;

namespace SportHub.StageA.ReadOnly;

public static class StageAReadOnlyPolicy
{
    public const string Database="sporthub_rs_e2e_phase143b",Username="sporthub_stagea_ro";
    public static void ValidateConfiguration(IReadOnlyDictionary<string,string?> values)
    {
        if(values.GetValueOrDefault("Host")!="localhost"||values.GetValueOrDefault("Port")!="3306"||values.GetValueOrDefault("Database")!=Database||
           values.GetValueOrDefault("Username")!=Username||string.IsNullOrWhiteSpace(values.GetValueOrDefault("Password")))
            throw new UnauthorizedAccessException("Stage A exact target/account configuration refused before connection.");
    }
    public static void ValidateIdentity(string? database,string? principal,string? roles,string? mandatoryRoles,bool transactionReadOnly)
    {
        if(database!=Database||principal is null||!Regex.IsMatch(principal,@"^sporthub_stagea_ro@(localhost|127\.0\.0\.1|::1)$",RegexOptions.CultureInvariant)||roles!="NONE"||
            !string.IsNullOrWhiteSpace(mandatoryRoles)||!transactionReadOnly)throw new UnauthorizedAccessException("Stage A principal/roles/transaction identity not proven.");
    }
    public static void ValidateGrants(IEnumerable<string> grants)
    {
        var any=false;var schemaSelect=false;
        foreach(var grant in grants)
        {
            any=true;
            if(grant.Contains("WITH GRANT OPTION",StringComparison.OrdinalIgnoreCase)||grant.Contains("IDENTIFIED",StringComparison.OrdinalIgnoreCase))throw new UnauthorizedAccessException("Unsupported grant metadata.");
            var match=Regex.Match(grant,@"^GRANT (?<priv>.+?) ON (?<scope>.+?) TO ['`]sporthub_stagea_ro['`]@['`](localhost|127\.0\.0\.1|::1)['`]$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(!match.Success)throw new UnauthorizedAccessException("Unknown privileges/role/proxy grants; read-only cannot be proven.");
            var privileges=match.Groups["priv"].Value.Split(',').Select(p=>p.Trim().ToUpperInvariant()).ToArray();var scope=match.Groups["scope"].Value;
            if(scope=="*.*"&&privileges.SequenceEqual(new[]{"USAGE"}))continue;
            if(scope!="`"+Database+"`.*"&&scope!=Database+".*")throw new UnauthorizedAccessException("Out-of-scope grants not accepted.");
            if(privileges.Any(p=>p is not ("SELECT" or "SHOW VIEW")))throw new UnauthorizedAccessException("Write/admin/execute/trigger/unknown privilege refused.");
            schemaSelect|=privileges.Contains("SELECT");
        }
        if(!any||!schemaSelect)throw new UnauthorizedAccessException("Whole-target SELECT grant not proven.");
    }
    public static async Task AdmitAsync(IReadOnlyDictionary<string,string?> values,Func<Task> connect)
    {ValidateConfiguration(values);await connect();}
}
