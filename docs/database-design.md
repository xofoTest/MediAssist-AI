# Database design

The Python application uses SQLite, initialized with `CREATE TABLE IF NOT EXISTS` when the Flask app starts. The default local file is `instance/mediassist.sqlite3`, configurable with `DATABASE_PATH`. The SQLite setup is intended for local development and a single application instance, not as an implicit production deployment recommendation.

## Entities and relations

| Table | Key data | Relations and constraints |
|---|---|---|
| `users` | Integer ID, case-insensitive unique email, password hash, creation time | User owns conversations and symptom sessions; foreign keys are enabled. |
| `conversations` | UUID text ID, owner ID, title, created/updated timestamps | Indexed by owner and most-recent update. |
| `messages` | Integer ID, conversation ID, role, text and timestamp | Role is `user` or `assistant`; indexed by conversation and sequence ID. |
| `symptom_sessions` | UUID text ID, owner ID, symptom, duration, self-reported severity, optional description, saved general guidance and timestamp | Severity constrained to 1–10; indexed by owner and creation date. |

All user-facing record lookups include the current user's ID. Foreign keys and deletion behavior prevent cross-account access. Queries use bound parameters.

## Operations and migration

The application creates missing tables and indexes on startup. It does not currently have a schema-versioning or migration tool; any future schema changes that require altering existing installations should introduce a migration strategy and backup/restore procedure before deployment. Tests use isolated temporary SQLite files and never touch a developer's local data.

No retention or automatic purge policy is implemented. Production operators must establish one with privacy and legal review. For a multi-instance production service, evaluate a managed database and migration tooling rather than sharing a local SQLite file.
