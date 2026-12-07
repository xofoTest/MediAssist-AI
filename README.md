# MediAssist AI

MediAssist AI is an AI-powered general health information assistant. The Next.js frontend includes the approved landing and account flows, a protected dashboard, AI chat, symptom check-ins, and persistent health history, connected to the ASP.NET Core API. Assistant responses are informational, not diagnoses or a substitute for professional care.

## Repository layout

```text
frontend/                     Next.js App Router application
backend/
  MediAssist.sln              .NET 10 solution
  MediAssist.API/             ASP.NET Core API, controllers, startup and configuration
  MediAssist.Application/     Application contracts and business-logic boundary
  MediAssist.Domain/          Domain layer (no project dependencies)
  MediAssist.Infrastructure/  PostgreSQL/Identity persistence and server-side OpenAI client
.env.example                  Names and placeholders for local environment settings
```

The project references follow Clean Architecture: Domain has no project references; Application references Domain; Infrastructure references Application and Domain; API references Application and Infrastructure.

## Prerequisites

- Node.js 20.9 or later and npm
- .NET 10 SDK
- A PostgreSQL instance for persistence
- An OpenAI API key only when making server-side OpenAI requests (the welcome page does not call OpenAI)

## Configure backend settings

Copy the root `.env.example` as a reference, then set the listed variables in your shell or local environment manager. ASP.NET Core reads environment variables with `__` as the section delimiter; it does not load a `.env` file automatically. Do not commit local credentials or add provider keys to frontend files.

Required backend settings:

- `ConnectionStrings__DefaultConnection`: PostgreSQL connection string for your local database.
- `Jwt__SigningKey`: unique random key of at least 32 bytes. For a PowerShell session, generate one with:

  ```powershell
  $env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
  ```

- `Jwt__Issuer` and `Jwt__Audience`: optional issuer/audience values (defaults are `MediAssist` and `MediAssist.Client`).
- OpenAI credentials are optional until an AI endpoint is used. Store `OpenAI:ApiKey` in .NET User Secrets (never in `.env`, source, or frontend files); see the backend setup command below. Model, timeout, and input/output limits are non-secret settings in `appsettings.json`.

The API requires the database connection string and a JWT signing key of at least 32 bytes at startup. It connects to PostgreSQL when data is read or written. Refresh tokens are random, one-use values stored only as SHA-256 hashes; access tokens expire after 15 minutes and refresh tokens after 30 days. Identity enforces unique email, a 12-character password minimum with mixed character classes, and a 15-minute lockout after five failed attempts.

## Migrate and run the backend (PowerShell)

Start PostgreSQL, set the connection string and signing key as above, then apply committed migrations and run the API:

```powershell
cd backend
# Install once if the EF command is not already available:
dotnet tool install --global dotnet-ef --version 10.0.15

dotnet ef database update `
  --project .\MediAssist.Infrastructure\MediAssist.Infrastructure.csproj `
  --startup-project .\MediAssist.API\MediAssist.API.csproj

dotnet run --project .\MediAssist.API\MediAssist.API.csproj
```

In Development, interactive documentation is at `/swagger`. The API authentication endpoints are:

- `POST /api/v1/auth/register` — JSON `{ "email": "person@example.com", "password": "..." }`; creates the account and returns access/refresh tokens.
- `POST /api/v1/auth/login` — same credentials; invalid credentials receive a generic `401`.
- `POST /api/v1/auth/refresh` — JSON `{ "refreshToken": "..." }`; consumes the token and returns a replacement token pair.
- `POST /api/v1/auth/logout` — authenticated; JSON `{ "refreshToken": "..." }`; revokes that user’s refresh token.
- `GET /api/v1/auth/me` — authenticated; returns only the current user’s public ID, email and user name.

The browser uses the Next.js `/api/auth/*` server route for register, login, refresh, and logout. That route keeps the 30-day refresh token in an HttpOnly, SameSite=Lax cookie (Secure in production), returns only the 15-minute access token to the browser, rotates refresh tokens server-side, and revokes the active token at logout. Only the short-lived access token is held in tab-scoped sessionStorage; it is not persisted in localStorage. Set `API_BASE_URL` for the server-side auth proxy and `NEXT_PUBLIC_API_BASE_URL` for browser API calls (both default to `http://localhost:5000`).

PowerShell smoke-test examples (keep responses in variables so credentials and tokens are not echoed):

```powershell
$base = "http://localhost:5000/api/v1/auth"
$email = "mediassist-smoke@example.test"
$password = Read-Host "Enter a unique test-account password"
$registration = Invoke-RestMethod "$base/register" -Method Post -ContentType "application/json" `
  -Body (@{ email = $email; password = $password } | ConvertTo-Json)
$headers = @{ Authorization = "Bearer $($registration.accessToken)" }
$currentUser = Invoke-RestMethod "$base/me" -Headers $headers
$rotated = Invoke-RestMethod "$base/refresh" -Method Post -ContentType "application/json" `
  -Body (@{ refreshToken = $registration.refreshToken } | ConvertTo-Json)
$login = Invoke-RestMethod "$base/login" -Method Post -ContentType "application/json" `
  -Body (@{ email = $email; password = $password } | ConvertTo-Json)
$loginHeaders = @{ Authorization = "Bearer $($login.accessToken)" }
Invoke-RestMethod "$base/logout" -Method Post -Headers $loginHeaders -ContentType "application/json" `
  -Body (@{ refreshToken = $login.refreshToken } | ConvertTo-Json) | Out-Null
```

The chat and symptom APIs require the same bearer token. They scope all reads and writes to its authenticated user ID, return resources as `{ "data": ... }`, and return validation/not-found errors as `{ "error": { "code": ..., "message": ... } }`. Conversation lists and session lists are paginated. User messages and validated assistant responses are persisted in sequence; structured assistant data is included in responses and message history. Each successful symptom analysis is saved to its session. AI output is general information, never a diagnosis or confirmed finding; its `Emergency` value is not a reliable detector. Symptom severity remains user-reported (1–10), with no clinical risk score.

The authenticated AI endpoints are `POST /api/v1/chat/conversations/{id}/messages` (body: `{ "text": "What does hypertension mean?" }`) and `POST /api/v1/symptoms/sessions/{id}/analyze` (no body; analyzes stored entries). Add entries with `{ "symptomName": "Headache", "duration": "2 hours", "severity": 4, "description": "Intermittent" }`. In Development, use Swagger at `/swagger`: authorize with a bearer access token, create a conversation or symptom session, add entries, then call the AI endpoint using the returned ID. Provider outages and rate limits return a safe `503`; invalid provider output is not persisted.

The repository’s integration tests exercise authentication and the conversation, message and symptom API workflows against isolated SQLite test databases; production persistence remains PostgreSQL. Apply committed migrations with `dotnet ef database update` before using the APIs against an existing database.

## Run the frontend (PowerShell)

```powershell
cd frontend
npm ci
npm run dev
```

Open <http://localhost:3000>. The approved seven-page experience is implemented in the Next.js App Router using TypeScript, Tailwind CSS, and reusable shadcn/ui-style components. Configure `NEXT_PUBLIC_API_BASE_URL` to the ASP.NET Core API origin (defaults to `http://localhost:5000`); the server-side auth proxy uses `API_BASE_URL` (or falls back to the public setting). Authenticated API requests use short-lived tab-scoped access tokens and refresh through an HttpOnly cookie-backed Next.js proxy. `npm run build` creates the production build.

## Run the backend (PowerShell)

Start PostgreSQL separately, then set local settings and run the API in a second PowerShell session:

```powershell
cd backend
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=mediassist;Username=postgres;Password=YOUR_LOCAL_PASSWORD"
$env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet run --project .\MediAssist.API\MediAssist.API.csproj
```

In Development, Swagger UI is available at `/swagger`, and the health endpoint is `GET /api/health`. Store the key with `dotnet user-secrets set "OpenAI:ApiKey" "YOUR_OPENAI_API_KEY" --project .\MediAssist.API\MediAssist.API.csproj`. CORS permits `http://localhost:3000` by default. OpenAI calls and credentials remain only on the .NET backend.

## Verification

```powershell
cd frontend
npm run lint
npx tsc --noEmit
npm run build

cd ..\backend
dotnet test .\MediAssist.sln
dotnet build .\MediAssist.sln
```

## Project documentation

- [Setup guide](docs/setup-guide.md) — prerequisites, environment variables, PostgreSQL, migrations, local startup, tests and checks.
- [Architecture](docs/architecture.md) — service boundaries, request flows, and deployment considerations.
- [Database design](docs/database-design.md) — entities, constraints, indexes, relations, and migration notes.
- [API documentation](docs/api-documentation.md) — authentication, chat, symptom, pagination, and error contracts.
- [AI safety](docs/ai-safety.md) — emergency behavior, output controls, privacy, and known limitations.

## CI/CD

Pull requests run the `test` check (`.github/workflows/ci.yml`); XOFO deploys QA, Staging and Production through `.github/workflows/deploy.yml`. Setup and failure testing are in [docs/CICD.md](docs/CICD.md).
