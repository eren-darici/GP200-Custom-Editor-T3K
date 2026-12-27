# TONE3000 integration prototype

This independent fork is experimental; neither TONE3000 nor Valeton endorsement is implied. The TONE3000 workspace uses the existing GP-200 transport and conversion services, without opening import dialogs. The standalone import dialogs remain available from the editor toolbar. No firmware changes are included.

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
2. In the editor open Settings → TONE3000 and save the publishable key and callback URI. These non-secret settings are stored in local AppData. Alternatively set environment variable TONE3000_CLIENT_ID before opening the editor (when no saved settings exist).
3. The prototype uses https://localhost/tone3000/callback as its proposed redirect URI. If the TONE3000 key has redirect restrictions, register that exact URI or enter an allowed loopback URI in the editor. The embedded browser intercepts the callback before loading it. Acceptance of loopback redirects by the live API still needs testing.
4. Click TONE3000 in the main editor toolbar. The embedded catalog opens in the same editor window. Choose NAM A2, NAM A1, NAM custom, or IR and click Browse TONE3000 to change the filter. Sign in on the official page and choose a tone.
5. Choose the model variant in the right-hand panel and click Download model. The downloaded file and attribution metadata are saved in the user's local AppData under GP200 Replica/TONE3000, not the Git repository.
6. Native NAM is selected by default for compatible A2 Lite files; other NAM may use SnapTone if the existing converter supports them. Convert only (offline) is available with the SnapTone route, even without a device. With a compatible GP-200 connected, choose Read GP-200 slots, explicitly select and confirm a slot, and click Load to GP-200. Loading a model into a slot is separate from selecting/saving a preset. Background editor device communication is suspended while browsing this workspace. Click Back to Editor to resume.

The prototype stores access tokens only in memory, does not use secret API keys, and rejects OAuth callbacks with mismatched state. WebView2 maintains a local browser profile for its session cookies. A single model is downloaded using its authorized URL, without scraping or bulk ZIP retrieval.

## My Library and Slot Manager

The embedded workspace has three views: Catalog, My Library and Slot Manager.

- My Library discovers prior individual downloads from the TONE3000 AppData directories using source.json. Identical copies of the same model/content are grouped without removing files. Search title, model, creator or type. Select a model and use it offline.
- A valid converted CLO is listed when a SnapTone manifest links its source SHA-256 to a local TONE3000 NAM. Older conversions are included when their source hashes match, valid CLO checksums are required. CLO imports use the prepared file; no conversion is necessary.
- Download / reuse model checks the local copy by tone ID, model ID and format first. Download fresh explicitly fetches the model again; IDs may remain unchanged when a remote file changes.
- Slot Manager reads actual Native NAM, SnapTone AMP/DST and IR records, reports partial failures and lists locked NAM slots. Select a compatible slot for the already selected model. The right panel retains explicit write confirmation and a fresh slot check. No rename/delete or preset changes are added by this prototype. Inventory is cleared after a write, and must be refreshed after reconnecting.
- My Library works offline and Slot Manager has no invented offline inventory. The original standalone import tools remain.

## Known gaps before public distribution

- The first prototype's OAuth, NAM download and offline SnapTone conversion were tested by the user. The revised embedded layout, settings persistence, IR listing and inline slot-write UI still need Windows/hardware verification.
- Native NAM and IR hardware writes require physical verification. Native NAM uses the unchanged A2 Lite check and existing firmware capability checks.
- SnapTone conversion support varies by model.
- The current prototype has a toolbar entry point and model/creator text attribution. Official logo, detailed tone/creator images and persistent signal-block attribution, as applicable, are pending. Follow TONE3000's API design and cross-promotion requirements before releasing.
- The inline SnapTone route uses default conversion options; corrective IR/reference selection remains in the original standalone SnapTone loader. The initial implementation is English-only; localization, paging beyond unusually large packs, token refresh and a persistent favorites browser are future work. To reauthenticate, browse again.
- WebView2 Runtime is separate from the app's bundled private .NET runtime. 

API reference: https://www.tone3000.com/api
