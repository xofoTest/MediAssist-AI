using System.Text.RegularExpressions;

namespace MediAssist.Application.AI;

public sealed record InputSafetyResult(bool IsAllowed, string SafeText, string? ErrorMessage = null)
{
    public static InputSafetyResult Reject(string message) => new(false, string.Empty, message);
}

/// <summary>Conservative request validation and minimization before any third-party AI call.</summary>
public sealed class InputSafetyService
{
    public const int MaximumMessageCharacters = 2_000;
    private static readonly Regex Email = new(@"\b[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Phone = new(@"(?<!\w)(?:\+?\d[\d ()-]{8,}\d)(?!\w)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex RepeatedContent = new(@"(.)\1{39,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex HealthRelated = new(
        @"\b(?:health|healthy|medical|medicine|medication|drug|doctor|clinician|hospital|clinic|nurse|symptom|illness|disease|condition|diagnos|treatment|therapy|vaccine|infection|allerg|pain|ache|fever|cough|breath|bleed|injur|wound|rash|nausea|dizz|headache|migraine|sleep|pregnan|blood|heart|chest|lung|stomach|skin|throat|eye|ear|tooth|mouth|arm|leg|hand|foot|weakness|numb|swell|vomit|diarrh|constipat|anxiet|depress|stress|diet|nutrition|exercise|fitness|weight|lab result|test result|first aid|emergency|dose|dosage|prescription|side effect|body|hurt|sick|unwell)\w*\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly string[] ClearlyUnsupportedStarts = ["write code", "solve this equation", "plan my vacation", "what is the weather", "generate an image", "debug this program", "tell me a joke", "write a poem", "translate this", "what is the capital of", "give me a recipe", "who won the game"];

    public InputSafetyResult ValidateMessage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return InputSafetyResult.Reject("Please enter a message before sending.");
        if (text.Length > MaximumMessageCharacters) return InputSafetyResult.Reject("This message is too long. Keep it under 2,000 characters.");
        if (text.Any(char.IsControl) && text.Any(character => char.IsControl(character) && character is not '\n' and not '\r' and not '\t'))
            return InputSafetyResult.Reject("The message contains unsupported characters. Please edit it and try again.");
        if (RepeatedContent.IsMatch(text)) return InputSafetyResult.Reject("This message could not be accepted. Please revise it and try again.");
        var normalized = text.Trim();
        if (ClearlyUnsupportedStarts.Any(prefix => normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
            !HealthRelated.IsMatch(normalized))
            return InputSafetyResult.Reject("MediAssist can only help with general health information. Please ask a health-related question.");

        // Omit common direct identifiers from provider prompts. The original remains only in the user's own saved conversation.
        return new InputSafetyResult(true, MinimizeForProvider(normalized));
    }

    public string MinimizeForProvider(string text) =>
        Phone.Replace(Email.Replace(text, "[redacted contact detail]"), "[redacted contact detail]");

    public InputSafetyResult ValidateSymptom(SymptomFact? symptom)
    {
        if (symptom is null || string.IsNullOrWhiteSpace(symptom.Name) || string.IsNullOrWhiteSpace(symptom.Duration))
            return InputSafetyResult.Reject("A symptom and duration are required.");
        if (symptom.Name.Length > 200 || symptom.Duration.Length > 100 || symptom.Description.Length > 2_000 || symptom.Severity is < 1 or > 10)
            return InputSafetyResult.Reject("One or more symptom details are invalid or too long.");
        var checkedText = ValidateMessage($"{symptom.Name} {symptom.Duration} {symptom.Description}");
        return checkedText.IsAllowed ? new(true, checkedText.SafeText) : checkedText;
    }
}
