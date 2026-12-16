# Host Session Approval

The host now includes a thread-safe local session approval state machine.

- Incoming requests are queued for explicit host review.
- The host grants either view-only or remote-control permission.
- A request cannot be approved with permissions greater than it requested.
- Only one active session is allowed.
- The host can pause, resume, or end the active session.
- Rejected requests cannot later be approved.

This is a local policy layer only. It is not connected to a network listener or remote client. No remote session can currently be established.
