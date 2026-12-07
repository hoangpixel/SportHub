using Microsoft.EntityFrameworkCore;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

// Pure expression composition, also usable for offline provider translation verification.
public static class SupportReadQueries
{
    public static int Offset(int page, int size)
    {
        if (page < 0 || size is < 1 or > 100)
        {
            throw new ArgumentException("Invalid Support pagination.");
        }
        var offset = (long)page * size;
        if (offset > int.MaxValue)
        {
            throw new ArgumentException("Invalid Support pagination.");
        }
        return (int)offset;
    }
    public static IQueryable<User> Keyword(IQueryable<User> query, string? keyword)
    {
        var term = (keyword ?? "").Trim().ToLowerInvariant();
        if (term.Length > 100)
        {
            throw new ArgumentException("Invalid Support keyword.");
        }
        var pattern = "%" + term.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
        return query.Where(u => EF.Functions.Like(u.Username.ToLower(), pattern, "!") ||
            EF.Functions.Like(u.Email.ToLower(), pattern, "!")
            ||
            (u.Profile != null
                && u.Profile.FullName != null
                && EF.Functions.Like(
                u.Profile.FullName.ToLower(),
                pattern,
                "!")));
    }
    public static IQueryable<Conversation> Status(
        IQueryable<Conversation> query,
        string? status) => status switch
        {
            null => query,
            "OPEN" => query.Where(c => c.Status == ConversationStatus.Pending || c.Status == ConversationStatus.InProgress),
            "RESOLVED" => query.Where(c => c.Status == ConversationStatus.Resolved),
            "CLOSED" => query.Where(c => c.Status == ConversationStatus.Closed),
            _ => throw new ArgumentException("Invalid Support status.")
        };
    public static IOrderedQueryable<Conversation> Ordered(IQueryable<Conversation> query) =>
        query.OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id);
    public static IQueryable<SupportUserSummary> Users(IQueryable<User> query) =>
        query.Select(u =>
        new SupportUserSummary(
            u.Id,
            u.Username,
            u.Profile == null ? null : u.Profile.FullName,
            u.Profile == null ? null : u.Profile.AvatarUrl,
            u.UserRoles
                .OrderBy(r => r.Role.Name)
                .Select(r => r.Role.Name)
                .ToList()));
    public static IQueryable<SupportConversationResponse> Conversations(IQueryable<Conversation> query) =>
        query.Select(c =>
        new SupportConversationResponse(
            c.Id,
            new SupportUserSummary(
                c.CustomerId,
                c.Customer!.Username,
                c.Customer.Profile == null ? null : c.Customer.Profile.FullName,
                c.Customer.Profile == null ? null : c.Customer.Profile.AvatarUrl,
                c.Customer.UserRoles
                    .OrderBy(r => r.Role.Name)
                    .Select(r => r.Role.Name)
                    .ToList()),
            c.AssignedStaff == null ? null : new SupportUserSummary(c.AssignedStaff.Id, c.AssignedStaff.Username,
                c.AssignedStaff.Profile == null ? null : c.AssignedStaff.Profile.FullName,
                c.AssignedStaff.Profile == null ? null : c.AssignedStaff.Profile.AvatarUrl,
                c.AssignedStaff.UserRoles.OrderBy(r => r.Role.Name).Select(r => r.Role.Name).ToList()),
            c.Subject,
            c.Status == ConversationStatus.Pending || c.Status == ConversationStatus.InProgress ? "OPEN" :
                c.Status == ConversationStatus.Resolved ? "RESOLVED" : "CLOSED",
            c.VenueId,
            c.TournamentId,
            c.InitiatedByUserId,
            c.CreatedAt,
            c.UpdatedAt,
            c.LastMessageAt,
            c.AssignedAt,
            c.ResolvedAt,
            c.ClosedAt,
            c.Version));
    public static IQueryable<SupportMessageResponse> Messages(IQueryable<Message> query) =>
        query.Select(m =>
        new SupportMessageResponse(
            m.Id,
            m.ConversationId,
            new SupportUserSummary(
                m.SenderId,
                m.Sender!.Username,
                m.Sender.Profile == null ? null : m.Sender.Profile.FullName,
                m.Sender.Profile == null ? null : m.Sender.Profile.AvatarUrl,
                m.Sender.UserRoles
                    .OrderBy(r => r.Role.Name)
                    .Select(r => r.Role.Name)
                    .ToList()),
            m.Content,
            m.SentAt,
            m.EditedAt));
}
