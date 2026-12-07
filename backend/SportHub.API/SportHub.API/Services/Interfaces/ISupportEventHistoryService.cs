using SportHub.API.DTOs.Support;

namespace SportHub.API.Services.Interfaces;

public interface ISupportEventHistoryService
{
    Task<SupportReadPage<SupportHistoryEventResponse>> ReadAsync(
        int conversationId,
        int page = 0,
        int size = 30,
        CancellationToken token = default);
}
