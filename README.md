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

The API requires the database connection string and valid JWT key at startup, but does not connect to PostgreSQL until a database operation is requested. Apply EF Core migrations when persistence features are added.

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
dotnet build .\MediAssist.sln
```

No test framework is included in this initial foundation; no business-feature tests are present yet.
