# AI safety and healthcare use limitations

MediAssist AI is intended only to provide general health information. It is not a medical device, diagnostic tool, emergency service, or substitute for a qualified health professional. No medical certification or clinical validation is claimed. Arrange clinical review before any real-world health deployment.

## Deterministic controls

- Emergency phrase rules run in the backend before ordinary OpenAI requests for chat and symptom analysis. Matching inputs get immediate urgent-care guidance without waiting for the provider. The rules are independent of OpenAI.
- The UI displays urgent-care guidance before submitting a request. It says the service is not monitored, warns automated detection can miss emergencies, and directs users to local emergency services (112 in India).
- Request validation caps lengths, rejects empty/unrelated inputs, screens control/repeated content, and redacts common email/phone contact details from provider prompts. Original user content remains in their own history.
- OpenAI output must match a strict structured schema. Unsafe diagnosis claims, medication instructions/dosages, and unsupported certainty phrases are rejected; output is not persisted on provider/validation failure.
- Application guidance sets a standard disclaimer, uncertainty statement, and professional-care direction. Provider-supplied emergency flags are not treated as a reliable detector.

The phrase matcher is intentionally limited and can miss emergencies, misunderstand negation/context, or trigger incorrectly. It is not clinical triage and must not be used to rule out urgent conditions. Users should seek emergency help whenever they believe a situation may be urgent, without waiting for the system.

## Privacy controls

The provider receives minimized prompts, with common contact details redacted. API request logs record only response status and elapsed time; they intentionally omit route identifiers, query strings, user claims, request/response bodies, tokens, and health content. Provider exceptions are surfaced through generic safe messages rather than raw provider response bodies. This does not constitute a complete privacy compliance assessment. Review database access, infrastructure telemetry, backups, retention, access auditing, and applicable health-data law before deployment.

## Verification and release gate

Automated tests cover representative emergency phrase classes, provider-independent emergency responses, AI schema and unsafe content rejection, timeout/rate-limit mapping, user ownership, and request privacy behavior/contracts. Tests use synthetic data, SQLite, and provider stubs; they do not prove clinical effectiveness, provider availability, PostgreSQL production behavior, or absence of all unsafe language. Perform independent security and privacy assessment and obtain qualified clinical review before any real-world release.
