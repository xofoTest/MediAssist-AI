# API documentation

API version: `/api/v1`. Unless an endpoint is listed as public, send `Authorization: Bearer <access-token>`. Successful resource responses generally use `{ "data": ... }`; paginated values include `items`, `page`, `pageSize`, and `totalCount`. Errors use `{ "error": { "code": "...", "message": "..." } }`. Request validation errors return HTTP 400; authentication failures return 401. Development Swagger UI is available at `/swagger`.

## Authentication

The Next.js UI uses its same-origin `/api/auth/{register|login|refresh|logout}` proxy. Backend endpoints:

| Method and route | Auth | Purpose |
| --- | --- | --- |
| `POST /api/v1/auth/register` | Public | Create an account and issue access/refresh tokens. Body: `{ "email", "password" }`. |
| `POST /api/v1/auth/login` | Public | Sign in. Invalid credentials produce a generic unauthorized response. |
| `POST /api/v1/auth/refresh` | Public | Consume a refresh token and rotate the token pair. Body: `{ "refreshToken" }`. |
| `POST /api/v1/auth/logout` | Bearer | Revoke the supplied refresh token. Returns 204. |
| `GET /api/v1/auth/me` | Bearer | Return current user's public ID, email, and name. |

## Conversations and chat

| Method and route | Purpose |
| --- | --- |
| `POST /api/v1/chat/conversations` | Create an owned conversation. Optional body `{ "title": "..." }`. |
| `GET /api/v1/chat/conversations?page=1&pageSize=20` | List the caller's conversations; page size 1–100. |
| `GET /api/v1/chat/conversations/{id}` | Get an owned conversation. |
| `PATCH /api/v1/chat/conversations/{id}` | Update title with `{ "title": "..." }`. |
| `DELETE /api/v1/chat/conversations/{id}` | Delete an owned conversation and dependent messages. |
| `GET /api/v1/chat/conversations/{id}/messages?page=1&pageSize=50` | Get paged messages in sequence order. |
| `POST /api/v1/chat/conversations/{id}/messages` | Submit `{ "text": "What does this health term mean?" }`; returns the saved user/assistant exchange and structured response. This AI endpoint is rate limited. |

Titles are limited to 200 characters and user text to 2,000 characters at the API boundary. Ownership failures return 404 to avoid disclosing another user's resource.

## Symptom sessions

| Method and route | Purpose |
| --- | --- |
| `POST /api/v1/symptoms/sessions` | Create an owned Active session. |
| `GET /api/v1/symptoms/sessions?page=1&pageSize=20` | List the caller's paged sessions. |
| `GET /api/v1/symptoms/sessions/{id}` | Get an owned session including entries and analyses. |
| `POST /api/v1/symptoms/sessions/{id}/entries` | Add `{ "symptomName", "duration", "severity", "description" }`; severity must be 1–10. |
| `POST /api/v1/symptoms/sessions/{id}/analyze` | Analyze stored entries and persist the structured response. This AI endpoint is rate limited. |
| `PATCH /api/v1/symptoms/sessions/{id}` | Change status to Active, Completed, or Archived with `{ "status": "Completed" }`. |
| `DELETE /api/v1/symptoms/sessions/{id}` | Delete an owned session and dependent entries/analyses. |

AI provider unavailability and rate limits map to safe service errors (503). Invalid provider output is rejected with a gateway error and is not saved. API endpoints do not fake a completed analysis if the provider fails. In urgent situations use emergency services, not this API.

Detailed DTOs and route implementation are in `backend/MediAssist.API/Contracts/CoreApiContracts.cs` and `backend/MediAssist.API/Controllers/`. See [ai-safety.md](ai-safety.md) for limitations and [setup-guide.md](setup-guide.md) for running the service.
