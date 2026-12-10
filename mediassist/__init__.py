from __future__ import annotations

import hmac
import json
import os
import re
import secrets
import sqlite3
import urllib.error
import urllib.request
from datetime import datetime, timezone
from functools import wraps
from pathlib import Path
from uuid import uuid4

from flask import (
    Flask,
    abort,
    current_app,
    flash,
    g,
    jsonify,
    redirect,
    render_template,
    request,
    session,
    url_for,
)
from werkzeug.security import check_password_hash, generate_password_hash


SCHEMA = """
CREATE TABLE IF NOT EXISTS users (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    email TEXT NOT NULL COLLATE NOCASE UNIQUE,
    password_hash TEXT NOT NULL,
    created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS conversations (
    id TEXT PRIMARY KEY,
    user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    title TEXT NOT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS messages (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    conversation_id TEXT NOT NULL REFERENCES conversations(id) ON DELETE CASCADE,
    role TEXT NOT NULL CHECK (role IN ('user', 'assistant')),
    text TEXT NOT NULL,
    created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS symptom_sessions (
    id TEXT PRIMARY KEY,
    user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    symptom TEXT NOT NULL,
    duration TEXT NOT NULL,
    severity INTEGER NOT NULL CHECK (severity BETWEEN 1 AND 10),
    description TEXT NOT NULL DEFAULT '',
    analysis TEXT NOT NULL,
    created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_conversations_user_updated
    ON conversations(user_id, updated_at DESC);
CREATE INDEX IF NOT EXISTS ix_symptom_sessions_user_created
    ON symptom_sessions(user_id, created_at DESC);
CREATE INDEX IF NOT EXISTS ix_messages_conversation
    ON messages(conversation_id, id);
"""

EMAIL_RE = re.compile(r"^[^\s@]+@[^\s@]+\.[^\s@]+$")
DURATIONS = {
    "Less than a day",
    "1-3 days",
    "4-7 days",
    "More than a week",
    "On and off for a while",
}
EMERGENCY_TERMS = (
    "chest pain",
    "difficulty breathing",
    "can't breathe",
    "cannot breathe",
    "overdose",
    "suicid",
    "stroke",
)


def _now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def _connect(path: str) -> sqlite3.Connection:
    connection = sqlite3.connect(path)
    connection.row_factory = sqlite3.Row
    connection.execute("PRAGMA foreign_keys = ON")
    return connection


def get_db() -> sqlite3.Connection:
    if "db" not in g:
        g.db = _connect(current_app_config_database())
    return g.db


def current_app_config_database() -> str:
    return current_app.config["DATABASE"]


def create_app(test_config: dict | None = None) -> Flask:
    app = Flask(__name__, instance_relative_config=True)
    default_db = os.environ.get("DATABASE_PATH") or str(Path(app.instance_path) / "mediassist.sqlite3")
    app.config.from_mapping(
        SECRET_KEY=os.environ.get("SESSION_SECRET") or secrets.token_hex(32),
        DATABASE=default_db,
        SESSION_COOKIE_HTTPONLY=True,
        SESSION_COOKIE_SAMESITE="Lax",
        SESSION_COOKIE_SECURE=os.environ.get("FLASK_ENV") == "production",
        MAX_CONTENT_LENGTH=16 * 1024,
    )
    if test_config:
        app.config.update(test_config)

    Path(app.instance_path).mkdir(parents=True, exist_ok=True)
    Path(app.config["DATABASE"]).parent.mkdir(parents=True, exist_ok=True)
    connection = _connect(app.config["DATABASE"])
    try:
        connection.executescript(SCHEMA)
    finally:
        connection.close()

    app.teardown_appcontext(close_db)
    app.before_request(validate_csrf)
    app.context_processor(template_context)

    @app.get("/")
    def home():
        return render_template("home.html")

    @app.route("/register", methods=["GET", "POST"])
    def register():
        if request.method == "POST":
            email = request.form.get("email", "").strip().lower()
            password = request.form.get("password", "")
            confirmation = request.form.get("confirmation", "")
            error = validate_registration(email, password, confirmation)
            if error:
                flash(error, "error")
                return render_template("auth.html", mode="register", email=email), 200
            try:
                connection = get_db()
                cursor = connection.execute(
                    "INSERT INTO users(email, password_hash, created_at) VALUES (?, ?, ?)",
                    (email, generate_password_hash(password), _now()),
                )
                connection.commit()
            except sqlite3.IntegrityError:
                flash("An account with that email already exists.", "error")
                return render_template("auth.html", mode="register", email=email), 200
            session.clear()
            session["user_id"] = cursor.lastrowid
            return redirect(url_for("dashboard"))
        return render_template("auth.html", mode="register", email="")

    @app.route("/login", methods=["GET", "POST"])
    def login():
        if request.method == "POST":
            email = request.form.get("email", "").strip().lower()
            password = request.form.get("password", "")
            error = validate_login(email, password)
            if error:
                flash(error, "error")
                return render_template("auth.html", mode="login", email=email), 200
            user = get_db().execute("SELECT * FROM users WHERE email = ?", (email,)).fetchone()
            if not user or not check_password_hash(user["password_hash"], password):
                flash("The email or password was not recognized.", "error")
                return render_template("auth.html", mode="login", email=email), 200
            session.clear()
            session["user_id"] = user["id"]
            return redirect(url_for("dashboard"))
        return render_template("auth.html", mode="login", email="")

    @app.post("/logout")
    @login_required
    def logout():
        session.clear()
        flash("You have signed out.", "success")
        return redirect(url_for("login"))

    @app.get("/dashboard")
    @login_required
    def dashboard():
        connection = get_db()
        user_id = g.user["id"]
        conversations = connection.execute(
            "SELECT id, title, updated_at FROM conversations WHERE user_id = ? ORDER BY updated_at DESC LIMIT 3",
            (user_id,),
        ).fetchall()
        symptoms = connection.execute(
            "SELECT id, symptom AS title, created_at AS updated_at FROM symptom_sessions WHERE user_id = ? ORDER BY created_at DESC LIMIT 3",
            (user_id,),
        ).fetchall()
        recent = sorted(
            [dict(row, kind="Conversation", href=url_for("chat", conversation=row["id"])) for row in conversations]
            + [dict(row, kind="Symptom check", href=url_for("symptoms", session_id=row["id"])) for row in symptoms],
            key=lambda row: row["updated_at"],
            reverse=True,
        )[:3]
        return render_template("dashboard.html", recent=recent)

    @app.route("/chat", methods=["GET", "POST"])
    @login_required
    def chat():
        connection = get_db()
        user_id = g.user["id"]
        if request.method == "POST":
            action = request.form.get("action")
            if action == "new":
                conversation_id = str(uuid4())
                now = _now()
                connection.execute(
                    "INSERT INTO conversations(id, user_id, title, created_at, updated_at) VALUES (?, ?, ?, ?, ?)",
                    (conversation_id, user_id, "New conversation", now, now),
                )
                connection.commit()
                return redirect(url_for("chat", conversation=conversation_id))
            if action == "send":
                message = request.form.get("message", "").strip()
                conversation_id = request.form.get("conversation_id", "")
                if not message or len(message) > 2000:
                    flash("Enter a message of up to 2,000 characters.", "error")
                    return redirect(url_for("chat", conversation=conversation_id))
                conversation = connection.execute(
                    "SELECT * FROM conversations WHERE id = ? AND user_id = ?",
                    (conversation_id, user_id),
                ).fetchone()
                if not conversation:
                    abort(404)
                answer = assistant_reply(message, conversation_id)
                now = _now()
                title = conversation["title"]
                if title == "New conversation":
                    title = message[:60] + ("…" if len(message) > 60 else "")
                connection.execute(
                    "INSERT INTO messages(conversation_id, role, text, created_at) VALUES (?, 'user', ?, ?)",
                    (conversation_id, message, now),
                )
                connection.execute(
                    "INSERT INTO messages(conversation_id, role, text, created_at) VALUES (?, 'assistant', ?, ?)",
                    (conversation_id, answer, now),
                )
                connection.execute(
                    "UPDATE conversations SET title = ?, updated_at = ? WHERE id = ? AND user_id = ?",
                    (title, now, conversation_id, user_id),
                )
                connection.commit()
                return redirect(url_for("chat", conversation=conversation_id))
            abort(400)

        conversations = connection.execute(
            "SELECT id, title, updated_at FROM conversations WHERE user_id = ? ORDER BY updated_at DESC LIMIT 30",
            (user_id,),
        ).fetchall()
        selected_id = request.args.get("conversation", "")
        selected = None
        messages = []
        if selected_id:
            selected = connection.execute(
                "SELECT * FROM conversations WHERE id = ? AND user_id = ?",
                (selected_id, user_id),
            ).fetchone()
            if not selected:
                abort(404)
            messages = connection.execute(
                "SELECT role, text, created_at FROM messages WHERE conversation_id = ? ORDER BY id",
                (selected_id,),
            ).fetchall()
        return render_template(
            "chat.html", conversations=conversations, selected=selected, messages=messages
        )

    @app.route("/symptoms", methods=["GET", "POST"])
    @login_required
    def symptoms():
        if request.method == "POST":
            symptom = request.form.get("symptom", "").strip()
            duration = request.form.get("duration", "")
            description = request.form.get("description", "").strip()
            try:
                severity = int(request.form.get("severity", ""))
            except ValueError:
                severity = 0
            if not symptom or len(symptom) > 200:
                flash("Enter a symptom using 1 to 200 characters.", "error")
                return render_template("symptoms.html", form=request.form, result=None), 200
            if duration not in DURATIONS:
                flash("Choose how long the symptom has been happening.", "error")
                return render_template("symptoms.html", form=request.form, result=None), 200
            if not 1 <= severity <= 10:
                flash("Choose a severity between 1 and 10.", "error")
                return render_template("symptoms.html", form=request.form, result=None), 200
            if len(description) > 2000:
                flash("Keep additional details to 2,000 characters or fewer.", "error")
                return render_template("symptoms.html", form=request.form, result=None), 200
            result = symptom_guidance(symptom, severity)
            session_id = str(uuid4())
            get_db().execute(
                "INSERT INTO symptom_sessions(id, user_id, symptom, duration, severity, description, analysis, created_at) "
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                (session_id, g.user["id"], symptom, duration, severity, description, result, _now()),
            )
            get_db().commit()
            return redirect(url_for("symptoms", session_id=session_id))

        result = None
        form = {}
        session_id = request.args.get("session_id", "")
        if session_id:
            result = get_db().execute(
                "SELECT * FROM symptom_sessions WHERE id = ? AND user_id = ?",
                (session_id, g.user["id"]),
            ).fetchone()
            if not result:
                abort(404)
            form = dict(result)
        return render_template("symptoms.html", form=form, result=result)

    @app.get("/history")
    @login_required
    def history():
        connection = get_db()
        conversations = connection.execute(
            "SELECT id, title, updated_at FROM conversations WHERE user_id = ? ORDER BY updated_at DESC",
            (g.user["id"],),
        ).fetchall()
        symptoms = connection.execute(
            "SELECT id, symptom, created_at FROM symptom_sessions WHERE user_id = ? ORDER BY created_at DESC",
            (g.user["id"],),
        ).fetchall()
        return render_template(
            "history.html",
            conversations=conversations,
            symptoms=symptoms,
            active_tab=request.args.get("tab", "conversations"),
        )

    @app.post("/history/delete")
    @login_required
    def delete_history():
        kind = request.form.get("kind")
        entry_id = request.form.get("entry_id", "")
        table = "conversations" if kind == "conversation" else "symptom_sessions" if kind == "symptom" else None
        if not table:
            abort(400)
        get_db().execute(
            f"DELETE FROM {table} WHERE id = ? AND user_id = ?", (entry_id, g.user["id"])
        )
        get_db().commit()
        flash("Saved item deleted.", "success")
        return redirect(url_for("history", tab="symptoms" if kind == "symptom" else "conversations"))

    @app.get("/api/health")
    def health():
        return jsonify(status="ok", service="mediassist-python")

    return app


def close_db(_error=None) -> None:
    connection = g.pop("db", None)
    if connection is not None:
        connection.close()


def validate_csrf() -> None:
    if request.method != "POST":
        return
    expected = session.get("csrf_token", "")
    supplied = request.form.get("csrf_token", "")
    if not expected or not hmac.compare_digest(expected, supplied):
        abort(400, description="The form expired. Reload the page and try again.")


def template_context() -> dict:
    if "csrf_token" not in session:
        session["csrf_token"] = secrets.token_urlsafe(32)
    user = None
    if session.get("user_id"):
        user = get_db().execute("SELECT id, email FROM users WHERE id = ?", (session["user_id"],)).fetchone()
        if user is None:
            session.clear()
    return {"csrf_token": session.get("csrf_token", ""), "current_user": user}


def login_required(view):
    @wraps(view)
    def wrapped(*args, **kwargs):
        if not session.get("user_id"):
            return redirect(url_for("login"))
        user = get_db().execute(
            "SELECT id, email FROM users WHERE id = ?", (session["user_id"],)
        ).fetchone()
        if not user:
            session.clear()
            return redirect(url_for("login"))
        g.user = user
        return view(*args, **kwargs)

    return wrapped


def validate_registration(email: str, password: str, confirmation: str) -> str:
    if not EMAIL_RE.match(email):
        return "Enter a valid email address."
    if len(password) < 12:
        return "Use a password with at least 12 characters."
    if password != confirmation:
        return "Your passwords do not match."
    return ""


def validate_login(email: str, password: str) -> str:
    if not EMAIL_RE.match(email):
        return "Enter a valid email address."
    if not password:
        return "Enter your password."
    return ""


def assistant_reply(message: str, session_id: str) -> str:
    lower = message.lower()
    if any(term in lower for term in EMERGENCY_TERMS):
        return (
            "Your message may describe an urgent situation. Please seek emergency help now or contact "
            "your local emergency number. In India, call 112. This service is not monitored for emergencies. "
            "Automated warnings can miss urgent situations."
        )

    api_key = os.environ.get("OPENCODE_API_KEY")
    if api_key:
        base_url = os.environ.get(
            "OPENCODE_BASE_URL", "https://opencode.ai/inference/go"
        ).rstrip("/")
        payload = {
            "model": os.environ.get("OPENCODE_MODEL", "gpt-6-luna"),
            "instructions": (
                "You are MediAssist, a cautious general health information assistant. Never diagnose, "
                "prescribe, or claim certainty. Encourage professional care, explain uncertainty, and "
                "direct possible emergencies to local emergency services. Be concise and compassionate."
            ),
            "input": message,
        }
        request_data = json.dumps(payload).encode("utf-8")
        provider_request = urllib.request.Request(
            f"{base_url}/openai/v1/responses",
            data=request_data,
            headers={
                "Authorization": f"Bearer {api_key}",
                "Content-Type": "application/json",
                "User-Agent": "MediAssist/1.0",
                "x-opencode-session": f"ses_{session_id}",
            },
            method="POST",
        )
        try:
            with urllib.request.urlopen(provider_request, timeout=20) as response:
                result = json.loads(response.read().decode("utf-8"))
            answer = "".join(
                content["text"]
                for item in result["output"]
                if item["type"] == "message"
                for content in item["content"]
                if content["type"] == "output_text"
            ).strip()
            if answer:
                return answer + "\n\nThis is general information, not a diagnosis or a substitute for professional care."
            return "The assistant is temporarily unavailable. Please try again later or speak with a qualified health professional."
        except (urllib.error.URLError, TimeoutError, ValueError, KeyError, IndexError, TypeError, AttributeError):
            return "The assistant is temporarily unavailable. Please try again later or speak with a qualified health professional."

    return (
        "I can help you explore general health information, but the AI service is not configured for this "
        "installation yet. Please speak with a qualified health professional for advice specific to you. "
        "If this may be urgent, contact local emergency services."
    )


def symptom_guidance(symptom: str, severity: int) -> str:
    if severity >= 8:
        guidance = "Because you described this as intense, consider contacting a qualified health professional promptly."
    else:
        guidance = "Consider noting when this began and what seems to change it, and discuss persistent concerns with a qualified health professional."
    return (
        f"You shared {symptom.lower()} with a reported intensity of {severity}/10. {guidance} "
        "Seek urgent care if symptoms become severe, rapidly worsen, or feel alarming. This reflection cannot diagnose a condition."
    )
