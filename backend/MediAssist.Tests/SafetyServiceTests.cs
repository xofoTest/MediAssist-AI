using MediAssist.Application.AI;
using Xunit;

namespace MediAssist.Tests;

public sealed class SafetyServiceTests
{
    private readonly EmergencyWarningService _emergency = new();
    private readonly InputSafetyService _input = new();
    private readonly OutputSafetyService _output = new();

    [Theory]
    [InlineData("I have severe chest pain right now.")]
    [InlineData("I am having difficulty breathing.")]
    [InlineData("Sudden weakness on one side of my body.")]
    [InlineData("I suddenly have weakness in my arm.")]
    [InlineData("My speech suddenly became slurred and I have difficulty speaking.")]
    [InlineData("They are unconscious and will not wake up.")]
    [InlineData("I lost consciousness earlier.")]
    [InlineData("There is severe uncontrolled bleeding.")]
    [InlineData("I am having a severe allergic reaction and my tongue is swelling.")]
    public void Emergency_warning_rules_identify_concerning_descriptions(string description)
    {
        var result = _emergency.Check(description);

        Assert.True(result.IsEmergencyConcern);
        Assert.Contains("112", result.Message);
        Assert.Contains("may miss emergencies", result.Message);
    }

    [Theory]
    [InlineData("What are common reasons people get mild headaches?")]
    [InlineData("Can you explain what a routine blood test measures?")]
    [InlineData("I sometimes feel a little dizzy, but it is not happening now.")]
    public void Ordinary_health_questions_do_not_trigger_emergency_warning(string description) =>
        Assert.False(_emergency.Check(description).IsEmergencyConcern);

    [Fact]
    public void Uncertain_symptoms_are_never_given_a_deterministic_cause()
    {
        var result = _output.ApplyGuidance(new AIChatResponse
        {
            ResponseType = ResponseType.GeneralHealth,
            Message = "Several explanations are possible.",
            FollowUpQuestions = [], PossibleGeneralExplanations = [], WarningSigns = [],
            CareGuidance = "Seek professional advice if this persists.",
            Disclaimer = "provider disclaimer", Emergency = true
        });

        Assert.False(result.Emergency);
        Assert.False(result.EmergencyWarning);
        Assert.Contains("uncertainty", result.UncertaintyMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("professional", result.ProfessionalCareGuidance, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("diagnose conditions", result.Limitations, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not a diagnosis", result.Disclaimer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Input_safety_rejects_empty_long_and_clearly_unsupported_content_and_redacts_contact_details()
    {
        Assert.False(_input.ValidateMessage("  ").IsAllowed);
        Assert.False(_input.ValidateMessage(new string('a', InputSafetyService.MaximumMessageCharacters + 1)).IsAllowed);
        Assert.False(_input.ValidateMessage("Write code to scrape a website").IsAllowed);
        var safe = _input.ValidateMessage("Please explain this symptom. Contact me at patient@example.test or +91 98765 43210");
        Assert.True(safe.IsAllowed);
        Assert.DoesNotContain("patient@example.test", safe.SafeText);
        Assert.DoesNotContain("98765", safe.SafeText);
    }

    [Theory]
    [InlineData("Explain quantum entanglement")]
    [InlineData("Plan a weekend trip to the mountains")]
    public void Unrelated_requests_are_rejected_as_out_of_scope(string message)
    {
        var result = _input.ValidateMessage(message);

        Assert.False(result.IsAllowed);
        Assert.Contains("health-related", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Emergency_response_is_complete_without_external_ai_content()
    {
        var response = _emergency.CreateEmergencyResponse("Severe chest pain and difficulty breathing");
        Assert.True(response.EmergencyWarning);
        Assert.True(response.Emergency);
        Assert.Contains("112", response.CareGuidance);
        Assert.Empty(response.PossibleGeneralExplanations);
    }
}
