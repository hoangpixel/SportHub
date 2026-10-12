using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services.Interfaces;

public interface ISupportChatService
{
    //Customer
    Task<ConversationDto> CreateConversationAsync(
        int customerId
    );
    Task<List<ConversationDto>> GetCustomerConversationsAsync(
        int customerId
    );
    Task<PagedResponse<MessageDto>> GetMessagesAsync(
        int conversationId,
        int userId,
        int page,
        int pageSize
    );
    Task<MessageDto> SendMessageAsync(
        int conversationId,
        int userId,
        string content
    );
    
    //Staff
    Task AssignStaffAsync(
        int conversationId,
        int staffId
    );
    Task UpdateStatusAsync(
        int conversationId,
        ConversationStatus status
    );
    Task<List<ConversationDto>> GetUnassignedConversationsAsync();
    Task<List<ConversationDto>> GetAssignedConversationsAsync(
        int staffId
    );
}