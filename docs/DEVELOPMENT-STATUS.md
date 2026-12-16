# Development Status

## Implemented on `remote-desktop-foundation`

- Repositioned the project as a standalone remote-desktop product.
- Added a Windows .NET 8 WPF host shell.
- Added cryptographically random, short-lived local pairing-code generation.
- Added explicit local screen capture initiated by the host user.
- Added a preview window that labels the image as local-only and not transmitted.
- Added a browser-based client shell with separate view-only and remote-control request choices.
- Added a Windows x64 self-contained publish workflow.

## Not implemented yet

- Pairing-code exchange between devices.
- Signaling server or peer discovery.
- Authenticated session establishment.
- Live screen encoding and transport.
- Android native client.
- Remote pointer, keyboard, touch, or scroll input.
- Installer or signed release package.

The pairing code currently exists only inside the Windows host process. The web client does not send it anywhere. The local screen preview is not a remote-streaming feature.

## Required order for the next implementation stages

1. Define and test a single-use pairing handshake with expiry, rate limits, and host identity verification.
2. Add a session request channel that carries device identity and requested permission only.
3. Display the incoming request on the Windows host and require an explicit approval decision.
4. Establish authenticated, encrypted view-only transport.
5. Add Android viewing and connection lifecycle controls.
6. Add interactive input only as a separate permission, with a persistent host indicator and immediate pause/revoke controls.

Do not expose a network listener or claim remote connectivity until the handshake, authentication, and session approval path are implemented and tested.


## Build fix

- Qualified the WPF button type in the session approval UI to avoid the Windows Forms/WPF `Button` name collision.
