# Database design

The production provider is PostgreSQL through EF Core/Npgsql. Schema changes are checked in as migrations under `backend/MediAssist.Infrastructure/Persistence/Migrations/`. The integration suite substitutes an in-memory SQLite database; this speeds up isolated tests but does not replace testing migrations against PostgreSQL before deployment.

## Entities and relations

| Table / entity | Key data | Relations and constraints |
| --- | --- | --- |
| ASP.NET Identity users (`AspNetUsers`) | GUID ID, email/normalized email, password hash, timestamps | Normalized email is unique. One user owns many conversations and symptom sessions; user deletion cascades. |
| `RefreshTokens` | GUID ID, user ID, family ID, SHA-256 token hash, expiry, creation and revocation timestamps | Unique hash; indexed by user and token family. Raw refresh values are not stored. User deletion cascades. |
| `Conversations` | GUID ID, user ID, title, created/updated timestamps | Title is required and at most 200 characters; indexed by owner. A conversation has many messages. |
| `Messages` | GUID ID, conversation ID, role, text, sequence, optional structured assistant JSON, timestamps | Unique `(ConversationId, Sequence)`; text capped at 10,000 characters; deleting the conversation cascades. |
| `SymptomSessions` | GUID ID, user ID, status, timestamps | Status is constrained to Active, Completed, or Archived; indexed by owner. A session has entries and analyses. |
| `SymptomEntries` | GUID ID, session ID, symptom name, duration, severity, description, onset, timestamps | Severity constrained to 1–10; name 200, duration 100, description 2,000 characters; indexed by session. |
| `SymptomAnalyses` | GUID ID, session ID, structured response JSON, timestamps | Indexed by session and creation time; session deletion cascades. |

Tracked domain records use UTC `DateTimeOffset` timestamps maintained by `MediAssistDbContext`. Resource access must still be scoped by authenticated owner in application queries; GUID identifiers are not authorization controls.

## Migrations

Migration history begins with Identity and application persistence, then adds a unique normalized-email constraint and subsequent API/AI response fields. To apply migrations, see [setup-guide.md](setup-guide.md). Review generated SQL and test both upgrade and rollback/restore procedures against a disposable PostgreSQL database before a production rollout. No real production database migration was run as part of this QA stage.

## Query and retention considerations

Conversation and symptom list endpoints return paginated results. Message ordering is by its per-conversation sequence; symptom entries and analyses are ordered by creation time. The frontend currently requests a bounded first page for its lists. No automated health-record retention or purge policy is implemented; operators must define one with privacy and legal review before deployment.
