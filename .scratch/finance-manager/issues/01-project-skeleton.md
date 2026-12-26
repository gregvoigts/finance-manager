# 01: Project skeleton

Status: resolved

Spec: [spec.md](../spec.md), sections: Architecture, Tests, Before the first commit

## Goal

`docker compose up` starts the app and Postgres, and the browser shows a German placeholder page served by the backend.

## Acceptance criteria

- [x] The app applies its database migrations on startup; Postgres is not reachable from the network
- [x] Database contents survive recreating both containers
- [x] Backend tests run against a real Postgres with one documented command
- [x] `.gitignore` excludes build output, secrets and `*.csv` except test fixtures
- [x] The README covers installation, development setup, and the lack of HTTPS
