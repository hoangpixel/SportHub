using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SportHub.API.Entities;

internal static class ModelContractChecks
{
    public static void AssertScopedModel(IModel model)
    {
        var lengths = new[]
        {
            (typeof(User), "Username",100), (typeof(User), "Email",150), (typeof(User), "PasswordHash",255),
            (typeof(UserProfile), "FullName",150), (typeof(UserProfile), "Phone",20), (typeof(UserProfile), "Gender",20),
            (typeof(UserProfile), "AvatarUrl",500), (typeof(UserProfile), "Address",255), (typeof(UserProfile), "City",100),
            (typeof(Role), "Name",50), (typeof(Role), "Description",255),
            (typeof(Permission), "Name",100), (typeof(Permission), "Description",255),
            (typeof(Sport), "Name",100), (typeof(Sport), "IconUrl",500), (typeof(Sport), "Status",30)
        };
        foreach (var (type,name,length) in lengths)
            Require(model.FindEntityType(type)!.FindProperty(name)!.GetMaxLength()==length, $"DBML bound mismatch: {type.Name}.{name}");
        foreach (var type in new[] { typeof(User),typeof(UserProfile),typeof(Role),typeof(Permission),typeof(UserRole),typeof(RolePermission),typeof(Sport) })
            Require(model.FindEntityType(type)!.FindPrimaryKey()!.Properties.Single().Name=="Id", $"Missing PK: {type.Name}");
        Require(!model.FindEntityType(typeof(User))!.FindProperty("Username")!.IsNullable,"Username must be required.");
        Require(model.FindEntityType(typeof(UserProfile))!.FindProperty("Phone")!.IsNullable,"Phone must remain optional.");
        Require(model.FindEntityType(typeof(UserProfile))!.GetForeignKeys().Single().IsUnique,"Profile must remain one-to-one.");
        foreach (var type in new[] { typeof(UserRole), typeof(RolePermission) })
        {
            var entity=model.FindEntityType(type)!;
            Require(entity.GetIndexes().Any(i=>i.IsUnique && i.Properties.Count==2),$"Missing unique pair: {type.Name}");
            Require(entity.GetForeignKeys().Count()==2,$"Missing junction FK: {type.Name}");
            Require(entity.GetForeignKeys().All(f=>f.DeleteBehavior==DeleteBehavior.Cascade),$"Unexpected junction delete behavior: {type.Name}");
        }
    }

    private static void Require(bool condition,string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
    }
}
