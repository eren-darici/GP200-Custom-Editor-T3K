# Assets and provenance

## Included

- Editor/Data/algorithms.json: compatibility metadata derived from the official editor XML. Included at the maintainer's explicit direction; provenance remains in catalog-provenance.json. This is not a claim that the manufacturer's original material has been relicensed under GPL.
- Editor/Converter/nam_input_wav.wav: conversion stimulus, included at the maintainer's explicit direction. It is not automatically played through the pedalboard.
- Editor/Data/clear-default-gp200-1.8.2.prst: the maintainer's empty-preset template used for clear/move operations.
- Project-created illustrations in `Editor/Data/OfficialImages/effects_bg/`: 87 AMP, 60 CAB, 40 DST, 15 EQ, 4 NR and 2 WAH files (S-Wah and B-Wah). They are original project artwork without third-party logos and are supplied under GPL-3.0-only. AMP/EQ/CAB/DST came from the project's generated proposal folders and their hashes were checked against the current application assets; NR and WAH have per-image provenance records.
- Catalogs and configuration files are data required by the editor. No firmware image is included.

## Excluded

Original editor PNGs, official chain icons, generated WAH illustrations with visible commercial marks, the official PDF manual, complete firmware BINs, user NAM/CLO/IR libraries, private backups, logs, SDKs and original application binaries are not part of this repository. The two included native binaries are documented source-built dependencies, not binaries extracted from the official editor.

## Rig UI: use the installed Valeton GP-200 editor

The inherited project-generated illustrations are not packaged or used as a
fallback on this branch. For original model art and chain icons, open
Settings → Application → Valeton artwork → Choose GP-200 editor folder…
and select the installed official editor's directory. The resolver recognizes:

```
<installed GP-200 editor>/
  Resource/
    GP-200/
      effects_bg/<MODULE>/<ResourceName>.png
      Background/chain_icon_<MODULE>_<state>.png
```

The Resource folder, GP-200 folder, or an existing separate artwork folder may
also be selected. The resolved local path is saved under application preferences.
The app reads the PNGs directly in the existing rig UI and does not copy, extract,
download, bundle, or redistribute them. No PDF, ZIP, or Python is needed. A
missing model can fall back to its original chain icon; if neither is available,
the controls and plain labels remain usable.

The user-supplied Resource.zip was inspected to verify this directory layout:
319 model PNGs and 44 chain-state PNGs; all 322 records from algorithm.xml in the
current catalog match model filenames (some records share an image). Newer or
custom capture models may not have artwork in a particular installation.

Use artwork you are authorized to use locally. Keep Valeton files out of the
public repository and release package; an installed copy is not itself a
redistribution license. The original application interface backgrounds, fonts,
and other resources are not used to recreate its UI.
