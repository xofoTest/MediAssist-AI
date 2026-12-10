# Architecture

MediAssist AI is a Python Flask application. Flask routes handle web requests, validate submitted forms, enforce account ownership, and render Jinja templates. SQLite stores accounts, conversations, messages and symptom sessions. Static CSS and server-rendered HTML provide the browser interface.

```text
Browser (HTML forms, CSS)
       │
       ▼
Flask routes and session authentication
       ├── Jinja templates for landing, account and health workflows
       ├── SQLite persistence (users, conversations, messages, symptoms)
       └── Optional server-side OpenAI chat completion
```

## Runtime components

- `app.py` creates the Flask app and runs it for local development.
- `mediassist/__init__.py` defines app construction, route handlers, validation, authentication, persistence and the optional AI integration.
- `mediassist/templates/` contains server-rendered pages and forms; `mediassist/static/styles.css` provides the responsive UI.
- SQLite tables are initialized when the app is created. User queries always filter by the authenticated account.

## Main data flows

### Authentication

Registration validates the email and password, and stores the password as a Werkzeug salted hash. Flask's signed session cookie contains only the user ID. Mutating forms include a session-bound CSRF token. The production session secret is read from `SESSION_SECRET` and must remain private and stable between app restarts.

### Conversations

A conversation is scoped to its owner. User messages and assistant replies are saved together. If `OPENAI_API_KEY` is configured, the server sends the prompt to the OpenAI chat completion API using a cautious general-information system prompt; credentials are never sent to or stored in browser code. Emergency keyword checks bypass the model and provide urgent-care language. If no key is configured, the app states that the AI service is unavailable rather than pretending it generated a response.

### Symptom workflows

A user can save one symptom, duration, self-reported severity and optional context. The app validates these inputs and returns cautious, non-diagnostic general guidance. It does not claim to diagnose a condition or provide a clinical risk score. Symptom records are account-scoped and appear in health history.

## Security and operations

- Keep `SESSION_SECRET` and `OPENAI_API_KEY` in the runtime environment or managed secret store.
- Production cookies are marked Secure when `FLASK_ENV=production`; terminate TLS at the app or trusted ingress.
- CSRF tokens protect all POST forms. Passwords are hashed and database access is parameterized.
- SQLite is for local development. A production database, rate limiting, backups and privacy-preserving monitoring should be planned for deployment.
- This app is not monitored for emergencies. AI output and emergency keyword matching are fallible; the service is not a substitute for qualified medical care.

The former ASP.NET Core and Next.js implementation remains under `backend/` and `frontend/` for migration reference only. Current Python tests are in `tests/` and use isolated temporary SQLite files without a live OpenAI key.
