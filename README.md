# MediAssist AI

MediAssist AI is a Python web application for general health information. A Flask application serves the landing, account, dashboard, chat, symptom-checker and health-history screens, with SQLite persistence for local use. Assistant messages can use the server-side OpenCode Go API integration when configured; without a key, the app clearly indicates that AI is unavailable. Health responses are informational, not diagnoses or a substitute for professional care.

## Technology

- Python 3.11 or later
- Flask 3.x with Jinja templates and HTML/CSS
- SQLite (created locally on first run)
- pytest for automated tests

The active application entry point is `app.py`; routes, data handling and app construction live in `mediassist/`. The prior `backend/` and `frontend/` trees are retained as legacy source from the former .NET/Next.js implementation and are not used by the Python app, tests, or current CI/deployment workflow.

## Run locally

```sh
python -m venv .venv
# Windows PowerShell: .venv\Scripts\Activate.ps1
# macOS/Linux: source .venv/bin/activate
python -m pip install -r requirements.txt
python app.py
```

Open <http://127.0.0.1:5000>. To enable live chat responses, set `OPENCODE_API_KEY` in the server environment or in a local `.env` file; use an OpenCode Console API key with access to Go. The Go base URL defaults to `https://opencode.ai/inference/go` and can be overridden with `OPENCODE_BASE_URL`; `OPENCODE_MODEL` defaults to `gpt-6-luna`. The server uses OpenAI Responses at `/openai/v1/responses` and sends a stable conversation session header. Configure a persistent random `SESSION_SECRET` outside local development and set `DATABASE_PATH` if the default `instance/mediassist.sqlite3` location is unsuitable. Environment variables take precedence over values in `.env`; keep that file private and never commit real credentials.

## Tests and checks

```sh
python -m pip install -r requirements-dev.txt
python -m pytest -q
python -m compileall -q app.py mediassist tests
```

The tests use isolated temporary SQLite databases and mock OpenCode responses, so they never make live provider calls. The Python service health endpoint is `/api/health`.

## Safety and privacy

- Passwords are stored as salted password hashes, never in plaintext.
- Browser sessions are signed and contain only the authenticated user ID; the secret belongs in the runtime environment.
- Mutating forms use session-bound CSRF tokens, and stored chat/symptom records are scoped to their owner.
- AI is optional and its API key is read only from the server-side `OPENCODE_API_KEY` environment variable. Avoid sharing identifying information or relying on this service for urgent care.
- The included SQLite database is suitable for local development; production deployment should use a managed database, TLS, a strong secret, secure cookies, rate limiting, backups and operational monitoring that does not capture health content.

## Legacy implementation

The `backend/` and `frontend/` directories are preserved for migration reference only. They are not part of the Python application's runtime. Use the Python setup, testing and deployment commands above rather than the former .NET or Node.js commands.
