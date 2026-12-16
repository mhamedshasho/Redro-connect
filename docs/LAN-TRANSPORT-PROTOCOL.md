# Redro Connect LAN Transport Protocol

## Scope

This document defines the first network milestone: a Windows host and a viewer on the same trusted local network. It does not enable internet relay, unattended access, remote input, or automatic acceptance.

## Listener lifecycle

- The host listener is stopped by default.
- The user must press an explicit Start LAN Hosting action.
- The listener binds to the host's LAN interfaces only and reports the selected local address and port.
- Stopping hosting closes the listener, revokes the active pairing code, cancels pending requests, and ends any active session.
- The Windows Firewall prompt and the app UI must clearly identify Redro Connect.

## Transport security

- Use TLS 1.3 where supported, with a host certificate generated locally for the host installation.
- The viewer must display the host certificate SHA-256 fingerprint and require an explicit first-connection confirmation. A changed fingerprint on later connections is a hard failure until the user deliberately re-verifies it.
- Never send a pairing code over plaintext TCP.
- Never log pairing codes, certificate private keys, screen data, or input payloads.
- Use bounded message sizes, strict message-type validation, read/write timeouts, and a small maximum number of pending connections.
- Do not silently downgrade to plaintext if TLS negotiation fails.

## Pairing handshake

1. Viewer connects to the advertised LAN address and completes TLS.
2. Viewer sends a protocol-version hello and a fresh client nonce.
3. Viewer submits the short-lived pairing code inside the TLS channel, plus a display name and requested permission.
4. Host validates and consumes the code using the existing single-use, five-attempt policy.
5. Host queues a request in the UI. No session is active at this stage.
6. Host explicitly approves view-only or remote-control permission. A request for view-only can never be upgraded.
7. Host returns a session identifier and the exact granted permission only after approval.
8. Any disconnect, timeout, rejection, pause, stop-hosting, or host shutdown invalidates the session.

## Message framing

- Use a length-prefixed binary frame with a fixed-width unsigned length field.
- Reject zero-length frames and frames above the protocol maximum before allocating payload memory.
- Encode control messages as versioned JSON objects with an explicit message type and required fields.
- Treat all client-supplied values as untrusted. Enforce maximum lengths and allowlisted enum values.
- Screen frames are a separate binary message type and must have explicit width, height, pixel format, and payload length metadata.
- Do not accept arbitrary file paths, shell commands, process launches, or file-transfer requests in this protocol.

## Session authorization

- View-only sessions may request screen frames only.
- Remote-control permission is a separate host decision and is not part of the initial view-only milestone.
- Pausing or ending a session must immediately stop screen publication and invalidate subsequent messages.
- The host remains visibly marked as hosting and shows the connected device and granted permission.

## First implementation boundary

The first implementation should support only TLS connection establishment, pairing-code submission, host-side pending request display, and explicit accept/reject. It must not publish screen frames until this handshake is independently tested. Screen streaming is a later milestone.

## Required tests

- TLS is mandatory and plaintext attempts fail.
- Expired, revoked, reused, malformed, and over-attempt pairing codes fail.
- A valid code is consumed exactly once.
- Invalid protocol versions and oversized frames are rejected.
- Pending requests cannot become sessions without host approval.
- A stopped listener cannot accept new connections.
- Disconnect and timeout clean up pending state.
- Certificate fingerprint changes are surfaced and never silently trusted.
