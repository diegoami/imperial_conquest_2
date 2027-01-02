# Scenario Authoring

Historical campaigns offered in New Game also need a sourced selection guide. See
[campaign guidance](campaign-guides.md#authoring-and-future-coverage) for the sidecar fields,
playable-nation validation, provisional advice and maintained historical briefs. Fictional
generated presets describe geography without inventing history; development fixtures may omit guidance.

This document is a complete reference for every field in the three file kinds that compose a scenario: `World`, `Ruleset`, and `Scenario`. Use it to author custom scenarios for Imperial Conquest 2.

A scenario is the moddable, shareable unit of gameplay. It consists of:
- **One World**: the map, terrain, nations, cities, and starting forces
- **One Ruleset**: all gameplay constants, costs, and formula-variant selectors
- **One Scenario**: victory conditions and seat (player control) assignments

Files are JSON with a conventional structure. Every numeric value should carry a `_provenance` field explaining where it came from — a report in the research repository, a design decision, or an open question. This ensures the doc stays truthful and reviewable.

---

## The Provenance Convention

Every field that is not metadata (like `id` or `name`) should have a sibling `_provenance` entry that explains its origin. The `_provenance` object is a map of field names to source strings.

Each source string must start with one of these tags:
- **`confirmed:`** The value comes from a report in `docs/reports/` or is computed from confirmed data. Include the report name.
- **`derived:`** The value is computed from other confirmed data (e.g., a total or average).
- **`designed:`** The value is a design choice (a toy fixture, a new invention, or an improvement). Must also state what was searched and came up empty.
- **`open:`** The value is a placeholder pending research. Include the research question.
- **`historical:`** A fact about the ancient world (a city, its site, a people, a date, a leader), with its source: an ancient author and passage (e.g. "Livy 2.48") or a modern reference work (e.g. the Barrington Atlas). Used by authored campaigns such as `italy-500bc`; whatever the source does not settle (a nation's grouping, a start-of-game owner) is added as `designed:` in the same entry.

Example:
```json
{
  "treasury": 500,
  "_provenance": {
    "treasury": "designed: a toy fixture value. No report records a starting treasury for an invented 2-nation map."
  }
}
```

---

## World Files

A world file is stored under `data/worlds/` as a JSON file (e.g., `data/worlds/toy-3city.json`). It defines the map, nations, cities, and starting military forces.

### Top-level fields

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `schemaVersion` | integer | Yes | The version of the World schema. Must be `1`. |
| `id` | string | Yes | Unique identifier for this world. Used in scenario files to reference it. |
| `name` | string | Yes | Display name (e.g., "Classical Mediterranean", "Toy 3-city skirmish"). |
| `width` | integer | Yes | Map width in tiles (e.g., 320 for the classical world). |
| `height` | integer | Yes | Map height in tiles (e.g., 140 for the classical world). |
| `terrain` | object | Yes | Terrain grid encoding. See "Terrain grid" below. |
| `tileTypes` | array | Yes | List of terrain type definitions. See "Tile types" below. |
| `nations` | array | Yes | List of nation definitions. See "Nations" below. |
| `cities` | array | Yes | List of city definitions. See "Cities" below. |
| `startingArmies` | array | Yes | List of starting army definitions. See "Starting armies" below. |
| `startingFleets` | array | Yes | List of starting fleet definitions. See "Starting fleets" below. |
| `turnOrder` | array of strings | Yes | Order in which nations take turns, by id (e.g., `["rome", "gaul", "egypt", ...]`). |
| `startingRelations` | object or null | No | Diplomatic relations matrix at game start (see T75). See "Starting relations" below. If omitted, all nations start at peace. |
| `startingNews` | object or null | No | News log entries at game start (see T75) — an object (`mostRecentSlot` + `slots`), not a plain array. See "Starting news" below. If omitted, the log is empty. |
| `startingNeighbours` | array or null | No | Adjacency list of neighbours for each nation (see T85). See "Starting neighbours" below. If omitted, neighbours are computed from geography. |
| `mercenaryTemplates` | array or null | No | The fixed mercenary template table the quarterly restock and the New Game fill draw from (see T56). See "Mercenary templates" below. If omitted, the restock and the fill have nothing to draw and change nothing. |
| `weatherCentres` | array or null | No | The 20 fixed centres of the weekly rough-sea overlay (see T81). See "Weather centres" below. If omitted, the world has no weather: no sea is ever rough. |
| `_provenance` | object | No | Provenance map for fields that need explanation. |

### Terrain grid

The `terrain` object (`TerrainGrid`) carries the row-major cell grid in one of two mutually exclusive
encodings, selected by `encoding`:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `encoding` | enum | Yes | `"runLength"` or `"base64"`. Selects which of `runs`/`data`/`dataFile` carries the cells. |
| `runs` | array or null | For `runLength` | List of `{ "code": <int>, "count": <int> }` runs. Present only for `"runLength"`; must not be set for `"base64"`. |
| `data` | string or null | For inline `base64` | The base64 cells inline, one little-endian unsigned 16-bit cell code per cell. Mutually exclusive with `dataFile`. |
| `dataFile` | string or null | For sidecar `base64` | The base64 cells in a sidecar file, named relative to the directory the world document itself was loaded from (e.g. `classical-mediterranean.terrain.b64` next to `classical-mediterranean.json`) — used for a world large enough that the blob would dominate the JSON. Resolved into `data` by the loader before any other code sees the document. |

A small fixture (this document's own examples, and `example-tiny-duel.json`) uses `"runLength"`:

```json
{
  "terrain": {
    "encoding": "runLength",
    "runs": [
      { "code": 0, "count": 10 },
      { "code": 2, "count": 5 },
      ...
    ],
    "data": null
  }
}
```

Each run is:
- `code`: the terrain type code (integer, must match a `code` value in `tileTypes`)
- `count`: how many consecutive tiles have this code

The total count across all runs must equal `width × height`. A large export (the shipped
`classical-mediterranean` world) instead uses `"base64"` with `dataFile`, keeping the grid out of the
JSON entirely; see rule 11 of `CLAUDE.md` — the sidecar is never worth reading directly.

### Authoring terrain from a PNG

New worlds paint their terrain as a PNG and convert it with the offline importer in `tools/TerrainImport` (T201). Each pixel is one tile, and the pixel's colour is the tile's terrain code. Cities, nations, armies and everything else stay hand-written JSON; the importer only does terrain.

**Palette** (`[designed]`; `dotnet run --project tools/TerrainImport -- palette` prints it):

| Code | Tile id | Colour |
|------|---------|--------|
| 0 | `sea_calm` | `#2A5CAA` |
| 1 | `sea_rough` | `#14306A` |
| 2 | `plain` | `#9CCB5A` |
| 3 | `desert` | `#E8D58A` |
| 4 | `forest` | `#2E7D32` |
| 5 | `mountains` | `#8D6E63` |
| 6 | `river_1` | `#80DEEA` |
| 7 | `river_2` | `#4DD0E1` |
| 8 | `river_3` | `#26C6DA` |
| 9 | `river_4` | `#00BCD4` |
| 10 | `river_5` | `#00ACC1` |
| 11 | `river_6` | `#0097A7` |

The six river codes are connectivity pieces, not kinds of river. Each one says which two edges of the tile the river leaves by: 6 west–east, 7 north–south, 8 east+north, 9 east+south, 10 west+south, 11 west+north. Paint each river tile with the piece that joins it to its neighbours. A river may end in the sea, in a lake (a calm-sea tile inside the land) or in another river.

**Workflow:**

1. Write the world JSON with its `width` and `height` (1–1024 tiles each), the `tileTypes` the map uses (copy the classical world's list for codes 0–11), and `"terrain": { "encoding": "base64", "dataFile": "<world-id>.terrain.b64" }`.
2. Start a map of the right size: `dotnet run --project tools/TerrainImport -- blank <width> <height> map.png` (all calm sea). To edit an existing world instead, use `export --world <world.json> map.png`.
3. Paint it in any image editor, using only the palette colours, with no antialiasing, transparency or interlacing. 8-bit RGB, RGBA or indexed PNGs are read.
4. Import: `dotnet run --project tools/TerrainImport -- import map.png --world <world.json>`. It refuses the map, naming the pixel or tiles, when:
   - its size differs from the world's;
   - a pixel is not a palette colour;
   - a river stroke (4-connected tiles of codes 6–11) touches neither the sea nor the map edge.

   It then loads the world through the engine's own loader with the new terrain. Only if that load succeeds does it write the sidecar named by `dataFile`, next to the world JSON.
5. Commit the PNG as the terrain's source with the world and its sidecar, and record the terrain's provenance (`[designed]`, or the source it was traced from). Re-importing the same PNG writes a byte-identical sidecar, and `export` then `import` reproduces a world's sidecar exactly. Never commit a map traced from, or derived from, the original game's files.

The area map draws any world inside its 320 × 180 px budget: a world that fits at a whole number of pixels per tile keeps that (the classical 320 × 140 at exactly 1), and a larger one is scaled down to fit (160 × 200 draws at 0.9 px per tile). The main map always fills its view, in portrait or wide proportions.

### Tile types

Each tile type in `tileTypes` is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `id` | string | Yes | Unique identifier for this terrain type (e.g., "plain", "forest", "sea_calm"). |
| `code` | integer | Yes | Numeric code used in the terrain grid (0–255). No two tile types may share a code. |
| `name` | string | Yes | Display name (e.g., "Plain", "Forest", "Sea"). |
| `passableByArmies` | boolean | Yes | Whether armies can move through this terrain. |
| `passableByFleets` | boolean | Yes | Whether fleets can move through this terrain. |
| `_provenance` | object | No | Provenance map. |

### Nations

Each nation in `nations` is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `id` | string | Yes | Unique identifier (e.g., "rome", "gaul", "egypt"). |
| `name` | string | Yes | Display name (e.g., "Roman Republic"). |
| `colorHex` | string | Yes | Hex color code for the nation (e.g., "#c62828"). |
| `glyphColorHex` | string | No | Hex color code for the glyph drawn on the nation's markers (e.g., "#0000FF"); `colorHex` is the background square. |
| `battleColorsHex` | array of strings | No | The nation's three tactical-battle icon colours as `#RRGGBB` strings, in the original's substitution order (the nation record's `+0x424`, `+0x428` and `+0x42C`; T128 recolours the 5 × 3 unit icons from this list). |
| `leaderName` | string | Yes | Name of the nation's leader. |
| `leaderNames` | array of strings | No | The nation's 12-candidate leader-name pool, in the original's DAT pool order (T146). When present it must hold exactly 12 non-empty names, at least two distinct, and `leaderName` must be one of them; the New Game draw and the fall/rebirth redraws select from it. Omit it for a scenario with fixed leaders. |
| `recruitmentSlots` | array of recruitment slots | No | The nation's starting recruitment queue (T161), in the original's DAT slot order; a new game seeds the nation's training list from it. Each slot has `targetCityId` (a city of this world), `unitTypeId` (a unit type of the ruleset), `troops` (above 0) and `stateCode` (the readiness counter, 0 to the ruleset's `calendar.cityUnitStateCodeCap`). Omit it for an empty queue. |
| `capitalCityId` | string | Yes | The `id` of the city that is this nation's capital (must resolve to a city in `cities`). |
| `treasury` | integer | Yes | Starting treasury (gold coins). |
| `unity` | integer | Yes | Starting unity (morale / cohesion). |
| `wealth` | integer | Yes | Starting wealth (used in economy calculations). |
| `taxBase` | integer | Yes | Starting tax base (calculated from city populations but can be stored as a fixed value). |
| `taxRatePercent` | integer | Yes | Tax rate as a percentage (0–100). |
| `mobilizedPercent` | integer | Yes | Percentage of population mobilized into military units (0–100). |
| `population` | integer | Yes | Total population (in thousands or as configured by the ruleset). |
| `_provenance` | object | No | Provenance map. |

### Cities

Each city in `cities` is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `id` | string | Yes | Unique identifier. |
| `name` | string | Yes | Display name. |
| `x` | integer | Yes | X coordinate on the map. |
| `y` | integer | Yes | Y coordinate on the map. |
| `owner` | string | Yes | Nation `id` that currently owns the city. |
| `allegiance` | string | Yes | Nation `id` that the city is loyal to (may differ from owner after conquest/defection). |
| `loyalty` | integer | Yes | Loyalty rating (0–100, where 65 is the defection floor). |
| `supplyTons` | integer | Yes | Supply stored in the city (tons). |
| `fortificationCode` | integer | Yes | The raw fortification word (see "Fortification code" below), not a plain percentage. |
| `populationThousands` | integer | Yes | Current population (in thousands). |
| `maxPopulationThousands` | integer | Yes | Maximum population the city can support. |
| `tribute` | integer | Yes | Tribute or tax owed from the city. |
| `garrison` | array of units | Yes | Units garrisoned in the city (may be empty). See "Units" below. |
| `_provenance` | object | No | Provenance map. |

#### Fortification code

`fortificationCode` is a dual-purpose word, not a plain 0–100 percentage (`src/IC2.Engine/Model/FortificationCode.cs`,
`[confirmed: decompiled-unit-map-orders-and-record-fields.md]`). It is decoded against the ruleset's
matching `cityOrders.orders[].maxPercent` / `.inProgressEncodingRadix` (`"fortify"` in every shipped
ruleset, both `100`):

- A value **at or below** `maxPercent` (100) is already a finished percentage, read directly.
- A value **above** `maxPercent` encodes a fortify order still in progress, written as
  `code = finishedPercent + pendingPoints × radix`. To decode it: `finishedPercent = code % radix` and
  `pendingPoints = code / radix` (integer division). For example, code `250` with `radix = 100` is 50%
  finished with 2 points still pending — **not** `(250 − 100) / 100 = 1.5`, a formula this document
  previously (and incorrectly) gave.

A city that is simply "60% fortified, nothing pending" — as every example scenario in this repository
uses — is written as the plain value `60`, which is already at or below `maxPercent` and needs no
decoding at all.

### Starting armies

Each army in `startingArmies` is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `id` | string | Yes | Unique identifier. |
| `nation` | string | Yes | Nation `id` that controls the army. |
| `x` | integer | Yes | X coordinate on the map. |
| `y` | integer | Yes | Y coordinate on the map. |
| `morale` | integer | Yes | Army morale (0–100). |
| `money` | integer | Yes | Money in the army's purse (0–1000). |
| `supplyTons` | integer | Yes | Supply the army is carrying (tons). |
| `moves` | integer | Yes | Movement points remaining (this is typically set during gameplay, but starting value may be specified). |
| `units` | array of units | Yes | Units in the army (at least one). See "Units" below. |
| `_provenance` | object | No | Provenance map. |

### Starting fleets

Each fleet in `startingFleets` is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `id` | string | Yes | Unique identifier. |
| `nation` | string | Yes | Nation `id` that controls the fleet. |
| `x` | integer | Yes | X coordinate on the map. |
| `y` | integer | Yes | Y coordinate on the map. |
| `ships` | integer | Yes | Number of ships (minimum 10). |
| `conditionPercent` | integer | Yes | Fleet condition (0–100). |
| `money` | integer | Yes | Money the fleet is carrying (0–1000). |
| `supplyTons` | integer | Yes | Supply the fleet is carrying (tons). |
| `moves` | integer | Yes | Movement points remaining. |
| `_provenance` | object | No | Provenance map. |

### Units

A unit is embedded in an army, fleet, or city garrison. Each unit is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `mercenaryLabel` | integer | Yes | Mercenary indicator: 0 for a regular unit, 1–255 for a named mercenary type. |
| `unitTypeId` | string | Yes | Unit type identifier (must resolve to a `UnitTypeRules` in the ruleset). |
| `troops` | integer | Yes | Number of troops in the unit. |
| `quality` | integer | Yes | Unit quality / experience rating. |
| `name` | string | Yes | Display name (e.g., "1st Guards Battalion"). |

### Starting relations

`startingRelations` (T75), when present, is a `DiplomaticRelations` object — the same shape the engine's
own live game state uses for its relation matrix, reused here rather than inventing a second type:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `nationIds` | array of strings | Yes | Row/column order of `matrix`. Length is the world's nation count, not fixed at 16. |
| `matrix` | array of arrays of integers | Yes | Row-major N×N cells. Symmetric by construction: cell `[a][b]` always equals `[b][a]`. Values are the ruleset's `diplomacy.stateCodes` codes; negative values are cooldown counters. |

### Starting news

`startingNews` (T75), when present, is a `NewsLog` object — the same shape the engine's own live news log uses:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `mostRecentSlot` | integer | Yes | Index of the most recently written slot in `slots`; `-1` for an empty log. |
| `slots` | array of `{ "text": string }` | Yes | Log entries, slot `0` through `mostRecentSlot` inclusive. |

### Starting neighbours

`startingNeighbours` (T85), when present, is an array of adjacency entries, one per nation:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `nationId` | string | Yes | The nation this entry is about. |
| `neighbourIds` | array of strings | Yes | Every nation this one borders. An entry with an empty list, and an omitted entry, both mean "borders nobody" — the engine never falls back to geometric adjacency once a world carries `startingNeighbours` at all. |

### Mercenary templates

`mercenaryTemplates` (T56), when present, is an array of template records in the original's own DAT
order, keyed by index — the index a restock draw selects. The shipped classical world carries all 201
records exported from the DAT's table at `0x1FCD6`; four (x, y, `label`, `unitTypeId`) keys appear
twice, so nothing may key templates by city and label. Template 200 is never drawn (the draw bound is
200) but is carried so the indices match.

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `x` | integer | Yes | The offer city's tile x; copied wholesale onto a refilled pool slot. Every template's (x, y) is a city tile. |
| `y` | integer | Yes | The offer city's tile y. |
| `label` | integer | Yes | The mercenary name-table index (1–51 against the DAT's 52 names). Round-trips as a number; the engine carries no display string for it. |
| `unitTypeId` | string | Yes | The unit type the offer hires as. |
| `troopsBase` | integer | Yes | The troops *base*: an offer is 1.5×–3× this value, capped at the type's standard battalion size. |
| `qualityBase` | integer | Yes | The quality base: an offer's quality is this value or one above it, clamped to 5–9. |

#### Regional campaigns from v0.15

Run `node scripts/author-mercenaries.mjs` after changing regional cities.
Use `--check` to verify the committed tables. Each of the 19 regional worlds has 200
designed entries. Each owner gets a site in its largest town, then other towns enter
in descending population order, cycling on smaller maps. The shuffled mix has 90 light
infantry, 40 light cavalry, 30 heavy infantry, 30 archers and 10 heavy cavalry entries.
These are game design choices, not historical estimates.

The update keeps existing world IDs. New games draw at creation. Loading an older
campaign preserves its saved pool until the ordinary quarterly restock. Subsequent
draws and campaign hashes can differ. Use the old build and data to reproduce earlier
regional results. Classical and the example worlds keep their previous data.

### Weather centres

`weatherCentres` (T81), when present, is an array of the tiles the weekly rough-sea overlay rolls around, in the original's DAT order (the DAT's table at `0x1F876`, 20 records), which is the order of the weekly roll's draws. The shipped classical world carries all 20; the toy worlds carry none, and a world without centres has no weather. Each centre is at least `economy.weather.clearRadiusTiles` from every map edge in the original; the engine bounds-checks every painted cell regardless.

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `x` | integer | Yes | The centre's tile column; it must lie on the map. |
| `y` | integer | Yes | The centre's tile row; it must lie on the map. |

---

## Ruleset Files

A ruleset file is stored under `data/rulesets/` as a JSON file. It defines all gameplay constants, unit stats, costs, and formula variants.

### Top-level fields

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `schemaVersion` | integer | Yes | Must be `1`. |
| `id` | string | Yes | Unique identifier (e.g., "classical-faithful", "toy-ruleset"). |
| `name` | string | Yes | Display name. |
| `description` | string | Yes | Description of the ruleset (e.g., "the original game's rules, bugs included"). |
| `calendar` | object | Yes | Calendar configuration. See "Calendar rules" below. |
| `unitTypes` | array | Yes | Unit type stat table. See "Unit types" below. |
| `archerUnitTypeId` | string | Yes | The `unitTypes` id (`"archers"` in all three shipped rulesets) that the siege and naval instant-resolver paths treat as archers — the type the original triples in the siege attacker's strength sum and carries into a fleet's carried-army term. A value naming no declared unit type is refused by the siege/naval command gates before either resolver runs, with a typed rejection rather than a thrown exception. |
| `terrain` | object | Yes | Terrain movement costs and defaults. See "Terrain rules" below. |
| `economy` | object | Yes | Economy parameters (tax rates, income formulas, etc.). |
| `recruitment` | object | Yes | Recruitment costs and formulas. |
| `armyManagement` | object | Yes | Army maintenance and supply costs. |
| `naval` | object | Yes | Naval rules (ship costs, fleet maintenance, etc.). |
| `combat` | object | Yes | Combat mechanics (battle formulas, casualty rates, etc.). |
| `siege` | object | Yes | Siege mechanics and attrition. |
| `loyalty` | object | Yes | Loyalty, defection, and rebellion rules. |
| `capture` | object | Yes | Capture mechanics (pillage, ransom, defection on capture). |
| `diplomacy` | object | Yes | Diplomatic relations, alliances, and treaties. |
| `cityOrders` | object | Yes | City work orders (fortification, unit building, etc.). |
| `newsLog` | object | Yes | News log messages and season names. |
| `mapMarkers` | object | Yes | Map marker configuration. |
| `victory` | object | Yes | Victory condition thresholds and parameters. |
| `ai` | object | Yes | AI weights and heuristics. |
| `endTurnWarnings` | object | Yes | End turn warning thresholds and line cap. See "End turn warnings" below. |
| `flags` | object | Yes | Feature flags selecting formula variants. See "Flags" below. |
| `_provenance` | object | No | Provenance map. |

### Calendar rules

The `calendar` object defines the game calendar:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `weekStep` | integer | Yes | Number of weeks advanced per turn. |
| `weekModulus` | integer | Yes | Total weeks per cycle (e.g., 12 for a 4-season year). |
| `seasonAdvanceFromWeek` | integer | Yes | Week number that triggers season advancement. |
| `seasonsPerYear` | integer | Yes | Number of seasons in a year (e.g., 4). |
| `startWeek` | integer | Yes | Starting week (must be able to reach `seasonAdvanceFromWeek`). |
| `startSeasonIndex` | integer | Yes | Starting season (0-indexed). |
| `startYearBc` | integer | Yes | Starting year (can be negative for BC, or positive for AD). |
| `cityUnitStateCodeStep` | integer | Yes | Step value for city unit state codes. |
| `cityUnitStateCodeCap` | integer | Yes | Maximum city unit state code. |
| `_provenance` | object | No | Provenance map. |

### Unit types

The `unitTypes` array is a list of unit stat rows. Each unit type is an object with:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `id` | string | Yes | Unique unit type identifier (e.g., "light_infantry", "heavy_cavalry"). |
| `name` | string | Yes | Display name. |
| `abbreviation` | string | Yes | Short abbreviation (e.g., "LI", "HC"). |
| `moves` | integer | Yes | Movement points the unit has per turn. |
| `standardBattalionSize` | integer | Yes | Default number of troops in a standard battalion of this type. |
| `shots` | integer | Yes | Number of ranged shots per combat (0 for a melee unit). |
| `range` | integer | Yes | Attack range, in tiles. |
| `recruitCost` | integer | Yes | Talents charged to place a standing-recruitment order for one battalion. |
| `quarterlyPrice` | integer | Yes | Quarterly upkeep cost (talents), and the same price a mercenary hire uses. |
| `combatPowerWeight` | integer | Yes | Per-unit weight this type contributes to a field battle's power calculation (`Strength/ArmyPower.cs`). |
| `shotVulnerability` | integer | Yes | The original unit-type table's `+0x20` shooting-vulnerability weight, read for the *target's* type by the tactical battle's shot formula (`combat.tactical`). Light infantry 18, heavy infantry 2, archers 18, light cavalry 15, heavy cavalry 4. |
| `battalionLabel` | string or null | No | Optional generated-unit name label for a period scenario, using the existing ordinal scan and Battalion suffix. Defaults preserve Foot/Guards/Bowmen/Lancers/Dragoons. Omitted when null; 1–32 printable characters without surrounding whitespace. |
| `visualTypeId` | string or null | No | Optional presentation alias, such as `light_chariot`, selecting `unit.<visual>.icon` and `battle.unit.<visual>.<size>` assets. Lowercase letters/digits/underscores, starting with a letter, at most 64 characters. No change to canonical `id`, numeric rules or battle icon codes; absent uses `id`. Extra asset keys are optional pack extensions. |
| `_provenance` | object | No | Provenance map. |

### Terrain rules

The `terrain` object defines movement costs:

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `moveCosts` | array | Yes | List of terrain type movement costs. Each entry has `tileTypeId` and `moveCost`. |
| `defaultMoveCost` | integer | Yes | Move cost for terrain types not explicitly listed. |
| `_provenance` | object | No | Provenance map. |

### Economy rules

The `economy` object holds tax, upkeep, supply-purchase, treasury, population-growth, loyalty-draw and
weather constants (`src/IC2.Engine/Model/Ruleset.cs`'s `EconomyRules`; formulas cross-checked against
`src/IC2.Engine/Economy/*.cs`). Three fields (`supplyConsumption`, `supplyMorale`, `weather`) are nested
objects documented in their own subsections below.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `taxRateDivisor` | integer | divisor | `TaxIncome`: quarterly tax income = `taxBase × taxRatePercent / this`. |
| `taxRateMinPercent` | integer | whole percent | `SetTaxRateCommandHandler`: the lowest rate `set-tax` accepts — the original `TChangeTax` slider's minimum. |
| `taxRateMaxPercent` | integer | whole percent | `SetTaxRateCommandHandler`: the highest rate `set-tax` accepts — the original `TChangeTax` slider's maximum. |
| `shipUpkeepPerQuarter` | integer | talents/ship | `ShipUpkeep`: quarterly fleet upkeep = `ships × this`. |
| `mobilizationDecayPerQuarter` | integer | percentage points | `NationUnityUpdate.DecayMobilization`: mobilization lost each quarter, floored at 0. |
| `unityCap` | integer | 0–this | The upper clamp every unity-changing formula in the engine respects. |
| `purseCapPerUnit` | integer | talents | Supply-dialog transfer cap; own-city automatic army/designed-fleet support sweeps excess to treasury. Original-mode fleets do not sweep surplus. |
| `supplyTonsPerTalent` | integer | tons/talent | Conversion rate for a paid supply purchase (`SupplyPurchase`, `AutomaticResupply`). |
| `armySupplyTonsPerTroops` | integer | divisor | `SupplyCapacity.ArmyCapacityTons`: an army's supply capacity = `troops / this`. |
| `fleetSupplyTonsPerShip` | integer | tons/ship | `SupplyCapacity.FleetCapacityTons`: a fleet's supply capacity = `ships × this`. |
| `supplyPercentNumerator` | integer | numerator | `SupplyCapacity.PercentFull`: the supply panel's percentage = `supplyTons × this / troops`. |
| `mercenaryDesertionSupplyDivisor` | integer | divisor | A deserting mercenary takes `troops / this` supply tons from the army on its way out. |
| `debtWealthDivisor` | integer | divisor | Debt test: a nation is in debt when `treasury < −(wealth / this)`. |
| `debtTreasuryFloor` | integer | talents | Debt test: also in debt when `treasury < this`. |
| `debtUnityThreshold` | integer | 0–unityCap | Debt test: also in debt when `unity < this`. |
| `depositionRandomDivisor` | integer | 1-in-this | An in-debt AI nation is deposed with this quarterly chance (a human nation is deposed deterministically at its turn start instead). |
| `depositionUnityGainAmount` | integer | unity points | Deposition effect: `unity = max(unity, min(depositionUnityCeiling, unity + this))`. |
| `depositionUnityCeiling` | integer | 0–unityCap | The ceiling `depositionUnityGainAmount` cannot push unity above. |
| `depositionTreasuryCredit` | integer | talents | Deposition effect: `treasury = treasury < 0 ? 0 : treasury + this`. |
| `depositionRelationResetThreshold` | integer | relation code | Deposition effect: any relation from this value up to (but not including) zero resets to zero. |
| `lowTaxLoyaltyThresholdPercent` | integer | tax rate % | `CityLoyaltyDraws`: the quarterly loyalty rise draw only runs when the owner's tax rate is below this. |
| `lowTaxLoyaltyCityThreshold` | integer | 0–100 loyalty | `CityLoyaltyDraws`: the rise draw also requires the city's own loyalty to be below this. |
| `rebellionLoyaltyThreshold` | integer | 0–100 loyalty | `CityLoyaltyDraws`: a non-capital city below this loyalty (after both draws) is flagged as a rebellion risk. |
| `supplyConsumption` | object | — | Per-turn army/fleet supply consumption. See "Supply consumption" below. |
| `supplyMorale` | object | — | The supply→strategic-morale rule. See "Supply morale" below. |
| `weather` | object | — | The weekly rough-sea overlay: odds, radii, and fleet costs. See "Weather events" below. |
| `supplyDialogArmyCapacityBonus` | integer | tons | Added to `armySupplyTonsPerTroops`'s capacity for the supply *dialog's* transfer cap only (both the free own-city and paid foreign paths); every other supply writer uses the plain capacity. |
| `autoResupplyPurseTopUpThreshold` | integer | talents | Army/designed-mode fleet own-city support: strictly below this purse balance and positive treasury, add the grant. Original fleets use the faithful fleet fields below. |
| `autoResupplyPurseTopUpAmount` | integer | talents | The additive army/designed-mode fleet grant when the threshold above is met; original fleets use `faithfulFleetPurseTopUpAmount`. |
| `autoResupplyRadiusTiles` | integer | tiles (Chebyshev) | Inclusive Chebyshev radius for armies/designed-mode fleets. Original fleets use strict `faithfulFleetResupplyDistanceBelow` ([evidence](investigations/original-ai-control-and-support.md#automatic-army-and-fleet-support)). |
| `faithfulFleetResupplyDistanceBelow` | integer | tiles (Chebyshev) | Caller distance strictly below this positive bound. Default 4; selected by `flags.aiEconomy=original` only. Code evidence: research500e521, `2026-10-16-strategic-ai-regions-resupply.md`, `FUN_0044e5dc`; staged Wine controls, native Windows confirmation open. |
| `faithfulFleetPurseTopUpThreshold` | integer | talents | Grant when purse strictly below this positive threshold. Default 100; selected by `flags.aiEconomy=original` only. Code evidence: research500e521, `2026-10-16-strategic-ai-regions-resupply.md`, `FUN_0044f7e4`; staged Wine controls, native Windows confirmation open. |
| `faithfulFleetPurseTopUpAmount` | integer | talents | Positive additive grant, debited from treasury before repair; threshold-minus-one plus grant must fit 32,767. Default 100; selected by `flags.aiEconomy=original` only. Code evidence: research500e521, `2026-10-16-strategic-ai-regions-resupply.md`, `FUN_0044f7e4`; staged Wine controls, native Windows confirmation open. |
| `faithfulFleetTreasuryAbove` | integer | talents | Grant only when treasury strictly above this positive threshold; does not gate repair. Default 100; selected by `flags.aiEconomy=original` only. Code evidence: research500e521, `2026-10-16-strategic-ai-regions-resupply.md`, `FUN_0044f7e4`; staged Wine controls, native Windows confirmation open. |
| `faithfulFleetRepairConditionBelow` | integer | percent | Repair when condition strictly below this positive threshold, at most `naval.maxConditionPercent`; restore that ceiling for truncated points × ships / `naval.repairCostDivisor`, even at negative treasury. Default 95; selected by `flags.aiEconomy=original` only. Code evidence: research500e521, `2026-10-16-strategic-ai-regions-resupply.md`, `FUN_0044f7e4`; staged Wine controls, native Windows confirmation open. |
| `commandAdjacencyRadiusTiles` | integer | tiles (Chebyshev, `<=`) | The one-tile adjacency test shared by the four supply-purchase command handlers, fleet repair/scuttle, and disembarkation's landing-tile check. |
| `taxBaseContributionMultiplier` | integer | multiplier | `NationTaxBaseRebuild`/`CityOwnershipTaxTransfer`: a city's tax-base contribution (`tribute × population / maxPopulation`) is multiplied by this before being summed into its owner's tax base. |
| `wealthPerPopulationThousand` | integer | talents per 1,000 pop | A city's wealth contribution to its owner = `populationThousands × this`. |
| `treasuryCreditTaxBaseQuarterShareDivisor` | integer | divisor | `NationTreasuryCredit`: quarterly credit includes `+ taxBase / this`. |
| `treasuryCreditPerCityUpkeep` | integer | talents/city | `NationTreasuryCredit`: quarterly credit includes `− cityCount × this`. |
| `treasuryCreditWealthDivisor` | integer | divisor | `NationTreasuryCredit`: quarterly credit includes `− wealth / this`. |
| `tradeIncomeTaxBaseDivisor` | integer | divisor | `NationTreasuryCredit`: quarterly credit includes `+ Σ(partner.taxBase / this)` over every trade or allied partner. |
| `populationGrowthGapDivisor` | integer | divisor | `CityPopulationGrowth`: `d = (maxPopulation − population) / this`. |
| `populationGrowthTaxDivisor` | integer | divisor | `CityPopulationGrowth`: `d′ = d − d × ownerTaxRatePercent / this`. |
| `populationGrowthMobilizationDivisor` | integer | divisor | `CityPopulationGrowth`: `growth = d′ − d′ × ownerMobilizedPercent / this + populationGrowthConstantAddend`. |
| `populationGrowthConstantAddend` | integer | population (thousands) | The flat addend of the same growth formula. |
| `threatenedCityAdjacencyRadius` | integer | tiles (Chebyshev) | `HostileArmyAdjacent.IsThreatened`: a city with a hostile army within this radius does not grow and is excluded from the AI's "threatened city" score bonus. |
| `unityFloor` | integer | 0–unityCap | `NationUnityUpdate`: the lower clamp of the quarterly unity update. |
| `unityBaseGainPerQuarter` | integer | unity points | `NationUnityUpdate`: flat unity gained each quarter before the tax and mobilization terms. |
| `unityTaxRateDivisor` | integer | divisor | `NationUnityUpdate`: quarterly unity update subtracts `taxRatePercent / this`. |
| `unityMobilizationDivisor` | integer | divisor | `NationUnityUpdate`: quarterly unity update subtracts `decayedMobilizedPercent / this`. |
| `loyaltyRiseRollBound` | integer | exclusive upper bound | `CityLoyaltyDraws`: the rise draw adds `Random(this)` (i.e. `0..this-1`) loyalty. |
| `loyaltyFallProbabilityDenominator` | integer | 1-in-this | `CityLoyaltyDraws`: chance the quarterly loyalty fall draw runs at all. |
| `loyaltyFallTaxDivisor` | integer | divisor | `CityLoyaltyDraws`: when it runs and `taxRate > 0`, the loss = `Random(taxRate) / this`. |
| `citySupplyBaselineSeasonValue` | integer | supply-table units | `CityWeeklySupply`: `s = population × (seasonValue − this) / citySupplyProductionDivisor`. |
| `citySupplyProductionDivisor` | integer | divisor | The divisor of the same term. |
| `citySupplyMobilizationDivisor` | integer | divisor | `CityWeeklySupply`: `inc = s − s × ownerMobilizedPercent / this`. |
| `citySupplyCapTonsPerPopulationThousand` | integer | tons per 1,000 pop | `CityWeeklySupply`: a city's supply stock is capped at `population × this`. |
| `famineLoyaltyLossProbabilityDenominator` | integer | 1-in-this | `CityWeeklySupply`: chance a Winter city whose stock just hit 0 loses loyalty. |
| `famineLoyaltyLossAmount` | integer | loyalty points | The loyalty lost when the famine-unrest roll fires. |
| `rebirthCandidateLoyaltyThreshold` | integer | 0–100 loyalty | `Rebirth`: a city whose *allegiance* is the dead nation (whoever currently *owns* it) qualifies for rebirth when its loyalty is below this (a higher threshold than, and not to be confused with, `rebellionLoyaltyThreshold`). |
| `rebirthMinimumQualifyingCityCount` | integer | city count | `Rebirth`: proceeds only when strictly more than this many qualifying cities exist. |
| `rebirthUnity` | integer | 0–unityCap | `Rebirth`: the reborn nation's own reset unity. |
| `rebirthTaxRatePercent` | integer | tax rate % | `Rebirth`: the reborn nation's own reset tax rate. |
| `rebirthMobilizedPercent` | integer | percentage points | `Rebirth`: the reborn nation's own reset mobilization. |
| `rebirthRequiresNoCities` | boolean | default `false` | Improved uses ordinary defection if the allegiance nation still owns a city, even at nonpositive unity. |
| `recoverUnityWithCities` | boolean | default `false` | Improved gives surviving non-barbarian owners the normal quarterly income, mobilization decay and unity update even at nonpositive unity. |
| `rebirthPreservesInboundRelations` | boolean | default `false` when omitted | Faithful/toy `true`: reset only the reborn nation's outgoing row, preserving inbound entries (g4 follow-ups case J). Improved `false`: symmetric reset. Subsequent moved-city cooldowns remain symmetric in both. |
| `rebirthDefectionRelationPenalty` | integer | relation code | `Rebirth`: the symmetric cooldown written between the reborn nation and each qualifying city's own former owner. |
| `balanceSheetDebtLimitLowMax` | integer | talents | Balance sheet (flag `balanceSheetTotals` = `original`): a Debt limit up to this figure is rounded down to `balanceSheetDebtLimitLowStep`. |
| `balanceSheetDebtLimitLowStep` | integer | talents | Balance sheet (`original`): the step a Debt limit up to `balanceSheetDebtLimitLowMax` is rounded down to. |
| `balanceSheetDebtLimitMidMax` | integer | talents | Balance sheet (`original`): a Debt limit above the low maximum and up to this figure is rounded down to `balanceSheetDebtLimitMidStep`. |
| `balanceSheetDebtLimitMidStep` | integer | talents | Balance sheet (`original`): the step a Debt limit above the low maximum and up to `balanceSheetDebtLimitMidMax` is rounded down to. |
| `balanceSheetDebtLimitHighStep` | integer | talents | Balance sheet (`original`): the step a Debt limit above `balanceSheetDebtLimitMidMax` is rounded down to. The deposition test keeps the unrounded figure. |
| `_provenance` | object | No | Provenance map. |

#### Supply consumption (`economy.supplyConsumption`)

Per-turn army/fleet supply consumption (`SupplyConsumptionRules`).

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `consumptionBaseValue` | integer | supply-table units | The `90` of `((90 − seasonValue) × troops) / consumptionDivisor`. |
| `consumptionDivisor` | integer | divisor | The `20000` divisor of the same expression. |
| `fleetEmbarkedDivisor` | integer | divisor | An army aboard a fleet consumes a flat `troops / this` instead, with no seasonal term. |
| `seasonValues` | array of integers | one per season | `seasonValue` indexed by `CalendarState.SeasonIndex` — Spring 50, Summer 80, Autumn 80, Winter 20 in the shipped rulesets. Sized to `calendar.seasonsPerYear`. |
| `_provenance` | object | No | Provenance map. |

#### Supply morale (`economy.supplyMorale`)

The supply→strategic-morale rule (`SupplyMoraleRules`), run every army tick after that turn's consumption.
Writes only an army's strategic morale, never per-unit tactical morale.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `decayThresholdPercent` | integer | 0–100 supply % | Below this supply percentage, morale decays. |
| `deadBandUpperPercent` | integer | 0–100 supply % | At or below this (and at or above `decayThresholdPercent`), morale is unchanged; above it, morale regenerates. |
| `decayAmount` | integer | morale points | Lost per turn while starving, floored at `moraleFloor`. |
| `moraleFloor` | integer | hard floor | The lowest strategic morale can reach through this rule. |
| `regenAmount` | integer | morale points | Gained per turn while well supplied, capped at `moraleCeiling`. |
| `moraleCeiling` | integer | hard ceiling | The highest strategic morale can reach through this rule. |
| `movesPenaltyOnDecay` | integer | moves | Lost, on top of `baseMovesMax`, the turn morale decays. |
| `baseMovesMax` | integer | moves | Recomputed every turn: `baseMovesMax − min(movesReductionCap, troops / movesTroopDivisor)`. |
| `movesTroopDivisor` | integer | divisor | The troop divisor of the base-moves formula above. |
| `movesReductionCap` | integer | moves | The cap on how much the base-moves formula can reduce moves by. |
| `_provenance` | object | No | Provenance map. |

#### Weather events (`economy.weather`)

The weekly rough-sea overlay (`WeatherEventRules`, T81): each week the engine clears the rough sea within `clearRadiusTiles` of every world weather centre, then rolls each centre and paints a square of rough sea around a hit. Confirmed from the decompiled `FUN_00451304` / `FUN_004511bc`.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `earlyLateWeekThreshold` | integer | week number | Below this week a season is in its "early" part; at or above it, "late". |
| `bySeason` | array of `WeatherSeasonOdds` | one per season | See table below. |
| `clearRadiusTiles` | integer | tiles | Every rough cell within this Chebyshev distance of a centre becomes calm before the roll. |
| `ringChanceNumerator` / `ringChanceDenominator` | integer | fraction | The chance that each cell of the ring (beyond the inner square, out to twice its radius) is painted. |
| `cityExclusionRadiusTiles` | integer | tiles | A cell with a city within this Chebyshev distance is never painted. |
| `calmSeaTileCode` | integer | terrain code | The only terrain code a patch can paint; also the value a fleet's covered cell is reset to each week. |
| `roughSeaTileCode` | integer | map code | The covered-cell code of a fleet standing on rough sea. |
| `roughSeaMoveCost` | integer | moves | What a fleet pays to enter a rough sea cell. |
| `newGameSeasonIndex` / `newGameWeek` | integer | season, week | The calendar position whose odds the one roll at new game uses. |
| `_provenance` | object | No | Provenance map. |

`WeatherSeasonOdds` (one entry per season, no `_provenance` of its own):

| Field | Type | Meaning |
|-------|------|---------|
| `seasonIndex` | integer | Which season (0-based) this entry is for. |
| `earlyNumerator` / `earlyDenominator` | integer | The chance a centre hits during the season's "early" part, as a fraction. |
| `earlyRadiusTiles` | integer | The radius of the always-painted inner square (the ring reaches twice as far) in the "early" part. |
| `lateNumerator` / `lateDenominator` | integer | The hit chance during the season's "late" part. |
| `lateRadiusTiles` | integer | The inner-square radius in the "late" part. |

### Recruitment rules

The `recruitment` object (`RecruitmentRules`) covers standing recruitment, mobilization, and the mercenary economy.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `troopsPerCostUnit` | integer | troops/talent | Conversion rate for a standing-recruitment order's troop count vs. its cost. |
| `mercenaryPoolSlots` | integer | count | Size of the mercenary hiring pool. |
| `mercenaryHireTroopDivisor` | integer | divisor | Divisor used when computing troops for a mercenary hire. |
| `mercenaryUpkeepQualityDivisor` | integer | divisor | Divisor used when computing a mercenary unit's quarterly upkeep from its quality. |
| `mercenaryHireRangeHumanSeat` | integer | tiles (Chebyshev, `==`) | Distance from the army at which a human seat's mercenary order finds a live offer's city — the original's `d == 1`, not "at most". |
| `mercenaryHireRangeAiSeat` | integer | tiles (Chebyshev, `<=`) | The radius within which a computer nation's automatic hire reaches a city's offers — one smaller than `mobilizationReceivingArmyRangeAiSeat`. |
| `mercenaryAiHireMinMoney` | integer | talents | The army purse an AI seat must hold more than before its automatic hire does anything; the hire itself charges nothing. |
| `mercenaryRestockEmptyRollDenominator` | integer | exclusive bound (6) | The quarterly restock's first roll on an empty slot (`rand(6)`, `FUN_00449130`). |
| `mercenaryRestockEmptyRollRefillCeiling` | integer | roll value (4) | An empty slot whose first-roll draw is at or below this refills immediately; above it, the slot falls through to the replace roll. |
| `mercenaryRestockReplaceRollDenominator` | integer | exclusive bound (9) | The roll every live offer gets each quarter; at or above the floor below, the offer is replaced. |
| `mercenaryRestockReplaceRollFloor` | integer | roll value (8) | The floor of the replace roll: a live offer is replaced with probability 1/9 per quarter. |
| `mercenaryRestockTemplateDrawCount` | integer | exclusive bound (200) | The template draw's bound over the world's 201-entry template table — template 200 can never be drawn. |
| `mercenaryRestockTroopsScaleNumerator` | integer | multiplier (3) | Numerator of the offer-size base `(numerator × templateTroopsBase) / denominator`; the offer is the base plus a roll under the base, capped at the type's standard battalion size. |
| `mercenaryRestockTroopsScaleDenominator` | integer | divisor (2) | Denominator of that same base expression (1.5×–3× the template value). |
| `mercenaryRestockQualityFloor` | integer | quality (5) | Low clamp of an offer's quality (always 5–9). |
| `mercenaryRestockQualityCeiling` | integer | quality (9) | High clamp of that same expression. |
| `mercenaryRestockQualityRaise` | integer | quality steps (1) | The `+1` of `qualityBase + raise − rand(steps)`: an offer's quality is the template's value or one above it. |
| `mercenaryRestockQualityJitterSteps` | integer | exclusive bound (2) | The 50/50 roll of that same expression. |
| `maxSlots` | integer | count (40 shipped) | Size of a nation's recruitment-slot table — a compacted list; occupying the last slot refuses further orders ("You have reached your limit of 40 units."). |
| `mobilizationQualityDivisor` | integer | divisor | The permanent quality a mobilized recruit is born with = `stateCode / this`, truncating toward zero. |
| `mobilizationMinStateCodeHumanSeat` | integer | state-code units | Lowest recruitment-slot state code a human seat may mobilize. |
| `mobilizationMinStateCodeAiSeat` | integer | state-code units | Lowest state code an AI seat may mobilize (compared as a minimum on this engine; an equality in the original). |
| `mobilizationReceivingArmyRangeHumanSeat` | integer | tiles (Chebyshev, `==`) | Distance from the training city at which a human seat's army may receive a mobilized recruit. |
| `mobilizationReceivingArmyRangeAiSeat` | integer | tiles (Chebyshev, `<`) | The same radius for an AI seat — wider, a confirmed AI advantage. |
| `mobilizationRateOrderStep` | integer | percentage points | Flat amount a nation's mobilization rate rises when a recruitment order is placed (and falls when cancelled). |
| `mobilizationRateWealthScale` | integer | divisor | Scales the mobilization-rate formula's troop term against the nation's wealth. |
| `mobilizationCapPercent` | integer | 0–100 | Ceiling the mobilization rate is clamped to. |
| `recruitTownMinFortificationPercent` | integer | 0–100 | T155 (#515): the raw fortification word at or above which a town that is **not** its nation's capital takes a new recruitment order (the capital always may). A pending fortify order (`points × inProgressEncodingRadix + current`, ≥ 100) therefore passes whatever the current level. The Recruit unit dialog's town list is the other predicate — it shows the capital, a town whose **current** level is at least this value, or a town with units in training. |
| `_provenance` | object | No | Provenance map. |

### Army management rules

The `armyManagement` object (`ArmyManagementRules`): join/split caps and what a newly split army starts with.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `maxUnitsPerArmy` | integer | units | A join that would exceed this is refused. |
| `maxTroopsPerArmy` | integer | troops | A join that would exceed this is refused. |
| `maxArmies` | integer | count | A split (or mobilization) that would exceed this many armies in the game, every nation's armies counted together, is refused. In the original that global count is seen for Split army only **[confirmed, partial: Split army only, Mobilize and recruitment not run; Wine candidate: [`2026-10-08-split-army-198-armies-cap-in-play.md`](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/2026-10-08-split-army-198-armies-cap-in-play.md), research `11157ca`]**. |
| `splitMinUnits` | integer | units | An army with fewer than this many units cannot be split. |
| `newArmyMorale` | integer | 0–100 | Strategic morale a newly split (or mobilized) army starts with. |
| `newArmyMovesHumanSeat` | integer | moves | Starting moves for a new army split from a human-controlled nation. |
| `newArmyMovesAiSeat` | integer | moves | Starting moves for a new army split from an AI-controlled nation (also used for every seat's mobilization-created army). |
| `_provenance` | object | No | Provenance map. |

### Naval rules

The `naval` object (`NavalRules`): fleet construction, transport, repair, management, and the per-turn
at-sea attrition pass. Structurally analogous to `economy.supplyMorale` but deliberately different in
every particular (trigger, decay shape, floor, regeneration, and lethality) — see the type's own remarks
in `src/IC2.Engine/Model/Ruleset.cs`.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `buildCostPerShip` | integer | talents/ship | Cost to order one ship of a fleet build. |
| `orderMinShips` / `orderMaxShips` | integer | ships | Legal range for a single build order's ship count. |
| `constructionTicks` | integer | ticks | Countdown a new fleet build order starts at. |
| `constructionTickStep` | integer | per turn | The countdown decrements by this every turn's fleet tick (2 in the shipped rulesets, not 1). |
| `launchConditionPercent` | integer | 0–100 | Condition a fleet launches at once construction completes. |
| `launchSupplyTons` | integer | tons | Supply a fleet launches with. |
| `transportTroopsPerShip` | integer | troops/ship | Troop-carrying capacity per ship. |
| `repairCostDivisor` | integer | divisor | Divisor for manual repair and original-mode automatic own-city fleet support: truncated condition points restored × ships / divisor. |
| `joinMaxShips` | integer | ships | A fleet join that would exceed this many ships is refused. |
| `splitMinShips` | integer | ships | A fleet with fewer than this many ships cannot be split. |
| `maxConditionPercent` | integer | 0–100 | The condition ceiling for manual repair and original-mode automatic own-city support. |
| `stormDamageRandomDivisor` | integer | divisor | Base storm roll: `dmg = max(1, Random(100 − condition) / this)`, run on every launched fleet every turn. |
| `stormWinterDamageMultiplier` / `stormWinterDamageCap` | integer | multiplier / cap | Doubles the roll in Winter, held to this cap, before the coast test. |
| `stormTripleDamageMultiplier` / `stormTripleDamageCap` | integer | multiplier / cap | Triples the roll instead when `stormTripleConditionTileCode`'s predicate holds. |
| `stormTripleConditionTileCode` | integer | tile-code value | `[derived]` predicate value selecting the tripling branch over the doubling one (a fleet's covered-tile-code field). |
| `stormAwayFromCoastDamageMultiplier` / `stormAwayFromCoastDamageAddend` | integer | multiplier / addend | Away from friendly coast: `dmg = dmg × multiplier + addend`. |
| `stormNearCoastDamageDivisor` | integer | divisor | Near friendly coast: halves the roll instead (`dmg / this`). |
| `stormWinterSpikeChanceDenominator` | integer | 1-in-this | Away-from-coast, Winter-only chance of spiking to `stormWinterSpikeDamage`. |
| `stormWinterSpikeDamage` | integer | dmg value | The spike value itself. |
| `stormShipLossDamageThreshold` | integer | dmg value | At or above this `dmg`, the storm costs ships as well as condition; below it, only condition is reduced, by `dmg` directly. |
| `stormShipLossRatioBase` / `stormShipLossRatioScale` | integer | formula constants | The heavier branch's proportional-damage ratio: `r = max(1, (ratioBase × ratioScale) / (dmg + ratioBase))`, `d = r² / ratioScale`. |
| `stormShipLossDivisor` | integer | divisor | Heavier branch: ships lost = `ships × d / this`; condition lost = `condition × d / this`. |
| `stormUnitLossDamageThreshold` | integer | `d` value | Above this `d`, a heavy storm also costs the carried army whole units. |
| `stormUnitLossDivisor` | integer | divisor | Whole units lost = `unitCount × d / this + 1`, chosen at random and removed. |
| `deathConditionThreshold` | integer | 0–100 condition | Below this, the fleet is lost at sea (checked after the storm pass, before the zero-supply penalty). |
| `movesBaseValue` / `movesShipOffset` / `movesShipDivisor` | integer | moves formula | `moves = movesBaseValue − (ships − movesShipOffset) / movesShipDivisor`, recomputed every turn. |
| `movesCarriedArmyTroopDivisor` / `movesCarriedArmyAddend` | integer | moves formula | A carried army further reduces moves by `troops(carried) / movesCarriedArmyTroopDivisor / ships + movesCarriedArmyAddend`. |
| `zeroSupplyMovesPenalty` | integer | moves | Lost when supply is exactly 0 (absolute, not a percentage). |
| `zeroSupplyConditionRandomBound` | integer | exclusive upper bound | Zero-supply condition roll: `condition −= Random(this)`. |
| `damageSlowdownConditionThreshold` / `damageSlowdownDivisor` | integer | condition / divisor | Below this condition, moves are further reduced by `(threshold − condition) / divisor`. |
| `friendlyCoastRadiusTiles` | integer | tiles (Chebyshev) | `[designed]` proxy for "near friendly coast": within this radius of an owned city. |
| `markerBandBaseTier1` / `markerBandStep` | integer | marker-code units | Map-marker encoding: `owner + band`, `band` starting at `markerBandBaseTier1` for the smallest ship-count tier and stepping up by `markerBandStep` per tier. |
| `_provenance` | object | No | Provenance map. |

### Combat rules

The `combat` object (`CombatRules`): the shipped instant battle resolver's field-battle constants, plus
two nested groups for the naval variant and the reserved "detailed" resolver.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `powerTroopDivisor` | integer | divisor | `ArmyPower`: `total += type.combatPowerWeight × unit.troops / this`, summed over units. |
| `powerDivisor` | integer | divisor | `ArmyPower`: army power = `(total / this) × morale`. |
| `winnerCasualtyNumerator` | integer | ratio numerator | The `40` of `ratio = loserPower × 40 / winnerPower`, fed to the per-unit casualty formula below. |
| `casualtyDivisorBase` | integer | divisor base | Per-unit casualty: `troops -= troops / (Random(casualtyDivisorRandomSpan) + this) × ratio`. |
| `casualtyDivisorRandomSpan` | integer | random band width | Width of the random band added to `casualtyDivisorBase`. |
| `deletionDivisorNational` | integer | divisor | A surviving national unit (mercenary label 0) below `standardBattalionSize / this` troops is deleted outright. |
| `deletionDivisorMercenary` | integer | divisor | The same deletion threshold for a mercenary unit — more forgiving than the national divisor. |
| `absorbedSupplyTroopDivisor` | integer | divisor | Reserved field; not yet read by any engine code. |
| `qualityFloor` | integer | quality units | A winning unit's surviving quality is raised to at least this. |
| `qualityCap` | integer | quality units | Ceiling a promotion roll cannot push quality above. |
| `promotionChanceDenominator` | integer | 1-in-this | Chance a winning unit's quality is promoted one further tier after the floor is applied. |
| `unitySwing` | integer | unity points | Flat unity change applied to the winner (gain) and loser (loss) after a field battle. |
| `autoPeaceChanceNumerator` / `autoPeaceChanceDenominator` | integer | fraction | Chance two AI nations make peace after a qualifying battle. |
| `autoPeaceLoserUnityThreshold` | integer | unity | The auto-peace roll only applies while the loser's unity is above this. |
| `autoPeaceLoserCityThreshold` | integer | cities | The auto-peace roll only applies while the loser holds more than this many cities. |
| `naval` | object | — | The naval variant of the instant resolver. See "Naval combat" below. |
| `scatteredDefeat` | object | — | The `improved` ruleset's alternative to annihilating the loser. See "Scattered defeat" below. |
| `detailedResolver` | object | — | Reserved constants for an optional, not-yet-wired resolver. See "Detailed resolver (reserved)" below. |
| `tactical` | object | — | Every constant of the v0.6.0 tactical battle (the ported `TBattleMap`). See "Tactical battle" below. |
| `_provenance` | object | No | Provenance map. |

#### Naval combat (`combat.naval`)

`NavalCombatRules`: the naval variant of the instant resolver.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `conditionDivisor` | integer | divisor | Fleet power base = `ships × conditionPercent / this`. |
| `carriedArmyPowerDivisor` | integer | divisor | A carried army's siege strength adds `siegeStrength / this` to the fleet's power. |
| `randomBandCount` | integer | exclusive upper bound | Upper bound of the random draw used for the power variance band. |
| `randomBandPercent` | integer | percent of base | The random bonus band added to base power = `baseValue × this / 100`. |
| `winnerDamageDivisor` | integer | divisor | Winner's own ships/condition lost = `winner.ships × damage / this` (and the same for condition). |
| `damageRatioScale` | integer | scale | `ratio = max(1, loserPower × this / winnerPower)`; `damage = ratio² / this`. |
| `unitLossDamageThreshold` | integer | damage value | Above this damage, the carried army also loses whole units. |
| `unitLossDivisor` | integer | divisor | Divisor of the carried army's whole-unit loss formula. |
| `unitySwingShipDivisor` | integer | divisor | A naval battle moves unity by `floor(loserShips / this)`, rather than the field battle's flat `unitySwing`. |
| `_provenance` | object | No | Provenance map. |

#### Scattered defeat (`combat.scatteredDefeat`)

`ScatteredDefeatRules`: selected by `flags.combatOnDefeat == "scatter"`. The loser survives at reduced
strength and scatters instead of being annihilated.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `survivorCasualtyNumerator` | integer | ratio numerator | The scattered survivor's own casualty ratio numerator (parallel to `winnerCasualtyNumerator`, applied to the loser instead). |
| `scatterTilesMin` / `scatterTilesMax` | integer | tiles (inclusive) | Range the survivor is displaced from the battle site; both bounds are inclusive. |
| `_provenance` | object | No | Provenance map. |

#### Detailed resolver (reserved) (`combat.detailedResolver`)

`DetailedResolverRules`: constants for an optional "detailed" tactical resolver held in reserve.
**Not used by the shipped instant resolver** — carried here so that adding it later is a ruleset change,
not a model change. Field meanings below are names only, not formulas, since the resolver that would
consume them does not exist yet.

| Field | Type | Meaning |
|-------|------|---------|
| `meleeLossCapPercent` | integer | Reserved: a cap, in percent, on melee losses. |
| `meleeLossCapOffset` | integer | Reserved: an offset applied to that cap. |
| `meleeLossHardCap` | integer | Reserved: an absolute upper bound on melee losses. |
| `meleeBasePowerFloor` | integer | Reserved: a floor on a unit's base melee power. |
| `meleePowerDivisor` | integer | Reserved: a divisor for melee power. |
| `inRangeShotMultiplier` | integer | Reserved: a multiplier applied to shots within range. |
| `typeEffectivenessOrder` | array of strings | Reserved: unit-type ids giving the row/column order of `typeEffectiveness`. |
| `typeEffectiveness` | array of arrays of integers | Reserved: a square matrix of effectiveness multipliers, indexed by `typeEffectivenessOrder`. |
| `_provenance` | object | Provenance map. |

#### Tactical battle (`combat.tactical`)

`TacticalBattleRules`: every gameplay constant of the original's 14 × 12 grid battle (`TBattleMap`),
transcribed from `2026-10-04-decompiled-tactical-battle-rules.md`. Read by the v0.6.0 tactical battle
(T123, T124), never by the shipped instant resolver. Field names are designed; every value is
confirmed from the report section named in each field's own provenance note.

| Field | Type | Meaning |
|-------|------|---------|
| `boardWidth` | integer | Board width in cells (14). |
| `boardHeight` | integer | Board height in cells (12). |
| `homeRows` | integer | The attacker places in `y < this`, the defender in `y > boardHeight − this − 1` (3). |
| `copyInColumns` | integer | Copy-in stride: `(s mod this, s div this)` for the attacker, mirrored for the defender (13). |
| `computerArmyMoraleBonus` | integer | Strategic army morale a computer-controlled side gains at copy-in (3). |
| `moraleQualityFactor` | integer | `Random(quality × this)` in the copy-in morale formula (4). |
| `moraleMin` | integer | Lower clamp of the copy-in battle morale (60). |
| `moraleMax` | integer | Upper clamp of the copy-in battle morale (90). |
| `slowAdvanceMoves` | integer | Moves a computer-controlled non-heavy-infantry unit gets during the slow advance (1). |
| `slowAdvanceMinDistance` | integer | The slow advance applies while the nearest-enemy distance is greater than this (2). |
| `slowAdvanceHalfRounds` | integer | The slow advance applies while the half-round counter is below this (10). |
| `slowAdvanceExemptType` | string | The unit-type id exempt from the slow advance (`"heavy_infantry"`). |
| `shotTroopsFactor` | integer | `troops_s × this` in the shot denominator (5). |
| `shotDivisorBase` | integer | The constant term added to the shot denominator (150000). |
| `shotShooterTroopsDivisor` | integer | `troops_s div this` cap of the shot bound (3). |
| `shotTargetTroopsDivisor` | integer | `troops_t div this` cap of the shot bound (2). |
| `shotMoraleNumerator` | integer | `(loss × this) div (troops_t + 1)` of a shot's target morale loss (35). |
| `shotMoraleCap` | integer | The cap on that morale loss (3). |
| `meleeFocusCap` | integer | The cap on the melee focus count `f` (4). |
| `meleeAttackerExchangeDivisor` | integer | The `div this` in the attacker's exchange bound `nA` (12). |
| `meleeDefenderExchangeDivisor` | integer | The `div this` in the defender's exchange bound `nD` (10). |
| `moraleWinnerDelta` | integer | Morale gained by the side that lost the smaller troop fraction (2). |
| `moraleLoserDelta` | integer | Morale lost by the other side, ties against the attacker (−3). |
| `moraleCap` | integer | Cap on every tactical morale gain (99). |
| `routTroopsDivisor` | integer | A unit below `standardBattalionSize div this` troops is removed (25). |
| `routMoraleAutomatic` | integer | Morale at or below which a unit is removed without a draw (19). |
| `routMoraleSafe` | integer | Morale above which the rout draw never removes the unit (39). |
| `routDrawThreshold` | integer | The `Random(m) + Random(m)` threshold of the rout draw (29). |
| `routFriendPenalty` | integer | Morale every live friend loses when a unit routs (6). |
| `routCascadeBelow` | integer | A friend dragged below this morale is removed, one cascade level deep (30). |
| `routEnemyBonus` | integer | Morale every live enemy gains when a unit routs (5). |
| `placementFormations` | array of arrays of strings | The computer general's placement table: five rows of four unit-type ids, in block order. |
| `typeOrder` | array of strings | Merged general: unit-type order reused in every movement pass. Original: Pass 1 only; later passes use ascending own slot ([source clarification](investigations/tactical-target-and-draw-attribution.md#source-backed-leads)). |
| `targetPreferences` | array of objects | The computer general's target preferences. Each entry has `type` (a unit-type id) and `prefers` (an ordered list of enemy unit-type ids; an entry absent means any enemy). |
| `scoreDivisor` | integer | Divisor of the computer general's target score (10000). |
| `claimLimit` | integer | The claim count below which the score is divided by `c + 1`, otherwise doubled (4). |
| `archerEngageDistance` | integer | Distance strictly below which archers engage instead of moving (3). |
| `approachBoxRadius` | array of integers | Merged approach-box radius per unit type, in `unitTypes` order (archers 2, others 1). Original threat movement uses radius 2 only for an archer actor with shots > 0, otherwise 1, including exhausted archers; engage is a separate path ([evidence](investigations/tactical-target-and-draw-attribution.md#reproduced-local-discrepancies)). |
| `flankFlipChanceDenominator` | integer | `Random(this) = 0` flips a flank's horizontal direction (3). |
| `dangerQualityDivisor` | integer | `quality div this` in the computer general's last-move danger term (100). |
| `shotsNeverNegative` | boolean | Default false preserves the computer's negative shots; true stops pass 2 at zero. `[designed]`, user decision 496; cite original shooting evidence in `_provenance`. |
| `wideArithmetic` | boolean | Default false preserves wrapping 32-bit products and the signed-word shot minimum; true uses 64-bit products and a 32-bit shot minimum. `[designed]`, user decision 496. |
| `resolveOverlaps` | boolean | Default false. Improved restores occupied markers after departure or removal. Focus can move off a shared enemy square to allow melee. |
| `placementStacks` | boolean | Default true preserves stacked formation blocks; false continues into empty home cells in ascending row/column order, retaining a unit's copy-in position if none is empty. `[designed]`, user decision 496. |
| `slowAdvance` | boolean | Default true retains reduced computer moves early in battle; false gives full moves from the start and disables the reduced-move flank exception. `[designed]`, user decision 496. |
| `halfRoundCap` | integer | Default 0 preserves unlimited battle length. Positive counts completed half-rounds including placement; at the cap, after ordinary exchanges, the attacker withdraws and defender holds. Natural victory takes priority. `[designed]`, approved PR 1142; improved uses 100. |
| `retreatLosses` | boolean | Default false preserves annihilation. True preserves positive troops at direct/cascade rout, excludes live surrendered units, applies retreat losses and reuses existing scatter placement/distance parameters. `[designed]`, approved PR 1142. |
| `winnerRoutedUnitsRejoin` | boolean | Default false. True restores the winner's routed troops after promotion/peace, at exit strength and unchanged quality, with no promotion draw. `[designed]`, approved PR 1142. |
| `retreatPursuitWeights` | array of integers | Nonnegative pursuit weight per `unitTypes` entry, required with retreat losses. Approved `[designed]` LI/HI/archers/LC/HC weights 1/1/2/4/3 count live on-board winner troops only. Dormant under classical. |
| `retreatLossBase` | integer | Base loss numerator; approved `[designed]` 50 over denominator 1000 (5%). |
| `retreatLossPursuit` | integer | Pursuit coefficient; approved `[designed]` 100. Fraction adds `floor(this × weightedWinnerTroops / remnantTroops)`. |
| `retreatLossCap` | integer | Fraction numerator cap; approved `[designed]` 500 over 1000 (50%). Require `0 <= base <= cap <= denominator`. |
| `retreatLossDenominator` | integer | Positive fraction unit; approved `[designed]` 1000. Each unit independently loses `floor(troops × fraction / this)`, with no variance, minimum-one loss or rounding redistribution. Cite the PR confirmation and searched original decompile/sweep limits in `_provenance`. |
| `midBattleSave` | string | `anyTime` (default): save at any point and run half-round setup again on reload. `halfRoundStart`: save before the first battle order of a half-round and restore it exactly, keeping the counter, moves, targets and draw stream as saved. Field and clone policy are `[designed]`; cite the user's 2026-10-04 decision on issue 496 and the original's resume evidence in `_provenance`. |
| `_provenance` | object | Provenance map. |

### Siege rules

The `siege` object (`SiegeRules`): the third variant of the instant resolver. The attacker's strength is
`SiegeStrength.Attacker` (`archerStrengthMultiplier`/`powerDivisor`, at the top level below); the
defender's is `SiegeStrength.Defender`, a weighted sum of the city's loyalty, fortification and
population, then two scaling branches, in this order.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `archerStrengthMultiplier` | integer | multiplier | The besieging army's archers count `troops × this` instead of being weighted by `combatPowerWeight`; every other unit type counts troops straight. |
| `powerDivisor` | integer | divisor | Attacker power = `(total / this) × morale` — no intermediate `/100`, unlike `ArmyPower`. |
| `defenderFortificationWeight` | integer | weight | Weight of the city's finished-fortification-percent term in the defender-strength sum. |
| `defenderLoyaltyWeight` | integer | weight | Weight of the city's loyalty term in the same sum. |
| `defenderPopulationWeight` | integer | weight | Weight of the city's population-in-thousands term in the same sum. |
| `highLoyaltyThreshold` | integer | 0–100 loyalty | Above this loyalty, and only for the city's controlling nation's capital, the weighted sum is scaled up. |
| `highLoyaltyBonusNumerator` / `highLoyaltyBonusDenominator` | integer | fraction | The `×numerator/denominator` bonus applied when the capital-and-loyalty branch fires. |
| `defenderGarrisonTroopDivisor` | integer | divisor | The garrison-troops addend's divisor, added last after both scaling branches; not yet wired into `SiegeStrength.Defender` (needs per-nation recruitment-slot state the pure function does not take). |
| `defenderNonAllegiantNumerator` / `defenderNonAllegiantDenominator` | integer | fraction | The `×numerator/denominator` penalty applied when the city's owner is not its allegiance. |
| `attackerIsAllegianceDefenderReductionPercent` | integer | percent | A separate reduction applied at the siege entry point (outside `SiegeStrength`) when the attacking nation equals the city's allegiance; already applied by `InstantBattleResolver.ResolveSiege`. |
| `attritionRatioMultiplier` | integer | ratio multiplier | The besieging attacker's own casualty ratio = `clamp(defenderStrength × this / attackerStrength, attritionRatioFloor, attritionRatioCeiling)`. |
| `attritionRatioFloor` / `attritionRatioCeiling` | integer | clamp bounds | Bounds of the same clamp — a siege always costs the attacker at least the floor, whatever the odds. |
| `erosionFloorNumerator` / `erosionFloorDenominator` | integer | fraction | Per-attempt erosion's floor term: `field × numerator / denominator`, applied to loyalty, then fortification, then population, in that order, on every attempt (win or lose). |
| `erosionCeilingNumerator` / `erosionCeilingDenominator` / `erosionCeilingAddend` | integer | fraction + addend | Erosion's ceiling term: `field × numerator / denominator + addend`. A failed siege always takes this branch. |
| `populationFloorDivisor` / `populationFloorAddend` | integer | divisor + addend | Post-erosion population floor: `population = max(population, maxPopulation / divisor + addend)`, applied once after the three erosion passes. |
| `_provenance` | object | No | Provenance map. |

See `docs/investigations/siege-defender-strength.md` for the full decompilation this section summarizes.

### Loyalty rules

The `loyalty` object (`LoyaltyRules`): the single-city capture/defection loyalty-transfer clamp bounds,
and the mass-conquest transfer's own, textually different clamp bounds.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `forcedCaptureFloor` | integer | 0–100 loyalty | Lower bound of the non-allegiant forced-capture clamp: `max(this, min(forcedCaptureCap, nonAllegiantTransferBase − L′))`. |
| `forcedCaptureCap` | integer | 0–100 loyalty | Upper bound of the same clamp. |
| `defectionFloor` | integer | 0–100 loyalty | Upper bound of the non-allegiant defection clamp: `min(this, max(defectionFormulaFloor, nonAllegiantTransferBase − L))`. |
| `defectionFormulaFloor` | integer | 0–100 loyalty | Lower bound of the same clamp. |
| `allegiantRecaptureTarget` | integer | 0–100 loyalty | Upper bound of the allegiant clamp (shared by forced capture and defection): `min(this, allegiantRecaptureBase − L)`. |
| `allegiantRecaptureBase` | integer | formula base | Base of the same allegiant clamp. |
| `nonAllegiantTransferBase` | integer | formula base | Shared base of the non-allegiant clamps (also used by the conquest transfer's non-allegiant formula). |
| `tierDivisor` | integer | divisor | Unrelated to the transfer formulas: the loyalty-tier display divisor. |
| `conquestAllegiantCap` | integer | 0–100 loyalty | Mass-conquest transfer's own allegiant clamp: `min(this, conquestAllegiantBase − L)` — deliberately different from the single-city allegiant pair above. |
| `conquestAllegiantBase` | integer | formula base | Base of the same conquest-transfer allegiant clamp. |
| `conquestNonAllegiantCap` | integer | 0–100 loyalty | Mass-conquest transfer's non-allegiant clamp: `min(this, max(conquestNonAllegiantFloor, nonAllegiantTransferBase − L))`. |
| `conquestNonAllegiantFloor` | integer | 0–100 loyalty | Lower bound of the same clamp. |
| `_provenance` | object | No | Provenance map. |

`L`/`L′` above are the city's loyalty before/after any siege erosion already applied at transfer time.
`IC2.Engine.Cities.Capture.CityCaptureResolver` applies the single-city formulas;
`IC2.Engine.Cities.Capture.ConquestCascade` applies the conquest ones.

### Capture rules

The `capture` object (`CaptureRules`): city-capture economy and unity, the cascading-defection mechanic,
nation elimination, the capital-move fallback, and the quarterly rebellion check.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `captureTreasuryCreditMultiplier` | integer | multiplier | New owner's treasury credit at a forced capture: `treasury += contribution × this`. |
| `captureUnityGain` | integer | unity points | New owner's unity gain at a forced capture (clamped to `economy.unityCap`). |
| `captureUnityLoss` | integer | unity points | Old owner's unity loss at a forced capture (not floored). |
| `defectionTreasuryCreditMultiplier` | integer | multiplier | New owner's treasury credit at a defection: `treasury += contribution × this`. |
| `defectionUnityGain` | integer | unity points | New owner's unity gain at a defection (clamped to `economy.unityCap`). |
| `defectionUnityLoss` | integer | unity points | Old owner's unity loss at a defection, floored at `defectionUnityLossFloor`. |
| `defectionUnityLossFloor` | integer | unity floor | Floor `defectionUnityLoss` does not push the old owner's unity below. |
| `eliminationUnityReset` | integer | unity value | A nation's unity once its last city is gone. |
| `cascadeDistanceMax` | integer | tiles (Chebyshev) | The forced-capture cascade only considers another city within this distance of the besieging army. |
| `cascadeUnityThreshold` | integer | unity | The cascade only fires while the losing nation's own unity (read live) is below this. |
| `cascadeLoyaltyThreshold` | integer | 0–100 loyalty | The cascade only considers a candidate city whose loyalty is below this. |
| `cascadeAllegiantDefenseDivisor` | integer | divisor | A candidate city's complete defender strength is divided by this when its allegiance already matches the new owner. |
| `conquestCityCountThreshold` | integer | cities | A non-capital capture leaving the loser with fewer than this many cities conquers it outright. |
| `capitalMoveUnityThreshold` | integer | unity | When the loser's capital falls, it may attempt to move its capital only while unity is over this. |
| `capitalMoveCityCountThreshold` | integer | cities | The capital-move attempt (capital-fall case only) also requires more than this many cities. |
| `capitalMoveUnityLoss` | integer | unity points | Cost of attempting to move the capital, whether or not a destination is found. |
| `capitalMoveMinDistanceTiles` | integer | tiles (Chebyshev, strict `<`) | The capital only moves to a city strictly more than this many tiles away. |
| `capitalMoveStrengthDivisor` | integer | divisor | A candidate destination's own defender strength is divided by this, then by its distance from the fallen capital, before comparing candidates. |
| `capitalMoveNewCapitalLoyaltyGain` | integer | loyalty points | New capital's loyalty gain on a successful move, capped at `capitalMoveNewCapitalStatCap`. |
| `capitalMoveNewCapitalFortificationGain` | integer | fortification-word units | New capital's raw fortification-word gain, capped the same way (applied to the stored word, not the decoded percentage). |
| `capitalMoveNewCapitalStatCap` | integer | cap | Shared cap for the loyalty and fortification gains above. |
| `capitalMoveNewCapitalPopulationGain` | integer | population (thousands) | New capital's population gain, uncapped. |
| `capitalMoveNewCapitalMaxPopulationGain` | integer | population (thousands) | New capital's maximum-population gain, uncapped. |
| `capitalMoveNewCapitalTributeGain` | integer | tribute | New capital's tribute gain, uncapped. |
| `conquestWinnerUnityGain` | integer | unity points | Winner's unity gain on conquering a nation outright (clamped to `economy.unityCap`); far larger than a single-city `captureUnityGain`. |
| `conquestLoyaltyRandomBonusMax` | integer | exclusive upper bound | `+ Random(this)` added to every moved city's loyalty during a conquest's mass transfer, one draw per city. |
| `conquestTreasuryCreditMultiplier` | integer | multiplier | Winner's per-city treasury credit during a conquest's mass transfer. |
| `rebellionArmyDistanceMax` | integer | tiles (Chebyshev, strict `<`) | An army of a nation at war with the city's owner only qualifies for the quarterly rebellion check within this distance. |
| `rebellionNeighbourScoreDistanceWeight` | integer | weight | Rebellion candidate score: `cities(n) − this × distance(city, capital(n))`. |
| `rebellionNeighbourScoreFloor` | integer | score floor | The running best rebellion candidate score starts here before any candidate is scored. |
| `_provenance` | object | No | Provenance map. |

### Diplomacy rules

The `diplomacy` object (`DiplomacyRules`): the confirmed diplomatic state machine, its cooldowns, the
reparation formula, and (nested) the AI's own direct diplomacy gates.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `stateCodes` | object | — | The four relation codes. See "Relation state codes" below. |
| `cooldownAfterBrokenTrade` | integer | relation-column value | Relation column written when trade is broken (negative; counts up toward 0 as it thaws). |
| `cooldownAfterBrokenAlliance` | integer | relation-column value | Relation column written when an alliance is broken. |
| `cooldownAfterEndedWar` | integer | relation-column value | Relation column written when a war ends. |
| `cooldownAfterPeaceTerms` | integer | relation-column value | Relation column written to the loser's surviving trade/alliance relations by peace terms. |
| `cooldownAfterAllyPeace` | integer | relation-column value | Relation column written to an ally still at war with the other side after peace terms. |
| `thawPerQuarter` | integer | relation-column step | Every negative relation column gains this much per quarter. |
| `thawBonus` | integer | relation-column step | Extra thaw applied with probability `1/thawBonusChanceDenominator`: `min(0, v + thawBonus)`. |
| `thawBonusChanceDenominator` | integer | 1-in-this | Chance the extra thaw bonus applies. |
| `maxTradePartners` | integer | count | Maximum simultaneous trade partners a nation may have. |
| `faithfulThawColumnLimit` | integer | columns | Number of a nation's 16 relation columns the quarterly thaw loop processes when `flags.faithfulThawColumnBug` is `true` — the confirmed original bug. |
| `reparationsWealthDivisor` | integer | divisor | Reparations formula: `wealth / this + Random(wealth / this) + cityCount × reparationsPerCity`. |
| `reparationsPerCity` | integer | talents/city | Per-city term of the same formula. |
| `offerRollDenominator` | integer | 1-in-this | Chance a human-facing AI turn-start candidate becomes a pending offer at all. |
| `aiOwnDiplomacy` | object | — | The AI's own, no-consent diplomacy gates. See "AI's own diplomacy" below. |
| `_provenance` | object | No | Provenance map. |

#### Relation state codes (`diplomacy.stateCodes`)

`RelationStateCodes`: the numeric codes the relation matrix stores for each diplomatic state (no `_provenance` of its own — annotate individual entries on the parent `diplomacy._provenance` with dotted paths, e.g. `"stateCodes.war"`).

| Field | Type | Meaning |
|-------|------|---------|
| `peace` | integer | Code for the peace state. |
| `trade` | integer | Code for the trade state. |
| `alliance` | integer | Code for the alliance state. |
| `war` | integer | Code for the war state. |

#### AI's own diplomacy (`diplomacy.aiOwnDiplomacy`)

`AiOwnDiplomacyRules`: the AI's own per-turn war-targeting, alliance roll and partner search. Trade's own
cap is the parent's `maxTradePartners`, shared with the human-initiated path.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `busyMobilizationThreshold` | integer | mobilization % | An AI already at war, or mobilized over this percent, or in the last season of the year, is "busy": declares no war and makes no alliance this turn. |
| `warTargetRatioBase` | integer | ratio floor | A war-target candidate's power ratio must exceed this (the loop's own running "best" starts here). |
| `warTargetRatioMultiplier` | integer | multiplier | War-target ratio = `this × P(me) / max(1, P(k))`. |
| `warDeclareRollDenominator` | integer | 1-in-this | Given a war target, the chance the AI actually declares this turn. |
| `allianceRollDenominator` | integer | 1-in-this | Given the AI is not busy, the chance it looks for an alliance partner this turn. |
| `allianceMaxPartnerWars` | integer | wars | The alliance partner search only considers an AI with fewer than this many active wars. |
| `powerWealthDivisor` | integer | divisor | War-target power formula: `P(n) = (wealth / this) × (unity / powerUnityDivisor)`. |
| `powerUnityDivisor` | integer | divisor | The unity-term divisor of the same formula. |
| `_provenance` | object | No | Provenance map. |

### City orders rules

The `cityOrders` object (`CityOrderRules`): a generic, data-driven list of city work orders. `fortify` is
the only shipped entry, not the only possible one.

| Field | Type | Meaning |
|-------|------|---------|
| `orders` | array of `CityOrderRule` | The order table. See below. |
| `fortifyWeeklyPointCap` | integer | points, > 0 | The most points the weekly tick moves from a pending fortify order into the finished percentage in one week (the original's `min(10, ...)` step; 10 in both shipped presets). |
| `_provenance` | object | Provenance map. |

`CityOrderRule` (one entry per order type):

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `id` | string | — | Stable key, e.g. `"fortify"`. |
| `maxPercent` | integer | 0–100 | The completed value the order may not exceed. |
| `inProgressEncodingRadix` | integer | radix | Multiplier used to encode a pending order into the stored word (`value += points × radix`); also the threshold above which the word means "in progress". See "Fortification code" under World files' Cities section. |
| `costPerPointPerPopulationThousand` | integer | talents | Cost per order point, per thousand population. |
| `refusedWhileUnderSiege` | boolean | — | Whether the order may be issued for a besieged city. |
| `wipedBySiegeAttempt` | boolean | — | Whether a siege attempt clears a pending order. |
| `_provenance` | object | — | Provenance map. |

### News log rules

The `newsLog` object (`NewsLogRules`): the news log's ring-buffer geometry, slot size, and round-header season names.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `ringBufferSlots` | integer | slots | Ring buffer capacity (40 shipped); the oldest entry is shifted out once full. |
| `messageByteLength` | integer | bytes | Fixed slot size. The slot is a NUL-terminated string, so at most `this − 1` bytes of text ever reach the log. |
| `seasonNames` | array of strings | one per season | Season names for the round-tick week header, in `CalendarState.SeasonIndex` order (index 0 = Spring). |
| `_provenance` | object | No | Provenance map. |

### Map marker rules

The `mapMarkers` object (`MapMarkerRules`): size tiering for map markers. The original encodes owner and
size together in one marker code; these are the size-band thresholds a renderer turns into per-tier icons.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `armyTroopTierThresholds` | array of integers | troop counts | Ascending thresholds splitting armies into size tiers (e.g. `[25000, 50000]` — 3 tiers). |
| `fleetShipTierThresholds` | array of integers | ship counts | Same, for fleets. |
| `cityPopulationTierThresholds` | array of integers | population (thousands) | Same, for cities — **four** tiers, confirmed 2026-10-07 by `2026-10-07-city-marker-variants.md` (writer `FUN_0044a794`, thresholds 25/50/100; variant 4, the capital, is a separate key). Still ships empty in the shipped rulesets: the pack has three city tier keys against the four confirmed tiers, so filling `[25, 50, 100]` waits on the fourth key (bug [#818](https://github.com/diegoami/imperial_conquest_2/issues/818)). |
| `_provenance` | object | No | Provenance map. |

### Victory rules

The `victory` object (`VictoryRules`): which victory condition a scenario gets when it does not state one, and the hard end year.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `defaultCondition` | enum | `VictoryConditionType` | The condition a scenario gets if it omits its own `victory.type`. |
| `totalConquestRequiresEveryCity` | boolean | — | Whether `totalConquest` requires literally every city on the map (`true`, the original's own rule) rather than some other threshold. |
| `hardEndYearBc` | integer | year (BC positive) | The year the original's own end-game screen compares against; whether this is the actual turn-loop trigger or only that screen's wording is not re-checked. |
| `defaultTurnLimit` | integer or null | turns | Turn limit a scenario gets if it omits its own `turnLimit` (`null` in `classical-faithful`, since the original has no turn limit distinct from the year comparison above). |
| `_provenance` | object | No | Provenance map. |

### AI weights rules

The `ai` object (`AiWeightsRules`): the heuristic AI's scoring constants. **Every field here is
`[designed]`, and that is the expected answer** — the original's own strategic turn is decompiled
(research `2026-10-07-strategic-ai-turn.md`) but runs on fixed phases and thresholds with no scoring
block, so these constants remain the clone's own design. Every field is an integer (`int` or `long`, never a floating-point type), on
one shared scale, so the AI's determinism guarantee never depends on floating-point rounding.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `permilleScale` | integer | denominator (1000 shipped) | Fixed-point denominator every personality parameter and every scoring ratio is expressed in (parts per thousand). |
| `defaultPersonalityPermille` | integer | 0–permilleScale | Value substituted for an AI seat's absent personality parameter (the midpoint of the declared 0–1 range). |
| `maxActionsPerTurn` | integer | commands | Hard ceiling on commands one AI seat may place in one turn, checked before anything else. |
| `minimumActionScore` | long | score | A candidate must reach this score to be worth placing at all. |
| `besiegeCityBaseScore` | long | score | Base score for besieging an adjacent enemy city — the highest of the per-phase base scores. |
| `attackArmyBaseScore` | long | score | Base score for attacking an adjacent enemy army. |
| `attackFleetBaseScore` | long | score | Base score for attacking an adjacent enemy fleet. |
| `approachCityBaseScore` | long | score | Base score for marching an army at an enemy city it is not yet adjacent to. |
| `sailAtFleetBaseScore` | long | score | Base score for sailing a fleet at an enemy fleet. |
| `reinforceCityBaseScore` | long | score | Base score for marching an army at one of its own cities a hostile army stands next to. |
| `recruitBaseScore` | long | score | Base score for placing a standing-recruitment order. |
| `mobilizeReadyRecruitBaseScore` | long | score | Base score for mobilizing a fully ready recruitment slot into an army unit. |
| `fortifyBaseScore` | long | score | Base score for ordering fortification at an owned city. |
| `requiredAttackRatioAtZeroAggressionPermille` | long | 0–permilleScale | Strength ratio an attack must show at `aggression = 0`. |
| `requiredAttackRatioAtFullAggressionPermille` | long | 0–permilleScale | Strength ratio an attack must show at `aggression = 1`. |
| `maxRatioScoreContribution` | long | score | Cap on how much the strength ratio can add to an attack's score. |
| `threatenedCityBonus` | long | score | Added to the score of every action answering a threatened city. |
| `distancePenaltyPerTile` | long | score/tile | How far a score decays per tile between an army and its target. |
| `victoryProgressWeight` | long | weight | Weight victory-awareness puts on a nation's progress toward the victory condition. |
| `treasuryCommitFloorPermille` | long | 0–permilleScale | Share of the treasury an AI with `expansionDrive = 0` will commit in one turn. |
| `treasuryCommitExpansionPermille` | long | 0–permilleScale | How much more of the treasury full `expansionDrive` unlocks (added to the floor above). |
| `maxOpenRecruitmentOrdersPerCity` | integer | orders | How many standing-recruitment orders the AI leaves open at one city at a time. |
| `maxFortifyPointsPerOrder` | integer | order points | Largest fortification order the AI will place in one command. |
| `ownWarDeclarationScore` | long | score | Score for the AI's own war-declaration candidate — comfortably above every other score. |
| `ownAllianceScore` | long | score | Score for the AI's own alliance-proposal candidate. |
| `ownTradeScore` | long | score | Score for the AI's own trade-proposal candidate. |
| `ownTradeSwapScore` | long | score | Score for the AI's own trade-partner-swap candidate, slightly below `ownTradeScore`. |
| `armyTargetStrengthNumerator` | int | factor | Numerator of the army target tree's scores: `strength x N / targetStrength - distance` (`FUN_0044ece4`, `FUN_0044ee60`); 110. |
| `cityScoreRegionHalvingDenominator` | int | divisor | A target in another region loses `score / N`; 2 halves it. Needs `cityRegionById`. |
| `cityAttackDistanceThreshold` | int | tiles | The city score doubles when the defence is below the strength and the distance is below N; 7. |
| `cityAttackCapitalDefenseRatioNumerator` | int | factor | Numerator of the capital doubling test `defence x N / D < strength`; 2. |
| `cityAttackCapitalDefenseRatioDenominator` | int | divisor | Denominator D of the same test; 3. |
| `armyScoreCap` | long | score | The army score is capped at N before the weaker bonus; 1000. |
| `armyScoreWeakerWithinBonus` | long | score | Added to the army score when the enemy is weaker and within the threshold below; 1000. |
| `armyScoreWeakerDistanceThreshold` | int | tiles | The `within N` of that bonus; 7. |
| `cityScoreThreshold` | int | score | The decision's city boundary: `cityScore < N` resupplies or hires, `cityScore > N` can make the city the better buy; 100. |
| `armyScoreThreshold` | int | score | The decision's army boundary: `armyScore < N` leaves the army target; 100. |
| `demoralisedMoraleThreshold` | int | morale | An army with morale below N, no supplies and a far target is demoralised; 60. |
| `demoralisedSuppliesThreshold` | int | tons | Supplies below N count as none in the same test and in the far-city test; 1. |
| `demoralisedArmyDistanceThreshold` | int | tiles | The army target must be farther than N for the demoralised test; 8. |
| `mercenaryRunTroopsDivisor` | int | divisor | The mercenary run needs `troops / N < supplies`; 500. |
| `mercenaryRunCityDistanceFar` | int | tiles | With no supplies, a city farther than N is not attacked; 19. |
| `mercenaryRunOfferRange` | int | tiles | Faithful must consider pool offers at distance strictly `< N` from the army (`FUN_0044e84c`); 20; equal-distance ties use the first mercenary-pool slot, not city id (research `78b63aa`, #1640). Native inclusive behavior needs correction; Improved keeps its policy. |
| `defendResupplyArmyScoreThreshold` | int | score | After the mercenary run: `armyScore < N` (with the city threshold below) takes the city continuation, otherwise `armyScore >= N` chases the army; 71. T249 uses the enemy-city target in faithful classical navigation; Designed/custom worlds retain the resupply destination. |
| `defendResupplyCityScoreThreshold` | int | score | The `cityScore > N` half of the mercenary continuation test; 85. Original F31C continues toward the enemy-city scorer target, not the resupply city (research `c159c93`, #1638); T249 preserves the legacy key name and Designed/custom-world resupply behavior. |
| `resupplyStrengthTroopsDivisor` | int | divisor | The resupply scorer's strength is `troops / N`; 100. |
| `resupplyForeignSupplyMargin` | int | tons | A foreign city needs stock above `strength + N`; 80. |
| `resupplyForeignMoneyDivisor` | int | divisor | A foreign city needs the army's money above `strength / N`; 5. |
| `resupplyCapitalPenalty` | int | score | An own capital scores minus N as a resupply city; 20. |
| `resupplyForeignBonus` | int | score | A qualifying foreign city scores plus N; 20. |
| `resupplyMaxForeignDistance` | int | tiles | A best foreign city beyond N is dropped for the nearest own city; 15. |
| `garrisonFallbackCapitalDistance` | int | tiles | Under the 2026-10-31 owner policy, Faithful must choose the nearest city of any owner (first city-table record on ties) when some own army is strictly `< N` from the capital, else the capital; 10 (research `78b63aa`, #1640). Improved alone keeps #925 reachable fallback/emergency. Native inclusive/reachable Faithful behavior needs correction; keep absent-capital/null-city safety guards. |
| `faithfulThreatPerEnemyNation` | int | threat | Threat added per nation at war with the acting nation; 15000. |
| `faithfulOwnPerAlly` | int | strength | Own strength added per ally; 6000. |
| `faithfulMobilizeArmyDistanceBelow` | int | > 0; default 6 | Under original AI economy, any own army at Chebyshev distance strictly below this from any positive-troop state-24 recruit opens the initial whole-queue mobilisation gate. [code]: research 0b0b55e, 2026-10-12-g4-followups.md case D, FUN_004504f4. |
| `faithfulMobilizeReadyCountAtLeast` | int | > 0; default 4 | Alternatively, this many positive-troop state-24 recruits opens that same gate. Count once before mobilisation; it stays open while the scan advances over the compacting queue. Same pinned report/routine; plays remain Wine candidates. |
| `faithfulValueTroopsDivisor` | int | divisor | A unit's AI value is `(troops / N) x combatPowerWeight`; 100. |
| `faithfulForeignNearDistance` | int | tiles | Foreign armies within N of the capital add value over `faithfulForeignNearDivisor` to the threat; 10. |
| `faithfulForeignNearDivisor` | int | divisor | Divisor of a foreign army's value inside that radius; 4. |
| `faithfulWarNearDistance` | int | tiles | Armies at war within N of the capital add value over `faithfulWarNearDivisor` to the threat; 20. |
| `faithfulWarNearDivisor` | int | divisor | Divisor of an at-war army's value inside that radius; 2. |
| `faithfulAlliedArmyDivisor` | int | divisor | Divisor of an allied army's value in the own strength; 2. |
| `faithfulMaxOrdersPerTurn` | int | orders | The most new recruitment orders the faithful economy places in a turn; 8. |
| `faithfulMaxOrdersBelowFloor` | int | orders | The most new orders a turn once the treasury is at or below the deficit floor; 3. |
| `faithfulDeficitFloorWealthDivisor` | int | divisor | The deficit floor is `-wealth / N`; 500. |
| `faithfulCapitalArmyDistance` | int | tiles | An own army within N of the capital lets an order leave the capital; 15. |
| `faithfulCapitalQueueShareDivisor` | int | divisor | Orders leave the capital only when more than `1 / N` of all queued orders sit there; 3. |
| `faithfulTypeDrawBound` | int | bound | Exclusive bound of the order type's draw; 100. |
| `faithfulRecruitTypeBuckets` | list | buckets | The type draw's buckets in ascending order (`unitTypeId`, `upperBoundExclusive`): light infantry below 35, heavy infantry below 60, archers below 75, light cavalry below 90, heavy cavalry below 100. |
| `unitTypeId` | string | unit type id | A `faithfulRecruitTypeBuckets` row's unit type. |
| `upperBoundExclusive` | int | draw value | A `faithfulRecruitTypeBuckets` row holds draws below this and at or above the previous row's. |
| `faithfulAmountMinDivisor` | int | divisor | An order's minimum is `standardSize / N`; 3. |
| `faithfulAmountSpanNumerator` | int | numerator | The random span added to the minimum is `standardSize x N / faithfulAmountSpanDenominator`; 4. |
| `faithfulAmountSpanDenominator` | int | denominator | The denominator of that span; 5. |
| `faithfulAmountRounding` | int | troops | An order's troops are rounded down to a multiple of N, then capped at the battalion size; 100. |
| `faithfulTaxWeek` | int | week | The calendar week whose economy phase runs the tax policy; 11. |
| `faithfulTaxCutUnityBelow` | int | unity | Tax rule 1 cuts when unity is below N; 650. |
| `faithfulTaxCutTreasuryWealthDivisor` | int | divisor | Tax rule 1 also cuts when the treasury exceeds `wealth / N`; 2000. |
| `faithfulTaxCut` | int | points | Tax rule 1's cut; 6. |
| `faithfulTaxFloor` | int | percent | Tax rule 1's floor; 5. |
| `faithfulTaxRaiseTreasuryBelow` | int | talents | Tax rule 2 raises when own strength does not exceed the threat and the treasury is below N; 1000. |
| `faithfulTaxRaise` | int | points | Tax rule 2's raise; 9. |
| `faithfulTaxCeiling` | int | percent | Tax rule 2's ceiling; 40. |
| `faithfulTaxZeroUnityBelow` | int | unity | Tax rule 3 zeroes the tax, with a positive treasury, when unity is below N; 500. |
| `faithfulFleetCountBelow` | int | fleets | The AI orders a new fleet only while it counts fewer than N fleets in the whole table (all nations); 99. |
| `faithfulFleetTreasuryAbove` | int | talents | ... and only while its treasury is above N; 3000. |
| `faithfulFleetScoreLaunched` | int | score | The fleet score's term for each own launched fleet; 1. |
| `faithfulFleetScoreUnderConstruction` | int | score | The fleet score's term for each own fleet under construction (instead of the launched term); 4. |
| `faithfulFleetScoreOneCitiesAbove` | int | cities | A fleet score of 1 still orders with more than N cities; 50. |
| `faithfulFleetScoreTwoCitiesAbove` | int | cities | A fleet score of 2 still orders with more than N cities; 100. |
| `faithfulFleetShipsCityOffset` | int | ships | The new fleet has `min(cap, cities + N)` ships; N is 50. |
| `faithfulFleetShipsCap` | int | ships | The cap of the ship count above; 100. |
| `faithfulConsolidateRegularBelowNumerator` | int | fraction | A regular unit below N/D of its type's standard size is merged; N is 2. |
| `faithfulConsolidateRegularBelowDenominator` | int | fraction | The D of that fraction; 3. |
| `faithfulConsolidatePartnerBelowNumerator` | int | fraction | Its merge partner (the next same-type regular slot) is below N/D of the standard size; N is 1. |
| `faithfulConsolidatePartnerBelowDenominator` | int | fraction | The D of that fraction; 3. |
| `faithfulConsolidateMercenaryBelowNumerator` | int | fraction | A mercenary unit below N/D of the standard size is disbanded (never an army's last unit); N is 1. |
| `faithfulConsolidateMercenaryBelowDenominator` | int | fraction | The D of that fraction; 6. |
| `faithfulMergeArmiesDonorTroopsBelow` | int | troops | The AI merges an army (the donor) into a nearby own army only while the donor's total troops are strictly below N; 20000. |
| `faithfulMergeArmiesDistanceBelow` | int | tiles | ... and the partner lies at Chebyshev distance strictly below N (17 merges, 18 does not); 18. |
| `faithfulMergeArmiesExtentBelow` | int | slots | ... and the two armies' slot extents (highest slot holding troops, plus 1) sum to strictly below N; 20. |
| `faithfulMergeArmiesPartnerTroopsBelow` | int | troops | ... and the partner's own troops are strictly below N; 80000. |
| `faithfulMergeFleetsSurvivorShipsBelow` | int | ships | The AI merges a nearby own fleet into an idle fleet (the survivor) holding strictly fewer than N ships; 40. |
| `faithfulMergeFleetsDistanceBelow` | int | tiles | ... the absorbed fleet lies at Chebyshev distance strictly below N (33 merges, 34 does not); 34. |
| `faithfulMergeFleetsCombinedShipsBelow` | int | ships | ... and the two fleets' ships sum to strictly below N; 100. |
| `cityRegionById` | list | region assignments | Pins cities to region ids (`cityId`, `region`); a coordinate takes the region of the nearest pinned city. Empty in the shipped data, so the merged implementation assigns every coordinate region 0 and its penalty never fires. The original coordinate classifier is now transcribed: eight strict boxes plus a coast flag, with index -1 fallback; a nearest-city region list does not reproduce it ([evidence](investigations/original-ai-control-and-support.md#coordinate-regions-and-scorer-arithmetic)). |
| `cityId` | string | city id | A `cityRegionById` row's city. |
| `region` | int | region id | A `cityRegionById` row's region. |
| `_provenance` | object | No | Provenance map. |

### End turn warnings

The `endTurnWarnings` object (`EndTurnWarningRules`) contains the record-level values used by the
original End turn gate and warning form. The not-acted recomputation reuses the economy supply-morale
values and the fleet allowance values described by the `naval` table.

| Field | Type | Range / unit | Meaning |
|-------|------|--------------|---------|
| `armySupplyThresholdNumerator` | integer | numerator | An army warns when `this × supplyTons < totalTroops` (below 20% of its capacity). |
| `fleetSupplyShipsDivisor` | integer | divisor | A fleet warns when `supplyTons < ships / this`. |
| `repairConditionThreshold` | integer | condition % | A fleet below this condition adds its repair line only when another warning has opened the box. |
| `maximumLines` | integer | lines | Maximum warning lines shown in one End turn box; lines are not de-duplicated. |
| `_provenance` | object | — | Provenance map. |

### Flags

The `flags` object (`RulesetFlags`): the formula-variant selectors. Each one picks between the original's
confirmed behaviour and a designed alternative; the two shipped presets (`classical-faithful`, `improved`)
are just two settings of this record.

| Field | Type | Values | Meaning |
|-------|------|--------|---------|
| `diplomacyModel` | enum | `"confirmedStateMachine"`, `"confirmedStateMachineWithOpinionScore"` | Whether diplomacy is the confirmed state machine alone, or with an AI opinion-score layer on top. |
| `economyPurses` | enum | `"perUnitPurses"`, `"centralTreasury"` | Whether supply/mercenary purchases are paid from per-unit purses (original) or a central treasury. |
| `seatAsymmetry` | enum | `"faithful"`, `"normalized"` | Whether confirmed human-vs-AI rule differences are reproduced (`faithful`) or normalized to one rule for every seat. |
| `combatOnDefeat` | enum | `"destroyed"`, `"scatter"` | Whether a battle's loser is destroyed outright (original) or survives reduced and scatters (`combat.scatteredDefeat`). |
| `faithfulThawColumnBug` | boolean | — | `true` reproduces the confirmed bug where the quarterly diplomatic thaw only ever touches the first `diplomacy.faithfulThawColumnLimit` of each nation's 16 relation columns; `false` thaws every column. |
| `bugPolicySiegeRatioClamp` | enum | `"reproduce16BitClamp"`, `"clamp32Bit"` | Whether the siege attrition ratio and erosion ratio term reproduce the original's signed 16-bit wraparound (`classical-faithful`) or are computed in ordinary 32-bit arithmetic, never wrapping (`improved`). |
| `unaffordableRecruitAndFortify` | enum | `"allowDebt"`, `"refuse"` | What a standing-unit recruitment order and a city fortification order do when the treasury cannot cover the cost: `allowDebt` (`classical-faithful`) takes the full cost and lets the treasury end below zero, as the original does; `refuse` (`improved`, and the small test ruleset) rejects the order. No other order reads it. |
| `aiEconomy` | enum | `"designed"`, `"original"` | Which economy the AI seats play: `original` (`classical-faithful`) is the original's threat budget, week-11 tax and no fortifying; `designed` (`improved`, the toy ruleset) keeps the affordability-scored economy. |
| `humanMoveResupply` | enum | `"never"`, `"againstNonHostileCity"` | Whether a human army's move also resupplies it: `never` (`classical-faithful`) runs no automatic resupply on a move, as the original, where only the AI resupplies; `againstNonHostileCity` (`improved`) resupplies an army whose move ends next to a city whose owner is not at war with it, against the first such city. Only the session's `move` reads it; the AI's resupply, buying supply and the Supply army dialog do not. |
| `endTurnWarningScope` | enum | `"notActedOnly"`, `"everyUnit"` | Whether End turn checks only units whose recomputed weekly allowance is untouched (`classical-faithful`) or every own unit (`improved`). |
| `newGameTurnOrder` | enum | `"fixed"`, `"shuffle"` | Whether a New Game keeps the world's turn order (`fixed`, `improved` and the toy ruleset) or shuffles it with the original's algorithm (`shuffle`, `classical-faithful`): for each slot in order, swap it with a slot drawn from all of them. Fixed for the whole game once drawn; a resumed save never reshuffles. |
| `balanceSheetTotals` | enum | `"reconciling"`, `"original"` | How the Balance sheet totals its Expenditure column (`reconciling`: `improved` and the toy ruleset; `original`: `classical-faithful`). `original` includes the Mercenary units line in the Total, counts every owned fleet (finished or under construction) in the Fleet line, and shows the Debt limit rounded down by the `balanceSheetDebtLimit*` keys. No charge changes: only the sheet's figures. |
| `strategicStep` | enum | `"straightLine"`, `"lateralAlternatives"` | How a strategic move's single step chooses its cell (#1012). `lateralAlternatives` (`classical-faithful`, Italy) is the original's: price the line's cell and two lateral alternatives, leave the line only for a strictly cheaper one (the first on a tie), and enter the destination without the comparison. `straightLine` (`improved`, the toy ruleset) keeps the line's cells. Under both, a city, army or fleet on the line is stepped around when an alternative is open, so a move past a town never spends 0 moves. |
| `unitTableCompaction` | enum | `"inOrder"`, `"swapRemoveSweep"` | How the army and fleet tables close the gap a removed army or fleet leaves (T240, #1601; T244, #1606, which renamed it from `armyTableCompaction` and added fleets). `inOrder` (`improved`, Italy, the toy ruleset) closes it at once and keeps the survivors in order. `swapRemoveSweep` (`classical-faithful`) is the original's: a removed army or fleet leaves a dead slot at its table position and a new one is appended after every slot; when a human ends the turn and before each AI seat's turn, the sweep moves the last record into each dead slot, from the last slot down, armies first, then fleets. Only the order of armies and fleets changes. |
| `_provenance` | object | No | Provenance map. |

---

## Scenario Files

A scenario file is stored under `data/scenarios/` as a JSON file. It specifies victory conditions and player seat assignments.

### Top-level fields

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `schemaVersion` | integer | Yes | Must be `1`. |
| `id` | string | Yes | Unique scenario identifier (e.g., "toy-3city", "classical-start-270ad"). |
| `name` | string | Yes | Display name. |
| `worldId` | string | Yes | The `id` of the world this scenario uses. |
| `rulesetId` | string | Yes | The `id` of the ruleset this scenario uses. |
| `seats` | array | Yes | Array of seat assignments, one per nation in the world. See "Seats" below. |
| `victory` | object | Yes | Victory condition specification. See "Victory condition" below. |
| `turnLimit` | integer or null | No | Maximum number of turns before the game ends (null for unlimited). |
| `blindHotseat` | boolean | Yes | If true, hotseat mode does not show the map between seats (for hidden movement). |
| `randomSeed` | integer | Yes | RNG seed for reproducible games — an **unsigned 64-bit integer** (`ulong`), not a plain `int`; set to a fixed value for testing. |
| `listed` | boolean | No | Default `false`. When `true`, New Game offers the scenario as its own card (name, map, rules, goal and nation count); the two classical presets keep their own cards. Leave test and example scenarios unlisted. |
| `barbarians` | object or null | No | Absent/null preserves the existing campaign. Optional designed boundary-arrival faction configuration, described below. |
| `_provenance` | object | No | Provenance map. |

### Barbarian faction configuration

The optional `barbarians` object identifies one AI-only nation already present
in the world's roster, turn order and scenario seats. It counts toward the
16-nation budget, has no capital or recruitment queue, remains active without
cities and cannot win. Captured towns use the existing capture and supply
mechanics but cannot recruit troops or build fleets. Original SAV export
refuses this role. Its permanent hostility does not count against diplomatic
war/busy restrictions between regular nations; military hostility still counts.
See [the barbarian contract](design/barbarians.md) for the owner decisions.

| Field | Type | Default / validation |
|---|---|---|
| `nationId` | string | Required existing AI-only, capitalless nation. |
| `arrivalUnits` | unit slot array | Required nonempty regular-unit composition, using the existing unit-slot fields. Positive troops, valid unit types/quality, within `maxUnitsPerArmy`; the whole army must fit the configured transport. |
| `fleetShips` | integer | Required positive transport ship count within `joinMaxShips`; existing `transportTroopsPerShip` admission applies. |
| `armyMorale` | integer | Default 70, within the ruleset's supply-morale floor/ceiling. |
| `chancePercent` | integer | Default 25; 0–100. One shared seasonal attempt, not one roll per border tile. |
| `armyCap` | integer | Default 4, positive; carried armies count. |
| `fleetCap` | integer | Default 4, positive. A sea arrival creates one fleet carrying one army. |

These values are designed provisional tuning, not original-game behavior or
historical troop counts. Native nation metadata `isBarbarian` and
`lastBarbarianArrivalTurn` preserve faction identity and arrival cadence; both
are omitted in ordinary campaigns. Enabled scenarios attempt arrival at the
existing end-of-season callback; failed chance, full caps or no legal entry
still records that attempt, so a repeated callback or reload cannot reroll it.
Arrivals have normal full supply and zero moves, and use the existing movement
reset before acting. Sea arrivals have reciprocal army/fleet links. They issue
existing military, sailing and landing commands; they do not run the ordinary
economic/recruitment/diplomacy passes. Existing campaigns are never modified
merely by loading an old save. Italy's separately listed barbarian variant
retains the old Italy world/scenario unchanged and shares its authored terrain.

### Seats

Each seat in `seats` is an object assigning one nation to a player. **Neither `Seat` nor `AiPersonality`
carries its own `_provenance` field** — annotate an invented personality value on the scenario's own
top-level `_provenance` map instead, using a dotted path such as `"seats[carthage].personality"` (see the
convention used by `data/scenarios/example-classical-improved.json`).

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `nation` | string | Yes | Nation `id` (must be in the world's nation list). |
| `control` | enum | Yes | Control type: `"human"` or `"ai"`. |
| `personality` | object or null | No | AI personality parameters (required if `control == "ai"`). See "AI personality" below. |

### AI personality

If a nation is controlled by the AI, the `personality` object defines its behavior. Every value here is
`[designed]` — the original's AI, now decompiled (research `2026-10-07-strategic-ai-turn.md`), carries
no per-nation personality parameters at all — so a personality is never a "confirmed" claim about the original game.

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `aggression` | number | Yes | Aggression level (0–1; higher = more aggressive). |
| `expansionDrive` | number | Yes | Desire to expand territory (0–1). |
| `loyaltyToAlliances` | number | Yes | Tendency to keep alliances (0–1; higher = more loyal). |

### Victory condition

The `victory` object specifies the win condition. `type` is serialized in camelCase, exactly like every
other enum in these files.

| Field | Type | Required | Description |
|-------|------|----------|-------------|
| `type` | enum | Yes | One of exactly four `VictoryConditionType` values (`src/IC2.Engine/Model/Ruleset.cs`): `"totalConquest"` (hold every city on the map — the original's only win), `"domination"` (hold every city belonging to nations still at war with you), `"scoreAtTurnLimit"` (highest weighted score when the turn limit is reached), or `"custom"` (a goal stated by the scenario itself). There is no `"diplomaticVictory"` value. |
| `goal` | string or null | No | Custom goal text (required if `type == "custom"`, unused otherwise). |

Example:
```json
{
  "victory": {
    "type": "totalConquest",
    "goal": null
  }
}
```

---

## Examples

### Minimal world file

```json
{
  "schemaVersion": 1,
  "id": "minimal-world",
  "name": "Minimal Test World",
  "width": 10,
  "height": 10,
  "terrain": {
    "encoding": "runLength",
    "runs": [
      { "code": 2, "count": 100 }
    ],
    "data": null
  },
  "tileTypes": [
    {
      "id": "plain",
      "code": 2,
      "name": "Plain",
      "passableByArmies": true,
      "passableByFleets": false,
      "_provenance": {
        "code": "designed: example value"
      }
    }
  ],
  "nations": [
    {
      "id": "nation_a",
      "name": "Nation A",
      "colorHex": "#FF0000",
      "leaderName": "Leader A",
      "capitalCityId": "city_a",
      "treasury": 1000,
      "unity": 600,
      "wealth": 500,
      "taxBase": 100,
      "taxRatePercent": 20,
      "mobilizedPercent": 25,
      "population": 100,
      "_provenance": {
        "treasury": "designed: example value"
      }
    }
  ],
  "cities": [
    {
      "id": "city_a",
      "name": "Capital A",
      "x": 5,
      "y": 5,
      "owner": "nation_a",
      "allegiance": "nation_a",
      "loyalty": 80,
      "supplyTons": 500,
      "fortificationCode": 50,
      "populationThousands": 150,
      "maxPopulationThousands": 250,
      "tribute": 50,
      "garrison": []
    }
  ],
  "startingArmies": [],
  "startingFleets": [],
  "turnOrder": ["nation_a"],
  "_provenance": {
    "width": "designed: minimal test world"
  }
}
```

### Minimal scenario file

```json
{
  "schemaVersion": 1,
  "id": "minimal-scenario",
  "name": "Minimal Test Scenario",
  "worldId": "minimal-world",
  "rulesetId": "classical-faithful",
  "seats": [
    {
      "nation": "nation_a",
      "control": "human",
      "personality": null
    }
  ],
  "victory": {
    "type": "totalConquest",
    "goal": null
  },
  "turnLimit": 50,
  "blindHotseat": false,
  "randomSeed": 12345,
  "_provenance": {
    "turnLimit": "designed: example limit for testing"
  }
}
```

---

## Authoring Custom Rulesets

While the shipped rulesets (`classical-faithful` and `improved`) cover the game's core mechanics, a modder can create entirely custom rulesets by authoring a new `.json` file under `data/rulesets/`.

A custom ruleset file follows the exact structure of `Ruleset` in this document. **Every numeric value must carry provenance**:
- **`confirmed:`** if transcribed from a report in `docs/reports/`
- **`designed:`** if a new design choice (must state what was searched and found empty)
- **`derived:`** if computed from other confirmed data

### Example: Custom ruleset based on a shipped one

A practical approach is to copy a shipped ruleset (e.g., `classical-faithful.json`), change a few clearly-labelled values, and document each change with `_provenance`. For instance:

```json
{
  "schemaVersion": 1,
  "id": "my-custom-ruleset",
  "name": "My House Rules",
  "description": "Classical rules with house-rule modifications",
  "calendar": { /* ... copy from classical-faithful ... */ },
  "economy": {
    "taxRateDivisor": 80,
    "_provenance": {
      "taxRateDivisor": "designed: lowered from the shipped 100 so a given tax rate yields more income, making the economy tighter to balance around. Searched docs/reports/ and found no evidence the original ever used a different divisor, so this is a design choice, not a correction."
    }
    /* ... rest of economy (every other field from the copied ruleset, unchanged) ... */
  },
  /* ... other rule sections ... */
}
```

Then author a scenario referencing it:

```json
{
  "id": "my-scenario",
  "worldId": "classical-mediterranean",
  "rulesetId": "my-custom-ruleset",
  /* ... */
}
```

Load with: `IC2.Cli --scenario my-scenario`

---

## Tips for custom scenarios

1. **Keep it small for testing**: Use a small world (e.g., 10×10) for fast unit tests.
2. **Always include provenance**: Even for toy values, document where they came from.
3. **Test your scenario**: Load it with `IC2.Cli --scenario <id>` and run a few turns to ensure all references resolve.
4. **Use realistic values when possible**: Draw from the research reports in `docs/reports/` or the shipped `classical-mediterranean` world.
5. **Reserve nation IDs carefully**: Use lowercase, hyphen-separated names (e.g., `northern-league`, `southern-league`).

---

## Schema versions

This document describes schema version `1`. If the schema changes in the future, old files will declare an older version number.
