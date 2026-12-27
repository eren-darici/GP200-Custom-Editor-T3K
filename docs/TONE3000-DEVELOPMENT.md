# TONE3000 integration prototype

This independent fork is experimental; neither TONE3000 nor Valeton endorsement is implied. The existing GP-200 import dialogs retain their destination and overwrite checks. No firmware changes are included.

## Windows build (GP-200 not required)

Install the .NET 10 SDK and the Microsoft Edge WebView2 Runtime if it is missing.
From the repository root in PowerShell:

~~~powershell
dotnet run --project tests/Tone3000.Tests/Tone3000.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File scripts/build-app.ps1
~~~

Run artifacts/app/GP200_Custom_Editor/GP200 Replica.exe, keeping the whole folder together. In an existing GitHub Actions installation, the build workflow also creates an artifact.

## Preview the integration

1. Open the TONE3000 API settings from https://www.tone3000.com/api and create/use a **publishable key** (client_id). Do not copy a secret key to the editor or the repository.
2. In the editor click TONE3000 and enter the publishable key. Alternatively set environment variable TONE3000_CLIENT_ID before opening the editor.
3. The prototype uses https://localhost/tone3000/callback as its proposed redirect URI. If the TONE3000 key has redirect restrictions, register that exact URI or enter an allowed loopback URI in the editor. The embedded browser intercepts the callback before loading it. Acceptance of loopback redirects by the live API still needs testing.
4. Choose NAM A2, NAM A1, NAM custom, or IR. Click Browse TONE3000, sign in on the official page and choose a tone.
5. Choose the model variant and click Download selected model. The downloaded file and attribution metadata are saved in the user's local AppData under GP200 Replica/TONE3000, not the Git repository.
6. Compatible NAM may use the native loader; other NAM may use SnapTone if the existing converter supports them. SnapTone Convert only works without an attached device. IR and native upload require the device.

The prototype stores access tokens only in memory, does not use secret API keys, and rejects OAuth callbacks with mismatched state. WebView2 maintains a local browser profile for its session cookies. A single model is downloaded using its authorized URL, without scraping or bulk ZIP retrieval.

## Known gaps before public distribution

- Live OAuth redirect acceptance, authenticated download behavior, IR listing and Windows UI compatibility are not verified yet.
- Native NAM and IR hardware writes require physical verification. Native NAM uses the unchanged A2 Lite check and existing firmware capability checks.
- SnapTone conversion support varies by model.
- The current prototype has a toolbar entry point and model/creator text attribution. Official logo, detailed tone/creator images and persistent signal-block attribution, as applicable, are pending. Follow TONE3000's API design and cross-promotion requirements before releasing.
- The initial implementation is English-only; localization, paging beyond unusually large packs, token refresh and a persistent favorites browser are future work. To reauthenticate, browse again.
- WebView2 Runtime is separate from the app's bundled private .NET runtime. 

API reference: https://www.tone3000.com/api
