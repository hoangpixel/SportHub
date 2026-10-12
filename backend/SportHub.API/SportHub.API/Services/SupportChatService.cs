using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public class SupportChatService : ISupportChatService
{
    private readonly AppDbContext _context;

    public SupportChatService(AppDbContext context)
    {
        _context = context;
    }

    // =========================
    // CUSTOMER
    // =========================

    public async Task<ConversationDto> CreateConversationAsync(
        int customerId)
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

       _context.Conversations.Add(conversation);

       await _context.SaveChangesAsync();

       await _context.Entry(conversation)
        .Reference(c => c.Customer)
        .LoadAsync();

        return MapConversationToDto(conversation);
    }

    public async Task<List<ConversationDto>> GetCustomerConversationsAsync(
        int customerId)
    {
        var conversations = await _context.Conversations
            .AsNoTracking()
            .Where(c => c.CustomerId == customerId)
            .OrderByDescending(c => c.UpdatedAt)
            .Select(c => new ConversationDto
            {
                Id = c.Id,
                Status = c.Status,
                AssignedStaffId = c.AssignedStaffId,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt 
            })
            .ToListAsync();

        return conversations;
    }

    public async Task<PagedResponse<MessageDto>> GetMessagesAsync(
        int conversationId,
        int userId,
        int page = 1,
        int pageSize = 20)
    {
        // Validate pagination parameters
        if (page < 1)
            throw new ArgumentOutOfRangeException(
                nameof(page), "Page must be greater than 0.");

        if (pageSize < 1) 
            throw new ArgumentOutOfRangeException(
                nameof(pageSize), "Page size must be greater than 0.");

        pageSize = Math.Min(pageSize, 100);

        var conversation = await _context.Conversations
            .FirstOrDefaultAsync(c => c.Id == conversationId);

        if (conversation == null)
            throw new KeyNotFoundException(
                "Conversation not found.");

        // Chỉ customer của conversation hoặc staff được xem
        if (conversation.CustomerId != userId &&
            conversation.AssignedStaffId != userId)
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to access this conversation.");
        }

        var query = _context.Messages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId);

        var totalCount = await query.CountAsync();

        // Lấy tin nhắn mới nhất trước
        var messages = await query
            .Include(m => m.Sender)
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // Đảo lại để giao diện hiển thị cũ -> mới
        messages.Reverse();

        return new PagedResponse<MessageDto>
        {
            Items = messages
                .Select(MapMessageToDto)
                .ToList(),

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

        var conversation = await _context.Conversations
            .FirstOrDefaultAsync(c => c.Id == conversationId);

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

        _context.Messages.Add(message);

        conversation.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        // Load Sender để tạo MessageDto
        await _context.Entry(message)
            .Reference(m => m.Sender)
            .LoadAsync();

        return MapMessageToDto(message);
    }


    // =========================
    // STAFF
    // =========================
    public async Task AssignStaffAsync(
        int conversationId,
        int staffId)
    {
        var conversation = await _context.Conversations
            .FirstOrDefaultAsync(c => c.Id == conversationId);

        if (conversation == null)
            throw new KeyNotFoundException(
                "Conversation not found.");

        var staff = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == staffId);

        if (staff == null)
            throw new KeyNotFoundException(
                "Staff not found.");

        conversation.AssignedStaffId = staffId;
        conversation.Status = ConversationStatus.InProgress;
        conversation.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
    }


    public async Task UpdateStatusAsync(
        int conversationId,
        ConversationStatus status)
    {
        var conversation = await _context.Conversations
            .FirstOrDefaultAsync(c => c.Id == conversationId);

        if (conversation == null)
            throw new KeyNotFoundException(
                "Conversation not found.");

        conversation.Status = status;
        conversation.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
    }


    public async Task<List<ConversationDto>> GetUnassignedConversationsAsync()
    {
        var conversations = await _context.Conversations
            .Include(c => c.Customer)
            .Where(c => 
                c.Status == ConversationStatus.Pending &&
                c.AssignedStaffId == null)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync();

        return conversations
            .Select(MapConversationToDto)
            .ToList();
    }


    public async Task<List<ConversationDto>> GetAssignedConversationsAsync(
        int staffId)
    {
        var conversations = await _context.Conversations
            .Include(c => c.Customer)
            .Include(c => c.AssignedStaff)
            .Where(c => c.AssignedStaffId == staffId)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync();

        return conversations
            .Select(MapConversationToDto)
            .ToList();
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