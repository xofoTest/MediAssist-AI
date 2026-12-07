# Local setup guide

## Prerequisites

- Node.js 20.9+ and npm
- .NET 10 SDK
- PostgreSQL (local instance or disposable development database)
- `dotnet-ef` 10.0.15 for applying migrations
- An OpenAI API key only for live AI requests; tests use doubles and do not need a real key

## Configure environment

Copy the root `.env.example` as a reference, then set the variables in your shell, IDE, or secret manager. ASP.NET Core does not automatically load `.env` files. Never commit actual credentials. `ConnectionStrings__DefaultConnection` and `Jwt__SigningKey` are required for API startup; signing key must be at least 32 bytes. `OpenAI__ApiKey` is needed only for live AI operations.

Frontend API origins:

- `NEXT_PUBLIC_API_BASE_URL`: API origin used for application data from browser code (default `http://localhost:5000`).
- `API_BASE_URL`: server-side API origin used by Next.js auth proxy (defaults to the public setting and then `http://localhost:5000`).

Backend settings use standard ASP.NET Core environment keys: `ConnectionStrings__DefaultConnection`, `Jwt__SigningKey`, `Jwt__Issuer`, `Jwt__Audience`, and `OpenAI__ApiKey`. OpenAI secrets may instead be configured with .NET User Secrets:

```powershell
cd backend
dotnet user-secrets set "OpenAI:ApiKey" "YOUR_OPENAI_API_KEY" --project .\MediAssist.API\MediAssist.API.csproj
```

Never expose the provider key to frontend environment variables.

## PostgreSQL and migrations

Create a local database and a dedicated local user/password using your PostgreSQL tooling. Set `ConnectionStrings__DefaultConnection` in the backend process environment, for example:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=mediassist;Username=postgres;Password=YOUR_LOCAL_PASSWORD"
$env:Jwt__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

Install EF tooling once if needed, then apply committed migrations from the backend folder:

```powershell
cd backend
dotnet tool install --global dotnet-ef --version 10.0.15
dotnet ef database update --project .\MediAssist.Infrastructure\MediAssist.Infrastructure.csproj --startup-project .\MediAssist.API\MediAssist.API.csproj
```

For an already installed tool, use `dotnet tool update --global dotnet-ef --version 10.0.15`. Inspect migration SQL and use a disposable database before applying changes to shared environments.

## Start services locally

Start the API in one terminal (after configuration and database migration):

```powershell
cd backend
dotnet run --project .\MediAssist.API\MediAssist.API.csproj
```

The development API listens on configured ASP.NET Core URLs (usually `http://localhost:5000` for this repository); check console output. Development Swagger is `/swagger` and health check is `/api/health`.

Install and start Next.js in a second terminal:

```powershell
cd frontend
npm ci
npm run dev
```

Open <http://localhost:3000>. Set `API_BASE_URL` and `NEXT_PUBLIC_API_BASE_URL` to the reachable API origin if defaults are not suitable. PostgreSQL must be reachable before protected features are used. OpenAI configuration is required for actual AI workflows; provider failures are displayed as errors, not successful responses.

## Tests and checks

From `frontend/`:

```powershell
npm test
npm run lint
npx tsc --noEmit
npm run build
```

`npm test` runs Node's built-in test runner for frontend contracts and then the backend .NET tests. From `backend/`:

```powershell
dotnet test MediAssist.sln
dotnet build MediAssist.sln
```

Backend integration tests use in-memory SQLite and a stub AI orchestrator/client; they do not require PostgreSQL or OpenAI. Before release, also exercise migration upgrades, PostgreSQL-specific behavior, backup/restore, secret rotation, and provider failure scenarios in an isolated environment.
