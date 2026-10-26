
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public class MessageRepository : IMessageRepository
{
    private readonly AppDbContext _context;

    public MessageRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<int> CountByConversationIdAsync(int conversationId)
    {
        return _context.Messages
            .CountAsync(m => m.ConversationId == conversationId);
    }

    public Task<List<Message>> GetPageByConversationIdAsync(
        int conversationId,
        int page,
        int pageSize)
    {
        return _context.Messages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .Include(m => m.Sender)
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<Message> AddAsync(Message message)
    {
        await _context.Messages.AddAsync(message);
        return message;
    }

    public Task SaveChangesAsync()
    {
        return _context.SaveChangesAsync();
    }
}
