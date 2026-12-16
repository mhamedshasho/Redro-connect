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

## Important implementation boundary

A web page or PWA alone cannot provide reliable full-desktop capture and system-wide input control. Redro Connect therefore requires a native Windows host component alongside its client interface.

## Development status

The current default branch contains an earlier peer-to-peer messaging prototype. It is not an AnyDesk-like remote desktop application yet.

The remote desktop rebuild is beginning on the `remote-desktop-foundation` branch. See [the architecture and milestone plan](docs/REMOTE-DESKTOP-ARCHITECTURE.md).

## Initial delivery plan

1. Windows host foundation and explicit session approval.
2. Android view-only client.
3. Permission-gated mouse and keyboard control.
4. Windows-to-Windows client.
5. Network connectivity, packaging, and security hardening.

## Security principles

- No hidden access or silent control.
- No unattended access by default.
- Every new session requires approval on the host.
- The host can pause or end control at any time.
- Pairing credentials expire and are scoped to a session.
- No desktop frames or input data are stored by a signaling service.

