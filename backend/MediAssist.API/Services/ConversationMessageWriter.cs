using MediAssist.Domain.Entities;
using MediAssist.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediAssist.API.Services;

/// <summary>Internal server-side writer for AI responses. It is not exposed as an HTTP endpoint.</summary>
public sealed class ConversationMessageWriter(MediAssistDbContext dbContext)
{
    public async Task<Message> StoreAssistantResponseAsync(Guid userId, Guid conversationId, string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 10_000)
        {
            throw new ArgumentException("Assistant response must contain 1 to 10000 characters.", nameof(text));
        }

        var conversation = await dbContext.Conversations
            .SingleOrDefaultAsync(item => item.Id == conversationId && item.UserId == userId, cancellationToken);
        if (conversation is null)
        {
            throw new KeyNotFoundException("Conversation was not found.");
        }

        var lastSequence = await dbContext.Messages
            .Where(item => item.ConversationId == conversationId)
            .Select(item => (int?)item.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        var message = new Message
        {
            ConversationId = conversationId,
            Role = "Assistant",
            Text = text.Trim(),
            Sequence = lastSequence + 1
        };
        dbContext.Messages.Add(message);
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return message;
    }
}
