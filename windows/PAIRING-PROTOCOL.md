# Pairing Protocol Contract

This document defines the security contract for the future transport implementation. It does not describe an active network service.

## Code lifecycle

- Generate codes with a cryptographically secure random-number generator.
- Use an eight-character code from an alphabet that omits visually ambiguous characters.
- Expire the code after two minutes by default.
- Accept a code only once.
- Allow no more than five failed guesses for one issued code; revoke it on the fifth failure.
- Revoke the code immediately when the host user disables it or closes the host session.
- Never write pairing codes to logs, analytics, URLs, crash reports, or persistent storage.

The Windows host currently implements the in-memory code lifecycle. The web client does not submit codes to a server, and no listener or signaling endpoint exists.

## Future request flow

1. The client submits the pairing code over an authenticated, encrypted channel.
2. The service atomically consumes the code and creates a short-lived pending request.
3. The host displays the requesting device identity and the requested permission.
4. The host user explicitly approves or denies the request.
5. Approval creates a session-scoped credential with the exact approved permission.
6. The client and host authenticate each other before media or input channels open.
7. The host shows a persistent session indicator and can pause, disconnect, or revoke immediately.

## Permission enforcement

- ViewOnly must not open an input channel.
- RemoteControl must be separately approved; it must never be inferred from view permission.
- The host must enforce permission server-side and reject unauthorized input messages.
- A disconnected, expired, denied, or revoked session must not be resumable with the same credential.

## Required tests before networking is enabled

- Expired, revoked, consumed, and malformed codes are rejected.
- A valid code is consumed exactly once, including under concurrent requests.
- The fifth invalid attempt revokes the active code.
- A new code invalidates any previously issued code.
- A view-only session cannot send input.
- Host denial and revocation close all associated session channels.
- No secrets appear in logs or URLs.

Do not expose a network listener until these rules are implemented and covered by automated tests.
