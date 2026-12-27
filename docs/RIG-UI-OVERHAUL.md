# Rig workspace redesign

Branch: `feature/rig-ui-overhaul` (based on the tested TONE3000 integration).

## Phase 1 — rig-first workspace

- Full-width signal path at the top, with preset name, previous/next, save and patch settings.
- Larger color-coded module cards, dimmed when bypassed, with existing model names and direct model selectors.
- Preset browser on the left, selected effect parameters in the center, and model/patch inspector on the right.
- Collapsible preset metadata; the TONE3000 workspace remains separate and embedded.
- Existing preset, routing, scene and device transport operations are reused. No firmware, preset format, or USB protocol changes.

The existing A/B routing ribbon stays intact for phase 1. Horizontal scrolling is intentional at small window widths or complex routing.

## Windows verification

1. Run `dotnet run --project tests/Tone3000.Tests/Tone3000.Tests.csproj -c Release`.
2. Run `powershell -ExecutionPolicy Bypass -File scripts/build-app.ps1`.
3. Launch `artifacts/app/GP200_Custom_Editor/GP200 Replica.exe`.
4. Check empty and local preset states, switch blocks, bypass, drag and reorder, edit parameters, select an algorithm and switch inspector tabs.
5. Check the window at 1080 and 1380 pixels, including UI scale settings and TONE3000 Catalog/My Library.
6. When hardware is available, verify live connection, scenes, A/B routing, and explicit save.

Phase 2 ideas: larger category-specific pedal visuals, a focused performance view, streamlined model browsing, and a cohesive visual theme. No clone of another vendor's interface.
