using SportHub.API.DTOs.Support;

namespace SportHub.API.Services.Interfaces;

public interface ISupportCreationService
{
    Task<SupportConversationResponse> CreateCustomerAsync(
        CreateSupportConversationRequest request,
        CancellationToken token = default);
    Task<SupportConversationResponse> CreateOperatorAsync(
        CreateStaffSupportConversationRequest request,
        CancellationToken token = default);
}
