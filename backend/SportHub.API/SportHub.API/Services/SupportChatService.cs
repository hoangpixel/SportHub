using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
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

    public async Task<List<MessageDto>> GetMessagesAsync(
        int conversationId,
        int userId)
    {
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

        var messages = await _context.Messages
            .Include(m => m.Sender)
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.SentAt)
            .ToListAsync();

        return messages
            .Select(MapMessageToDto)
            .ToList();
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


