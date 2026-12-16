# Redro Connect Windows Host

The Windows host is a native WPF application targeting .NET 8 on Windows 10/11.

## Build

Install the .NET 8 SDK on Windows, then run:

```powershell
dotnet build .\RedroConnect.Host\RedroConnect.Host.csproj -c Release
dotnet run --project .\RedroConnect.Host\RedroConnect.Host.csproj
```

## Current scope

This first host-shell milestone provides:
- Redro Connect host application shell.
- Cryptographically generated, short-lived local pairing preview codes.
- Automatic expiry and manual disable.
- Visible disclosure that no network listener or remote session is active.
- No administrator elevation, background service, unattended access, screen capture, or remote input.

The pairing code is not yet a network credential. No remote device can connect in this milestone.

## Next implementation steps

1. Add a real, authenticated signaling transport and one-time pairing exchange.
2. Add host-side incoming request approval with separate view-only/control grants.
3. Add Windows Graphics Capture for user-selected display capture.
4. Add WebRTC media transport and explicit session lifecycle.
5. Add input control only after a host-approved control grant.
