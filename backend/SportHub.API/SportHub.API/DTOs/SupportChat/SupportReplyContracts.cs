using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Support;

public sealed class ReopenSupportConversationRequest
{
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
}
public sealed record SupportReplyResponse(
    SupportMessageResponse Message,
    SupportConversationResponse Conversation);

// Mutation response only. GET MessageDto remains unchanged.
public sealed record SupportLegacyReplyResponse(int Id, int ConversationId, int SenderId, string SenderName,
    string? SenderAvatar, string SenderRole, string Content, DateTime SentAt, bool IsDeleted, long Version)
{
    public static SupportLegacyReplyResponse From(SupportReplyResponse result) => new(result.Message.Id,
        result.Message.ConversationId, result.Message.Sender.Id, result.Message.Sender.Username,
        null, "", result.Message.Content, result.Message.SentAt, false, result.Conversation.Version);
}
