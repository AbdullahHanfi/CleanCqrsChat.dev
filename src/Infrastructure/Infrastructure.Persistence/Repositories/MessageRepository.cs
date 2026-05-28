using Domain.Entities;
using Domain.Enums;
using Domain.Repositories;
using Domain.Shared.Collections;
using Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories;

public class MessageRepository(ApplicationDbContext context) : Repository<Message>(context), IMessageRepository
{
    public override async Task<Message?> GetByIdAsync(Guid messageId)
    {
        return await Context.Messages
            .Include(m => m.Attachments)
            .Include(m => m.Reactions)
            .Include(m => m.Deliveries)
            .FirstOrDefaultAsync(m => m.Id == messageId);
    }

    public async Task<PaginatedList<Message>> GetMessagesForChatAsync(Guid chatId, int page, int pageSize)
    {
        var query = Context.Messages
            .Include(m => m.Attachments)
            .Include(m => m.Reactions)
            .Include(m => m.Deliveries)
            .Where(m => m.ChatId == chatId)
            .OrderByDescending(m => m.CreatedAt);

        return await PaginatedList<Message>.CreateAsync(query, page, pageSize);
    }

    public async Task CreateAsync(Message message)
    {
        await AddAsync(message);
    }

    public async Task<bool> AddReactionAsync(Guid messageId, MessageReaction reaction)
    {
        var message = await GetByIdAsync(messageId);
        if (message == null) return false;

        // Check if user already reacted with this emoji to avoid duplicates
        var existingReaction = message.Reactions.FirstOrDefault(r => r.UserId == reaction.UserId && r.Emoji == reaction.Emoji);
        if (existingReaction != null) return true; // Already exists

        message.Reactions.Add(reaction);
        return true;
    }

    public async Task<bool> UpdateDeliveryStatusAsync(Guid messageId, Guid userId, MessageStatus status, DateTime? readAt = null)
    {
        var message = await GetByIdAsync(messageId);
        if (message == null) return false;

        var delivery = message.Deliveries.FirstOrDefault(d => d.UserId == userId);
        if (delivery == null)
        {
            delivery = new MessageDelivery
            {
                UserId = userId,
                Status = status,
                DeliveredAt = DateTime.UtcNow,
                ReadAt = readAt
            };
            message.Deliveries.Add(delivery);
        }
        else
        {
            delivery.Status = status;
            if (readAt.HasValue)
            {
                delivery.ReadAt = readAt;
            }
            else if (status == MessageStatus.Read && !delivery.ReadAt.HasValue)
            {
                delivery.ReadAt = DateTime.UtcNow;
            }
        }

        return true;
    }
}
