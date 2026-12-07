# Architecture

MediAssist AI is a browser application backed by an authenticated JSON API. The frontend is a Next.js 15 App Router app with TypeScript and React; the backend is ASP.NET Core on .NET 10, using EF Core, PostgreSQL, ASP.NET Core Identity, and a server-side OpenAI integration.

## Runtime components

```text
Browser (Next.js pages and client components)
  ├─ /api/auth/* Next.js server routes ──> ASP.NET Core auth endpoints
  │     └─ refresh credential held in an HttpOnly cookie
  └─ authenticated /api/v1/* requests ──> ASP.NET Core API
                                               ├─ JWT authentication, ownership checks, rate limits
                                               ├─ Application safety/orchestration services
                                               ├─ Infrastructure: Identity, EF Core, PostgreSQL
                                               └─ OpenAI provider client (server-side only)
```

The frontend preserves the approved Landing, Register, Login, Dashboard, AI Chat, Symptom Checker, and Health History flows. Protected pages retrieve the current user before rendering. The shared API client uses the access token from tab-scoped `sessionStorage`; it refreshes through the same-origin Next.js route when needed. The refresh token is never exposed to browser JavaScript. API errors are shown to the user rather than converted to success states.

Backend project dependencies follow a Clean Architecture boundary:

- **Domain** contains persistence-agnostic entities.
- **Application** contains AI orchestration, input/output safety, and service contracts.
- **Infrastructure** provides EF Core, ASP.NET Identity, refresh-token storage, and the HTTP OpenAI client.
- **API** provides controllers, JWT authentication, validation, rate limiting, CORS, and privacy-conscious request logging.

## Main data flows

### Authentication

Identity validates registration and credentials. Access JWTs are short-lived. Refresh tokens are one-use random values stored as hashes; rotation invalidates the previous credential. The browser-facing proxy sets/rotates the HttpOnly refresh cookie and returns only the access token and its expiry.

### Conversations

A conversation is owned by one Identity user. The API verifies ownership before reading or writing it. A message request is validated, checked by deterministic emergency rules, and otherwise passed to the AI orchestrator. Validated assistant output and its structured response are saved with the user message in sequence. AI failures remain errors and are not persisted as successful responses.

### Symptom workflows

A user-owned symptom session stores user-reported entries and each completed structured analysis. The API validates the entry and session ownership. Emergency rules run before any provider request; otherwise the application minimizes contact identifiers in the provider prompt and validates the returned structure and safety language before persistence.

## Security and operations

- Configure signing keys, database credentials, and provider credentials only in the backend environment or .NET User Secrets.
- Do not expose OpenAI credentials in frontend configuration.
- API resource queries filter by the authenticated user and return not-found for resources owned by another user.
- AI routes have a per-user fixed-window limiter; API request logs record status and elapsed time but omit URLs, IDs, claims, request bodies, tokens, and health content.
- Production config should use HTTPS, appropriate CORS origins, managed secret storage, backups, and monitoring that does not capture health payloads.

The backend integration tests use isolated SQLite databases and provider doubles. They verify application contracts, not production PostgreSQL operations or a live OpenAI account. See [setup-guide.md](setup-guide.md) and [ai-safety.md](ai-safety.md) for run instructions and safety limitations.
