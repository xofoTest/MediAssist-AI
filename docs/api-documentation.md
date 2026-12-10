# Application routes

MediAssist is a server-rendered Flask application rather than a separate browser/API service. Browser forms submit to the routes below. All data-changing form requests require the session-bound `csrf_token` hidden field; unauthenticated access to health-history routes redirects to sign-in. Records are scoped to the signed-in user.

| Method and route | Auth | Purpose |
|---|---|---|
| `GET /` | Public | Landing page and health disclaimer. |
| `GET, POST /register` | Public | Create an account with email, 12-character-minimum password and confirmation. |
| `GET, POST /login` | Public | Sign in with an existing account. |
| `POST /logout` | Signed in | End the current browser session. |
| `GET /dashboard` | Signed in | Show recent conversation and symptom activity. |
| `GET, POST /chat` | Signed in | Create conversations (`action=new`), view one by `?conversation=<id>`, or submit a message (`action=send`, `conversation_id`, `message`). Text is limited to 2,000 characters. |
| `GET, POST /symptoms` | Signed in | Submit one symptom, duration, self-reported severity (1–10), and optional description; `?session_id=<id>` shows the saved result. |
| `GET /history` | Signed in | View conversations or symptom checks with `?tab=conversations` / `?tab=symptoms`. |
| `POST /history/delete` | Signed in | Delete an owned record by `kind` and `entry_id`. |
| `GET /api/health` | Public | Return `{"status":"ok","service":"mediassist-python"}`. |

HTML errors and validation messages are shown in the rendered page. Requests for another user's conversation or symptom record return 404. Chat uses the optional server-side OpenCode Go integration when `OPENCODE_API_KEY` is configured; without it, the app clearly indicates that live AI is unavailable. Requests use the `gpt-6-luna` model by default, configurable with `OPENCODE_MODEL`, and use `OPENCODE_BASE_URL` for the Go provider base URL. The app does not expose a JSON API for health records.
