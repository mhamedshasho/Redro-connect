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
- Persistent TLS viewer connection remains open after approval.
- Host streams resized JPEG desktop frames as bounded binary frames with basic adaptive quality (JPEG 35–70) and frame pacing (up to 5 FPS).
- Viewer disconnect and host End Session terminate the active session; pause suppresses frame delivery until resumed.
- Stopping LAN hosting revokes the pairing code, rejects pending connection decisions, clears pending requests, closes all active TCP clients, awaits their connection tasks, and ends the approved session.
- Windows x64 framework-dependent single-file publish workflow, with runtime prerequisites documented and artifact sizes reported by CI.
- Regression tests for pairing lifecycle and session approval.
- Shared LAN protocol frame codec with regression tests for round-trip framing, oversized frames, and truncated frames.
- Cross-platform .NET LAN pairing test viewer that verifies the host certificate SHA-256 fingerprint before sending a pairing request.
- Native Windows WPF viewer with host details, certificate fingerprint verification, explicit view-only pairing, and live JPEG frame display.
- Native Android Compose viewer with TLS certificate pinning, explicit view-only pairing, and live JPEG frame display.
- Android debug APK build and artifact workflow.

## Current verified boundary

The LAN transport establishes a persistent TLS session after explicit host approval. The host sends resized JPEG screen frames over bounded binary frames while the viewer remains connected. Both the Windows and Android viewer UIs decode and display those frames. CI builds the Windows EXEs and Android debug APK. These builds have not yet been field-tested between physical devices on a real LAN.

Latest verified Windows build: [run 49774860189](https://github.com/mhamedshasho/Redro-connect/actions/runs/49774860189). All 30 pairing, approval, TLS, frame-stream, pause/resume, disconnect, listener-shutdown, permission-boundary, and frame-pacing tests passed. Host and both Windows viewer builds, compact publishing, size reporting, and artifact uploads passed.

Latest verified Android build: [run 49771159009](https://github.com/mhamedshasho/Redro-connect/actions/runs/49771159009). The Android debug APK built and uploaded successfully at approximately 8.4 MB.

## Compact Windows build

The Windows workflow publishes framework-dependent single-file executables to keep the application EXEs small. The host and graphical Windows viewer require the .NET 8 Desktop Runtime (x64); the command-line pairing viewer requires the .NET 8 Runtime (x64). Verified executable sizes: Host 0.22 MB, graphical Windows Viewer 0.18 MB, and command-line diagnostic Viewer 0.18 MB. These are not self-contained executables, so the required runtime must be installed on the target PC.

## Not implemented

- Remote mouse, keyboard, touch, and scroll input.
- Internet signaling, STUN, or TURN.
- Signed installer and production release package.

## Next implementation stages

1. Field-test host-to-Windows-viewer and host-to-Android-viewer connections on physical devices over a real LAN.
2. Improve bandwidth-aware screen quality and frame-rate adaptation using real network measurements.
3. Implement remote input as a separately granted permission, with a persistent host indicator and immediate pause/revoke controls.
4. Add optional internet connectivity only after the LAN session lifecycle is stable.
5. Produce a signed installer and production Android release package.

No unattended access, stealth access, shell execution, file transfer, or process control is part of this scope.
