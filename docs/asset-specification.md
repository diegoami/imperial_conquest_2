# Asset specification: what the finished game needs to draw and play, and in what format

> **This is a requirements document so new art and audio can be authored — it is not an extraction
> plan.** The original *Imperial Conquest 2*'s own sprites and sounds can never ship. They live in the
> `.EXE`, the `.DAT`, and the `WAVS/` folder, and original game files never enter either repository (this
> has been the standing policy since the project's earliest RE work, and it is unchanged and
> unchallenged here). Everything below describes **what each asset must depict and how it must be
> formatted**, sourced to a screenshot, a research report, or an explicit `[designed]` tag, so that an
> artist with no access to the original can draw a faithful replacement. Nobody reading this should ever
> need to open the DAT.
>
> The original *is* on this machine, under the directory `assets.local.ini` names, which is why this
> task is `local-only`: the DAT, `WAVS/`, and the `screenshots/`/`screenshots-processed/` corpora were
> used **to describe faithfully and cite what shows it** — never to copy, trace pixel-for-pixel, or embed.

## Who this is for

The artist commissioned to draw or record replacement assets, and the implementer of any future task
that draws or plays one. Every row below is written to be actionable without also reading the engine
source: a key, a depiction specific enough to draw from, a size, a format, and a citation.

## How to read the tags

Same convention as `game-design.md` and `design-audit.md`: **[confirmed]** (direct RE evidence, cited),
**[derived]** (extrapolation from confirmed evidence), **[designed]** (new design, no RE evidence — valid
only when this document says what was searched and came up empty, per `design-audit.md` §4.5), **[open]**
(a question neither confirmed nor designed yet, with a pointer to where it will be settled).

---

## 0. Where the project actually stands

`src/IC2.Engine/Assets/AssetKeys.cs` declares **25** constants in six groups, and T11's placeholder pack
(`assets/packs/placeholder/`) holds exactly 25 matching files — flat colours and silent-but-valid audio
stubs, generated deterministically, "good enough for development and testing," never art. That set was
sized to what a placeholder generator could emit, not to what the finished game needs. Section 4 below
lists all 25 alongside every gap the finished game will actually hit: nation identity for 16 nations,
what a renderer does when a key is missing, and the chrome that later UI tasks need but nothing names
yet. **The gaps are the deliverable, not the 25.**

Nothing in this document adds a constant to `AssetKeys.cs` or a file to the placeholder pack — both are
T11's, and out of this task's Owns list. A key this document says is missing is a finding recorded here,
for a later task to act on.

---

## 1. Format specification

### 1.1 Visual assets: file format — BMP, and why not PNG

**The pack ships as uncompressed Windows BMP.** This is not the default choice — it is a decision made
once already, for a documented reason, and this document keeps it rather than re-opening it by default:

T11's placeholder generator originally emitted PNG. Its hand-rolled PNG writer **twice produced files
with structurally invalid chunks** (a little-endian chunk-length field where the format requires
big-endian, and a CRC hard-coded to `0xFFFFFFFF` instead of computed) that **green CI accepted both
times** — nothing in the test suite parsed the files deeply enough to notice, and a human reviewer caught
it, not the tests, on PR #96. T11's own regression test for this
(`PlaceholderPackIntegrationTests.ValidateBMPStructure`, in the file this task must not touch) exists
specifically because BMP's simpler, fully-specified 54-byte header made an equivalently strict,
independently-recomputed structural check practical to write; nothing comparable was ever written for the
PNG path before it was abandoned.

That specific defect was in a *generator* — a program writing PNG chunk headers by hand — not an inherent
property of the PNG format. A human using a real editor (Aseprite, GIMP, Photoshop) to export PNG would
not hit the same bug class, because they are not hand-encoding chunk lengths and CRCs. So the case for
BMP here is not "PNG is unsafe"; it is:

1. **One format, one loader, one validated pipeline.** `AssetPack.ResolveAsset` treats every key as an
   opaque relative path — the engine has no format-specific code — so splitting the pack across two
   formats buys nothing on the engine side and forces every future pack (including a hand-authored art
   pack) to carry two sets of tooling and two validators instead of one.
2. **Godot's BMP import path is still an open question, not a settled one.** T48's own hazard list says
   so explicitly: *"Godot's importer may or may not handle `.bmp` in the shape needed; a runtime `Image`
   load is the likely route. Confirm which works before building on it."* That confirmation is T48's to
   make, not this document's — but until it lands, introducing a *second* unverified format (PNG) instead
   of the one already partially exercised would be strictly worse, not better.
3. **The existing 25 files, the manifest, and every test that hashes them are already BMP.** Changing
   format now would mean re-touching T11's Owns list, which this task may not do.

**Decision: new hand-authored visual assets ship as BMP**, uncompressed, `BI_RGB` (no RLE compression),
matching the shipped pack's own `BITMAPFILEHEADER`/`BITMAPINFOHEADER` shape (54-byte header, bottom-up row
order, 4-byte row padding) that `PlaceholderPackIntegrationTests.ValidateBMPStructure` already checks
byte-for-byte. If Godot's own import behaviour (T48's open item) turns out to make BMP impractical for a
*hand-drawn* pack specifically, that is new evidence for a future revision of this decision — not a
reason to guess PNG back in now without it.

### 1.2 Visual assets: colour depth and transparency

The shipped placeholder pack's marker, unit and terrain images are **24-bit RGB, no alpha channel** — confirmed by reading every
such placeholder file's own DIB header (`width=32, height=32, bitCount=24, compression=0`). Its 36 `ui.command.*` toolbar stand-ins are 32-bit BGRA, under the chrome rule (§1.3, §4.7). That is correct
for a **terrain tile**, which always fully covers its grid cell.

**Correction (rework round 1): every marker examined in the corpus is fully opaque, and the previous
version of this section justified 32-bit alpha with a claim the screenshots contradict.** Direct
inspection of both cited screenshots shows the army marker and every city-building variant (§3.3) as a
**solid nation-coloured square filling the entire 32×32 cell**. `rivers-and-map-markers.md` depends on
this too: it samples "the corners of registered city tiles" to read owner colour, which only works if
the corners are opaque. So **"terrain visible around the marker" is false, and there is no fidelity
argument for alpha** — a pack that matched the original exactly could ship every asset as opaque 24-bit,
including markers.

**Correction (rework round 2): the round-1 replacement argument — that the fleet marker is a
non-square "diamond," so alpha is needed to reproduce it faithfully — is also false, and for a
specific, checkable reason.** The black diamond outline round 1 read as the fleet sprite's own
silhouette is a **selection cursor**, not part of the sprite: the identical diamond — same geometry,
points meeting the midpoints of all four tile edges — is drawn over a **city** in
`screenshots-processed/1_rome_270_autumn_7_1.png` at tile (746, 303): a pale-green field, the same black
diamond outline, and a plain-house glyph inside it. That tile is Felsina, the very city §4.7 cites two
sections later, and Felsina is the city whose Information panel is open in that frame — exactly as the
Carthaginian fleet §3.2 describes is the fleet whose panel is open (*"Ships 90"*) in its own frame. Both
are the **selected unit**, and the diamond is how the original marks a selection, not how it draws a
fleet. The field colour confirms it independently: Carthage is owner 1 (red) in `NationCatalog` order,
but the fleet cell's field is **cyan**, which `rivers-and-map-markers.md` assigns to owner 7 — cyan is
not Carthage's colour, so it cannot be the fleet sprite's own background either. **So there is no
fidelity argument for 32-bit alpha at all, from either round's evidence** — every marker examined,
including the one this document twice misread, is opaque, and the corpus contains exactly one fleet,
which happens to be selected, so its own unselected field colour and border shape are not established by
anything in this document's sources.

**The actual argument for 32-bit BGRA, stated as what it is**: a forward-looking `[designed]` choice for
the *new* renderer, not a claim about the original's fidelity. `AssetPack`/`AssetLoader` are already
built — as a key→path manifest map and a missing-file validator, not drawing code (`#176` N14:
substance right, attribution loose) — for T47 and T48 to draw markers as discrete shapes composited
over terrain, not as full
terrain-tile backgrounds — and while the original's own convention for the *tiles this document has
direct evidence of* happens to be fully opaque, that is a fact about the original, not a constraint this
new renderer must repeat. A future glyph that *isn't* a plain square (a rounder icon, a banner, anything
softer than the original's own hard-edged, tile-filling style) is easier to author correctly with an
alpha channel than by hard-coding a background colour that must then exactly match whatever pack or
terrain palette sits behind it. Searched: whether the original itself ever draws a non-square,
non-cursor marker — no report or screenshot in this corpus shows one; every glyph this document has
directly confirmed (army, city, and the fleet once the cursor is subtracted) reads as filling its cell.
This is therefore recorded as `[designed]`, not `[confirmed]` or `[derived]`, and the search behind that
tag is the one just stated.

**Decision**:
- **Terrain tiles**: 24-bit RGB, no alpha (fully opaque, unchanged from today, and matching the
  original's own fully-opaque tile convention).
- **Terrain surface textures** (the six `terrain.*.surface` keys, [T148](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T148.md)): **24-bit
  RGB, no alpha, 256 × 256 pixels each** — the same fully-opaque convention as the tiles, but not
  §1.3's 32×32 grid assets: a surface texture spans several cells (2–3 per repeat) and is blended
  per pixel by the game map's shader.
- **Every marker/icon/chrome asset that is not a full-tile background** (unit icons, army/fleet/city
  tier markers, and every UI-chrome key in §4.7): **32-bit BGRA, straight (non-premultiplied) alpha** —
  the standard 32-bit `BI_RGB` BMP variant most image editors export when "transparency" is checked, with
  the unused byte of the file's declared 32bpp repurposed as the alpha channel. This is specified
  uniformly across the whole non-terrain category — including assets whose silhouette genuinely is a
  full square, like every marker this document has directly confirmed — for one format and one
  validator across the pack, rather than a third BMP variant held in reserve for a shape nothing in the
  corpus actually shows. **A marker whose silhouette is a full square may fill every pixel opaque**
  (`alpha = 255` throughout, functionally identical to 24-bit); the alpha channel exists so a future
  non-square silhouette *can* leave its corners
  transparent, not because every asset is required to use them.
- Whether the engine-side loader (Godot, via T48/T24) actually honours 32-bit BMP alpha the way this
  section assumes is **unverified and explicitly out of this document's scope to confirm** — that is the
  same open item T48's hazard list already names for BMP import generally. This section states the
  *authoring* requirement; the first task that actually loads a transparent icon on screen must record
  whether Godot's `Image`/import path preserves the alpha channel, and if not, that becomes a new finding
  against this section, not a silent workaround.

### 1.3 Visual assets: pixel dimensions

**32×32 pixels for every map-grid and marker asset** (unit icons, army/fleet/city tier markers, terrain
tiles) — unchanged from the shipped placeholder pack. This is kept rather than re-derived because it
already matches the one piece of engine code that renders a grid today: `MapViewer.cs`'s cell size is
`mapRect.Size.X / WorldPrefix.MapWidth` (a 320-column map) at a zoom the same file clamps to `1×`–`10×`
with an initial `4×` (`MapViewer.cs:10-12,138`) — i.e. an on-screen cell in the tens of pixels across the
supported zoom range, for which a single 32×32 source authored once and scaled by the engine is the right
authoring resolution (crisp at native zoom, and Godot's own texture filtering handles the rest), rather
than shipping multiple resolutions with no evidence anything needs them.

**32×32 pixels for new UI chrome too** (bottom-toolbar icons, any diplomacy/dialog iconography from
§4.7): **[designed]** — no report or the published mockup fixes a pixel size for chrome icons; searched
`game-design.md`'s UI section, `design-audit.md`, and the mockup artifact's own description, and found a
layout description but no stated icon dimension. 32×32 is chosen to keep the whole pack on one
resolution, one import path, and one visual scale language, not because any evidence requires it. If the
artist finds 32×32 illegible for a dialog-sized icon once it is on screen, that is grounds to revise this
line, not a constraint this document derived from anywhere.

### 1.4 Audio assets: format

The placeholder pack's ten `sfx/*.wav` are silent stubs, each a 1-second, mono, 44,100 Hz, 16-bit PCM WAV —
confirmed by reading each file's own `fmt ` chunk. The authored pack's ten are generated by
`scripts/generate-sounds.ps1` (ElevenLabs' sound-generation endpoint, prompts in `assets/sound-prompts.json`;
[T149](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T149.md)) in the same format: 0.06 s for the two step ticks (`sfx.unit_move`, `sfx.fleet_move`) and up
to 1.48 s for the rest, high-passed at 120 Hz and normalised to about −18 dBFS RMS, so they are audible on small
speakers. `AuthoredPackConformanceTests` holds them to 0.02–2.0 s, a peak above −30 dBFS and at least 30% of their
energy above 300 Hz **[designed: T149; the user's listening review of 2026-10-09]**. The
original's own `SOUND1.WAV`…`SOUND10.WAV` are mono and short (0.02 s to 1.41 s), but not one format: as
shipped, eight are 8-bit PCM (seven at 11,025 Hz, `SOUND8` at 5,512 Hz) and two (`SOUND2`, `SOUND9`) are
16-bit at 22,050 Hz. The `WAVS/` folder under the directory `assets.local.ini` names holds working copies
converted to 16-bit, 44,100 Hz; the shipped files are its sibling `WAVS - Copy/` **[confirmed: each of the
twenty files' `fmt ` chunk and `data` frame count; the same formats in the research report
[`2026-10-06-sound-events.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/8da1588/docs/reports/2026-10-06-sound-events.md),
research `8da1588`, "The ten sounds"]**.

**Decision: new sound effects ship as mono, 44,100 Hz, 16-bit PCM WAV**, matching the existing
placeholder stubs (so the pipeline stays one format). Duration is content-appropriate and short — the
original's own range (well under 1.5 s per effect) is the guide, not a hard cap; nothing in the engine
reads WAV duration.

**What the original's ten files trigger is read from code** and listed in §4.6: one function,
`TPremierForm_MakeSound`, plays `SOUND<n>.WAV` for its argument 1–10 through a synchronous `PlaySoundA`,
from 16 call sites **[derived: code, [`2026-10-06-sound-events.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/8da1588/docs/reports/2026-10-06-sound-events.md), research `8da1588`; not heard in play]**.

### 1.5 Naming and folder convention

The shipped manifest already establishes the convention; new keys under an **existing** category follow
it exactly:

```
assets/packs/<pack-name>/<category-folder>/<name>.<ext>
```

| Key's first segment | Existing folder | Example |
| --- | --- | --- |
| `unit.*` | `units/` (plural — the one inconsistency already shipped; kept for drop-in compatibility with the current manifest, not repeated for new categories) | `units/light_infantry.bmp` |
| `army.*` | `army/` | `army/tier1.bmp` |
| `fleet.*` | `fleet/` | `fleet/tier1.bmp` |
| `city.*` | `city/` | `city/capital.bmp` |
| `terrain.*` | `terrain/` | `terrain/plain.bmp` |
| `sfx.*` | `sfx/` | `sfx/battle.wav` |

The file's own name is the key's remaining segment(s) joined by `_`, dropping the trailing `.icon`/
`.tile`/(no suffix for sfx) the same way the shipped manifest already does (`unit.light_infantry.icon` →
`light_infantry.bmp`). **A wholly new category** (the UI-chrome candidates in §4.7, should a future task
adopt any of them) should use the key's first segment, singular, as its folder — `unit.*` is the one
already-shipped exception, not the pattern to copy. None of this is enforced by code:
`AssetPack.ResolveAsset` returns whatever relative path string the manifest gives it, so this section is
a human convention for anyone authoring a manifest by hand, not a loader constraint.

### 1.6 The fallback rule

**What a renderer must do when a key is missing, and what it must never do:**

Two different code paths already exist, for two different moments, and they must stay different:

- **Pack-validation time** (`AssetLoader.ValidateAssets`, or `AssetPack.ResolveAsset` called directly):
  **failing loudly is correct.** `ResolveAsset` throws `AssetNotFoundException` naming the key;
  `ValidateAssets` returns the full list of missing keys. This runs before a pack ships, or in a test —
  never on a path a player is on — so there is nothing to protect the player from here, and softening it
  would only hide a broken pack until it hits someone.
- **Render time** (any UI code drawing a specific army, fleet, city or unit on screen, once such code
  exists — T24, and T48's own fallback for the map slice): **must call `TryResolveAsset`, never
  `ResolveAsset`, on any path that runs per-frame or per-draw.** On a miss it must:
  1. **substitute a fixed, always-present fallback** — T48's own DoD line 4 already establishes the
     pattern for the map slice (*"the affected marker falls back to T47's coloured shape"*); any later
     renderer with its own fallback shape follows the same rule: a fixed substitute the pack cannot fail
     to have, not another lookup that can itself miss;
  2. **log the failure once per missing key**, not once per frame/draw — the same key will typically miss
     on every redraw of the same marker, and a per-frame log is not a diagnostic, it is a denial-of-service
     against the log;
  3. **keep rendering.** The marker (or icon, or tile) must remain visible in its fallback form.

  It must **never**:
  - **throw an unhandled exception into the render/gameplay loop** — a missing icon is a degraded
    presentation, not a corrupted game state, and must not be treated as one;
  - **silently draw nothing** — an invisible marker for a live unit or city is strictly worse than an
    ugly but visible fallback, because it hides information the player needs (that something is there)
    behind a rendering failure the player has no way to distinguish from "nothing is there."

---

## 2. The sixteen-nation palette

> **Superseded for nations by the original's own colours (T97, 2026-09-29).** The designed palette below optimised
> distinctness but coloured the glyph alone, so its greens vanished on the green map (the user's visual review). Since T97
> (PR #539), the game and the inspector draw each marker as a square in the nation's background colour (`colorHex`) with the
> glyph tinted in one foreground colour (`glyphColorHex`), both from the research report
> [`2026-09-29-nation-marker-colours.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-09-29-nation-marker-colours.md).
> This section stays as the record of the designed alternative, including the Rome change below, which T97 also supersedes:
> the original's Rome is purple, with a white outline and a blue fill.
>
> **Not this palette: the authored worlds (#2177, 2026-12-23).** The authored worlds (every world except the
> original-derived `classical-mediterranean`) take the browser's v0.13.0 sixteen-swatch palette as their field
> colours, not the table below, because their own hues sat too close together to tell two nations apart; see
> the Nations row of [`design/web-brief.md`](design/web-brief.md) and `scripts/recolour-authored-worlds.mjs`.
>
> **The original draws every marker in three colours per nation: a background, an outline and a fill.**
> - **Cities and capitals** are bitmaps with each owner's colours baked in (`TUnitMap`'s `Cities1List` to `Cities4List` and
>   `CapitalsList`, 16 images each). Each of the five variants is one fixed three-colour template for all 16 owners, and
>   nothing is recoloured when a city is drawn: the 80 stored images equal the Wine drawing, 80 of 80
>   **[derived: resources; drawn in Wine, a candidate until the desktop check, [`2026-10-09-city-marker-colours.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-city-marker-colours.md), research `cdffb27`, and [`2026-10-09-unit-icon-recolour-and-nation-glyphs.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-unit-icon-recolour-and-nation-glyphs.md), research `4ef90ec`]**.
> - **Armies and fleets** are three army and three fleet templates in Rome's colours (purple background, white outline, blue
>   fill), recoloured at draw time by `FUN_0044a6c8` from the nation record's `+0x424`/`+0x428`/`+0x42C`. New-game setup
>   (`FUN_00448aa4`) writes those three dwords for every nation as constants, and the save keeps them. The 96 drawn icons are
>   those six templates recoloured, 96 of 96 **[confirmed: decompile + resources; the drawn match a Wine candidate, [`2026-10-09-unit-icon-recolour-and-nation-glyphs.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-unit-icon-recolour-and-nation-glyphs.md), research `4ef90ec`;
>   [`2026-10-09-owner-colours-by-band.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-owner-colours-by-band.md), research `ba103a0`]**. The classical world's `battleColorsHex` equals the three dwords for all 16 nations.
> - **The toolbar's 16 nation buttons** carry the capital glyphs' colours, all three roles, for all 16 owners (same report).
> - **The two sources agree for 15 nations**: a city's (background, outline, fill) equals `battleColorsHex`. **Numidia** is
>   the exception: its city art's fill is teal `#008080`, its fill dword grey `#808080`. So its cities, capital and toolbar
>   button are lime, black and teal, and its armies, fleets and battle units lime, black and grey. This inconsistency is in
>   the original's own data, not in Wine.
> - **The 2026-09-29 table** differs from the art for four nations: Macedonia (outline and fill swapped), Gaul (white and cyan
>   against cyan and grey), Illyria (white and olive against olive and cyan) and Media (white and purple against silver and
>   purple). For Gaul and Illyria, the stored glyphs explain it: the table took the glyph's white transparent margin for the
>   outline, and the real outline for the foreground **[derived]**.
> - **What the clone draws.** `glyphColorHex` is the art's fill for 13 nations and its outline for Macedonia, Gaul and Illyria
>   (bug [#912](https://github.com/diegoami/imperial_conquest_2/issues/912)). One tint cannot show the outline colour at all.
>   Unit markers are to take the `battleColorsHex` triple (the user's decision of 2026-10-09,
>   [#891](https://github.com/diegoami/imperial_conquest_2/issues/891)).
> - The drawings are Wine's. The resources use the standard 16 Windows colours, and the desktop palette was not checked.

### 2.1 Why this section exists: the current offenders

Sixteen nations need sixteen distinguishable colours. When this section was written the game had **two** palettes, and neither
was fit for purpose. **From T94 (PR #500) until T97 (PR #539), `godot/MapViewer.cs`'s `OwnerColor` carried §2.3's sixteen values and its dark-glyph list,
and from fix 525 (PR #527) until T97 the classical world's `colorHex` carried them too. Since T97 both carry the original's background and foreground pairs (above).** The table below is the old `OwnerColor` (`:595-614`), the one then in play, in
`NationCatalog`'s index order (`0`=Rome … `15`=Thracia, confirmed against `NationCatalog.cs` and the
DAT's own 16-name nation table at stride 1,055, `investigations/dat-file-layout.md:120-124`):

| Index | Nation | `OwnerColor` (R, G, B) |
| ---: | --- | --- |
| 0 | Rome | (0.50, 0, 0.50) |
| 1 | **Carthage** | **(1, 0, 0)** |
| 3 | **Ptolemaic** | **(0, 0, 0.50)** |
| 6 | Gaul | (0.50, 0, 0) |
| 9 | **Illyria** | **(0, 0, 0.50)** |
| 14 | **Media** | **(1, 0, 0)** |

**Carthage and Media are byte-identical: `(1, 0, 0)`.** **Ptolemaic and Illyria are byte-identical:
`(0, 0, 0.50)`.** **Rome and Gaul differ in exactly one channel** (blue: `0.50` vs `0`) — a difference
easy to lose at map scale, and how the user noticed this in play (issue #154). Sixteen nations, at most
**fourteen** distinguishable colours as shipped. This is the worked example DoD 3/8 asks for, and it is
why the check below is not optional.

### 2.2 The accessibility check applied

The palette below was constructed, then verified, against three conditions simultaneously — not just
picked by eye:

1. **Normal colour vision**, using CIE76 ΔE in CIELAB space (perceptually-uniform-ish colour distance;
   a difference below ≈2.3 is a "just noticeable difference," below ≈10 is often still hard to tell apart
   quickly at a glance, and the palette below targets well clear of both).
2. **Simulated protanopia and deuteranopia** (the two red-green colour-vision deficiencies that would
   most threaten a "just use more distinct reds and greens" palette), via a standard LMS cone-response
   transform with the deficient cone's response reconstructed from the other two (the Brettel/Viénot
   approach) — every candidate colour was projected through both simulations and re-measured in Lab
   space, not just eyeballed on a normal-vision screen.
3. **The map's own terrain colours as fixed background anchors** — `MapViewer.TerrainColor`'s seven
   values (deep/coastal sea, plain, desert, forest, mountain, and the generic fallback) — because DoD 3
   asks for a palette that "survives being drawn small, **on the map's terrain**," not just against its
   own fourteen other members.

The palette below was optimised (a randomised hill-climb over hue/saturation/lightness, maximising the
single worst pairwise distance across all three conditions above, including nation-vs-terrain pairs).
The true worst case, under that definition, is **ΔE 18.64** — deuteranopia, Carthage (`#DDB69C`) against
the plain terrain anchor `(0.46, 0.66, 0.37)`. The worst *nation-vs-nation* pair alone (ignoring terrain)
is ΔE 18.71, under protanopia, Carthage against Greece; **18.7 is that nation-only figure, not the
figure for the metric as this section defines it, and is corrected here to 18.6.** Both numbers land in
the same place for the purpose this section exists for: comfortably clear of the ~10 "quick glance"
threshold under every one of the three checked conditions, against nations and against terrain, and far
clear of the ~2.3 JND. (For comparison: the current `OwnerColor` table's worst case is ΔE = 0, twice.)

**Method sensitivity, stated rather than hidden**: the protanopia/deuteranopia figures above apply the
Viénot/Brettel LMS substitution in **linear RGB** (the colour-science-correct space for a cone-response
transform). Applying the same substitution in gamma-encoded sRGB instead — an easy mistake, and one this
document does not make, but a plausible one for anyone re-deriving this check — drops the global minimum
to **16.00**, still clear of both thresholds but by a smaller margin. Anyone re-running this check should
confirm which variant they are using before comparing results to this section's numbers.

### 2.3 The palette

Sixteen colours, in `NationCatalog` order. **Dark glyph** means the colour is light enough that a marker
glyph drawn on top of it (city roofline, unit silhouette, etc.) should be dark, mirroring `MapViewer.cs`'s
existing `codes 4,5,7,8,13,14 ? MarkerOutline : CityColor` rule at `:178` — that exact code list is
**superseded** by this palette (it was keyed to the *old* colours) and must be replaced with the list
below wherever it is applied, per DoD 8's folded follow-up (`#154`, T24 DoD 7).

| Index | Nation | Hex | RGB | Relative luminance | Glyph |
| ---: | --- | --- | --- | ---: | --- |
| 0 | Rome | `#D32F2F` | (211, 47, 47) | 0.161 | light |
| 1 | Carthage | `#DDB69C` | (221, 182, 156) | 0.512 | **dark** |
| 2 | Seleucid | `#671E0B` | (103, 30, 11) | 0.038 | light |
| 3 | Ptolemaic | `#E1EC25` | (225, 236, 37) | 0.761 | **dark** |
| 4 | Macedonia | `#719D16` | (113, 157, 22) | 0.277 | **dark** |
| 5 | Numidia | `#C3E155` | (195, 225, 85) | 0.661 | **dark** |
| 6 | Gaul | `#107A16` | (16, 122, 22) | 0.141 | light |
| 7 | Greece | `#93F6D6` | (147, 246, 214) | 0.770 | **dark** |
| 8 | Celtiberia | `#29796D` | (41, 121, 109) | 0.153 | light |
| 9 | Illyria | `#A7DCF8` | (167, 220, 248) | 0.662 | **dark** |
| 10 | Dacia | `#237084` | (35, 112, 132) | 0.136 | light |
| 11 | Bithynia | `#5F50E6` | (95, 80, 230) | 0.139 | light |
| 12 | Galatia | `#4C0C8D` | (76, 12, 141) | 0.037 | light |
| 13 | Armenia | `#D760E8` | (215, 96, 232) | 0.286 | **dark** |
| 14 | Media | `#581B45` | (88, 27, 69) | 0.033 | light |
| 15 | Thracia | `#D46CBB` | (212, 108, 187) | 0.283 | **dark** |

**Rome, changed by the user's decision of 2026-09-29:** the optimiser's `#4C0D19` (a very dark maroon,
luminance 0.019) read as nearly black on the map, and the user chose a strong red, `#D32F2F`. It stays distinct from
Seleucid's dark rust `#671E0B`, Armenia's violet and Thracia's pink, and keeps the light glyph (0.161 < 0.190).

**Relative luminance** uses the standard sRGB-to-linear + WCAG luminance formula
(`0.2126R + 0.7152G + 0.0722B` in linear space).

**Correction (rework round 1): the glyph cut is not 0.4, and is not picked by eye.** The two colours
`MarkerOutline` and `CityColor` (`MapViewer.cs`) actually draw the glyph — dark glyph
`(0.07, 0.09, 0.14)`, luminance ≈0.0086, and light glyph `(1.0, 0.97, 0.86)`, luminance ≈0.931. The
background luminance at which the WCAG contrast ratio of each glyph colour against that background is
equal — the correct cut, derived from the two colours the code actually uses, not asserted — is
**`Lbg ≈ 0.190`**, giving ≈4.09:1 either way at the boundary. Applying **0.4** instead (the previous,
unsourced value) misclassified three nations as light-glyph when dark gives meaningfully better
contrast: Macedonia (0.277), Armenia (0.286) and Thracia (0.283) each sit **below** 0.4 but **above**
0.190 — under the old cut they got the light glyph at **~2.9–3.0:1**, under the 3:1 floor this table
exists to avoid missing again (`#154` was exactly a glyph going invisible); under the corrected 0.190
cut they get the dark glyph at **~5.6–5.7:1**. The table above uses the corrected cut: **dark-glyph
indices are `{1, 3, 4, 5, 7, 9, 13, 15}`**, superseding both the original code's `{4, 5, 7, 8, 13, 14}`
and this document's own first-round `{1, 3, 5, 7, 9}`.

**Where this lands**: `NationDefinition.ColorHex` (`src/IC2.Engine/Model/World.cs:215`) is the one field
both `MapViewer.cs`'s `OwnerColor` and the Godot slice's `NationColor` (`godot/Slice/Slice.cs:270-276`,
which explicitly reads `World.NationById(id).ColorHex` and is the helper T48 says to reuse instead of
copying `OwnerColor`) are meant to converge on. The two-nation toy world keeps arbitrary placeholder values
(`data/worlds/toy-3city.json:178,199`); the sixteen real nations carry this table since fix 525 (PR #527), and
`scripts/export-classical-world.cs` emits it. **This table is that population**, ready for T29 (or whichever task first writes
`data/worlds/classical-mediterranean.json`) to use verbatim, and for T24's folded follow-up (`#154`) to
apply to `MapViewer.cs`'s `OwnerColor` and its `:178` light-colour list — which becomes indices
`{1, 3, 4, 5, 7, 9, 13, 15}`, replacing `{4, 5, 7, 8, 13, 14}`.

---

## 3. Army, fleet and city marker variants: confirmed for all three families

**Correction (rework round 1): this section previously extended a size-tier reading to cities on the
strength of a mid-task correction that turned out to be wrong on both the variant count (three, not
five) and the occupied code range (180-wide, not 80-wide) — see §3.3.** What holds, confirmed directly
from the decompilation for **armies and fleets**: each is a genuine three-band size split, and the
single most useful thing to tell an artist about *those two* families is that **a size tier is the same
subject drawn larger/heavier, not a different unit** — a `tier2` icon should read, at a glance, as "a
bigger version of `tier1`," exactly what the placeholder pack's own `ArmyTierIcons_ArePixelDifferent`-
style tests require (visually distinct, but the same family). **Cities now get the same framing at four
sizes plus one distinct marker** — settled 2026-10-07 by
`2026-10-07-city-marker-variants.md` (decompilation plan item 16, resolved): of the five confirmed
map-code variants, **0–3 are population tiers** (split at 25/50/100 thousand) and **4 is the national
capital** — a separate subject, not a fifth size — with direct evidence (unchanged) that the original
draws more than one distinct building shape. §3.3 has the full picture.

**The authored pack's markers (the owner's request of 2026-10-21).** The authored pack draws its army, fleet and town markers as opaque 32 × 32 recolour templates, made by [`scripts/generate-strategic-markers.py`](../scripts/generate-strategic-markers.py) from shapes (not traced from the original). The field is purple `0x800080`, the outline and details white, and the body, sail or building blue `0x0000FF`; a fleet's hull is black. The map recolours them per owner with the battle icons' recolour (`BattleIconTint`, §2), so each marker is a soldier, ship or building on a square in the owner's three colours, as the original's are. Armies go from a slim spearman to a mace-bearer with a crested shield, fleets from a sailboat to galleys with three and four shields, towns from a house through a hall, a castle and a walled town with a keep, and a capital is a columned temple **[designed: the general idea of the original's markers, owner's request]**. The placeholder pack keeps its light silhouettes, drawn tinted as before. Numidia's town colours differ from its `battleColorsHex` in the original (above); the clone draws its towns in `battleColorsHex`.

### 3.1 Armies — three bands, thresholds confirmed

`FUN_0044A80C` (`decompiled-unit-map-orders-and-record-fields.md`, part 3): with `t = troops / 1000`,

```
marker = owner + (t < 25 ? 200 : t < 50 ? 216 : 232)
```

**[confirmed]** — `army.tier1.icon` = **under 25,000 troops**, `army.tier2.icon` = **25,000–49,999**,
`army.tier3.icon` = **≥ 50,000**. The boundaries are also seen in play: armies of 24,999 / 25,000 / 49,999 / 50,000 troops leave map words owner + 200 / 216 / 216 / 232 **[Wine candidate, [`2026-10-08-army-marker-size-band-on-the-map.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-08-army-marker-size-band-on-the-map.md), research `be0691a`]**. The original also draws a different icon per band: Rome's army is a small soldier with a spear at 200, a medium one at 216, and a large one with a bigger shield and a mace at 232, three pixel-different 32×32 tiles **[Wine candidate, [`2026-10-08-army-icon-follows-the-size-band.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-08-army-icon-follows-the-size-band.md), research `bff6bff`]**. Every owner's army and fleet icons have the same shapes, in that owner's three colours **[Wine candidate, [`2026-10-09-owner-colours-by-band.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-owner-colours-by-band.md), research `ba103a0`]** (§2). It picks the icon by the stored map word, not the troops; the clone draws the tier of the current troop count instead, a deliberate difference (the user's decision of 2026-10-08, [#874](https://github.com/diegoami/imperial_conquest_2/issues/874)). Depict the same army figure at increasing size and weight across the three tiers, as the original does (a larger figure, then a bigger shield and a heavier weapon; more
figures, a denser formation or a larger banner are equally in the family) — cite the original's own red/purple
unit-map glyph for the shape family (`screenshots-processed/1_rome_270_summer_7_1.png`,
`screenshots-processed/1_rome_270_autumn_7_1.png`: a small upright figure pictogram on a nation-coloured
square).

### 3.2 Fleets — three bands, thresholds confirmed

`FUN_0044A878` (same report): with `s = ships`,

```
marker = owner + (s < 25 ? 300 : s < 50 ? 316 : 332)
```

**[confirmed]** — `fleet.tier1.icon` = **under 25 ships**, `fleet.tier2.icon` = **25–49**,
`fleet.tier3.icon` = **≥ 50**. Cross-checked against two real fleets: a 90-ship fleet reads marker `333`
(band 332 + owner 1, Carthage) and a 70-ship fleet reads `335` (band 332 + owner 3, Ptolemaic) — both
correctly in the ≥ 50 band. The writer and its every caller are now decompiled in full
(`2026-10-07-city-marker-variants.md` **[confirmed: decompile]**: `FUN_0044a878` recomputes the band
wherever a fleet's ship count changes — joins and splits, construction completion, storm damage, the
AI merge — which is what produces the `333`/`335` codes cross-checked above). The boundaries are seen in play (24 / 25 / 49 / 50 ships give owner + 300 / 316 / 316 / 332 after Join fleets), and Split fleet and Transfer ships re-band every fleet they change **[Wine candidate, [`2026-10-08-fleet-marker-band-and-icon.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-08-fleet-marker-band-and-icon.md), research `f9d061a`, and [`2026-10-08-split-and-transfer-reband-fleets.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-08-split-and-transfer-reband-fleets.md), research `0389684`]**. **The original's three fleet icons**, for Rome: a small sailboat (300), a galley with three shields along the hull (316), and a larger galley with a bigger sail and four shields (332), three pixel-different tiles chosen by the stored word, not the ships **[Wine candidate, the same fleet report]**. The clone draws the tier of the current ship count, the same deliberate difference as for armies (§3.1).

**Correction (rework round 1): the depiction below previously cited a screenshot with no fleet in it,
and misdescribed the glyph.** The 90-ship Carthaginian fleet cross-checked above is the one visible on
the map in `screenshots/1_cartago_271_spring_3_1.png` (its own info panel reads *"Fleet of Carthage /
Ships 90"*), not `screenshots-processed/1_rome_270_summer_7_1.png`, which has no fleet marker anywhere
on its unit-map panel.

**Correction (rework round 2): the round-1 replacement description put a UI element into the sprite.**
The "diamond inscribed corner-to-corner" and its "cyan halo" are not part of the fleet marker — they are
a **selection cursor**, confirmed by the identical diamond drawn over a *city* (Felsina) in
`screenshots-processed/1_rome_270_autumn_7_1.png` (§1.2 has the full evidence), and by the field colour
itself: the cell's cyan does not match Carthage's owner colour (owner 1, red) in
`rivers-and-map-markers.md`'s colour table, so cyan is the cursor's fixed colour, not the fleet's. The
Carthaginian fleet in this screenshot is the **selected** unit — its own info panel is what this section
already quotes for "Ships 90" — so what round 1 measured was the cursor drawn over the marker, the same
way the autumn frame draws it over a city.

**What the glyph itself shows, with the cursor and halo set aside**: a **ship silhouette** — a hull, a
mast with a horizontal yardarm/crossbar near the top, and a forked shape at the base reading as an
anchor — rendered in white against a black interior in this one observed instance. **The black's
attribution is left open** (corrected, `#176` N12: this passage previously attributed it to "the
black cursor fill," but the same selection cursor over Felsina — §1.2's own evidence — is a *hollow
outline*, so the black is more plausibly the marker's own fill than the cursor's), and the
upper-quadrant masses flanking the mast read plausibly as **sails** — if they are, the "hull, mast
with crossbar, anchor" enumeration above omits them; recorded here rather than guessed either way.
**The corpus contains exactly one fleet marker, and it is the selected one**: nothing in this document's
sources shows an *unselected* fleet. Every owner's unselected fleets have since been drawn: an opaque
32 × 32 square in the owner's background colour, with the ship in its outline and fill colours (§2)
**[Wine candidate, [`2026-10-09-owner-colours-by-band.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-owner-colours-by-band.md), research `ba103a0`]**. Depict the ship silhouette itself — hull, mast with crossbar, the sail-like upper masses,
anchor — at increasing size/count
across the three tiers (the original goes from a small sailboat to a galley with three shields and then a larger galley with four; every owner's fleets are the same three templates in the owner's three colours, §2), on the tier's own nation-coloured square background (matching the army and city
convention, §1.2), **without** a diamond outline or a cursor halo, which belong to the game's selection
UI, not to any one marker type.

### 3.3 Cities — five confirmed map-code variants: four population tiers plus the capital; more than one glyph shape confirmed

**Correction (rework round 1, superseding this section's first draft in full).** The first draft of this
section was built on a mid-task correction that was itself wrong on two points, both now fixed upstream
(research commit `c3cb609`; the residual inconsistency between reports is filed as build-repo issue
`#175`) — and on a `[designed]` search claim (the capital glyph) that the cited screenshots directly
contradict. Both are corrected here from primary evidence, not patched over.

**The confirmed encoding.** `rivers-and-map-markers.md`, verified against every city in the data:

```
map code = 20 + owner + 16 × variant,  variant ∈ {0, 1, 2, 3, 4}
```

holding for **334/334 cities**. This is the *same* `owner + 16 × band` shape armies (`200/216/232`) and
fleets (`300/316/332`) use — so, contrary to this section's first draft, **the city map code does carry
a band term**; "a pure identity/index with no population term in the arithmetic" was this document's own
unsupported inference, not something any cited report says. Five 16-wide bands starting at 20, variants
0–4, top out at `20 + 15 + 4×16 = 99` — an **80-value space (20–99)**, not the 180-value "20–199" the
first draft attributed to `terrain-move-cost-table-in-dat.md`. That report's own city-code note gives
20–99; "20–199" is a range from `rivers-and-map-markers.md` that the earlier draft mis-cited as the
*occupied* range when the report itself gives it as the range that was *searched*. Both corrections are
upstream, in the research repo, not repeated here as new derivations.

**So: the original has five city map-code variants, not three.** The placeholder pack ships four keys
(`city.tier1/2/3.icon` + `city.capital.icon`). **Five confirmed variants against four shipped keys is
itself the gap this section now records**, rather than closing early the way the first draft did.
**Closed by [T163](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T163.md):** both packs ship five keys, `city.tier1/2/3/4.icon` + `city.capital.icon`,
and every ruleset ships the thresholds `[25, 50, 100]`.
**Resolved (2026-10-07): the variant's meaning is settled** — decompilation plan item 16, closed by
`2026-10-07-city-marker-variants.md`. **Variants 0–3 are population size tiers**: unsigned thresholds on
the city's current population in thousands — `< 25`, `25–49`, `50–99`, `≥ 100` — written by the
original's marker writer `FUN_0044a794` **[confirmed: decompile]**. **Variant 4 is the national
capital**: the writer refuses to touch a capital (the `FUN_0044b8d0` gate), and the variant-4 marker is
written by the capital-relocation and rebirth paths instead; in eighteen saves every live nation's
capital city and only those carry variant 4 **[confirmed: decompile + saves]**. Two consequences an
artist and an implementer both need:

- **The city thresholds are confirmed numbers, not inventions**: 25/50/100 thousand, from the same
  decompiled writer as the army and fleet bands — this section's earlier "do not copy the army/fleet
  troop/ship thresholds onto cities" warning is superseded (the city split adds a third boundary, 100,
  that the army/fleet bands lack, giving **four** tiers where they have three).
- **The tier is refreshed only when a city changes owner, never by growth**: the writer's callers are
  the ownership-change paths (siege transfer, transfer/defection, elimination, conquest) and nothing in
  the weekly or quarterly tick calls it, so a city that grows past a threshold keeps its old, smaller
  icon until captured — the long-run saves hold variant-0 cities at population 26–28, above the
  variant-1 threshold **[confirmed: decompile + saves]**. A capital keeps its variant-4 marker
  regardless of population; whether the clone reproduces this staleness or consciously refreshes live
  is a design decision recorded as bug [#818](https://github.com/diegoami/imperial_conquest_2/issues/818).

**Direct evidence, from looking again at the corpus myself: the original draws more than one city
building shape, correcting this section's first draft outright.** The first draft's capital-glyph
`[designed]` tag stated a search of `screenshots-processed/1_rome_270_summer_7_1.png` and
`screenshots/1_cartago_271_spring_3_1.png` that found "the same generic building glyph" everywhere. That
search result was false, and I re-ran it by eye, at 6–10x pixel zoom, tile by tile. **Correction (rework
round 2): the first correction (round 1) itself undercounted — there are four distinct shapes, not
three, because the "house" is actually two different sprites, not one house at a shared size.**

- **A small house**: a compact peaked roof over a narrower body with **two window/door openings per
  row** — with a central divider and a pane-shape change (corrected, `#176` N11: this passage
  previously said "no internal subdivision," which overstated it) — the more common of the two house
  variants, in every nation colour sampled (e.g. cyan glyph on a dark-maroon tile, magenta glyph on
  cyan, white glyph on purple, gold glyph on navy — all in
  `screenshots-processed/1_rome_270_summer_7_1.png`). Body 10×6 px, with a chimney tick on the
  roofline — **both** houses carry one (corrected, `#176` N11: the tick was previously listed as a
  large-house feature only).
- **A large house**: a wider body under a broader, more angled roofline with a small chimney tick, and
  **two rows of five window openings** — about ten panes in total: 3 + 2 either side of a central
  divider, with an open band between the rows (corrected, `#176` N11: previously "a 2×2 grid of
  windows — four separate panes divided by a visible cross-frame," which the pixels contradict).
  Body 14×8 px. Confirmed directly, side by side with a small house at identical zoom: a
  cyan-on-maroon large house at one map location and a cyan-on-maroon small house elsewhere in the
  same screenshot (`screenshots-processed/1_rome_270_summer_7_1.png`) are unmistakably different
  sprites, not the same shape at two scales — the large one has genuine additional structure (the
  denser window rows), and the measured dimensions confirm it independently: a 1.4× scale-up of the
  small house's 10×6 px body with 2 openings per row would give two *wider* openings, not five
  narrower ones in two rows — matching the "same motif, bigger, with more detail" pattern §3 sets out
  for armies and fleets. This is the strongest visual hint the corpus holds about what the variant
  code might select, and a description that collapses it into "one or two vertical bars" loses it.
- **A columned temple with a stepped triangular pediment and four columns** (corrected from "three": the
  column band reads two outer pairs of white members flanking a wider central gap, four members in
  total, not three), structurally distinct from either house — not a recolour, a different silhouette —
  on a purple-nation tile in the same screenshot, `screenshots-processed/1_rome_270_summer_7_1.png`,
  roughly **three-quarters of the way down** the unit-map panel (not "a third," corrected) and
  immediately **south and east** of a north–south river reach that runs through the tiles to its north
  and west (not "north... west," corrected — the direction was backwards).
- **A crenellated walled castle with two corner towers and a gatehouse**, a fourth distinct silhouette,
  on a red-nation tile in `screenshots/1_cartago_271_spring_3_1.png` (the southernmost city marker
  visible in that panel).

That is **four distinct building shapes**, not one uniform glyph and not three — direct, first-hand
confirmation (not merely a report citation) that the original's city iconography varies by more than
colour, and a second, independent line of evidence for the same conclusion the five-variant map code
already implies. **Which shape each variant draws** is settled by drawing all 80 city words and reading the stored images
**[derived: resources; drawn in Wine, a candidate until the desktop check, [`2026-10-09-city-marker-colours.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-city-marker-colours.md), research `cdffb27`; [`2026-10-09-unit-icon-recolour-and-nation-glyphs.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-unit-icon-recolour-and-nation-glyphs.md), research `4ef90ec`]**:
variant 0 (under 25 thousand) is a small house, 1 (25–49) a house, 2 (50–99) a small castle, 3 (≥ 100) a large
castle, and 4 (the capital) the columned temple. Each is a fixed three-colour template (§2); in the 28 × 28
inset the background covers 673, 582, 446, 278 and 342 pixels for variants 0 to 4. The four shapes seen in the
corpus are the two houses, the temple and one of the castles; the purple temple tile above is a capital.

**Depiction for an artist, kept deliberately general given the above**: draw at least the four shapes
directly observed — a small house, a large house (the same motif, scaled up and given its denser
two-row window pattern, not just a bigger copy of the small one), a columned temple, and a walled
castle — as the working
example of the kind of variety the five-variant code plausibly selects between, each recognisable at
32×32 and each distinct from the others in silhouette, not just colour, matching `MapViewer.cs`'s own
synthetic `DrawCity` glyph shape (`:179-182`, three line segments forming a roofline-and-walls
silhouette — the generic case, closest to the small house) as the baseline `city.tier1/2/3.icon` keys
already draw from. The original's order is `tier1` small house, `tier2` house, `tier3` small castle, a fourth tier large castle,
and `city.capital.icon` the temple (above). The clone's pictures stay its own drawings. Since [T163](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T163.md) the packs ship
four tier keys, the large castle's being `city.tier4.icon` (bug [#818](https://github.com/diegoami/imperial_conquest_2/issues/818)).

---

## 4. The asset inventory

### 4.1 Unit icons — complete roster, no gap

**Optional historical presentation (T271).** The canonical five troop IDs and
required keys below remain unchanged. A unit type's optional `visualTypeId`
can select `unit.light_chariot.icon` / `unit.heavy_chariot.icon` and their
`battle.unit.<visual>.<small|medium|large>` keys. These are optional manifest
extensions in both shipped packs, generated offline by
`python scripts/generate-period-unit-glyphs.py` and checked with `--verify`.
They reuse the native integer rasterizer, neutral transparent 32px strategic
sprite and existing three-size battle tint frame. No required core asset key,
troop statistic or icon-code identity changes. A custom pack lacking an
optional key retains the existing missing-texture fallback. Chariots are
explicit presentation proxies for existing mobile-unit mechanics, not new
combat rules or original-game artwork. The authored-marker stature discrepancy
in the broader legacy verifier remains separately tracked by T272/#1710.

Five unit types, and confirmed as the complete strategic-map roster (no elephants, siege engines, or
other types anywhere in the design or the audit — `game-design.md`'s Combat/Recruitment sections and
`design-audit.md`'s missing-mechanics sweep, §1, name exactly these five throughout and introduce no
sixth).

| Key | Depicts | First needed by | Exists today |
| --- | --- | --- | --- |
| `unit.light_infantry.icon` | Light infantry — a lightly-armoured foot soldier, minimal shield | T48 (first on-screen draw), T24 | Yes |
| `unit.heavy_infantry.icon` | Heavy infantry — armoured foot soldier, large shield, close order | T48, T24 | Yes |
| `unit.archers.icon` | Archers — a bow-armed foot soldier | T48, T24 | Yes |
| `unit.light_cavalry.icon` | Light cavalry — a lightly-armoured mounted soldier | T48, T24 | Yes |
| `unit.heavy_cavalry.icon` | Heavy cavalry — an armoured mounted soldier, heavier tack | T48, T24 | Yes |

These five feed the context panel's army-composition display (`game-design.md` §UI item 2), not the map
grid directly (the map grid uses the army/fleet/city tier markers in §3, not per-unit-type icons — T48
DoD 2 records that an army mixing several unit types needs its own stated drawing rule, `[designed]`,
separate from this table). No new key is needed here; this group is complete.

### 4.2 Army markers — see §3.1

`army.tier1.icon`, `army.tier2.icon`, `army.tier3.icon` — thresholds and depiction in §3.1. First needed
by T48, then T24. Exists today.

### 4.3 Fleet markers — see §3.2

`fleet.tier1.icon`, `fleet.tier2.icon`, `fleet.tier3.icon` — thresholds and depiction in §3.2. First
needed by T48, then T24. Exists today.

### 4.4 City markers — see §3.3; five shipped keys for five confirmed variants

`city.tier1.icon`, `city.tier2.icon`, `city.tier3.icon`, `city.tier4.icon`, `city.capital.icon` — depiction
guidance in §3.3. First needed by T48, then T24; the fourth tier key since [T163](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T163.md). The original's
confirmed map-code encoding has **five** variants (`rivers-and-map-markers.md`, 334/334 cities) — **four
population tiers at 25/50/100 thousand plus the capital**, meaning settled 2026-10-07 by
`2026-10-07-city-marker-variants.md` — and the five keys provide for all of them (bug
[#818](https://github.com/diegoami/imperial_conquest_2/issues/818)). The clone recomputes a town's tier from its
current population whenever it is drawn, where the original sets it only when a town changes owner: a
recorded deliberate difference (`[designed]`, the user's decision of 2026-10-11 on #818).

### 4.5 Terrain tiles — complete; the game map tiles by default or paints the surfaces, the river gap closed by strokes

| Key | Depicts | First needed by | Exists today |
| --- | --- | --- | --- |
| `terrain.plain.tile` | Grassland — bright green base with a brown undulating ridge line and scattered dark-green/red speckles | T47 (data only, "no art"), T48 (first art) | Yes |
| `terrain.desert.tile` | Arid terrain — see below (corrected) | T48 | Yes |
| `terrain.forest.tile` | Wooded terrain — green base with a dense tree/brush motif | T48 | Yes |
| `terrain.mountain.tile` | Mountainous terrain — grey base, jagged black peaks, white snow caps, a dark red-brown foothill band | T48 | Yes |
| `terrain.river.tile` | A river-bearing tile | T48 | Yes, but see below |
| `terrain.sea_calm.tile` | Shallow/coastal sea — lighter blue, wave motif | T48 | Yes |
| `terrain.sea_rough.tile` | Deep sea — darker blue, same wave motif | T48 | Yes |

**Correction (rework round 1): the plain and mountain depictions above were wrong, and the desert
`[designed]` tag missed evidence the corpus holds.** Direct pixel sampling of
`screenshots-processed/1_rome_270_summer_7_1.png`'s unit-map tiles: the **plain** tile is not "uniform
green, no motif" — every plain tile samples as bright green (`#00FF00`) carrying a darker-green
(`#008000`) undulating ridge line plus scattered olive (`#808000`) speckles, a clear repeating motif.
The **mountain** tile's base is not green — it samples as grey (`#808080`) with jagged black (`#000000`)
peaks, white (`#FFFFFF`) snow caps, and a dark red-brown (`#800000`) foothill band, matching what the
table above now says. **Desert**: the previous `[designed]` tag said the unit-map tiles were searched
and no desert tile was found in the local corpus, which is true as far as it went, but incomplete — the
same screenshots' **Area map** panel (the small strategic overview, top-left of each frame) renders the
North African/Middle Eastern desert band as a flat **`#808000` olive** (11,582 px sampled in that
region of `screenshots-processed/1_rome_270_autumn_7_1.png`, the only such colour band on that panel
outside sea-blue and plain-green). That is the one piece of evidence the corpus holds about the
original's own desert colour, and it points at olive, not the "tan/yellow" this section previously
adopted by convention without checking. Given the area map is a coarse, zoomed-out overview rather than
the unit-map tile art itself, this document does not treat `#808000` as `[confirmed]` for the *tile*'s
exact hue — it is evidence a `[designed]` choice should engage with, not silently contradict. **Revised
tag**: `terrain.desert.tile` is arid terrain in an olive-to-tan range; searched the unit-map tiles in
both `screenshots/` and `screenshots-processed/` for a desert tile directly and found none, but the area
map's `#808000` olive band is the corpus's only colour evidence and should be the starting point, not
an unrelated tan/yellow guess. The terrain code's own name
("Desert," confirmed in `terrain-move-cost-table-in-dat.md`) is not in doubt.

**The real gap, found while cross-checking this section**: the world model's own terrain table has
**12 tile-*type* codes and 6 distinct *names*** (`design-audit.md` §2.12) — Sea ×2 (coastal/deep, already
two separate keys above), Plain, Desert, Forest, Mountains, and **River ×6** (`river_1`…`river_6`, cell
codes 6–11, `data/worlds/toy-3city.json:114-120` and `terrain-move-cost-table-in-dat.md`). Those six river
codes are not six flavours of river — they are **connectivity codes**: `MapViewer.cs`'s own
`DrawRiver(code)` (`:161-169`) draws a different combination of the four cardinal edges for each of the
six values (e.g. code `6` draws right+left, code `7` draws up+down, codes `8`–`11` draw the four bends).
That is a **tile-connection/autotile problem**, and one static `terrain.river.tile` sprite cannot depict a
connected river network correctly — a straight horizontal reach and a bend look identical today only
because the current inspector draws rivers as procedural vector lines, never a sprite. **If a future
renderer (T24) draws terrain from the sprite pack instead of procedurally, it will need up to six river
tile variants — one per connectivity code — mapped 1:1 to `river_1`…`river_6`, not the single
`terrain.river.tile` key that exists today.** No `AssetKeys` change is proposed here (T11's list, out of
this task's Owns list); this is recorded as a finding for whichever task first draws terrain from
sprites, tagged `[designed]` (searched `game-design.md`, `design-audit.md` and `MapViewer.cs` for an
existing river-tile-variant convention and found none — the six-way connectivity split above is `[confirmed]` from the code and the world data; only *whether a sprite renderer needs six sprites* is
new, and follows directly from that confirmed fact).

**Resolved by [T148](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T148.md) (merged)**: the game map never draws terrain per cell — it blends the six `terrain.*.surface` textures (§6) through a splat map baked from the terrain grid — and rivers are drawn as smooth strokes whose chains follow exactly these six connectivity codes, so no river tile variants are needed. The seven `terrain.*.tile` keys remain. **Since the owner's request of 2026-10-21 the map draws them by default**: Settings → Map style → "Classic tiles" (the default) lays one tile per cell, as the original does, through `godot/UI/TerrainTiles.gdshader` (cell code 0 calm sea, 1 rough sea, 2 plain, 3 desert, 4 forest, 5 mountain; a river cell is a plain under its stroke); "Painted" keeps T148's blended surface. The authored pack's tiles are drawn by [`scripts/generate-strategic-markers.py`](../scripts/generate-strategic-markers.py), seamless at the cell edges, in the general idea of the original's: plains with grass strokes, round trees, snow-capped peaks, sand with specks and dunes, waves on calm and rough sea **[designed]**.

**The original's own river tiles** (for the optional local original-assets pack only, never shipped): `TUnitMap.TerrainList[6..11]` stores one 32×32 picture per connectivity code: 6 E–W, 7 N–S, 8 N–E, 9 E–S, 10 S–W, 11 N–W **[confirmed: resources and code; research [extraction spec](https://github.com/diegoami/imperial-conquest-2-research/blob/963c58d/docs/reports/2026-11-07-original-assets218-extraction-spec.md), research `963c58d`, category matrix]**. Showing them needs six keys in place of `terrain.river.tile`; see [original-assets-implementation-plan.md](design/original-assets-implementation-plan.md).

### 4.6 Sound effects — ten keys, and the original's ten sounds

| Key | Plays on (the clone's event) | Original sound | Exists today |
| --- | --- | --- | --- |
| `sfx.unit_move` | `ArmyMoved` of a human seat's army, once per tile (Chebyshev distance, at most 12, 70 ms apart) | 1 | Yes (authored, a 0.06 s tick) |
| `sfx.fleet_move` | `FleetMoved` of a human seat's fleet, counted the same way | 2 | Yes (authored, a 0.06 s tick) |
| `sfx.battle_arrows` | nothing yet: the tactical battle screen (v0.6.0) | 3 | Yes (authored) |
| `sfx.battle_javelin` | nothing yet: the tactical battle screen (v0.6.0) | 4 | Yes (authored) |
| `sfx.battle_melee` | nothing yet: the tactical battle screen (v0.6.0) | 5 | Yes (authored) |
| `sfx.siege_failed` | `CityFailsToBeCaptured` | 6 | Yes (authored) |
| `sfx.city_captured` | `CityFallsToNation` | 7 | Yes (authored) |
| `sfx.fleet_sunk` | `BattleFleetSunk`, `FleetLostAtSea`, `FleetScuttled` | 8 | Yes (authored) |
| `sfx.battle` | `BattleResolved` of a field battle | 9 | Yes (authored) |
| `sfx.nation_conquered` | `NationConquered` | 10 | Yes (authored) |

[T149](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/tasks/T149.md) plays them from the session's `EventsPublished` (every seat's events, the computer's
included; only the steps are limited to a human seat), asynchronously, and never restarts a key that is still
playing. A Sound on/off switch in Settings, on by default, is the clone's own: the original has none. A key the
pack lacks plays nothing **[designed: T149]**. The placeholder pack's ten are silent stubs.

**The original's ten sounds and their events** (§1.4) **[derived: code, [`2026-10-06-sound-events.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/8da1588/docs/reports/2026-10-06-sound-events.md), research `8da1588`; none heard in play]**. `TPremierForm_MakeSound` (`0x0045BF28`) plays `SOUND<n>.WAV` from the folder `WAVS\`, through `PlaySoundA(path, NULL, 0)`: synchronous, so each sound stalls the game until it ends, and never looped. It has 16 call sites, and every one of the ten sounds is used:

| Sound | Events |
| --- | --- |
| 1 | an army steps one tile on the unit map, only while the current seat is human; a tactical-battle unit is placed (either side) or moves one cell |
| 2 | a fleet steps one tile, only while the current seat is human |
| 3 | archers shoot (tactical battle) |
| 4 | light infantry or light cavalry throw (tactical battle) |
| 5 | a human sets a melee target; each melee exchange (tactical battle) |
| 6 | a siege fails |
| 7 | a city is taken |
| 8 | a fleet battle (a fleet is sunk); a fleet lost in a storm; a human scuttles a fleet |
| 9 | a field battle between two computer nations (a human's own field battle opens the tactical screen instead, and its end window plays nothing) |
| 10 | a nation is conquered |

The file-to-key order in the first table is the [extraction spec](https://github.com/diegoami/imperial-conquest-2-research/blob/963c58d/docs/reports/2026-11-07-original-assets218-extraction-spec.md)'s sound crosswalk too (research `963c58d`), and the optional local original-assets cache uses it. The shipped files are mostly 8-bit (§1.4) and the game's loader plays only mono 16-bit, so that cache has to convert them (#1870).

Sounds 6 to 10 play whoever is involved, the computer's turns included, and the tactical-battle sounds
for both sides. The original has **no sound
option**: no menu item, no flag and no setting. Nothing silences it: with a missing `WAVS\` folder, `PlaySoundA`
(flags 0, no `SND_NODEFAULT`) plays the Windows default sound for every event instead **[derived: code and form resources, the same report; the default
sound is the documented `PlaySound` behaviour, not observed]**.

**Candidate additional sfx keys — none required by any current task, all `[designed]`**: a diplomacy-proposal
alert (T19 DoD 10's modal *"X wants to trade/ally"* dialog), a turn/round-end chime, and a command-rejected
error tone. The original plays none of these: its 16 call sites are every sound it makes **[derived: code,
the same report]**, so each would be the clone's own UI/audio-design choice, not a fidelity requirement.
(The naval loss at sea, *"A fleet belonging to X is lost at sea"*, does have one: sound 8, above.)

### 4.7 Chrome with no key today — the main-screen, dialog, and battle-result gaps

Checked against the callouts in `task-catalogue.md`'s own T49 scope line (*"the fortification and siege
states T17 and T18 will draw, battle-screen sprites for T16, the news and dialog chrome T23 and T24
need"*) one at a time, against what each of those tasks' own Done-when lines and `game-design.md`'s UI
section actually require:

- **T16 battle-screen sprites: none needed.** T16's own scope is explicit that `BattleResult` "must stay
  presentation-agnostic" — it is an engine task and draws nothing. The eventual battle-result *screen*
  (T25, following `game-design.md` §UI item 3) is specified as a **numeric/text summary** — winner/loser,
  casualties, captured money/supplies, unity swing — with no icon named anywhere in that description or
  in the published mockup. **No new asset key is required for any current DoD.** If a future task wants a
  visual flourish (a victory/defeat banner), that is a new gap to record *then*, tagged `[designed]` at
  that point — inventing one now would be art direction this document is not supposed to specify.
- **The original's tactical battle screen: the 25 keys it draws** (T128, [#669](https://github.com/diegoami/imperial_conquest_2/issues/669); the battle screen is T127,
  [#496](https://github.com/diegoami/imperial_conquest_2/issues/496)). The inventory is
  **[confirmed: code and the `TBATTLEMAP` resource, static:
  [`2026-10-04-decompiled-tactical-battle-rules.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-04-decompiled-tactical-battle-rules.md) §10]**,
  and the running game confirms the toolbar's eight buttons and their order (the battle window is 448 × 414, and a tooltip scan found *Computer general on* seventh)
  **[Wine candidate: [`2026-10-04-battle-probe.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-04-battle-probe.md) item 1, research `dee8150`]**.
  The key names are **[designed]**, following §1.5's convention, and the pictures are the clone's own drawings: the report's descriptions are a guide, never a copy, and no bitmap, resource or screenshot of the original enters either pack.
  The constants are `godot/Assets/BattleAssetKeys.cs` (Godot-free, so the front end alone draws them); §6 lists them after the engine's `AssetKeys`, and the drift test reads both.

  | Key | File | Size | Depth | Draws |
  | --- | --- | --- | --- | --- |
  | `battle.unit.<type>.<small\|medium\|large>` (15: the five types of §4.1 at three sizes) | `battle/unit_<type>_<size>.bmp` | 32 × 32 | 32-bit BGRA, alpha 255 throughout | a unit on the board; three recolourable regions (below). §1.2 makes every non-terrain asset 32-bit BGRA; a unit icon fills its cell, so it is opaque, which is the case §1.2 allows ("may fill every pixel opaque") |
  | `battle.ground` | `battle/ground.bmp` | 32 × 32 | 24-bit opaque | the one ground tile, a full-tile background like a terrain tile (§1.2's terrain rule): grass with brown contour lines (the battlefield has no terrain) |
  | `battle.cursor` | `battle/cursor.bmp` | 32 × 32 | 32-bit BGRA | the one selection cursor (the original draws it with an erase raster op) |
  | `battle.toolbar.<unit_moves\|friendly_units\|enemy_units\|cancel_selection\|end_turn\|change_pauses\|computer_general\|surrender>` (8) | `battle/toolbar_<button>.bmp` | 20 × 20 | 32-bit BGRA | the eight toolbar buttons, in the original's order |

  - **The size of a unit's icon**: `min(2, troops div (standardBattalionSize div 3))`, recomputed after every loss, 0 = small, 1 = medium, 2 = large
    **[confirmed: code]**. The running game agrees: on both sides an icon changes size at exactly `std div 3` and `2 × (std div 3)` troops (light infantry 5,000 / 10,000, heavy infantry 2,000 / 4,000,
    archers 1,166 / 2,332, light cavalry 2,333 / 4,666, heavy cavalry 833 / 1,666), and the 30 (type, side, size) combinations draw 30 distinct 26 × 26 tile interiors, one per icon code
    **[Wine candidate: [`2026-10-04-tactical-battle-sweep.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-04-tactical-battle-sweep.md) B8, research `87d1571`]**.
    That is a reading of the original's pixels for the rule only: the clone's icons stay its own drawings. These are not §4.1's five strategic icons: §4.1's roster is complete for the strategic map only.
  - **Three recolourable regions per unit icon**: the original's purple `0x800080`, white and blue are replaced by the nation's three colours (nation `+0x424`, `+0x428`, `+0x42C`), once per side;
    the green dotted cell border is kept **[confirmed: code, `FUN_0044A6C8`]**. The colours are each nation's `battleColorsHex`, the same dwords that recolour the unit map's army and fleet icons (§2).
    `godot/Assets/BattleIconTint.cs` maps purple to the first, white to the second and blue to the third, and a world without the field falls back to the nation's `colorHex`, white and `glyphColorHex` **[designed]**.
    So every `battle.unit.*` file is painted in exactly four colours: purple `(128, 0, 128)`, white `(255, 255, 255)`, blue `(0, 0, 255)` and black outlines, with a lime dotted frame; `BattleAssetKeysTests` pins the three marker colours in every file.
    The attacker's copies in the original are images 0–14 and the defender's 15–29. Rome, Gaul and an edited Numidian army were drawn in Wine, and every sprite equals its template recoloured, pixel for pixel
    **[confirmed: decompile; the drawn match a Wine candidate, [`2026-10-09-battle-map-units-use-the-nation-recolour.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-battle-map-units-use-the-nation-recolour.md), research `ef19e2c`;
    [`2026-10-09-numidian-battle-drawn-in-wine.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-09-numidian-battle-drawn-in-wine.md), research `ca08a33`]**.
    The templates are `BatMapList` images 0–14 of 17, with a lime frame that is not recoloured. Image 15 is the ground tile (lime, with green, olive, white and black). Image 16 is the selection cursor (`battle.cursor`), drawn with a raster operation **[research [extraction spec](https://github.com/diegoami/imperial-conquest-2-research/blob/963c58d/docs/reports/2026-11-07-original-assets218-extraction-spec.md), research `963c58d`, category matrix]**.
    Numidia's background colour is lime, so a Numidian unit is a flat lime square with a black outline and a grey fill on the lime ground. Macedonia, Numidia and Gaul all have a grey fill.
  - **The ground tile and the cursor** keep the static tag: they were not compared with the running game. There is no routed, selected or wounded image: a routed unit's cell becomes empty ground.
  - **The eight glyphs**: Unit moves, Friendly units, Enemy units, Cancel selection, End turn, Change pauses, Computer general on, Surrender.
  - The board is 14 × 12 cells of 32 px, a 448 × 414 client area.
- **T17/T18 fortification and siege states: no sprite is confirmed needed, from the one data point
  available.** Checked the original's own screenshots directly — **correction (rework round 1): the
  citation named the wrong file.** Felsina at 51% fortification is in
  `screenshots-processed/1_rome_270_autumn_7_1.png`'s Information panel (*City Felsina / Controlled by
  Rome / Allegiance to Gaul / Fortification 51%*), not the summer frame, whose Information panel shows
  the news log instead. In the autumn frame, Felsina's own map glyph is the plain-house shape (§3.3) —
  the percentage is carried in the text info panel
  (`screenshots-processed/processed/12_rom_1.png`: "Fortification 78% (70,000)" for Rome itself, in the
  same text-panel form), not in a distinct sprite for either city. This is one city, checked once, not a
  sweep of every fortification level — §3.3's correction means this document can no longer claim "the
  *same* generic glyph every other city uses" as a general fact, only that *this* city's glyph does not
  visibly track its own fortification percentage over this one comparison. A future task may still choose
  to add a siege/fortification indicator for at-a-glance legibility (a besieged-city ring/overlay, say) —
  that would be a genuinely new `[designed]` UI decision, not a missing recreation. Recorded here as an
  open option, not a requirement.
- **T24 bottom filter toolbar: real chrome is missing, and enumerating it is the deliverable —
  correction (rework round 1), reversing this bullet's first draft.** The first draft claimed the
  toolbar "reuses the pack" and needs no new asset, citing `game-design.md` §UI item 2's *"the original's
  city/army/fleet-type filter icons ([`menu-and-toolbar-inventory.md`]), reused as map-overlay toggles."*
  That citation is about the map's *type filters* specifically, and does not cover the rest of what the
  original's own toolbars carry — which the cited report's own words say has never been fully catalogued:
  *"the area-map and unit-map toolbars expose pictorial shortcuts"*, and *"We have not yet mapped every
  area-map and unit-map icon or checked whether every menu command has a toolbar icon."* Counted directly
  from the two cited screenshots, tile by tile:

  - The **area-map toolbar** in `screenshots-processed/1_rome_270_summer_7_1.png` carries **13 buttons**:
    a multicoloured map/palette toggle; a house (city filter); a columned building matching §3.3's
    temple shape (a second, distinct city-related filter); a soldier with spear and shield (army
    filter); a grey ship/anchor icon (fleet filter); a small combined soldier-and-house icon (a combined
    filter); five plain geometric overlay toggles (`+`, `×`, `#`, an outlined diamond, an outlined
    circle); a combined multi-symbol icon (toggle-all); and a gold coin (an economy/money overlay).
  - The **unit-map toolbar** in `screenshots/1_cartago_271_spring_3_1.png` carries **7 buttons** on a
    teal background. The code read for the audit settles the **list of six fleet orders** — Supply,
    Repair, Transfer ships, Split, Join, Scuttle — as `[derived: code]`. Matching those six orders to
    the seven buttons is **provisional, inferred from icon shape**, not verified. The audit's own
    wording calls the ship with cargo and a marker and the ship with a plus sign **the likely match** —
    Supply fleet and Transfer ships respectively (§3.3) — while the ship ringed with dots is **Repair
    fleet**, the two ships inside a bracket/frame are **Join fleets** (corrected, rework round 2:
    previously mis-described as "ship with a '1' and split arrows"), the single ship bisected by a
    vertical bar is **Split fleet** (corrected; previously described as "two ships either side of a
    divider," a description that belongs to the Join button, not this one), and the tilted beached ship
    over a blue line is **Scuttle fleet** — those four matches remain **provisional, inferred from icon
    shape**, not verified. The seventh, white circle is outside the fleet group: most likely the
    unit-map strip's 15th button, Cancel selection, which the fleet strip's tooltips name
    **[Wine candidate: [`2026-10-02-fleet-orders-live.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-02-fleet-orders-live.md)]** (audit §3.3); T101's
    `ui.command.cancel_selection.icon` is `[designed]` for that slot. The pixel descriptions beside
    each are verified (`#176` N13).

  That is **13 + 7 = 20 buttons across the two toolbars I actually counted** (corrected, rework round 2:
  previously miscounted as "at least 18," an arithmetic error against this section's own enumeration),
  most of them either a
  *command* (a fleet order, a filter toggle) rather than the *marker* icons `AssetKeys` already has, or a
  filter for something (the temple-shaped building filter, the economy coin) with no existing key at all.
  This is a floor, not a ceiling — I checked two toolbar rows in two screenshots, not the full menu
  surface `menu-and-toolbar-inventory.md` itself says is still incompletely mapped. **The "no new asset
  needed" conclusion in this bullet's first draft cannot stand against this evidence.** Recorded here as
  a real gap. T101 adopted the `ui.command.<id>.icon` naming for **36 pictorial toolbar commands**,
  equal to the audit's §3.5 total although not its per-strip split (the audit's table gives 9 / 13 / 14
  plus one [open]). This catalogue regroups the same total as 9 on the main toolbar, 12 on the Area-map
  strip and 15 on the unit-map strip: it drops the Area-map strip's ToggleMap and gold-coin buttons,
  because what they do is [open] (audit §1.5, §3.2), and adds `find_city` — the audit §3.2 names that
  sole candidate for what the coin means — and `cancel_selection`. The 16 nation buttons and All
  nations are colour swatches (§2's palette) and get no key; `cancel_selection` is `[designed]`: the
  unit-map strip's 15th button is most likely Cancel selection, a Wine candidate (audit §3.3). Every key is
  `ui.command.<id>.icon`, 32×32 32-bit BGRA with straight alpha (§1.2, §1.3).
  A later command that gains a toolbar icon extends this table and `AssetKeys` together.

  **Settled 2026-11-09 by the [#223 crosswalk](https://github.com/diegoami/imperial-conquest-2-research/blob/963c58d/docs/reports/2026-11-09-assets223-command-glyph-crosswalk.md), research `963c58d`, §A:** each of the 36 `ui.command.*` keys and the 8 `battle.toolbar.*` keys is one original `TSpeedButton` whose `OnClick` handler does exactly that command **[confirmed: code]**. That confirms the four fleet buttons above by their handlers (`SplitFleet`, `JoinFleets`, `FleetToFleetTransfer`, `ScuttleFleet`), not by their shape. It also confirms the unit-map strip's 15th button as `TUnitMap.sb_cancel` → `CancelSelection`, so the key `cancel_selection` names a real original command. The Area-map strip holds the 12 keyed buttons plus `sb_areatog` (Toggle colour), so its coin button is `sb_findcity` ("Find a city") **[derived]**. The authored depictions below stay `[designed]`.

**The 36 toolbar-command keys and their commands (T101).** Each depiction is `[designed]` — the
original's own art cannot ship, so every icon is new work; the command each key serves is the audit's.

| Key | Command | Depiction |
| --- | --- | --- |
| `ui.command.open.icon` | Open | an open folder |
| `ui.command.save.icon` | Save | a floppy disk |
| `ui.command.end_turn.icon` | End turn | an hourglass |
| `ui.command.news.icon` | News | a rolled scroll |
| `ui.command.relations.icon` | International relations | two clasped hands |
| `ui.command.taxation.icon` | Taxation | a coin purse with coins |
| `ui.command.balance_sheet.icon` | Balance sheet | a two-pan balance scale |
| `ui.command.recruit_unit.icon` | Recruit unit | a crested soldier's helmet |
| `ui.command.build_fleet.icon` | Build fleet | a ship's hull on a wooden slipway with a hammer, no water |
| `ui.command.show_cities.icon` | Show cities | a house with a pitched roof |
| `ui.command.show_capital.icon` | Show capital | a crown above a columned building |
| `ui.command.show_armies.icon` | Show armies | a round shield with a spear |
| `ui.command.show_fleets.icon` | Show fleets | a sailing ship in side view |
| `ui.command.show_all.icon` | Show all | a house, a crown, a shield and a ship together |
| `ui.command.show_mercs_light_infantry.icon` | Show mercenaries Light infantry | a throwing javelin |
| `ui.command.show_mercs_heavy_infantry.icon` | Show mercenaries Heavy infantry | a large round shield |
| `ui.command.show_mercs_archers.icon` | Show mercenaries Archers | a bow with an arrow |
| `ui.command.show_mercs_light_cavalry.icon` | Show mercenaries Light cavalry | a horse's head |
| `ui.command.show_mercs_heavy_cavalry.icon` | Show mercenaries Heavy cavalry | an armoured rider on a horse |
| `ui.command.show_mercs_all.icon` | Show mercenaries All mercenaries | a cluster of crossed weapons |
| `ui.command.find_city.icon` | Find a city | a magnifying glass over a house |
| `ui.command.army_supply.icon` | Army Supply army | a woven supply basket with grain |
| `ui.command.army_recruit_mercenaries.icon` | Army Recruit mercenaries | a helmet with a stack of coins |
| `ui.command.army_transfer_unit.icon` | Army Transfer unit | two arrows pointing in opposite directions |
| `ui.command.army_split.icon` | Army Split army | one arrow branching into two |
| `ui.command.army_join.icon` | Army Join armies | two arrows merging into one |
| `ui.command.army_change_units.icon` | Army Change units | two curved arrows forming a cycle |
| `ui.command.army_disband.icon` | Army Disband army | a broken sword |
| `ui.command.fleet_supply.icon` | Fleet Supply fleet | a supply amphora over a wave |
| `ui.command.fleet_repair.icon` | Fleet Repair fleet | a hammer crossed with a wrench |
| `ui.command.fleet_transfer_ships.icon` | Fleet Transfer ships | two arrows in opposite directions over a wave |
| `ui.command.fleet_split.icon` | Fleet Split fleet | one arrow branching into two over a wave |
| `ui.command.fleet_join.icon` | Fleet Join fleets | two arrows merging into one over a wave |
| `ui.command.fleet_scuttle.icon` | Fleet Scuttle fleet | an anchor with a downward arrow |
| `ui.command.city_fortify.icon` | City Fortify city | a crenellated castle wall with a tower |
| `ui.command.cancel_selection.icon` | Cancel selection | a circle with a diagonal slash |
- **T24 diplomacy relation grid (peace/trade/alliance/war): no new asset — text/colour, per the cited
  report.** `game-design.md` §UI item 4 describes it as *"the original's peace/trade/ally/war grid...
  reused as-is"* from `menu-and-toolbar-inventory.md`'s International Relations screen — a grid, not an
  iconset. No pictorial badge is required to be faithful to the cited source; a future task adding one for
  polish would be a new `[designed]` choice.
- **T24/T25 hotseat handoff screen, and T19's pending-offer dialog: no new asset required.**
  `game-design.md` §UI item 5 specifies the handoff screen by its function (a blocking "Pass to
  [Nation]" screen) and T19 DoD 10 specifies the offer dialog by its exact text (*"X wants to trade with
  Y."*) — both are named as text/flow requirements, with nation identity already covered by §2's colour
  palette. Neither cites or implies an icon.

**Net finding for this section — corrected, rework round 1**: this section's first draft concluded that
every UI-chrome callout resolves to "no new asset required." That conclusion does not survive checking
the evidence it claimed to have checked: the **T24 toolbar** gap is real: 20 buttons (13 + 7, corrected
rework round 2) across the two toolbar rows this document counted directly, and **36 pictorial commands**
on the audit's full count (9 + 12 + 15, T101's catalogue above). Two
resolutions still hold on inspection
— **T16/T25 battle-screen iconography** (a text/numeric summary, nothing icon-shaped named anywhere) and
**T17/T18 fortification/siege state** (no visual difference confirmed for the one city checked, though
now on a corrected citation and a narrower claim) — and two more hold on the same reasoning as before
(**T24 diplomacy grid**, **T24/T25 hotseat and offer dialogs**, both specified as text/flow, not icons).
So: **one real, sizeable gap (the toolbar), one already-recorded gap this section originally missed
folding in (§3.3/§4.4's five-vs-four city variant mismatch, which is chrome-adjacent since it affects
the same map rendering T24 builds), and three callouts that do check out as "no new asset needed."** The
lesson carried forward: a "nothing is missing" finding is only as good as how many of the cited sources
were actually re-opened, not just cited — the two blocking findings that reverse this section's first
draft (this one and B4/B2 above) are both cases where the citation was named but not re-checked against
what it actually shows.

---

### 4.8 Illustrated action controls (T284)

Renderer-owned `ui.action.*` keys in the authored manifest cover observer playback/report controls and QOL actions. They use 32×32 RGBA PNG with transparent padding; the runtime samples a copy to 24px, preserves its colors across themes and fades disabled alpha. Existing engine `ui.command.*`, strategic and battle BMP files retain their format and bytes. Menus and dialog choices retain meaningful text; the watch-action icon keeps its numeric selection count.

The owner requests Gemini through OpenRouter for this family. `scripts/generate-authored-assets.py --ui-icons-gemini` is dry-run by default; explicit repeated `--key ui.action.<name>` selects billable work and `--all` is rejected. `--reconform --raw artifacts/ui-icons/v0.10.2/generated-sources` processes the archived images offline with provenance/hash checks. `--self-check` exercises normalization and scoped routes with synthetic images and stubbed network. No model request belongs in CI or the running game.

See [the artwork ledger and sheets](../artifacts/ui-icons/v0.10.2/README.md) for control mapping, actual model/prompt/raw hashes and retained revisions. `UnitActionIconsCheck` checks actual Godot decoding, alpha, color diversity, live palette changes and accessibility, verifies the fifteen images stay distinct and each renders the bytes of its own manifest file (a copied or swapped illustration fails, #1815), and writes the loaded-texture/theme-state composite. Strategic-travel Skip and Fast stay plain text controls (movement-playback only; Fast toggles), and the F12 column toggle mirrors its existing button — neither joins this family. `ObserverPlaybackCheck` covers action icons and stateful Play/Pause imagery along the existing no-reroll playback path. These checks establish asset availability and behavioral boundaries; they do not replace visible play acceptance.

## 5. The drift test

`tests/IC2.Engine.Tests/Assets/AssetSpecificationCoverageTests.cs` (new file, this task's Owns list)
asserts, in both directions, against the fenced block in §6 below:

1. Every string in `AssetKeys.AllKeys` (read live from the compiled engine, not copied into the test)
   appears as its own line in §6's fenced block.
2. Every line in §6's fenced block also appears in `AssetKeys.AllKeys` — so a stray or misspelled "existing"
   key claimed here without a matching constant fails the same way a missing one does.

Gap/candidate keys throughout §4 (river variants, new sfx, chrome candidates) are deliberately **not** in
that block — DoD 4 only requires the *existing* set to round-trip; a proposed key that does not exist yet
must not make the test pass by accident, and must not make it fail either, since `AssetKeys.cs` is out of
this task's Owns list to change.

## 6. Existing keys — machine-checked ground truth

The exact 75 keys `AssetKeys.AllKeys` yields today (the original sprite, tile and sound keys with T163's
`city.tier4.icon`, T148's six seamless terrain surface keys and T101's 36 toolbar commands), one per line, in the same eight-group order as
`AssetKeys.cs` itself, followed by the 25 `battle.*` keys of `godot/Assets/BattleAssetKeys.cs` (T128: the tactical battle screen's assets, §4.7), which are Godot-side
constants and so not in the engine's `AssetKeys`. This block is read verbatim by `AssetSpecificationCoverageTests.cs`, which takes the union of `AssetKeys.AllKeys` and
`BattleAssetKeys.AllKeys` (100 keys); do not reformat it without updating that test's expectations.

```text
unit.light_infantry.icon
unit.heavy_infantry.icon
unit.archers.icon
unit.light_cavalry.icon
unit.heavy_cavalry.icon
army.tier1.icon
army.tier2.icon
army.tier3.icon
fleet.tier1.icon
fleet.tier2.icon
fleet.tier3.icon
city.tier1.icon
city.tier2.icon
city.tier3.icon
city.tier4.icon
city.capital.icon
terrain.plain.tile
terrain.desert.tile
terrain.forest.tile
terrain.mountain.tile
terrain.river.tile
terrain.sea_calm.tile
terrain.sea_rough.tile
terrain.plain.surface
terrain.desert.surface
terrain.forest.surface
terrain.mountain.surface
terrain.sea_shallow.surface
terrain.sea_open.surface
sfx.city_captured
sfx.battle
sfx.unit_move
sfx.fleet_move
sfx.battle_arrows
sfx.battle_javelin
sfx.battle_melee
sfx.siege_failed
sfx.fleet_sunk
sfx.nation_conquered
ui.command.open.icon
ui.command.save.icon
ui.command.end_turn.icon
ui.command.news.icon
ui.command.relations.icon
ui.command.taxation.icon
ui.command.balance_sheet.icon
ui.command.recruit_unit.icon
ui.command.build_fleet.icon
ui.command.show_cities.icon
ui.command.show_capital.icon
ui.command.show_armies.icon
ui.command.show_fleets.icon
ui.command.show_all.icon
ui.command.show_mercs_light_infantry.icon
ui.command.show_mercs_heavy_infantry.icon
ui.command.show_mercs_archers.icon
ui.command.show_mercs_light_cavalry.icon
ui.command.show_mercs_heavy_cavalry.icon
ui.command.show_mercs_all.icon
ui.command.find_city.icon
ui.command.army_supply.icon
ui.command.army_recruit_mercenaries.icon
ui.command.army_transfer_unit.icon
ui.command.army_split.icon
ui.command.army_join.icon
ui.command.army_change_units.icon
ui.command.army_disband.icon
ui.command.fleet_supply.icon
ui.command.fleet_repair.icon
ui.command.fleet_transfer_ships.icon
ui.command.fleet_split.icon
ui.command.fleet_join.icon
ui.command.fleet_scuttle.icon
ui.command.city_fortify.icon
ui.command.cancel_selection.icon
battle.unit.light_infantry.small
battle.unit.light_infantry.medium
battle.unit.light_infantry.large
battle.unit.heavy_infantry.small
battle.unit.heavy_infantry.medium
battle.unit.heavy_infantry.large
battle.unit.archers.small
battle.unit.archers.medium
battle.unit.archers.large
battle.unit.light_cavalry.small
battle.unit.light_cavalry.medium
battle.unit.light_cavalry.large
battle.unit.heavy_cavalry.small
battle.unit.heavy_cavalry.medium
battle.unit.heavy_cavalry.large
battle.ground
battle.cursor
battle.toolbar.unit_moves
battle.toolbar.friendly_units
battle.toolbar.enemy_units
battle.toolbar.cancel_selection
battle.toolbar.end_turn
battle.toolbar.change_pauses
battle.toolbar.computer_general
battle.toolbar.surrender
```

---

## 7. Sourcing ledger

Every depiction claim above traces to one of:

- **A screenshot filename**, cited inline wherever used, from `screenshots/` or `screenshots-processed/`
  under the directory `assets.local.ini` names — never a byte, pixel, or frame of the file itself is
  reproduced here or anywhere in the repository.
- **A research report or investigation**, cited inline by filename (`decompiled-unit-map-orders-and-
  record-fields.md`, `terrain-move-cost-table-in-dat.md`, `rivers-and-map-markers.md`, `design-audit.md`
  sections, `investigations/dat-file-layout.md`), several already cited by `game-design.md`/
  `design-audit.md` and re-cited here for the same claim, not re-derived independently.
- **An explicit `[designed]` tag** stating what was searched and came up empty, per `design-audit.md`
  §4.5, everywhere one appears above (desert tile colour, UI-chrome pixel size, the
  candidate new sfx keys, the optional siege/fortification overlay, the capital's distinguishing mark as
  a fallback rather than a finding, and — new in rework round 2 — §1.2's 32-bit BGRA decision itself,
  now stated as a forward-looking design choice for the new renderer rather than a fidelity claim about
  the original). Where an earlier round's `[designed]` tag or evidence claim stated a search result or a
  reading the corpus itself contradicted (the city-glyph claim in §3.3, corrected in rework round 1; the
  fleet marker's diamond and cyan halo, twice misread — first as the sprite's own shape, then corrected
  in round 1 to a still-wrong description — and only established as a selection cursor by cross-checking
  a second screenshot in round 2), the correction is recorded in place, from direct re-inspection,
  rather than quietly replaced.

No claim in this document rests on having opened the `.EXE`'s or `.DAT`'s own image/audio resources —
only on the DAT's *data* tables (nation names, terrain codes, marker arithmetic — all numeric/structural,
already covered by the project's standing decompilation work), the screenshots corpus, and existing
research reports.

## App theme (T169)

The project default is `godot/UI/AppTheme.tres`: **Bronze Night**, with Cinzel at weight 500 for titles, headers, menu captions and command buttons, and Source Sans 3 at weight 400 for body text and figures (tabular by default). Both variable fonts ship unmodified under `godot/Assets/Fonts/`, each with its SIL Open Font License 1.1 (`OFL.txt`). Sources: [Cinzel](https://github.com/google/fonts/tree/main/ofl/cinzel) and [Source Sans 3](https://github.com/google/fonts/tree/main/ofl/sourcesans3); local provenance is `godot/Assets/Fonts/SOURCES.txt`.

| Role | Colour |
| --- | --- |
| Background | `#14110D` |
| Panel | `#1E1912` |
| Raised panel | `#2C251B` |
| Text | `#EDE3CC` |
| Muted text | `#B8AB8E` |
| Accent | `#D9A55B` |

Nation, terrain and map-marker colours retain their game meaning and are independent of this palette.
