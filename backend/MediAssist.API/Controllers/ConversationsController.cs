using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MediAssist.API.Contracts;
using MediAssist.Application.AI;
using MediAssist.API.Services;
using MediAssist.Domain.Entities;
using MediAssist.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediAssist.API.Controllers;

[ApiController]
[Authorize]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
[Route("api/v1/chat/conversations")]
public sealed class ConversationsController(MediAssistDbContext dbContext, IAIOrchestrator aiOrchestrator,
    InputSafetyService inputSafety, EmergencyWarningService emergencyWarning) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ConversationResponse>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateConversationRequest request, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var title = string.IsNullOrWhiteSpace(request.Title) ? "New conversation" : request.Title.Trim();
        if (title.Length > 200) return BadRequest(new ApiErrorResponse(new("validation_error", "Title must not exceed 200 characters.")));

        var conversation = new Conversation { UserId = userId, Title = title };
        dbContext.Conversations.Add(conversation);
        await dbContext.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = conversation.Id }, new ApiResponse<ConversationResponse>(ToResponse(conversation)));
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PageResponse<ConversationResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery, Range(1, 10_000_000)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var query = dbContext.Conversations.AsNoTracking().Where(item => item.UserId == userId);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(item => new ConversationResponse(item.Id, item.Title, item.CreatedAt, item.UpdatedAt))
            .ToListAsync(cancellationToken);
        return Ok(new ApiResponse<PageResponse<ConversationResponse>>(new(items, page, pageSize, totalCount)));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ConversationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var conversation = await dbContext.Conversations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        return conversation is null ? NotFound(NotFoundError("Conversation")) : Ok(new ApiResponse<ConversationResponse>(ToResponse(conversation)));
    }

    [HttpPatch("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ConversationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateConversationRequest request, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var title = request.Title.Trim();
        if (title.Length == 0) return BadRequest(new ApiErrorResponse(new("validation_error", "Title cannot be empty.")));
        var conversation = await dbContext.Conversations
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (conversation is null) return NotFound(NotFoundError("Conversation"));
        conversation.Title = title;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new ApiResponse<ConversationResponse>(ToResponse(conversation)));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var conversation = await dbContext.Conversations
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (conversation is null) return NotFound(NotFoundError("Conversation"));
        dbContext.Conversations.Remove(conversation);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new ApiResponse<bool>(true));
    }

    [HttpPost("{id:guid}/messages")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    [ProducesResponseType(typeof(ApiResponse<ChatExchangeResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> AddMessage(Guid id, [FromBody] AddMessageRequest request, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var conversation = await dbContext.Conversations
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (conversation is null) return NotFound(NotFoundError("Conversation"));

        var safeInput = inputSafety.ValidateMessage(request.Text);
        if (!safeInput.IsAllowed) return BadRequest(new ApiErrorResponse(new("validation_error", safeInput.ErrorMessage!)));
        var text = request.Text.Trim();
        var existingMessages = await dbContext.Messages.AsNoTracking().Where(item => item.ConversationId == id)
            .OrderByDescending(item => item.Sequence).Take(12).ToListAsync(cancellationToken);
        existingMessages.Reverse();
        var history = existingMessages.Select(item => new ChatTurn(item.Role, item.Text)).ToArray();
        AIChatResponse assistant;
        var detectedEmergency = emergencyWarning.Check(safeInput.SafeText).IsEmergencyConcern;
        try
        {
            // Independent emergency rules short-circuit normal AI processing.
            assistant = detectedEmergency
                ? emergencyWarning.CreateEmergencyResponse(safeInput.SafeText)
                : await aiOrchestrator.ChatAsync(history, text, cancellationToken);
        }
        catch (AiServiceException exception)
        {
            return StatusCode(exception.StatusCode, new ApiErrorResponse(new("ai_unavailable", exception.Message)));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ApiErrorResponse(new("validation_error", exception.Message)));
        }

        var lastSequence = await dbContext.Messages.Where(item => item.ConversationId == id)
            .Select(item => (int?)item.Sequence).MaxAsync(cancellationToken) ?? 0;
        var userMessage = new Message { ConversationId = id, Role = "User", Text = text, Sequence = lastSequence + 1 };
        var assistantMessage = new Message
        {
            ConversationId = id,
            Role = "Assistant",
            Text = assistant.Message,
            Sequence = lastSequence + 2,
            StructuredResponseJson = JsonSerializer.Serialize(assistant)
        };
        dbContext.Messages.AddRange(userMessage, assistantMessage);
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            new ApiResponse<ChatExchangeResponse>(new(ToResponse(userMessage), ToResponse(assistantMessage), assistant)));
    }

    [HttpGet("{id:guid}/messages")]
    [ProducesResponseType(typeof(ApiResponse<PageResponse<MessageResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMessages(Guid id, [FromQuery, Range(1, 10_000_000)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var ownsConversation = await dbContext.Conversations.AsNoTracking()
            .AnyAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (!ownsConversation) return NotFound(NotFoundError("Conversation"));
        var query = dbContext.Messages.AsNoTracking().Where(item => item.ConversationId == id);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(item => item.Sequence).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(item => ToResponse(item)).ToListAsync(cancellationToken);
        return Ok(new ApiResponse<PageResponse<MessageResponse>>(new(items, page, pageSize, totalCount)));
    }

    private static ConversationResponse ToResponse(Conversation item) => new(item.Id, item.Title, item.CreatedAt, item.UpdatedAt);
    private static MessageResponse ToResponse(Message item) => new(item.Id, item.Role, item.Text, item.CreatedAt, item.Sequence,
        item.StructuredResponseJson is null ? null : JsonSerializer.Deserialize<AIChatResponse>(item.StructuredResponseJson));
    private new UnauthorizedObjectResult Unauthorized() => base.Unauthorized(new ApiErrorResponse(new("unauthorized", "Authentication is required.")));
    private static ApiErrorResponse NotFoundError(string resource) => new(new("not_found", $"{resource} was not found."));
}
