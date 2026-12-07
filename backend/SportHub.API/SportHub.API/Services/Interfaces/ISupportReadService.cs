using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Support;

namespace SportHub.API.Services.Interfaces;

// No actor IDs accepted: all operations resolve the authenticated, current backend actor.
public interface ISupportReadService
{
    Task<SupportReadPage<SupportConversationResponse>> MyAsync(
        int page,
        int size,
        CancellationToken token = default);
    Task<SupportReadPage<SupportConversationResponse>> InboxAsync(
        string? status,
        int page,
        int size,
        CancellationToken token = default);
    Task<SupportReadPage<SupportUserSummary>> CustomersAsync(
        string? keyword,
        int page,
        int size,
        CancellationToken token = default);
    Task<SupportConversationResponse> DetailAsync(int id, CancellationToken token = default);
    Task<SupportReadPage<SupportMessageResponse>> MessagesAsync(
        int id,
        int page,
        int size,
        CancellationToken token = default);
    Task<List<ConversationDto>> LegacyMyAsync(CancellationToken token = default);
    Task<List<ConversationDto>> LegacyInboxAsync(bool assigned, CancellationToken token = default);
    Task<PagedResponse<MessageDto>> LegacyMessagesAsync(
        int id,
        int page,
        int pageSize,
        CancellationToken token = default);
}
