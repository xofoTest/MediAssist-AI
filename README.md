# MediAssist AI

MediAssist AI is the foundation for an AI-powered health information assistant. The current frontend is an informational welcome page; chat, health-information workflows, and user-facing authentication are intentionally out of scope for this setup stage.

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
- `OpenAI__ApiKey`: optional unless the backend OpenAI client is used; configure it only in the backend process environment.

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

In Development, interactive documentation is at `/swagger`. The API-only authentication endpoints are:

- `POST /api/v1/auth/register` — JSON `{ "email": "person@example.com", "password": "..." }`; creates the account and returns access/refresh tokens.
- `POST /api/v1/auth/login` — same credentials; invalid credentials receive a generic `401`.
- `POST /api/v1/auth/refresh` — JSON `{ "refreshToken": "..." }`; consumes the token and returns a replacement token pair.
- `POST /api/v1/auth/logout` — authenticated; JSON `{ "refreshToken": "..." }`; revokes that user’s refresh token.
- `GET /api/v1/auth/me` — authenticated; returns only the current user’s public ID, email and user name.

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

The chat and symptom APIs require the same bearer token. They scope all reads and writes to its authenticated user ID (never an ID from the request body), return resources as `{ "data": ... }`, and return validation/not-found errors as `{ "error": { "code": ..., "message": ... } }`. Conversation lists, message history and symptom-session lists accept `page` (default 1) and `pageSize` (defaults 20/50/20; maximum 100); paginated responses include `items`, `page`, `pageSize` and `totalCount`. User messages are always stored with the `User` role; assistant responses are written by the internal server-side `ConversationMessageWriter`, not a public endpoint. Symptom severity is a user-reported value from 1 to 10 and no clinical risk score is calculated. Session status updates use `PATCH /api/v1/symptoms/sessions/{id}` and allow only `Active`, `Completed` or `Archived`.

Available authenticated endpoints are `POST/GET /api/v1/chat/conversations`, `GET/PATCH/DELETE /api/v1/chat/conversations/{id}`, `POST/GET /api/v1/chat/conversations/{id}/messages`, `POST/GET /api/v1/symptoms/sessions`, `POST /api/v1/symptoms/sessions/{id}/entries`, `GET/PATCH/DELETE /api/v1/symptoms/sessions/{id}`. In Development, request and response schemas are available in Swagger at `/swagger`.

The repository’s integration tests exercise authentication and the conversation, message and symptom API workflows against isolated SQLite test databases; production persistence remains PostgreSQL. Apply the new `AddCoreApiFields` migration with the existing `dotnet ef database update` command before using the APIs against an existing database.

## Run the frontend (PowerShell)

```powershell
cd frontend
npm ci
npm run dev
```

Open <http://localhost:3000>. The approved welcome page is implemented in the Next.js App Router, with Tailwind CSS and a shadcn/ui-style component setup. `npm run build` creates the production build.

## Run the backend (PowerShell)

Start PostgreSQL separately, then set local settings and run the API in a second PowerShell session:

```powershell
cd backend
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=mediassist;Username=postgres;Password=YOUR_LOCAL_PASSWORD"
$env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:OpenAI__ApiKey = "YOUR_OPENAI_API_KEY" # Optional until an AI request is made

dotnet run --project .\MediAssist.API\MediAssist.API.csproj
```

In Development, Swagger UI is available at `/swagger`, and the health endpoint is `GET /api/health`. CORS permits `http://localhost:3000` by default; adjust `Cors:AllowedOrigins` for other local frontend origins. OpenAI calls are made only from Infrastructure through the .NET backend.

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
