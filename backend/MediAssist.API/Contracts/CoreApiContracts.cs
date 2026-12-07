using System.ComponentModel.DataAnnotations;
using MediAssist.Application.AI;

namespace MediAssist.API.Contracts;

public sealed record ApiResponse<T>(T Data);
public sealed record ApiError(string Code, string Message, IDictionary<string, string[]>? Details = null);
public sealed record ApiErrorResponse(ApiError Error);
public sealed record PageResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record CreateConversationRequest([StringLength(200, MinimumLength = 1)] string? Title = null);
public sealed record UpdateConversationRequest([Required, StringLength(200, MinimumLength = 1)] string Title);
public sealed record ConversationResponse(Guid Id, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AddMessageRequest([Required, StringLength(10000, MinimumLength = 1)] string Text);
public sealed record MessageResponse(Guid Id, string Role, string Text, DateTimeOffset CreatedAt, int Sequence, AIChatResponse? AssistantResponse = null);
public sealed record ChatExchangeResponse(MessageResponse UserMessage, MessageResponse AssistantMessage, AIChatResponse AssistantResponse);

public sealed record CreateSymptomSessionRequest;
public sealed record UpdateSymptomSessionStatusRequest([Required] string Status);
public sealed record AddSymptomEntryRequest(
    [Required, StringLength(200, MinimumLength = 1)] string SymptomName,
    [Required, StringLength(100, MinimumLength = 1)] string Duration,
    [Range(1, 10)] int Severity,
    [StringLength(2000)] string? Description = null);
public sealed record SymptomEntryResponse(Guid Id, string SymptomName, string Duration, int Severity, string Description, DateTimeOffset CreatedAt);
public sealed record SymptomSessionResponse(Guid Id, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<SymptomEntryResponse> Entries, IReadOnlyList<SymptomAnalysisRecordResponse>? Analyses = null);
