# AI safety and healthcare use limitations

MediAssist AI is intended only to provide general health information. It is not a medical device, diagnostic tool, emergency service, or substitute for a qualified health professional. No medical certification or clinical validation is claimed. Arrange qualified clinical review before any real-world health deployment.

## Current controls and limitations

- Chat includes a small set of emergency phrase checks that returns an immediate urgent-care message without calling the model. This is not triage: phrase matching can miss emergencies, misunderstand context or negation, and trigger incorrectly.
- When configured, OpenCode Go is called only from the Python server with a cautious general-information instruction. `OPENCODE_API_KEY` is not sent to browser code. Provider failures produce a generic unavailable message.
- Without a configured provider key, the app explicitly says live AI is unavailable rather than implying a model answered.
- Symptom check-ins provide general, non-diagnostic language based only on the user's self-reported symptom and severity. No clinical risk score or diagnosis is generated.
- Responses remind users that the service is not a substitute for professional care. The service is not monitored for emergencies; seek local emergency services whenever a situation may be urgent.

These safeguards are limited and do not establish clinical safety or accuracy. Users should not wait for an automated response when urgent help is needed.

## Privacy controls

Passwords are stored as salted hashes. Browser sessions are signed and contain a user ID, not chat or symptom contents. The optional model receives the submitted chat prompt when enabled; do not enter identifying information or sensitive details that are not necessary. Review the provider's data terms and configure a suitable account before enabling live AI. This implementation does not claim health-data regulatory compliance. Review database access, infrastructure telemetry, backups, retention, access auditing and applicable law before deployment.

## Verification

Automated tests cover account validation, authentication, user-specific record access, chat persistence, symptom input validation, history visibility, the health endpoint, and mocked OpenCode request/failure behavior. They use synthetic inputs and temporary SQLite databases, with no live provider requests. They do not prove clinical effectiveness, provider availability, production security, or absence of unsafe language. Obtain independent security/privacy assessment and qualified clinical review before release.
