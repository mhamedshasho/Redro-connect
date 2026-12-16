# Redro Connect Windows Host

A native .NET 8 WPF host for the Redro Connect remote desktop project.

## Build

Open this folder on Windows with the .NET 8 SDK. The published compact Host and graphical Viewer executables require the .NET 8 Desktop Runtime (x64); the command-line pairing utility requires the .NET 8 Runtime (x64):

```powershell
dotnet restore
dotnet build -c Release
dotnet run
```

## Implemented

- Dark/red Windows host dashboard.
- Cryptographically random, short-lived, single-use pairing codes.
- Pairing-code expiry, revocation, and five-attempt limit.
- Explicit host approval for every incoming request.
- Host can downgrade a request to view-only; remote-control requests are rejected until the input transport exists.
- TLS-protected LAN listener on the selected active IPv4 LAN interface.
- Persistent per-user self-signed host certificate and displayed SHA-256 fingerprint.
- Bounded protocol frames, limited concurrent connections, and a 15-second handshake timeout.
- Local screen preview only after the host presses **Preview this screen**.

## Current LAN pairing flow

1. Start LAN hosting on the Windows host.
2. Share the displayed LAN endpoint and certificate SHA-256 fingerprint with the viewer.
3. Generate a short-lived pairing code.
4. The viewer must connect using TLS and verify the certificate fingerprint out of band.
5. The host displays the incoming request and requires an explicit decision.
6. The TLS connection returns the host's approval or rejection, then remains open for the view-only JPEG screen stream.

After explicit host approval, the TLS connection remains open and the host streams resized JPEG desktop frames. The graphical Windows viewer displays those frames. The command-line pairing utility is retained for diagnostics. Remote input is not implemented.

## Not implemented

- Remote mouse, keyboard, touch, or scroll input.
- Internet signaling, STUN, or TURN.
- Installer or unattended access.

No session is silently accepted. The host can pause or end an approved session, stop LAN hosting, and revoke the active pairing code at any time. Stopping the host also closes connected TCP clients and awaits connection cleanup before disposing the TLS certificate.

The native Android viewer is built separately from `android/RedroConnect.Viewer`. The current debug APK is approximately 8.4 MB and is published by the Android Viewer Build workflow.


The shared length-prefixed frame codec is covered by regression tests for valid round trips, oversized frames, and truncated frames. These tests run with the Windows host build workflow.
