# Redro Connect Windows Host

A native .NET 8 WPF host shell for the Redro Connect remote desktop project.

## Build

Open this folder on Windows with the .NET 8 SDK:

```powershell
dotnet restore
dotnet build -c Release
dotnet run
```

## Current functionality

- Generates a cryptographically random, short-lived pairing preview code.
- Allows the host user to revoke the code immediately.
- Captures a local virtual-desktop preview only after the user presses **Preview this screen**.
- Shows the captured image in a separate window with an explicit local-only notice.
- Does not transmit, save, or upload the captured image.

## Not implemented

- Network listener, signaling, or authenticated pairing.
- Remote screen streaming.
- Android or Windows remote viewer.
- Remote mouse or keyboard input.
- Installer or unattended access.

The pairing code is a local preview only and cannot be used to connect another device. Every future remote session must require explicit approval on the host.
