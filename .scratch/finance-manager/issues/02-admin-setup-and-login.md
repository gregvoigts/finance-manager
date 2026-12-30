# 02: Admin setup and login

Status: resolved
Blocked by: 01

Spec: [spec.md](../spec.md), sections: Login, Architecture (ownership)

## Goal

The first visitor sets up the admin; after that, everything needs a login.

## Acceptance criteria

- [x] Setup is refused once a user exists, and two simultaneous setup requests create only one user
- [x] API requests without a session are rejected by default, so a new endpoint is protected unless it opts out
- [x] Login, logout and slowed-down repeated failures work
- [x] Sessions survive recreating the app container
- [x] A command in the container resets the password and ends existing sessions; the README documents it
