
using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces;

public interface IMessageRepository
{
    Task<int> CountByConversationIdAsync(int conversationId);

    Task<List<Message>> GetPageByConversationIdAsync(
        int conversationId,
        int page,
        int pageSize);

    Task<Message> AddAsync(Message message);

    Task SaveChangesAsync();
}
