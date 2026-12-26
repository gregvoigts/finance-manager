# 14: Backup and restore guide

Status: ready-for-agent
Blocked by: 01

Spec: [spec.md](../spec.md), sections: Documentation

## Goal

The owner can back up the database and restore it.

## Acceptance criteria

- [ ] The README gives a `pg_dump` command, an example cron job and restore steps
- [ ] The steps were run once against the Compose setup, restoring into an empty database
- [ ] The README warns that backups contain financial data and the unencrypted AI key
