# MediAssist AI safety, privacy, and operational limits

MediAssist AI is an informational software feature. It is not a clinician, medical device, validated triage system, or emergency monitoring service. Passing automated tests does **not** establish clinical validation or safety. Users should contact a qualified health professional for care and local emergency services for urgent needs; in India call **112**.

## Request handling

`InputSafetyService` validates messages before processing: blank or malformed content, messages above 2,000 characters, certain clearly non-health requests, and obvious repeated-content abuse are rejected with generic validation errors. Symptom fields have bounded lengths and severity range. AI-backed chat and symptom analysis endpoints require authentication and are limited to 30 requests per minute per authenticated user per application instance. Authentication already uses account lockout controls. Rate limiting is in-memory; production deployments with multiple API instances should use a shared/distributed limiter to enforce a fleet-wide quota.

Only a short recent chat context is considered. Common email addresses and phone numbers are redacted before prompts leave the service, and symptom analysis sends at most five entries with descriptions capped at 200 characters. These measures are best-effort minimization, not a guarantee of anonymization: users should avoid sharing identifying details. Data is sent to the configured OpenAI provider when ordinary AI-backed requests are made. Configure `OpenAI__ApiKey` as a deployment secret and review the provider's privacy and retention terms. Do not put credentials in source control.

## Emergency warnings

`EmergencyWarningService` independently checks a limited set of phrases for severe chest pain, breathing difficulty, sudden one-sided weakness or speech problems, unconsciousness, severe uncontrolled bleeding, and severe allergic reactions. It runs synchronously before AI processing; a matching message returns urgent guidance without waiting for or calling the AI provider. The response advises users in India to call 112 and others to use their local emergency number.

These are conservative keyword/phrase warning rules, **not** a validated clinical triage algorithm. They can miss emergencies, can be uncertain, and cannot assess a person's condition. They do not predict disease or establish a diagnosis. When uncertain or worried, users should seek urgent professional help rather than rely on this feature.

## AI output safety

`OutputSafetyService` accepts only the expected complete structured schema and checks generated text for unsupported diagnosis claims, unsafe medication instructions, and false certainty/reassurance. Invalid, incomplete, malformed, or potentially unsafe output is rejected with a generic safe API error; raw provider detail is not returned. AI-provided emergency flags are ignored. Successful informational responses carry a disclaimer, uncertainty message, professional-care guidance, and limitations; the emergency flag is set only by the independent warning service.

These checks are defense-in-depth, not a proof that all unsafe language can be recognized. AI may be wrong, omit relevant context, or fail. Never treat a successful response as a diagnosis, prescription, or assurance that symptoms are harmless.

## Privacy and security controls

All conversation and symptom-session resource routes require authorization and scope database reads, updates, and deletes to the authenticated owner. Deleting a conversation cascades to its messages; deleting a symptom session cascades to entries and analysis records. Access tokens are not accepted from request bodies for health endpoints. Password policy and failed-login lockout are configured in ASP.NET Identity. API errors are generic, and request logging records status and duration only: it deliberately excludes paths/IDs, query strings, bodies, claims, health text, passwords, and tokens.

Production mode enables HSTS and HTTPS redirection. Configure the production host/reverse proxy to terminate TLS correctly and set its HTTPS port/forwarded-header configuration; never expose the API over plaintext HTTP in production. Keep JWT signing keys and provider credentials in a secret manager or environment variables. `.env.example` contains placeholders only.

## User-facing response fields

AI responses include `emergencyWarning`, `uncertaintyMessage`, `professionalCareGuidance`, `limitations`, and `disclaimer` fields for the chat and symptom experiences. Warnings are advisory and do not replace emergency services. The front end shows India 112 guidance and explains that automated warnings may miss emergencies.

## Tests

The automated unit and API tests cover the supported warning phrases, common non-emergency questions, input validation and identifier minimization, response safety metadata, provider-output validation/failure, ownership boundaries, deletion, and the 30-request rate limit. Tests verify software behavior only; they are not clinical evaluation or medical validation.
