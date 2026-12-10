import json
import re
import urllib.error

import pytest

import mediassist
from mediassist import assistant_reply, create_app


@pytest.fixture()
def app(tmp_path, monkeypatch):
    monkeypatch.delenv("OPENCODE_API_KEY", raising=False)
    app = create_app(
        {
            "TESTING": True,
            "SECRET_KEY": "pytest-session-secret",
            "DATABASE": str(tmp_path / "mediassist.sqlite3"),
        }
    )
    yield app


@pytest.fixture()
def client(app):
    return app.test_client()


def csrf_token(client, path="/"):
    response = client.get(path)
    assert response.status_code == 200
    match = re.search(rb'name="csrf_token" value="([^"]+)"', response.data)
    assert match, f"No CSRF token found on {path}"
    return match.group(1).decode()


def register(client, email="person@example.test", password="ThoughtfulPass123"):
    token = csrf_token(client, "/register")
    return client.post(
        "/register",
        data={
            "csrf_token": token,
            "email": email,
            "password": password,
            "confirmation": password,
        },
        follow_redirects=True,
    )


def test_landing_has_account_workflows_and_medical_disclaimer(client):
    response = client.get("/")
    assert response.status_code == 200
    assert b'href="/register"' in response.data
    assert b'href="/login"' in response.data
    assert b"not a diagnosis" in response.data.lower()


def test_registration_validation_and_protected_dashboard(client):
    token = csrf_token(client, "/register")
    invalid = client.post(
        "/register",
        data={"csrf_token": token, "email": "not-an-email", "password": "short", "confirmation": "different"},
    )
    assert invalid.status_code == 200
    assert b"Enter a valid email address" in invalid.data

    created = register(client)
    assert created.status_code == 200
    assert b"Welcome to your health space" in created.data

    csrf = csrf_token(client, "/dashboard")
    signed_out = client.post("/logout", data={"csrf_token": csrf}, follow_redirects=True)
    assert b"Sign in to MediAssist" in signed_out.data
    protected = client.get("/history")
    assert protected.status_code == 302
    assert protected.headers["Location"].endswith("/login")


def test_registration_rejects_duplicate_accounts_and_mismatched_passwords(client):
    register(client)
    token = csrf_token(client, "/register")
    duplicate = client.post(
        "/register",
        data={
            "csrf_token": token,
            "email": "PERSON@example.test",
            "password": "ThoughtfulPass123",
            "confirmation": "ThoughtfulPass123",
        },
    )
    assert b"An account with that email already exists" in duplicate.data

    mismatch = client.post(
        "/register",
        data={
            "csrf_token": token,
            "email": "another@example.test",
            "password": "ThoughtfulPass123",
            "confirmation": "DifferentPass123",
        },
    )
    assert b"Your passwords do not match" in mismatch.data


def test_login_rejects_invalid_credentials_and_requires_csrf(client):
    register(client)
    token = csrf_token(client, "/dashboard")
    client.post("/logout", data={"csrf_token": token})

    missing_csrf = client.post("/login", data={"email": "person@example.test", "password": "ThoughtfulPass123"})
    assert missing_csrf.status_code == 400

    token = csrf_token(client, "/login")
    rejected = client.post(
        "/login",
        data={"csrf_token": token, "email": "person@example.test", "password": "WrongPassword123"},
    )
    assert b"email or password was not recognized" in rejected.data

    accepted = client.post(
        "/login",
        data={"csrf_token": token, "email": "PERSON@example.test", "password": "ThoughtfulPass123"},
        follow_redirects=True,
    )
    assert b"Welcome to your health space" in accepted.data


def test_chat_messages_are_owned_and_persisted_in_history(client):
    register(client)
    token = csrf_token(client, "/chat")
    created = client.post("/chat", data={"csrf_token": token, "action": "new"})
    assert created.status_code == 302
    conversation_url = created.headers["Location"]
    conversation_id = conversation_url.rsplit("=", 1)[1]

    token = csrf_token(client, conversation_url)
    sent = client.post(
        "/chat",
        data={
            "csrf_token": token,
            "action": "send",
            "conversation_id": conversation_id,
            "message": "What can help me sleep better?",
        },
        follow_redirects=True,
    )
    assert sent.status_code == 200
    assert b"What can help me sleep better?" in sent.data
    assert b"general health information" in sent.data.lower()

    history = client.get("/history")
    assert b"What can help me sleep better?" in history.data

    csrf = csrf_token(client, "/chat")
    client.post("/logout", data={"csrf_token": csrf})
    register(client, email="other@example.test")
    forbidden = client.get(conversation_url)
    assert forbidden.status_code == 404


def test_symptom_check_validates_saves_and_appears_in_history(client):
    register(client)
    token = csrf_token(client, "/symptoms")
    invalid = client.post(
        "/symptoms",
        data={"csrf_token": token, "symptom": "Headache", "duration": "Less than a day", "severity": "11"},
    )
    assert b"Choose a severity between 1 and 10" in invalid.data

    token = csrf_token(client, "/symptoms")
    checked = client.post(
        "/symptoms",
        data={
            "csrf_token": token,
            "symptom": "Headache",
            "duration": "1-3 days",
            "severity": "4",
            "description": "Intermittent discomfort",
        },
        follow_redirects=True,
    )
    assert checked.status_code == 200
    assert b"Some general things to consider" in checked.data
    assert b"cannot diagnose" in checked.data.lower()
    assert b"Headache" in client.get("/history?tab=symptoms").data


def test_health_endpoint_reports_python_service(client):
    response = client.get("/api/health")
    assert response.status_code == 200
    assert response.json == {"status": "ok", "service": "mediassist-python"}


def test_chat_uses_opencode_go_responses_api_and_adds_health_disclaimer(monkeypatch):
    monkeypatch.setenv("OPENCODE_API_KEY", "placeholder")
    monkeypatch.delenv("OPENCODE_MODEL", raising=False)
    captured = {}

    class ProviderResponse:
        def __enter__(self):
            return self

        def __exit__(self, *_args):
            return False

        def read(self):
            return json.dumps(
                {
                    "output": [
                        {
                            "type": "message",
                            "content": [
                                {"type": "output_text", "text": "Rest and hydration may help."}
                            ],
                        }
                    ]
                }
            ).encode()

    def fake_urlopen(provider_request, timeout):
        captured["url"] = provider_request.full_url
        captured["headers"] = provider_request.headers
        captured["payload"] = json.loads(provider_request.data)
        captured["timeout"] = timeout
        return ProviderResponse()

    monkeypatch.setattr(mediassist.urllib.request, "urlopen", fake_urlopen)

    answer = assistant_reply("What can help me feel better?", "conversation-123")

    assert captured["url"] == "https://opencode.ai/inference/go/openai/v1/responses"
    assert captured["headers"]["Authorization"] == "Bearer placeholder"
    assert captured["headers"]["User-agent"] == "MediAssist/1.0"
    assert captured["headers"]["X-opencode-session"] == "ses_conversation-123"
    assert captured["payload"]["model"] == "gpt-6-luna"
    assert captured["payload"]["input"] == "What can help me feel better?"
    assert "cautious general health information assistant" in captured["payload"]["instructions"]
    assert captured["timeout"] == 20
    assert "Rest and hydration may help." in answer
    assert "not a diagnosis" in answer


def test_chat_uses_configured_opencode_model(monkeypatch):
    monkeypatch.setenv("OPENCODE_API_KEY", "placeholder")
    monkeypatch.setenv("OPENCODE_MODEL", "custom-health-model")
    monkeypatch.setenv("OPENCODE_BASE_URL", "https://provider.example/inference/go/")
    observed_requests = []

    class ProviderResponse:
        def __enter__(self):
            return self

        def __exit__(self, *_args):
            return False

        def read(self):
            return b'{"output":[{"type":"message","content":[{"type":"output_text","text":"General guidance."}]}]}'

    def fake_urlopen(provider_request, timeout):
        observed_requests.append(
            (provider_request.full_url, json.loads(provider_request.data)["model"])
        )
        return ProviderResponse()

    monkeypatch.setattr(mediassist.urllib.request, "urlopen", fake_urlopen)

    assistant_reply("Could you share general guidance?", "conversation-456")

    assert observed_requests == [
        ("https://provider.example/inference/go/openai/v1/responses", "custom-health-model")
    ]


def test_chat_without_opencode_key_returns_unconfigured_message(monkeypatch):
    monkeypatch.delenv("OPENCODE_API_KEY", raising=False)

    def unexpected_request(*_args, **_kwargs):
        pytest.fail("No provider request should be made without an API key")

    monkeypatch.setattr(mediassist.urllib.request, "urlopen", unexpected_request)

    answer = assistant_reply("How can I sleep better?", "conversation-789")

    assert "AI service is not configured" in answer
    assert "qualified health professional" in answer


@pytest.mark.parametrize(
    "provider_failure",
    [urllib.error.URLError("provider detail"), TimeoutError("provider detail")],
)
def test_opencode_failures_return_safe_unavailable_message(monkeypatch, provider_failure):
    monkeypatch.setenv("OPENCODE_API_KEY", "placeholder")
    def failed_request(*_args, **_kwargs):
        raise provider_failure

    monkeypatch.setattr(mediassist.urllib.request, "urlopen", failed_request)

    answer = assistant_reply("What might cause a mild headache?", "conversation-101")

    assert "temporarily unavailable" in answer
    assert "provider detail" not in answer


def test_emergency_chat_short_circuits_without_opencode_request(monkeypatch):
    monkeypatch.setenv("OPENCODE_API_KEY", "placeholder")

    def unexpected_request(*_args, **_kwargs):
        pytest.fail("Emergency messages must not call the AI provider")

    monkeypatch.setattr(mediassist.urllib.request, "urlopen", unexpected_request)

    answer = assistant_reply("I have chest pain", "conversation-112")

    assert "seek emergency help now" in answer
    assert "112" in answer
