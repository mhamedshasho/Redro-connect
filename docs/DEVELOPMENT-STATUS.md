# Development Status

## Implemented on `remote-desktop-foundation`

- Standalone remote-desktop product direction; separate from Redro Forge.
- Windows .NET 8 WPF host with dark/red interface.
- Cryptographically random, short-lived, single-use pairing codes with expiry, revocation, normalization, and attempt limits.
- Local screen preview initiated explicitly by the host; preview is not transmitted.
- Local session approval state machine with separate view-only and remote-control permissions.
- One active approved session at a time, with pause, resume, end, and reject operations.
- Explicitly started LAN listener bound to an active IPv4 LAN address.
- TLS 1.2/1.3 server transport with a persistent per-user certificate and displayed SHA-256 certificate fingerprint.
- Pairing code submitted only inside the TLS connection.
- Bounded length-prefixed JSON frames, connection limit, and handshake timeout.
- Host approval result returned to the pairing connection.
- Stopping LAN hosting revokes the pairing code, rejects pending connection decisions, clears pending requests, and ends the approved session.
- Windows x64 framework-dependent single-file publish workflow, with runtime prerequisites documented and artifact sizes reported by CI.
- Regression tests for pairing lifecycle and session approval.
- Shared LAN protocol frame codec with regression tests for round-trip framing, oversized frames, and truncated frames.
- Cross-platform .NET LAN pairing test viewer that verifies the host certificate SHA-256 fingerprint before sending a pairing request.

## Current verified boundary

The LAN transport currently implements the initial encrypted pairing and host-approval exchange. It does not establish a persistent desktop session. The approval response is not a screen stream.

The latest completed build for the LAN transport before compact publishing passed:
- Pairing/session tests.
- Windows Host build.
- Self-contained publish.
- Artifact upload.

The subsequent protocol-codec extraction and new frame tests are committed on this branch and require their own CI run before being treated as verified.

## Compact Windows build

The Windows workflow publishes framework-dependent single-file executables to keep the application EXEs small. The host requires the .NET 8 Desktop Runtime (x64); the pairing viewer requires the .NET 8 Runtime (x64). The workflow reports exact file sizes for each artifact. These are not self-contained executables, so the required runtime must be installed on the target PC.

## Not implemented

- Android native viewer.
- Windows viewer client.
- Persistent authenticated viewer session after pairing.
- Live desktop capture encoding and screen streaming.
- Remote pointer, keyboard, touch, or scroll input.
- Internet signaling, STUN, or TURN.
- Installer and signed release package.

## Next implementation stages

1. Verify the latest protocol codec tests and Windows build.
2. Build and run the independent LAN viewer test client, which verifies the host certificate fingerprint before sending a pairing request.
3. Exercise accept, reject, invalid code, expired code, duplicate code, timeout, and listener shutdown end to end.
4. Implement a persistent session channel and view-only screen transport.
5. Build the Android viewer and connection lifecycle UI.
6. Add remote input only as a separate permission, with a persistent host indicator and immediate pause/revoke controls.

No unattended access, stealth access, shell execution, file transfer, or process control is part of this scope.
