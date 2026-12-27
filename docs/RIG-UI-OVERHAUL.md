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

## Demo Mode (no pedal required)

Open **Settings → Application → Enable Demo Mode**, then close Settings.
The setting persists. Four editable stock example rigs are generated from the
bundled empty PRST and catalog. No factory preset or hardware inventory is
claimed. The sample edits are in-memory; Save applies to the current session,
and Save As / Export writes a user-chosen local file. Switching Demo Mode off
hides sample rigs without removing them from the session.

Demo Mode blocks real MIDI reads, writes and scene CCs, including automatic
connection. TONE3000 browsing, downloads and offline SnapTone conversion remain
available. Real slot inventory and upload are disabled; no audio simulation.

Manual Windows checks: turn on with USB disconnected; confirm four rigs appear,
switch rigs, edit knobs, bypass and drag blocks, undo/redo, save/export, check
the demo badge, switch off and on again, restart, and check TONE3000 offline.
The normal hardware connection behavior resumes only with Demo Mode off.

## Phase 2 — compact workspace and neutral hardware styling

- Effect parameters now occupy a fitted grid, without the outer vertical scrollbar. Column count adapts to the available width and height; artwork is a compact header thumbnail. All existing parameter handlers are retained.
- Compact signal path fits ordinary 1080+ logical-pixel windows, including smaller routing gaps and shorter A/B ribbon. Unusually constrained widths retain horizontal scroll as a safety fallback.
- Warm neutral graphite, subtle brass accents, flatter controls and proportional rotary knob graphics; neutral scrollbars for long lists.
- Clear preset/model search, Escape clears search, Ctrl+F finds presets, Ctrl+Z/Y undo/redo, Ctrl+S saves the active rig (exports local files), Ctrl+Shift+S exports. Text field undo remains native.
- Existing bundled artwork reused; no new image license dependency.

Windows checks: demo and imported presets with 4, 8 and 15 parameters; minimize/maximize, 1080/1380 logical widths and scaling; knob mouse/keyboard, direct number entry, switches, model dropdown, block drag and bypass; patch tab; TONE3000 browser. A/B routing geometry and real hardware should be checked when available.

## Phase 3 — model artwork and selectable appearance

- The selected effect stage centers actual bundled Valeton model artwork above a compact control grid. Artwork and grid scale to viewport height; the grid width is capped by the number of controls instead of spreading five knobs across a wide display.
- The signal path uses the actual model image when present, with the existing official chain bitmap/text fallback and bypass dimming. Image cache separates small and large decodes so the stage is not rendered from a tiny cached thumbnail.
- Settings → Application → Appearance offers Graphite / Brass (existing), Pastel Sage, and Pastel Lavender. The saved choice persists in local app preferences; restart to apply it consistently to cached WPF controls. Embedded TONE3000 pages use TONE3000's own theme.
- Check clean, high-gain, effect pedal, and unavailable/empty model imagery; at narrow widths or dense 15-parameter effects the stage image intentionally shrinks before parameter controls do.

## Artwork provenance correction

The earlier phase referred to the upstream folder named OfficialImages as
Valeton artwork. Its contents are project-generated illustrations as documented
in ASSETS.md, not official Valeton PNGs. This branch no longer packages or
loads those illustrations. Select a separate local artwork directory through
Settings → Application → Valeton artwork; missing artwork uses text-only
tiles. No third-party files are added to Git or redistributed.
