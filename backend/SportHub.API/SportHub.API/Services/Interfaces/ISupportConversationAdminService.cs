using SportHub.API.DTOs.Support;

namespace SportHub.API.Services.Interfaces;

public interface ISupportConversationAdminService
{
    Task<SupportConversationResponse> AssignAsync(
        int conversationId,
        AssignSupportConversationRequest request,
        CancellationToken token = default);
    Task<SupportConversationResponse> ClaimAsync(
        int conversationId,
        ClaimSupportConversationRequest request,
        CancellationToken token = default);
    Task<SupportConversationResponse> ChangeStatusAsync(
        int conversationId,
        UpdateSupportConversationStatusRequest request,
        CancellationToken token = default);
}
