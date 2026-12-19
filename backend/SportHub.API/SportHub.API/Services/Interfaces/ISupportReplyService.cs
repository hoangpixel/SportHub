using SportHub.API.DTOs.Support;

namespace SportHub.API.Services.Interfaces;

public interface ISupportReplyService
{
    Task<SupportReplyResponse> ReplyAsync(
        int conversationId,
        SendSupportMessageRequest request,
        CancellationToken token = default);
    Task<SupportConversationResponse> ReopenAsync(
        int conversationId,
        ReopenSupportConversationRequest request,
        CancellationToken token = default);
}
