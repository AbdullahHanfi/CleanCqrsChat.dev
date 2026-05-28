using Domain.Entities;
using Domain.Enums;
using Domain.Repositories;
using Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public class ChatRepository(ApplicationDbContext context) : Repository<Chat>(context), IChatRepository
{
    public override async Task<Chat?> GetByIdAsync(Guid id)
    {
        return await Context.Chats
            .Include(c => c.Members)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<IEnumerable<Chat>> GetChatsForUserAsync(Guid userId)
    {
        return await Context.Chats
            .Include(c => c.Members)
            .Where(c => c.Members.Any(m => m.UserId == userId))
            .ToListAsync();
    }

    public async Task<Chat?> FindDirectChatBetweenUsersAsync(Guid userId1, Guid userId2)
    {
        return await Context.Chats
            .Include(c => c.Members)
            .FirstOrDefaultAsync(c => c.Type == ChatType.Direct 
                && c.Members.Any(m => m.UserId == userId1) 
                && c.Members.Any(m => m.UserId == userId2));
    }

    public async Task CreateAsync(Chat chat)
    {
        await AddAsync(chat);
    }

    public async Task<bool> UpdateAsync(Chat chat)
    {
        Update(chat);
        return await Task.FromResult(true);
    }

    public async Task<bool> DeleteAsync(Guid chatId)
    {
        var chat = await Context.Chats.FindAsync(chatId);
        if (chat == null) return false;
        Remove(chat);
        return true;
    }
}
