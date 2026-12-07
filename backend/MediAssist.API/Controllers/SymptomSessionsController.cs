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
[Route("api/v1/symptoms/sessions")]
public sealed class SymptomSessionsController(MediAssistDbContext dbContext, IAIOrchestrator aiOrchestrator,
    InputSafetyService inputSafety, EmergencyWarningService emergencyWarning) : ControllerBase
{
    private static readonly string[] AllowedStatuses = ["Active", "Completed", "Archived"];

    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<SymptomSessionResponse>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var session = new SymptomSession { UserId = userId, Status = "Active" };
        dbContext.SymptomSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = session.Id }, new ApiResponse<SymptomSessionResponse>(ToResponse(session)));
    }

    [HttpPost("{id:guid}/entries")]
    [ProducesResponseType(typeof(ApiResponse<SymptomEntryResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddEntry(Guid id, [FromBody] AddSymptomEntryRequest request, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var session = await dbContext.SymptomSessions
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (session is null) return NotFound(NotFoundError("Symptom session"));

        var symptomName = request.SymptomName.Trim();
        var duration = request.Duration.Trim();
        if (symptomName.Length == 0 || duration.Length == 0)
        {
            return BadRequest(new ApiErrorResponse(new("validation_error", "Symptom name and duration cannot be empty.")));
        }
        var symptomInput = new SymptomFact(symptomName, duration, request.Severity, request.Description?.Trim() ?? string.Empty);
        var validation = inputSafety.ValidateSymptom(symptomInput);
        if (!validation.IsAllowed) return BadRequest(new ApiErrorResponse(new("validation_error", validation.ErrorMessage!)));
        var entry = new SymptomEntry
        {
            SymptomSessionId = id,
            SymptomName = symptomName,
            Duration = duration,
            Severity = request.Severity,
            Description = request.Description?.Trim() ?? string.Empty,
            Onset = DateTimeOffset.UtcNow
        };
        dbContext.SymptomEntries.Add(entry);
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new ApiResponse<SymptomEntryResponse>(ToResponse(entry)));
    }

    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PageResponse<SymptomSessionResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery, Range(1, 10_000_000)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var query = dbContext.SymptomSessions.AsNoTracking().Where(item => item.UserId == userId);
        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query.OrderBy(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(item => new SymptomSessionResponse(item.Id, item.Status, item.CreatedAt, item.UpdatedAt,
                Array.Empty<SymptomEntryResponse>(), Array.Empty<SymptomAnalysisRecordResponse>()))
            .ToListAsync(cancellationToken);
        return Ok(new ApiResponse<PageResponse<SymptomSessionResponse>>(new(rows, page, pageSize, totalCount)));
    }

    [HttpPost("{id:guid}/analyze")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai")]
    [ProducesResponseType(typeof(ApiResponse<SymptomAnalysisRecordResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Analyze(Guid id, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var session = await dbContext.SymptomSessions.Include(item => item.Entries)
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (session is null) return NotFound(NotFoundError("Symptom session"));
        if (session.Entries.Count == 0)
            return BadRequest(new ApiErrorResponse(new("validation_error", "Add at least one symptom entry before analysis.")));

        var symptoms = session.Entries.OrderBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id)
            .Select(entry => new SymptomFact(entry.SymptomName, entry.Duration, entry.Severity, entry.Description)).ToArray();
        if (symptoms.Any(item => !inputSafety.ValidateSymptom(item).IsAllowed))
            return BadRequest(new ApiErrorResponse(new("validation_error", "One or more symptom entries are invalid.")));
        var description = string.Join(" ", symptoms.Select(item => $"{item.Name} {item.Description}"));
        SymptomAnalysisResponse analysis;
        try
        {
            // Emergency warning rules run synchronously before any external AI request.
            if (emergencyWarning.Check(description).IsEmergencyConcern)
            {
                var warning = emergencyWarning.CreateEmergencyResponse(description, ResponseType.SymptomInformation);
                analysis = new SymptomAnalysisResponse
                {
                    ResponseType = warning.ResponseType,
                    Message = warning.Message,
                    FollowUpQuestions = warning.FollowUpQuestions,
                    PossibleGeneralExplanations = warning.PossibleGeneralExplanations,
                    WarningSigns = warning.WarningSigns,
                    CareGuidance = warning.CareGuidance,
                    Disclaimer = warning.Disclaimer,
                    Emergency = true,
                    EmergencyWarning = true,
                    UncertaintyMessage = warning.UncertaintyMessage,
                    ProfessionalCareGuidance = warning.ProfessionalCareGuidance,
                    Limitations = warning.Limitations
                };
            }
            else
            {
                analysis = await aiOrchestrator.AnalyzeSymptomsAsync(symptoms, cancellationToken);
            }
        }
        catch (AiServiceException exception)
        {
            return StatusCode(exception.StatusCode, new ApiErrorResponse(new("ai_unavailable", exception.Message)));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ApiErrorResponse(new("validation_error", exception.Message)));
        }

        var record = new SymptomAnalysis { SymptomSessionId = id, ResponseJson = JsonSerializer.Serialize(analysis) };
        dbContext.SymptomAnalyses.Add(record);
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            new ApiResponse<SymptomAnalysisRecordResponse>(new(record.Id, id, analysis, record.CreatedAt)));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SymptomSessionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var session = await dbContext.SymptomSessions.AsNoTracking()
            .Include(item => item.Entries)
            .Include(item => item.Analyses)
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        return session is null
            ? NotFound(NotFoundError("Symptom session"))
            : Ok(new ApiResponse<SymptomSessionResponse>(ToResponse(session)));
    }

    [HttpPatch("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SymptomSessionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateSymptomSessionStatusRequest request, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var status = AllowedStatuses.FirstOrDefault(value => string.Equals(value, request.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (status is null)
        {
            return BadRequest(new ApiErrorResponse(new("validation_error", "Status must be Active, Completed, or Archived.")));
        }

        var session = await dbContext.SymptomSessions
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (session is null) return NotFound(NotFoundError("Symptom session"));
        session.Status = status;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new ApiResponse<SymptomSessionResponse>(ToResponse(session)));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!ApiUserContext.TryGetUserId(User, out var userId)) return Unauthorized();
        var session = await dbContext.SymptomSessions
            .SingleOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (session is null) return NotFound(NotFoundError("Symptom session"));
        dbContext.SymptomSessions.Remove(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new ApiResponse<bool>(true));
    }

    private static SymptomSessionResponse ToResponse(SymptomSession item) => new(
        item.Id, item.Status, item.CreatedAt, item.UpdatedAt,
        item.Entries.OrderBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id).Select(ToResponse).ToArray(),
        item.Analyses.OrderBy(analysis => analysis.CreatedAt).ThenBy(analysis => analysis.Id)
            .Select(analysis => new SymptomAnalysisRecordResponse(analysis.Id, analysis.SymptomSessionId,
                JsonSerializer.Deserialize<SymptomAnalysisResponse>(analysis.ResponseJson)!, analysis.CreatedAt)).ToArray());

    private static SymptomEntryResponse ToResponse(SymptomEntry item) =>
        new(item.Id, item.SymptomName, item.Duration, item.Severity, item.Description, item.CreatedAt);

    private new UnauthorizedObjectResult Unauthorized() => base.Unauthorized(new ApiErrorResponse(new("unauthorized", "Authentication is required.")));
    private static ApiErrorResponse NotFoundError(string resource) => new(new("not_found", $"{resource} was not found."));
}
