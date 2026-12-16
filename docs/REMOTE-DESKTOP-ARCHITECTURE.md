# Redro Connect Remote Desktop Architecture

## Product boundary

Redro Connect is a remote desktop application in the AnyDesk category. It is not a chat app, AI assistant, or part of Redro Forge.

## Target platforms

- Windows 10 and Windows 11: installable host application and connecting client.
- Android: connecting client.
- Initial release: a Windows host that can be viewed and controlled by an explicitly approved Android or Windows client.

## Core connection model

1. The Windows host starts only after the user launches it.
2. The host displays a short-lived pairing code and a clear local approval prompt.
3. The client enters the code and requests a session.
4. The host user sees the requesting device and chooses view-only or interactive control.
5. The host and client establish an encrypted peer-to-peer media/data connection where network conditions allow it.
6. The host can pause input, end the session, or revoke the pairing at any time.

A signaling service is needed to exchange connection setup messages. STUN may help peers establish a direct route. TURN may be needed on restrictive networks; it relays live traffic and is not a permanent file or message store. The product must disclose when relay connectivity is used rather than claim every connection is direct.

## Required components

### Windows Host

A native Windows component is required. A browser-only PWA cannot reliably capture the entire Windows desktop or inject system-wide mouse and keyboard input.

Responsibilities:
- Capture the selected display using supported Windows APIs.
- Encode and publish the desktop stream.
- Receive only authenticated, session-scoped input events.
- Apply input only after explicit host approval.
- Display a persistent connected/controlling indicator.
- Provide immediate pause, disconnect, and revoke controls.
- Bind local control endpoints to the minimum required interfaces and reject unauthenticated requests.

### Client

Android and Windows clients provide:
- Pairing-code entry and device identity display.
- View-only and control-request actions.
- Live remote display with fit-to-screen and scaling.
- Mouse, keyboard, touch-to-pointer, and scroll input.
- Connection quality and reconnect status.
- A visible disconnect action.

### Signaling and connectivity

Signaling carries short-lived session setup data only. It must not store desktop frames, keystrokes, or user files. Credentials and pairing codes must expire, be rate-limited, and be bound to the intended host/session.

## Security requirements

- No silent or hidden remote access.
- No default unattended access.
- Host approval is required for every new session.
- Viewing and controlling are separate permissions.
- Pairing codes are short-lived and single-use.
- Session traffic uses authenticated encryption.
- Input messages are rejected unless the session has control permission.
- Host can revoke a session immediately.
- No passwords, private keys, or long-lived access tokens in URLs or logs.
- Do not claim end-to-end security until the implementation and key verification flow have been reviewed and tested.

## Delivery milestones

1. **Foundation:** repository boundary, architecture, threat model, and supported-platform definition.
2. **Windows host MVP:** local host UI, screen capture, explicit approval, and safe session lifecycle.
3. **First client:** Android view-only connection to a Windows host.
4. **Interactive control:** pointer, keyboard, touch, and scroll with host-granted permission.
5. **Windows client:** connect from one Windows PC to another.
6. **Connectivity hardening:** signaling deployment, STUN/TURN configuration, reconnect behavior, diagnostics, and security testing.
7. **Packaging:** Windows installer and Android APK release workflows.

## Current repository status

The existing repository contains an older peer-to-peer messaging PWA and its Android WebView packaging workflow. Those files are not a working remote desktop implementation. The remote desktop work is being developed on the `remote-desktop-foundation` branch so the existing default branch remains intact while the product is rebuilt.
