using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.SchemaUpgrade;

// Only this explicitly invoked deployment tool installs the verified adoption path.
// The API and ordinary dotnet ef update retain the immutable fresh-schema guard.
internal sealed class VerifiedUpgradeContext(DbContextOptions<AppDbContext> options, SchemaProof proof) : AppDbContext(options)
{
    internal SchemaProof Proof { get; } = proof;
}

internal sealed class VerifiedMigrationsAssembly(ICurrentDbContext current) : IMigrationsAssembly
{
    public Assembly Assembly => typeof(AppDbContext).Assembly;
    public IReadOnlyDictionary<string, TypeInfo> Migrations { get; } = typeof(AppDbContext).Assembly.DefinedTypes
        .Where(t => t.IsSubclassOf(typeof(Migration)) && t.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(AppDbContext))
        .Where(t => t.GetCustomAttribute<MigrationAttribute>() != null)
        .OrderBy(t => t.GetCustomAttribute<MigrationAttribute>()!.Id)
        .ToDictionary(t => t.GetCustomAttribute<MigrationAttribute>()!.Id, t => t);
    public ModelSnapshot? ModelSnapshot { get; } = (ModelSnapshot?)Activator.CreateInstance(typeof(AppDbContext).Assembly.DefinedTypes
        .Single(t => t.IsSubclassOf(typeof(ModelSnapshot)) && t.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(AppDbContext)).AsType(), nonPublic: true);
    public string? FindMigrationId(string nameOrId) => Migrations.Keys.SingleOrDefault(id => id.Equals(nameOrId, StringComparison.OrdinalIgnoreCase)
        || id[15..].Equals(nameOrId, StringComparison.OrdinalIgnoreCase));
    public Migration CreateMigration(TypeInfo migrationClass, string activeProvider)
    {
        Migration result = migrationClass.GetCustomAttribute<MigrationAttribute>()!.Id == SchemaProof.MigrationId
            && current.Context is VerifiedUpgradeContext verified
            ? new VerifiedSchemaAdoption(verified.Proof)
            : (Migration)Activator.CreateInstance(migrationClass.AsType())!;
        result.ActiveProvider = activeProvider;
        return result;
    }
}

[Migration(SchemaProof.MigrationId)]
[DbContext(typeof(AppDbContext))]
internal sealed class VerifiedSchemaAdoption(SchemaProof proof) : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        // Recheck every catalog row, including definitions, on the actual migration
        // connection before EF is allowed to record the adoption in its own history.
        foreach (var sql in proof.Guards) builder.Sql(sql);
    }
    protected override void Down(MigrationBuilder builder) => throw new NotSupportedException("Verified adoption is forward-only.");
}

internal sealed class SchemaProof
{
    internal const string MigrationId = "20261119120000_ManageSupplementalRankedSchema";
    internal IReadOnlyList<string> Guards { get; }
    private SchemaProof(IReadOnlyList<string> guards) => Guards = guards;
    internal static SchemaProof Verify(SchemaSnapshot expected, SchemaSnapshot actual)
    {
        if (expected.Fingerprint != actual.Fingerprint) throw new InvalidOperationException("Supplemental schema is not exactly equivalent to the clean reference.");
        return new(expected.Guards());
    }
}
