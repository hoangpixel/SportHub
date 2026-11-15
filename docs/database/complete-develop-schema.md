# Complete the develop database tables

> Historical develop-only supplement. For the integrated Venue-Court-Schedule
> branch, follow `DATABASE_INTEGRATION.md` and use
> `supplement-integrated-schema.sql` after EF migrations instead. Do not run
> this older script on `sporthub_integrated`.

`complete-develop-schema.sql` supplements the five EF migrations in develop
commit `4539a58aedcdf726522cb14ecb7bac5dfa798772`. Those migrations create ten
business tables; `sporthub.dbml` describes thirty logical business tables.

The script creates the twenty missing tables and forty-five foreign keys in
`sporthub_db`. It does not modify existing tables, insert seed data, or modify
the EF migration history. The resulting database has thirty business tables
and one `__EFMigrationsHistory` table.

## Existing EF table names

Existing auth, ranking, and chat tables retain their EF names and definitions.
Do not create separate snake_case copies of these tables:

| DBML name | Existing EF table |
| --- | --- |
| user_roles | UserRoles |
| role_permissions | RolePermissions |
| user_profiles | UserProfiles |
| user_sport_ranks | UserSportRanks |
| support_conversations | Conversations |
| support_messages | Messages |

The local Windows MySQL server has `lower_case_table_names=1`, so these names
are displayed in lowercase. This supplement targets that local setup, not a
case-sensitive server. References from new tables use the existing user and
sport primary keys. Existing columns retain the EF schema; this is not a
conversion of every table to the DBML column naming or types.

The final DBML relation from `support_conversations.id` to
`support_conversations.last_message_at` uses the invalid operator `?<?` and
connects incompatible key/date columns. It is not applied. Existing chat
relationships remain exactly as defined by the EF migrations.

## Apply once

1. Apply the five develop migrations to `sporthub_db` first.
2. Back up the database. Confirm none of the twenty new tables already exist.
3. In a MySQL client connected to the intended local server, run
   `SOURCE D:/NET/SportHub/docs/database/complete-develop-schema.sql;`.
4. Verify thirty-one tables, fifty-six foreign keys, and the original five
   entries in `__EFMigrationsHistory`.

This script is intentionally not idempotent: it fails rather than silently
accepting an existing table with a different schema. MySQL DDL is not
transactionally rolled back; inspect any partial application before retrying.

## Application limitations

The integrated branch now includes the develop ranking/chat entities and a
reconciled migration chain. This historical script still overlaps the five
Venue-Court-Schedule tables created by the new migration. Do not run it on an
integrated database. No unapplied EF migration is marked as applied by this
SQL script. See `DATABASE_INTEGRATION.md` for the supported fresh setup and
limitations for existing databases.
