# Redro Connect Android Viewer

A native Android view-only client for Redro Connect.

## Current scope

- TLS 1.2/1.3 connection to a Windows host over the same LAN.
- SHA-256 host certificate pinning before pairing data is sent.
- One-time pairing code and explicit host approval.
- Persistent TLS session receiving bounded JPEG screen frames.
- View-only; no remote input permissions are requested.

## Build

Requires JDK 17, Android SDK Platform 35, and Gradle 8.9.

```bash
gradle --no-daemon :app:assembleDebug
```

The debug APK is written to `app/build/outputs/apk/debug/app-debug.apk`.
