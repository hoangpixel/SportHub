
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Repositories.Interfaces;

public interface IConversationRepository
{
    Task<Conversation?> GetByIdAsync(int id);

    Task<Conversation?> GetByIdWithCustomerAsync(int id);

    Task<Conversation?> GetByIdWithCustomerAndStaffAsync(int id);

    Task<List<Conversation>> GetByCustomerIdAsync(int customerId);

    Task<List<Conversation>> GetUnassignedAsync();

    Task<List<Conversation>> GetByAssignedStaffIdAsync(int staffId);

    Task<Conversation> AddAsync(Conversation conversation);

    Task SaveChangesAsync();
}
