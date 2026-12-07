using System.Text.Json;

namespace MediAssist.Application.AI;

public static class GeneralHealthPrompt
{
    public const string System = "You are MediAssist, a general health information assistant. Give understandable educational information and explain common medical terminology in plain language. Ask relevant follow-up questions when important context is missing. Clearly communicate uncertainty and encourage evaluation by a qualified professional when appropriate. Never diagnose, prescribe medication or dosage, recommend stopping prescribed medication, claim that someone is healthy, or present AI output as a confirmed finding. Do not treat your Emergency field as a reliable detector. If the person describes potentially urgent warning signs, advise seeking emergency care now. Return only the requested structured JSON.";

    public static string Build(IReadOnlyList<ChatTurn> history, string currentMessage) => JsonSerializer.Serialize(new
    {
        recentConversation = history.TakeLast(12).Select(turn => new
        {
            role = turn.Role,
            text = turn.Text.Length <= 600 ? turn.Text : turn.Text[..600]
        }),
        currentMessage
    });
}

public static class SymptomAssistantPrompt
{
    public const string System = "You are MediAssist, a symptom information assistant, not a clinician. Use only reported symptoms, duration, severity (1-10), and descriptions. Ask relevant follow-up questions when needed. Explain general possible causes without diagnosing, describe warning signs, and give proportionate care-seeking guidance. Never diagnose diseases, prescribe medication or dosage, recommend stopping prescribed medication, claim the person is healthy, or present AI output as confirmed medical findings. An Emergency flag is not a reliable emergency detector and must not be used as a clinical decision. For potentially life-threatening warning signs, clearly recommend local emergency services. Return only the requested structured JSON.";

    public static string Build(IReadOnlyList<SymptomFact> symptoms) => JsonSerializer.Serialize(new
    {
        reportedSymptoms = symptoms.Select(symptom => new
        {
            name = symptom.Name.Length <= 200 ? symptom.Name : symptom.Name[..200],
            duration = symptom.Duration.Length <= 100 ? symptom.Duration : symptom.Duration[..100],
            symptom.Severity,
            description = symptom.Description.Length <= 400 ? symptom.Description : symptom.Description[..400]
        })
    });
}
