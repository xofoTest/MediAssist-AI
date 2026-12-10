# Local setup guide

## Prerequisites

- Python 3.11 or later
- pip and venv
- An OpenCode Zen API key only if live AI chat responses are needed

## Install and run

From the repository root:

```powershell
python -m venv .venv
.venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
python app.py
```

On macOS/Linux, activate with `source .venv/bin/activate`. Open <http://127.0.0.1:5000>. Flask initializes a local SQLite database at `instance/mediassist.sqlite3` on first run.

## Configuration

The application reads configuration from its process environment; it does not automatically load `.env` files. Set these values in a local shell, IDE, or secret manager:

- `SESSION_SECRET`: a unique, random secret for signing browser sessions. Required for production; development generates an ephemeral value if not set.
- `DATABASE_PATH`: optional SQLite file path; defaults to `instance/mediassist.sqlite3`.
- `OPENCODE_API_KEY`: optional server-only credential for OpenCode Zen chat completions. Never expose this to the browser or commit a real key.
- `OPENCODE_MODEL`: optional OpenCode model name, defaults to `gpt-6-luna`.

The chat service sends OpenAI-compatible chat-completion requests to `https://opencode.ai/zen/v1/chat/completions`. Set the key in the server process environment or secret manager; the application does not load `.env` files automatically.
- `FLASK_ENV=production`: enables secure session cookies when served over HTTPS.

For example, set secrets through your deployment environment rather than creating a committed local configuration file. `.env.example` contains placeholders only.

## Tests and checks

```powershell
python -m pip install -r requirements-dev.txt
python -m pytest -q
python -m compileall -q app.py mediassist tests
```

Tests use temporary databases and mock OpenCode responses, so they do not require a live model or external API key. The health endpoint is `GET /api/health`.

## Application behavior

The Flask application serves account registration and login, a protected dashboard, chat conversations, symptom check-ins and health history. Forms have CSRF protection; user records are isolated by account. Passwords are salted hashes. OpenCode calls are made only from the Python server when `OPENCODE_API_KEY` is configured. The default model is `gpt-6-luna`; set `OPENCODE_MODEL` to override it. Without a provider key, the chat clearly reports that the AI service is not configured. Emergency language in chat is handled with a conservative immediate message, but automated checks can miss emergencies and the service is not monitored.

SQLite is intended for local development and a single application instance. Production deployments should select a database strategy appropriate for their traffic, use HTTPS and a strong persistent session secret, configure secure cookies, add abuse/rate controls, and establish backups and privacy-preserving monitoring.
