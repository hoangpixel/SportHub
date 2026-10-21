using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public class SupportChatService : ISupportChatService
{
    private readonly IConversationRepository _conversationRepository;
    private readonly IMessageRepository _messageRepository;
    private readonly IUserRepository _userRepository;

    public SupportChatService(
        IConversationRepository conversationRepository,
        IMessageRepository messageRepository,
        IUserRepository userRepository)
    {
        _conversationRepository = conversationRepository;
        _messageRepository = messageRepository;
        _userRepository = userRepository;
    }

    // =========================
    // CUSTOMER
    // =========================

    public async Task<ConversationDto> CreateConversationAsync(int customerId)
    {
        var now = DateTime.UtcNow;

        var conversation = new Conversation
        {
            CustomerId = customerId,
            AssignedStaffId = null,
            Status = ConversationStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        await _conversationRepository.AddAsync(conversation);

        // Tải lại kèm Customer để lấy CustomerName.
        var savedConversation =
            await _conversationRepository.GetByIdWithCustomerAsync(
                conversation.Id);

        return MapConversationToDto(savedConversation!);
    }

    public async Task<List<ConversationDto>> GetCustomerConversationsAsync(
        int customerId)
    {
        var conversations =
            await _conversationRepository.GetByCustomerIdAsync(customerId);

        return conversations.Select(c => new ConversationDto
        {
            Id = c.Id,
            Status = c.Status,
            AssignedStaffId = c.AssignedStaffId,
            CreatedAt = c.CreatedAt,
            UpdatedAt = c.UpdatedAt
        }).ToList();
    }

    public async Task<PagedResponse<MessageDto>> GetMessagesAsync(
        int conversationId,
        int userId,
        int page = 1,
        int pageSize = 20)
    {
        if (page < 1)
            throw new ArgumentOutOfRangeException(
                nameof(page), "Page must be greater than 0.");

        if (pageSize < 1)
            throw new ArgumentOutOfRangeException(
                nameof(pageSize), "Page size must be greater than 0.");

        pageSize = Math.Min(pageSize, 100);

        var conversation =
            await _conversationRepository.GetByIdAsync(conversationId);

        if (conversation is null)
            throw new KeyNotFoundException("Conversation not found.");

        if (conversation.CustomerId != userId &&
            conversation.AssignedStaffId != userId)
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to access this conversation.");
        }

        var totalCount =
            await _messageRepository.CountByConversationIdAsync(
                conversationId);

        var messages =
            await _messageRepository.GetPageByConversationIdAsync(
                conversationId, page, pageSize);

        messages.Reverse();

        return new PagedResponse<MessageDto>
        {
            Items = messages.Select(MapMessageToDto).ToList(),
            Page = page,
            Size = pageSize,
            TotalItems = totalCount,
            TotalPages = (int)Math.Ceiling(
                (double)totalCount / pageSize)
        };
    }

    public async Task<MessageDto> SendMessageAsync(
        int conversationId,
        int userId,
        string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException(
                "Message content cannot be empty.");

        var conversation = await _conversationRepository.GetByIdAsync(conversationId);

        if (conversation == null)
            throw new KeyNotFoundException(
                "Conversation not found.");

        // Customer hoặc staff được assign mới được gửi
        if (conversation.CustomerId != userId &&
            conversation.AssignedStaffId != userId)
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to send messages in this conversation.");
        }

        var message = new Message
        {
            ConversationId = conversationId,
            SenderId = userId,
            Content = content.Trim(),
            SentAt = DateTime.UtcNow
        };

        await _messageRepository.AddAsync(message);

        conversation.UpdatedAt = DateTime.UtcNow;

        await _conversationRepository.SaveChangesAsync();

        // Load Sender để tạo MessageDto
        var sender = await _userRepository.GetByIdAsync(userId);
        message.Sender = sender;

        return MapMessageToDto(message);
    }

    // =========================
    // STAFF
    // =========================

    public async Task AssignStaffAsync(int conversationId, int staffId)
    {
        var conversation =
            await _conversationRepository.GetByIdAsync(conversationId);

        if (conversation is null)
            throw new KeyNotFoundException("Conversation not found.");

        var staff = await _userRepository.GetByIdAsync(staffId);

        if (staff is null)
            throw new KeyNotFoundException("Staff not found.");

        // Nên kiểm tra thêm staff có role Staff/Admin
        // bằng hệ thống phân quyền hiện tại của SportHub.

        conversation.AssignedStaffId = staffId;
        conversation.Status = ConversationStatus.InProgress;
        conversation.UpdatedAt = DateTime.UtcNow;

        await _conversationRepository.SaveChangesAsync();
    }

    public async Task UpdateStatusAsync(
        int conversationId,
        ConversationStatus status)
    {
        var conversation = await _conversationRepository.GetByIdAsync(conversationId);

        if (conversation == null)
            throw new KeyNotFoundException(
                "Conversation not found.");

        conversation.Status = status;
        conversation.UpdatedAt = DateTime.UtcNow;

        await _conversationRepository.SaveChangesAsync();
    }

    public async Task<List<ConversationDto>> GetUnassignedConversationsAsync()
    {
        var conversations =
            await _conversationRepository.GetUnassignedAsync();

        return conversations.Select(MapConversationToDto).ToList();
    }

    public async Task<List<ConversationDto>> GetAssignedConversationsAsync(
        int staffId)
    {
        var conversations =
            await _conversationRepository.GetByAssignedStaffIdAsync(staffId);

        return conversations.Select(MapConversationToDto).ToList();
    }

    // =========================
    // MAPPING
    // =========================

    private static ConversationDto MapConversationToDto(
        Conversation conversation)
    {
        return new ConversationDto
        {
            Id = conversation.Id,

            CustomerId = conversation.CustomerId,
            CustomerName = conversation.Customer?.Username,

            AssignedStaffId = conversation.AssignedStaffId,
            AssignedStaffName =
                conversation.AssignedStaff?.Username,

            Status = conversation.Status,

            CreatedAt = conversation.CreatedAt,
            UpdatedAt = conversation.UpdatedAt
        };
    }

    private static MessageDto MapMessageToDto(
        Message message)
    {
        return new MessageDto
        {
            Id = message.Id,
            ConversationId = message.ConversationId,

            SenderId = message.SenderId,
            SenderName = message.Sender?.Username ?? string.Empty,

            Content = message.Content,
            SentAt = message.SentAt,
            IsDeleted = message.IsDeleted
        };
    }
}