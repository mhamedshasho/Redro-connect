# Redro Connect

**Redro Connect is Redro's LAN-first remote desktop application** for viewing a Windows computer from another Windows computer or an Android phone.

It is a standalone product. It is not Redro Forge and has no AI features.

## Current implemented scope

- Windows 10/11 host with explicit Start LAN Hosting control.
- Windows graphical viewer and native Android view-only viewer.
- TLS 1.2/1.3 transport with a persistent host certificate and SHA-256 fingerprint pinning.
- Short-lived, single-use pairing codes sent only inside the authenticated TLS connection.
- Explicit host approval for every incoming session.
- Persistent approved session with resized JPEG desktop frames.
- Host pause, end-session, and stop-hosting controls.
- Bounded protocol frames and connection limits.

## Current limitations

- Remote mouse, keyboard, touch, and scroll input are not implemented.
- The viewers currently request view-only permission.
- No internet relay, STUN, or TURN; both devices must be on the same reachable LAN.
- No unattended access, file transfer, shell execution, or process control.
- No signed installer or production release package yet.

## Build outputs

The latest Windows workflow publishes framework-dependent single-file EXEs:
- Host EXE: approximately 0.21 MB.
- Windows Viewer EXE: approximately 0.18 MB.
- Command-line pairing diagnostic EXE: approximately 0.18 MB.

The compact Windows applications require the .NET 8 Desktop Runtime x64 (Host and graphical Viewer) or .NET 8 Runtime x64 (diagnostic utility). They are deliberately not self-contained so the runtime is not duplicated inside each EXE.

The Android debug APK is approximately 8.4 MB. It is a view-only development build.

## Development branch

The active development branch is `remote-desktop-foundation`.

- [Windows build and artifacts](https://github.com/mhamedshasho/Redro-connect/actions/runs/49769947465)
- [Android APK build and artifact](https://github.com/mhamedshasho/Redro-connect/actions/runs/49771159009)
- [Development status](docs/DEVELOPMENT-STATUS.md)
- [Architecture](docs/REMOTE-DESKTOP-ARCHITECTURE.md)

## Security principles

- No hidden access or silent control.
- Every new session requires approval on the host.
- The host can pause or end a session at any time.
- Pairing credentials expire and are single-use.
- The viewer verifies the host certificate fingerprint before sending pairing data.
- Desktop frames are streamed only over the authenticated TLS session.
