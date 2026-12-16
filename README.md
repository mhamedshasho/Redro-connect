# Redro Connect

**Redro Connect is Redro's remote desktop application**, designed to let a user view and control an approved Windows computer from Android or another Windows computer.

It is a standalone product. It is not Redro Forge and has no AI features.

## Product scope

- Windows 10 and Windows 11 host.
- Android and Windows clients.
- Live desktop viewing.
- Remote mouse, keyboard, touch, and scrolling.
- Pairing and explicit approval on the host computer.
- Separate view-only and interactive-control permissions.
- Encrypted session transport and immediate host-side disconnect/revoke controls.

## Current development branch

The remote desktop rebuild is in `remote-desktop-foundation`.

Implemented:
- Native .NET 8 WPF Windows host shell.
- Cryptographically generated, short-lived pairing preview codes.
- Manual code revocation and automatic expiry.
- User-triggered local desktop preview using Windows screen capture APIs; captured frames remain local and are not transmitted.
- Redro Connect mobile-friendly web client shell.
- Separate view-only and remote-control request selection.
- Explicit disclosure that the signaling service is not available in this preview.
- Windows x64 build and publish workflow.

Not implemented yet:
- Network signaling and authenticated pairing.
- Real screen capture or streaming.
- Android live screen viewer.
- Remote input transport.
- Installer or Android APK.

The pairing code shown by the current Windows host is a local preview only. It cannot be used to connect another device yet.

## Architecture

A web page or PWA alone cannot provide reliable full-desktop capture and system-wide input control. Redro Connect therefore requires a native Windows host component alongside its client interface.

See [the architecture and milestone plan](docs/REMOTE-DESKTOP-ARCHITECTURE.md).

## Security principles

- No hidden access or silent control.
- No unattended access by default.
- Every new session requires approval on the host.
- The host can pause or end control at any time.
- Pairing credentials expire and are scoped to a session.
- No desktop frames or input data are stored by a signaling service.
