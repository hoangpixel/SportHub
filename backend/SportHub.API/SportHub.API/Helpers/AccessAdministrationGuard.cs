using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Role;
using SportHub.API.DTOs.User;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;

namespace SportHub.API.Helpers;

// Access administration checks current DB grants as well as JWT policy claims.
// This filter never creates or changes an assignment itself.
public sealed class AccessAdministrationGuard(AppDbContext db) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext action, ActionExecutionDelegate next)
    {
        var user = action.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true
            || !int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)
            || actor <= 0)
        {
            action.Result = new UnauthorizedResult();
            return;
        }
        var token = action.HttpContext.RequestAborted;
        var writing = HttpMethods.IsPost(action.HttpContext.Request.Method)
            || HttpMethods.IsPut(action.HttpContext.Request.Method)
            || HttpMethods.IsDelete(action.HttpContext.Request.Method)
            || HttpMethods.IsPatch(action.HttpContext.Request.Method);
        if (writing
            && db.Database.IsRelational()
            && (db.Database.CurrentTransaction != null
            || db.ChangeTracker.HasChanges()))
        {
            throw new InvalidOperationException("Access updates require a clean unit of work.");
        }
        await using var boundary = writing
            && db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token) : null;
        var grants = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == actor && u.Status == UserStatus.Active)
            .SelectMany(u => u.UserRoles.SelectMany(ur => ur.Role.RolePermissions.Select(rp => rp.Permission.Name)))
            .Distinct()
            .ToListAsync(token);
        bool Has(string permission) => user.HasClaim("permission", permission) && grants.Contains(permission);
        var descriptor = action.ActionDescriptor as ControllerActionDescriptor;
        var policies = descriptor?.MethodInfo.GetCustomAttributes<AuthorizeAttribute>()
            .Select(a => a.Policy)
            .Where(p => p != null)
            .ToArray();
        if (policies is not { Length: > 0 } || policies.Any(p => !Has(p!)))
        {
            action.Result = new ForbidResult();
            return;
        }
        var target = action.ActionArguments.TryGetValue("id", out var id) && id is int value ? value : 0;
        action.ActionArguments.TryGetValue("request", out var request);
        if (request is UpdateUserRolesRequest || request is AdminUpdateUserRequest { Roles: not null })
        {
            if (target == actor || !Has(Permissions.UpdateUserRoles))
            {
                action.Result = new ForbidResult();
                return;
            }
        }
        if (request is AdminCreateUserRequest create && create.Roles is not null
            &&
            (create.Roles.Count != 1
                || !string.Equals(
                create.Roles[0]?.Trim(),
                "USER",
                StringComparison.OrdinalIgnoreCase))
            && !Has(Permissions.UpdateUserRoles))
        {
            action.Result = new ForbidResult();
            return;
        }
        if ((request is AdminCreateUserRequest c
            && !string.Equals(
            c.Status?.Trim(),
            "ACTIVE",
            StringComparison.OrdinalIgnoreCase)
            ||
            request is AdminUpdateUserRequest { Status: not null })
            && !Has(Permissions.UpdateUserStatus))
        {
            action.Result = new ForbidResult();
            return;
        }
        if (boundary != null)
        {
            var required = policies.Select(p => p!).ToHashSet();
            if (request is UpdateUserRolesRequest
                || request is AdminUpdateUserRequest { Roles: not null }
                || request is AdminCreateUserRequest createUser
                && createUser.Roles?.Any(r => r?.Trim().ToUpperInvariant() != "USER") == true)
            {
                required.Add(Permissions.UpdateUserRoles);
            }
            if (request is AdminUpdateUserRequest { Status: not null }
                || request is AdminCreateUserRequest createStatus
                && !string.Equals(
                createStatus.Status?.Trim(),
                "ACTIVE",
                StringComparison.OrdinalIgnoreCase))
            {
                required.Add(Permissions.UpdateUserStatus);
            }
            foreach (var permission in required)
            {
                if (!await SeasonFinalizationAuthorization.LockAsync(db, actor, permission, token))
                {
                    action.Result = new ForbidResult();
                    return;
                }
            }
            if (target > 0)
            {
                var table = descriptor!.ControllerTypeInfo.AsType() == typeof(Controllers.AdminRolesController) ? "Roles" : "Users";
                await using var targetLock = new MatchIntegrationRepository(db).Command($"SELECT Id FROM {table} WHERE Id=@id FOR UPDATE", ("@id", target));
                await targetLock.ExecuteScalarAsync(token);
            }
        }
        if (request is UpdateRolePermissionsRequest roleUpdate
            && await db.UserRoles.AnyAsync(ur => ur.UserId == actor
            && ur.RoleId == target, token))
        {
            var existing = await db.RolePermissions
                .Where(rp => rp.RoleId == target)
                .Select(rp => rp.Permission.Name)
                .ToListAsync(token);
            if (roleUpdate.Permissions?.Any(p => p is not null
                && !existing.Contains(p.Trim().ToUpperInvariant())) == true)
            {
                action.Result = new ForbidResult();
                return;
            }
        }
        if (request is UpdateUserRolesRequest { ExpectedRoles: not null } roleAssignment)
        {
            var current = await db.UserRoles
                .Where(ur => ur.UserId == target)
                .Select(ur => ur.Role.Name)
                .ToListAsync(token);
            if (!RequestValidation.Names(roleAssignment.ExpectedRoles, allowEmpty: true).ToHashSet().SetEquals(current))
            {
                action.Result = new ConflictObjectResult(new
                {
                    message = "Vai trò của tài khoản đã thay đổi. Hãy tải lại trước khi lưu."
                });
                return;
            }
        }
        var executed = await next();
        if (boundary != null
            && executed.Exception == null
            && executed.Result is not ForbidResult
            && executed.Result is not UnauthorizedResult
            &&
            (executed.Result is not Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult status
                || (status.StatusCode ?? 200) < 400))
        {
            await boundary.CommitAsync(token);
        }
    }
}
