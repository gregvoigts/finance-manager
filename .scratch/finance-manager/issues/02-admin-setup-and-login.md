# 02: Admin setup and login

Status: ready-for-agent
Blocked by: 01

Spec: [spec.md](../spec.md), sections: Login, Architecture (ownership)

## Goal

The first visitor sets up the admin; after that, everything needs a login.

## Acceptance criteria

- [ ] Setup is refused once a user exists, and two simultaneous setup requests create only one user
- [ ] API requests without a session are rejected by default, so a new endpoint is protected unless it opts out
- [ ] Login, logout and slowed-down repeated failures work
- [ ] Sessions survive recreating the app container
- [ ] A command in the container resets the password and ends existing sessions; the README documents it
