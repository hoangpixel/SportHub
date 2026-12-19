
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public class ConversationRepository : IConversationRepository
{
    private readonly AppDbContext _context;

    public ConversationRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<Conversation?> GetByIdAsync(int id)
    {
        return _context.Conversations
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public Task<Conversation?> GetByIdWithCustomerAsync(int id)
    {
        return _context.Conversations
            .Include(c => c.Customer)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public Task<Conversation?> GetByIdWithCustomerAndStaffAsync(int id)
    {
        return _context.Conversations
            .Include(c => c.Customer)
            .Include(c => c.AssignedStaff)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public Task<List<Conversation>> GetByCustomerIdAsync(int customerId)
    {
        return _context.Conversations
            .AsNoTracking()
            .Where(c => c.CustomerId == customerId)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync();
    }

    public Task<List<Conversation>> GetUnassignedAsync()
    {
        return _context.Conversations
            .AsNoTracking()
            .Include(c => c.Customer)
            .Where(c =>
                c.Status == ConversationStatus.Pending &&
                c.AssignedStaffId == null)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync();
    }

    public Task<List<Conversation>> GetByAssignedStaffIdAsync(int staffId)
    {
        return _context.Conversations
            .AsNoTracking()
            .Include(c => c.Customer)
            .Include(c => c.AssignedStaff)
            .Where(c => c.AssignedStaffId == staffId)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync();
    }

    public async Task<Conversation> AddAsync(Conversation conversation)
    {
        await _context.Conversations.AddAsync(conversation);
        await _context.SaveChangesAsync();

        return conversation;
    }

    public Task SaveChangesAsync()
    {
        return _context.SaveChangesAsync();
    }
}
