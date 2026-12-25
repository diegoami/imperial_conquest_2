#:project ../src/IC2.Data/IC2.Data.csproj
#:project ../src/IC2.Engine/IC2.Engine.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true

// T29: one-shot, re-runnable export of the shipped classical-mediterranean world, the
// classical-faithful ruleset, and the scenario that starts the original game on that world.
//
// This is the ONLY step in the whole build that reads the user's original game files
// (docs/task-catalogue.md, "T29 Export the shipped classical-mediterranean world and ruleset").
// Every later build, test and play session uses the three committed JSON files this script
// writes, never the original DAT again.
//
// Usage:
//   dotnet run scripts/export-classical-world.cs [path-to-assets.local.ini [output-root]]
// With no argument, it looks for assets.local.ini at the repository root (this file's parent
// directory). The four files go to <output-root>/data, by default the repository itself; the tests name
// a scratch folder, so that nothing that reads the live data meanwhile finds a file missing or half
// written. The DAT itself is never committed; only the JSON this script writes is.
//
// Re-running this script against the same DAT must produce byte-identical output
// (docs/task-catalogue.md T29 DoD 5, the same pattern as T11's asset generator). Every value
// below is either read straight from the DAT through IC2.Data's parsers (T30), transcribed from
// the T04 fixtures corpus (tests/fixtures/corpus.json), or an explicitly [designed] placeholder
// with its own _provenance note — nothing is invented, and nothing is hand-edited into the
// committed JSON afterwards. If a mismatch is ever found in the committed files, the fix is a
// change to this script followed by a re-run, never a direct edit to the JSON
// (docs/task-catalogue.md T29 Hazards).

using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using IC2.Data;
using IC2.Engine.Model;
using IC2.Engine.Serialization;

// ============================================================================================
// Bug #795 R2: a small, DAT-free probe so the regression test can drive AnnotateProvenance
// directly on toy inputs (tests/IC2.Engine.Tests/Export/ProvenanceCitationTests.cs) instead of
// only inspecting the committed output. It runs before anything reads the original game files and
// prints one JSON object of key -> resulting provenance string. Usage:
//   dotnet run scripts/export-classical-world.cs -- --provenance-probe <cases.json>
// where <cases.json> is { "<key>": { "existing": "...", "suffix": " T04 fixtures corpus id: '...'." } }.
// This does not change the export itself: the shipped files are still produced only by the normal
// run below, and nothing here is written.
// ============================================================================================
if (args.Length == 2 && string.Equals(args[0], "--provenance-probe", StringComparison.Ordinal))
{
    var probeCases = JsonNode.Parse(File.ReadAllText(args[1]))!.AsObject();
    var probeResults = new JsonObject();
    foreach (var (probeKey, probeSpec) in probeCases)
    {
        var probeParent = new JsonObject();
        var probeExisting = probeSpec!["existing"]!.GetValue<string>();
        if (!string.IsNullOrEmpty(probeExisting))
            probeParent["_provenance"] = new JsonObject { [probeKey] = probeExisting };
        AnnotateProvenance(probeParent, probeKey, probeSpec["suffix"]!.GetValue<string>());
        probeResults[probeKey] = ((JsonObject)probeParent["_provenance"]!)[probeKey]!.GetValue<string>();
    }

    Console.WriteLine(probeResults.ToJsonString());
    return;
}

var scriptDir = AppContext.BaseDirectory; // not reliable for file-based apps; use source path instead
var repoRoot = Path.GetFullPath(Path.Combine(FindThisFileDirectory(), ".."));

var iniPath = args.Length > 0 ? args[0] : Path.Combine(repoRoot, "assets.local.ini");
var outputRoot = args.Length > 1 ? Path.GetFullPath(args[1]) : repoRoot;
Console.WriteLine($"Repository root: {repoRoot}");
Console.WriteLine($"assets.local.ini: {iniPath}");

var settings = AssetSettings.Load(iniPath);
var datBytes = File.ReadAllBytes(settings.DatPath);
Console.WriteLine($"Read DAT: {settings.DatPath} ({datBytes.Length} bytes)");

// ============================================================================================
// 1. Parse the DAT through IC2.Data's own parsers (T30). No byte-level parsing happens here:
//    every field below comes from a public IC2.Data type, so a DAT-layout correction only ever
//    needs a change there, never here.
// ============================================================================================
var prefix = WorldPrefix.Parse(datBytes);
var nationTable = SaveNationTable.Parse(datBytes);
var armyTable = SaveArmyTable.Parse(datBytes);
var fleetTable = SaveFleetTable.Parse(datBytes);
// T75: the starting relation matrix (nationTable.Nations[i].Relations) and the news seed both come
// from this same T73 parse -- SaveNewsLog.Parse for the seed, never typed by hand.
var newsLog = SaveNewsLog.Parse(datBytes);
// T146: the leader-name pool (16 x 12 x 26 bytes at DAT 0x2089A), straight through IC2.Data's own
// DatLeaderPool parse -- never typed by hand, the same rule every other DAT-sourced value here follows.
var leaderPool = DatLeaderPool.Parse(datBytes);

// ---- DoD 1: cross-check against IC2.Data's own parse, never re-derived independently -------
// WorldPrefix.Parse and SaveNationTable.Parse are exactly "T30's DAT nation-table parse" the
// task entry names; NationCatalog is the cross-check, not the source of record. The Detect/Parse
// chain already refuses to load a differently-ordered or differently-named table (SaveNationTable
// .ParseDat throws if a name disagrees with NationCatalog), so this loop is a second, explicit,
// non-tautological check over the exported values themselves, not a repeat of the parser's own
// internal guard.
if (prefix.Cities.Count != WorldPrefix.CityCount)
    throw new InvalidOperationException($"Expected {WorldPrefix.CityCount} cities; DAT parse gave {prefix.Cities.Count}.");
if (WorldPrefix.MapWidth != 320 || WorldPrefix.MapHeight != 140)
    throw new InvalidOperationException("The confirmed 320x140 map size has changed in IC2.Data; T29 must be re-checked against the investigation before re-running.");
if (nationTable.Nations.Count != 16)
    throw new InvalidOperationException($"Expected 16 nations; DAT parse gave {nationTable.Nations.Count}.");
for (ushort i = 0; i < nationTable.Nations.Count; i++)
{
    var expected = NationCatalog.Name(i);
    var actual = nationTable.Nations[i].Name;
    if (!string.Equals(expected, actual, StringComparison.Ordinal))
    {
        throw new InvalidOperationException(
            $"Nation {i}: DAT parse gives '{actual}' but NationCatalog gives '{expected}'. " +
            "Per T29's hazard, this is an escalation, not a fallback to NationCatalog's list.");
    }
}
Console.WriteLine($"DoD 1 cross-check OK: {prefix.Cities.Count} cities, {nationTable.Nations.Count} nations, {WorldPrefix.MapWidth}x{WorldPrefix.MapHeight} map, names match NationCatalog in order.");

// T146: the pool's own shape, checked before it is written out -- one 12-name list per DAT nation,
// each name non-empty, so a DatLeaderPool that silently parsed the wrong stride cannot ship a world.
if (leaderPool.Pools.Count != nationTable.Nations.Count)
    throw new InvalidOperationException(
        $"Expected {nationTable.Nations.Count} leader pools; DatLeaderPool gave {leaderPool.Pools.Count}.");
for (var i = 0; i < leaderPool.Pools.Count; i++)
{
    if (leaderPool[i].Count != DatLeaderPool.NamesPerNation)
        throw new InvalidOperationException($"Nation {i} ({nationTable.Nations[i].Name}) has {leaderPool[i].Count} leader names, not {DatLeaderPool.NamesPerNation}.");
    if (leaderPool[i].Any(string.IsNullOrWhiteSpace))
        throw new InvalidOperationException($"Nation {i} ({nationTable.Nations[i].Name}) has an empty leader name.");
}
Console.WriteLine($"T146 leader pool: {leaderPool.Pools.Count} nations x 12 names from DAT 0x2089A.");

// ============================================================================================
// 2. Ids. Deterministic, derived only from DAT content (never a random or ordering-dependent
//    choice), so a re-run assigns exactly the same ids.
// ============================================================================================
string Slug(string name)
{
    var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
    var s = new string(chars);
    while (s.Contains("--")) s = s.Replace("--", "-");
    return s.Trim('-');
}

var nationIds = nationTable.Nations.Select(n => Slug(n.Name)).ToArray();
if (nationIds.Distinct(StringComparer.Ordinal).Count() != nationIds.Length)
    throw new InvalidOperationException("Two nations produced the same slug id.");

// City ids: slug the name, disambiguating a repeated slug with a stable numeric suffix in city
// table order (the DAT's own order, so a re-run always assigns the same suffix).
var cityIds = new string[prefix.Cities.Count];
var slugCounts = new Dictionary<string, int>(StringComparer.Ordinal);
for (var i = 0; i < prefix.Cities.Count; i++)
{
    var baseSlug = Slug(prefix.Cities[i].Name);
    var count = slugCounts.GetValueOrDefault(baseSlug, 0) + 1;
    slugCounts[baseSlug] = count;
    cityIds[i] = count == 1 ? baseSlug : $"{baseSlug}-{count}";
}
if (cityIds.Distinct(StringComparer.Ordinal).Count() != cityIds.Length)
    throw new InvalidOperationException("Two cities produced the same id after disambiguation.");

string NationId(ushort code) => nationIds[code];
string CityId(int index) => cityIds[index];

// ============================================================================================
// 3. Terrain grid: row-major cell codes, recovered from the DAT's map array.
//
//    The raw map array doubles as a render buffer: at a city or a launched unit's own tile it
//    stores that entity's marker code (confirmed empirically below), not the terrain underneath.
//    An army or fleet record carries its own "covered cell" word precisely so the original can
//    restore the terrain when the unit leaves (ArmyRecord.CoveredCell's own doc comment;
//    docs/investigations/dat-file-layout.md). This script uses that field to recover true terrain
//    at every starting army's and fleet's tile.
//
//    A city has no such restore field: nothing in the 34-byte city record
//    (docs/investigations/dat-file-layout.md) stores a pre-city terrain code, and a city's tile
//    is permanently overwritten by its own marker in the shipped DAT. [designed]: searched
//    CityRecord's own fields and dat-file-layout.md's field table for a stored terrain-under-city
//    value and found none, so every city tile defaults to "plain" (code 2) — the commonest, and
//    cheapest, terrain in the confirmed move-cost table. This is a known, bounded gap (334 of
//    44,800 cells, 0.75%) that the export cannot close from the DAT alone.
// ============================================================================================
const int PlainTerrainCode = 2;

var armyPositions = armyTable.Armies.ToDictionary(a => ((int)a.X, (int)a.Y), a => (int)a.CoveredCell);
var fleetPositions = new Dictionary<(int, int), int>();
foreach (var f in fleetTable.Fleets)
{
    var covered = f.RawByteAt(24) | (f.RawByteAt(25) << 8);
    fleetPositions[((int)f.X, (int)f.Y)] = covered;
}
var cityPositions = new HashSet<(int, int)>(prefix.Cities.Select(c => ((int)c.X, (int)c.Y)));

// Sanity: DoD 7's army/fleet tiles must not double as a city tile (would make "restore from
// CoveredCell" and "default city terrain" disagree about the same cell). Confirmed empirically
// disjoint for the shipped DAT; guarded here so a different DAT fails loudly instead of silently
// picking one value over the other.
foreach (var pos in armyPositions.Keys)
    if (cityPositions.Contains(pos))
        throw new InvalidOperationException($"Army at {pos} sits on a city tile; terrain recovery is ambiguous.");
foreach (var pos in fleetPositions.Keys)
    if (cityPositions.Contains(pos))
        throw new InvalidOperationException($"Fleet at {pos} sits on a city tile; terrain recovery is ambiguous.");

var cellCodes = new ushort[WorldPrefix.MapWidth * WorldPrefix.MapHeight]; // row-major: index = y*width + x
var recoveredCount = 0;
var cityDefaultedCount = 0;
for (var y = 0; y < WorldPrefix.MapHeight; y++)
{
    for (var x = 0; x < WorldPrefix.MapWidth; x++)
    {
        var raw = prefix.CellAt(x, y);
        ushort resolved;
        if (armyPositions.TryGetValue((x, y), out var armyCovered))
        {
            resolved = (ushort)armyCovered;
            recoveredCount++;
        }
        else if (fleetPositions.TryGetValue((x, y), out var fleetCovered))
        {
            resolved = (ushort)fleetCovered;
            recoveredCount++;
        }
        else if (cityPositions.Contains((x, y)))
        {
            resolved = PlainTerrainCode;
            cityDefaultedCount++;
        }
        else
        {
            resolved = raw;
        }

        if (resolved > 11)
            throw new InvalidOperationException($"Resolved terrain code {resolved} at ({x},{y}) is outside the confirmed 0..11 terrain table.");

        cellCodes[(y * WorldPrefix.MapWidth) + x] = resolved;
    }
}
Console.WriteLine($"Terrain: {recoveredCount} cells recovered from a unit's own CoveredCell, {cityDefaultedCount} city cells defaulted to plain [designed].");

var terrainBytes = new byte[cellCodes.Length * 2];
for (var i = 0; i < cellCodes.Length; i++)
    BinaryPrimitives.WriteUInt16LittleEndian(terrainBytes.AsSpan(i * 2, 2), cellCodes[i]);

// Kept as an ordinary inline-Data grid for the rest of this script: GameDataValidation.Validate
// below and GameStateFactory.CreateInitial both call TerrainGrid.Decode directly on this in-memory
// value, before anything is written to disk, so there is no sidecar file yet to resolve one from.
// Step 11 below is what actually splits this into the shipped world.json + sidecar pair (T62).
var terrainGrid = new TerrainGrid(TerrainEncoding.Base64, Runs: null, Data: Convert.ToBase64String(terrainBytes));

// ============================================================================================
// 4. Tile types: the confirmed 12-entry terrain table (DAT offset 0x1F622), the same one
//    data/worlds/toy-3city.json already ships — this table is a property of the game, not of any
//    one world, so it is transcribed here rather than re-derived.
// ============================================================================================
var tileTypes = ValueList.Of(
    TileType("sea_calm", 0, "Sea", passableByArmies: false, passableByFleets: true,
        "confirmed: terrain-move-cost-table-in-dat.md -- cell code 0, named 'Sea' in the DAT terrain table at 0x1F622; corpus id terrain.moveCost.code0."),
    TileType("sea_rough", 1, "Sea", passableByArmies: false, passableByFleets: true,
        "confirmed: terrain-move-cost-table-in-dat.md -- cell code 1, a second 'Sea' entry distinguished only by its higher move cost; corpus id terrain.moveCost.code1."),
    TileType("plain", 2, "Plain", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code2."),
    TileType("desert", 3, "Desert", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code3."),
    TileType("forest", 4, "Forest", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code4."),
    TileType("mountains", 5, "Mountains", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code5."),
    TileType("river_1", 6, "River", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md -- six distinct river codes, 6..11, all named 'River'; corpus id terrain.moveCost.code6."),
    TileType("river_2", 7, "River", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code7."),
    TileType("river_3", 8, "River", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code8."),
    TileType("river_4", 9, "River", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code9."),
    TileType("river_5", 10, "River", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code10."),
    TileType("river_6", 11, "River", passableByArmies: true, passableByFleets: false,
        "confirmed: terrain-move-cost-table-in-dat.md; corpus id terrain.moveCost.code11."));

static TileType TileType(string id, int code, string name, bool passableByArmies, bool passableByFleets, string note) =>
    new(id, code, name, passableByArmies, passableByFleets,
        ProvenanceMap.Of(("code", note)));

// ============================================================================================
// 5. Nations. Every numeric field is the DAT nation record, taken straight from
//    SaveNationTable.Parse (T30) -- DoD 9's tax base is exported as stored, never recomputed.
//    T146: the leader-name POOL is world data and comes straight from DatLeaderPool.Parse (DAT
//    0x2089A, 16 x 12 x 26); each nation's leaderName is its pool's index-0 name. The human-player
//    flag remains New Game state, not world data.
// ============================================================================================
// The original's own marker colours (T97, superseding T49's designed palette): every city, army and
// fleet marker is a square filled with the owner's *background* colour, with the glyph drawn on it in
// the owner's *foreground* colour -- 2026-09-29-nation-marker-colours.md, read from the user's
// 2026-09-29 screenshot strip and cross-checked against the pre-T94 research inspector's OwnerColor
// table. Applied verbatim in NationCatalog order (0 Rome … 15 Thracia). Two backgrounds are shared on
// purpose (red: Carthage/Media; navy: Ptolemaic/Illyria) and told apart by their foreground, so the
// backgrounds are deliberately NOT pairwise distinct.
var palette = new[]
{
    "#800080", "#FF0000", "#808000", "#000080", "#FFFFFF", "#00FF00", "#800000", "#00FFFF",
    "#FFFF00", "#000080", "#008000", "#008080", "#0000FF", "#FF00FF", "#FF0000", "#808080",
};
var glyphPalette = new[]
{
    "#0000FF", "#FFFFFF", "#800000", "#FF00FF", "#0000FF", "#008080", "#00FFFF", "#FF00FF",
    "#FF0000", "#808000", "#FFFF00", "#0000FF", "#00FFFF", "#FF0000", "#800080", "#000000",
};
if (palette.Length != 16 || glyphPalette.Length != 16)
    throw new InvalidOperationException("Nation colour palettes must each have 16 entries.");
if (palette.Zip(glyphPalette).Distinct().Count() != 16)
    throw new InvalidOperationException("Two nations share the same (background, foreground) pair.");

// ---- T122: the nation battle-icon colours ----
// FUN_0044A6C8 substitutes a tactical-battle icon's purple / white / blue with the nation record's
// +0x424 / +0x428 / +0x42C (2026-10-04-decompiled-tactical-battle-rules.md §10). The SAV holds those
// three words in a 12-byte block between its own recruitment queue (+0x2E4..+0x424) and wealth
// (+0x430); the DAT has no such block (its queue +0x2C9..+0x409 runs straight into wealth), and no
// nation's triple occurs anywhere in the DAT's raw bytes (T122 review B3). Saves of separate campaigns
// agree on the same triple per nation. So the values come from the start save the T04 fixtures name,
// resolved through the same documented search order every other corpus fixture uses (the three plain
// save folders, then releases/<tag>/). The per-nation provenance note records both facts.
const string startSaveName = "1_rome_270_winter_11.sav";
var startSaveNations = SaveNationTable.Parse(File.ReadAllBytes(ResolveStartSave(settings, startSaveName)));

// T161: each nation's starting recruitment queue, read straight from the DAT's nation record
// (+0x2C9, 40 slots x 8 bytes, words state/type/troops/city) through IC2.Data's own
// SaveRecruitmentTable.Parse. Its emptiness test is "troops == 0" (the parse skips such a slot), and the
// slots keep the DAT's slot order. The type code is the DAT's unit order, the city index goes through the
// same CityId mapping the cities use, and the state word is carried as the readiness counter.
string[] recruitmentUnitTypeIds = ["light_infantry", "heavy_infantry", "archers", "light_cavalry", "heavy_cavalry"];
var recruitmentTable = SaveRecruitmentTable.Parse(datBytes);
ValueList<RecruitmentSlot> NationRecruitmentSlots(int nationCode) => ValueList.Of(recruitmentTable.Entries
    .Where(e => e.NationCode == nationCode)
    .OrderBy(e => e.Slot)
    .Select(e => new RecruitmentSlot(
        TargetCityId: CityId(e.CityIndex),
        UnitTypeId: recruitmentUnitTypeIds[e.TypeCode],
        Troops: e.Troops,
        StateCode: e.StateCode))
    .ToArray());

var nationDefs = new NationDefinition[16];
for (var i = 0; i < 16; i++)
{
    var n = nationTable.Nations[i];
    var population = 0;
    for (var ci = 0; ci < prefix.Cities.Count; ci++)
        if (prefix.Cities[ci].OwnerCode == n.Code)
            population += prefix.Cities[ci].PopulationThousands;

    string? capitalId = n.CapitalCityIndex == SaveNationTable.NoCapitalSentinel
        ? null
        : CityId(n.CapitalCityIndex);

    var battleColors = startSaveNations.Nations[i].BattleColors
        ?? throw new InvalidOperationException(
            $"T122: start save '{startSaveName}' nation {i} ({startSaveNations.Nations[i].Name}) carries no +0x424/+0x428/+0x42C battle colours.");
    if (battleColors.Count != 3)
        throw new InvalidOperationException(
            $"T122: start save '{startSaveName}' nation {i} has {battleColors.Count} battle colours, not 3.");
    var battleColorsHex = ValueList.Of(battleColors
        .Select(c => $"#{c & 0xFF:X2}{(c >> 8) & 0xFF:X2}{(c >> 16) & 0xFF:X2}")
        .ToArray());

    // T146: this nation's own 12-name pool, in the DAT's pool order (DatLeaderPool is indexed by the
    // same DAT nation order the nation table uses). leaderName is its index-0 name -- the name a state
    // carries before any New Game draw (GameStateFactory.CreateInitial and OriginalSaveImporter's own
    // fallback). The index-0 convention is [designed]: the cited documents pin the pool and the draw,
    // not which name a state holds before it, so the provenance below tags the choice designed even
    // though the name's text is DAT-confirmed. The full list is exported as leaderNames for the New
    // Game and fall draws.
    var leaderNames = leaderPool[i];
    nationDefs[i] = new NationDefinition(
        Id: nationIds[i],
        Name: n.Name,
        ColorHex: palette[i],
        GlyphColorHex: glyphPalette[i],
        LeaderName: leaderNames[0],
        CapitalCityId: capitalId,
        Treasury: n.Treasury,
        Unity: n.UnityValue,
        Wealth: n.Wealth,
        TaxBase: n.TaxBase,
        TaxRatePercent: n.TaxRatePercent,
        MobilizedPercent: n.MobilizedPercent,
        Population: population,
        BattleColorsHex: battleColorsHex,
        LeaderNames: ValueList.Of(leaderNames.ToArray()),
        RecruitmentSlots: NationRecruitmentSlots(i),
        Provenance: ProvenanceMap.Of(
            ("name", "confirmed: T30's DAT nation-table parse (IC2.Data.SaveNationTable.Parse), DAT 0x1B100; cross-checked against NationCatalog -- docs/investigations/dat-file-layout.md."),
            ("colorHex", "confirmed: 2026-09-29-nation-marker-colours.md -- the report's background-square colour for this nation (read from the user's 2026-09-29 screenshot strip, cross-checked against the pre-T94 research inspector's OwnerColor table); replaces T49's designed palette."),
            ("battleColorsHex", "confirmed: 2026-10-04-decompiled-tactical-battle-rules.md §10 -- FUN_0044A6C8 substitutes a battle icon's purple 0x800080, white and blue with the nation record's +0x424, +0x428 and +0x42C. The SAV holds the three words in a 12-byte block between its recruitment queue (+0x2E4..+0x424) and wealth (+0x430); the DAT has no such block (its queue +0x2C9..+0x409 runs straight into wealth), and no nation's triple occurs anywhere in the DAT's bytes, so the values are read from the +0x424/+0x428/+0x42C words of the start save 1_rome_270_winter_11.sav."),
            ("glyphColorHex", "confirmed: 2026-09-29-nation-marker-colours.md -- the report's foreground glyph colour for this nation, the first record of it."),
            ("leaderName", "designed: the nation's own leader-name pool's index-0 entry. The name's text is confirmed at DAT 0x2089A (16 x 12 x 26 bytes) through IC2.Data.DatLeaderPool.Parse -- docs/investigations/dat-file-layout.md, 'leader-name pool, 16 x 12 x 26 bytes'; 2026-10-03-new-game-turn-order-shuffle.md (research 871ca91) and decompiled-new-game-mercenary-fill.md pin the offset. Which name a state carries before the New Game draw is not in any source: those documents describe the pool and the draw, not a pre-draw convention; this index-0 choice is this task's own (the name GameStateFactory.CreateInitial and OriginalSaveImporter fall back on), so the choice is tagged [designed] while the name's text stays DAT-confirmed."),
            ("leaderNames", "confirmed: the nation's 12-candidate leader-name pool in DAT order, DAT 0x2089A, through IC2.Data.DatLeaderPool.Parse -- docs/investigations/dat-file-layout.md's read-order row and FUN_00448aa4's strcpy(record + 0x0b, leaderPool + i * 0x1a). 2026-10-03-new-game-turn-order-shuffle.md (research 871ca91) replays the pool against the saved leaders, and decompiled-new-game-mercenary-fill.md pins the offset by the loader's sequential reads (0x1FCD6 + 0xBC4 + 0x1380 + 0x988 = 0x225A2)."),
            ("capitalCityId", "confirmed: DAT nation record capital-city-index field (+0x415), T30's parse."),
            ("treasury", "confirmed: DAT nation record +0x40d, T30's parse."),
            ("unity", "confirmed: DAT nation record +0x411, T30's parse."),
            ("wealth", "confirmed: DAT nation record +0x409, T30's parse -- nation-tax-base-and-city-economy-fields.md."),
            ("taxBase", "confirmed: DAT nation record +0x41b, exported as stored, not recomputed -- nation-tax-base-and-city-economy-fields.md, docs/task-catalogue.md T29 DoD 9."),
            ("taxRatePercent", "confirmed: DAT nation record +0x419, T30's parse."),
            ("mobilizedPercent", "confirmed: DAT nation record +0x413, T30's parse."),
            ("population", "derived: not itself a DAT nation-record field; summed from this nation's own cities' populationThousands (WorldPrefix.Parse), consistent with the score formula's use of a nation-level population figure (corpus id diplomacy.scoreFormula)."),
            ("recruitmentSlots", "confirmed: 2026-09-29-new-game-recruitment-queues-come-from-the-dat.md -- a new game copies the DAT nation record's recruitment block as it is (three headless new games in Wine, every nation's slots identical to its DAT record). DAT nation record +0x2C9 (IC2.Data.DatLayout.NationRecruitmentOffset), 40 slots of 8 bytes, words state/type/troops/city, through IC2.Data.SaveRecruitmentTable.Parse; a slot with troops 0 is empty and not exported, the rest keep the DAT's slot order. State is the readiness counter, type 0-4 is light_infantry, heavy_infantry, archers, light_cavalry, heavy_cavalry, and the city index maps to a city id as the cities do.")));
}

// ============================================================================================
// 6. Cities.
// ============================================================================================
var cityDefs = new CityDefinition[prefix.Cities.Count];
for (var i = 0; i < prefix.Cities.Count; i++)
{
    var c = prefix.Cities[i];
    cityDefs[i] = new CityDefinition(
        Id: CityId(i),
        Name: c.Name,
        X: c.X,
        Y: c.Y,
        Owner: NationId(c.OwnerCode),
        Allegiance: NationId(c.AllegianceCode),
        Loyalty: c.LoyaltyValue,
        SupplyTons: c.Supplies,
        FortificationCode: c.FortificationPercent,
        PopulationThousands: c.PopulationThousands,
        MaxPopulationThousands: c.ReferencePopulationThousands,
        Tribute: c.TributeTalents,
        Garrison: ValueList<UnitSlot>.Empty,
        Provenance: ProvenanceMap.Of(
            ("garrison", "confirmed absence: the DAT's 34-byte city record (docs/investigations/dat-file-layout.md) has no unit-slot data; every city record field is accounted for by name/x/y/owner/allegiance/loyalty/supplies/fortification/population/referencePopulation/tribute.")));
}

// ============================================================================================
// 7. Starting armies and fleets -- DoD 7: taken from T30's parse, unit slots included, never
//    re-derived.
// ============================================================================================
var startingArmies = new StartingArmy[armyTable.Armies.Count];
for (var i = 0; i < armyTable.Armies.Count; i++)
{
    var a = armyTable.Armies[i];
    var units = a.Units.Select(u => new UnitSlot(
        MercenaryLabel: u.MercenaryLabel,
        UnitTypeId: UnitTypeIdFor(u.TypeCode),
        Troops: u.Troops,
        Quality: u.QualityCode,
        Name: u.Name)).ToArray();

    startingArmies[i] = new StartingArmy(
        Id: $"army-{a.Index}",
        Nation: NationId(a.OwnerCode),
        X: a.X,
        Y: a.Y,
        Morale: a.Morale,
        Money: a.Money,
        SupplyTons: a.Supplies,
        Moves: a.Moves,
        Units: ValueList.Of(units),
        Provenance: ProvenanceMap.Of(
            ("_group", "confirmed: T30's DAT army-table parse (IC2.Data.SaveArmyTable.Parse), DAT 0x18A5C, record " + a.Index + ".")));
}

var startingFleets = new StartingFleet[fleetTable.Fleets.Count];
for (var i = 0; i < fleetTable.Fleets.Count; i++)
{
    var f = fleetTable.Fleets[i];
    startingFleets[i] = new StartingFleet(
        Id: $"fleet-{f.Index}",
        Nation: NationId(f.OwnerCode),
        X: f.X,
        Y: f.Y,
        Ships: f.ShipCount,
        ConditionPercent: f.ConditionPercent ?? throw new InvalidOperationException($"Fleet {f.Index} is not launched in the shipped DAT."),
        Money: f.Money,
        SupplyTons: f.Supplies,
        Moves: f.Moves,
        Provenance: ProvenanceMap.Of(
            ("_group", "confirmed: T30's DAT fleet-table parse (IC2.Data.SaveFleetTable.Parse), DAT 0x1B0CC, record " + f.Index + ".")));
}

static string UnitTypeIdFor(ushort typeCode) => typeCode switch
{
    0 => "light_infantry",
    1 => "heavy_infantry",
    2 => "archers",
    3 => "light_cavalry",
    4 => "heavy_cavalry",
    _ => throw new InvalidOperationException($"Unknown unit type code {typeCode}."),
};

// ============================================================================================
// 7b. Starting relations and the news seed (T75) -- both straight through T73's IC2.Data parse,
//     never typed by hand. nationTable.Nations[i].Relations is already validated symmetric with a
//     zero diagonal by SaveNationTable.Parse itself; newsLog.Slots[0..26] are the DAT's own 27
//     scripted history lines, kept byte-for-byte (no trim, no re-render through the news writer --
//     T75 Hazards: slots 12 and 25 are a single space, and "270 BC" carries a space the engine's
//     own header format does not).
// ============================================================================================
var startingRelations = new DiplomaticRelations(
    NationIds: ValueList.Of(nationIds),
    Matrix: ValueList.Of(nationTable.Nations
        .Select(n => ValueList.Of(n.Relations.Select(v => (int)v).ToArray()))
        .ToArray()));

var startingNews = new NewsLog(
    MostRecentSlot: 26,
    Slots: ValueList.Of(newsLog.Slots.Take(27).Select(text => new NewsEntry(text)).ToArray()));

// ============================================================================================
// 7c. The neighbour mask (T85, correction for #385; T86 moved it onto NationRecord.NeighbourMask
//     itself -- see that field's own remarks) -- straight through IC2.Data's own DAT parse, never
//     derived or typed by hand. One entry per nation, in DAT nation-table order (nationIds' own
//     order); each entry's own neighbour list is bit order (ascending nation code), matching
//     World.StartingNeighbours' own doc comment.
// ============================================================================================
var startingNeighbours = ValueList.Of(nationTable.Nations
    .Select(n =>
    {
        var mask = n.NeighbourMask;
        var neighbourIds = new List<string>();
        for (var bit = 0; bit < nationIds.Length; bit++)
        {
            if ((mask & (1 << bit)) != 0)
                neighbourIds.Add(nationIds[bit]);
        }
        return new NationNeighbours(nationIds[n.Code], ValueList.Of(neighbourIds.ToArray()));
    })
    .ToArray());

// ============================================================================================
// 7d. The mercenary template table (T56, bug #457) -- 201 records at DAT 0x1FCD6, the first 201 of
//     the 251 x 12-byte block the loader reads into 0x0049D0A4 (the other 50 are the live pool slots,
//     shipped empty as (0,0,0,0,-1,0)), plus the 52 Label names at 0x1F8C6, 20-byte NUL-terminated
//     (decompiled-new-game-mercenary-fill.md §4). Parsed here with BinaryPrimitives rather than
//     through an IC2.Data parser: this task's Owns grants only remarks in SaveMercenaryTable.cs /
//     DatLayout.cs, not a new parser there, so the byte-level read lives in this script, the one file
//     this task owns outright. Every offset below is [confirmed] by that report's
//     count-backwards pin (0x1FCD6 + 0xBC4 + 0x1380 + 0x988 = 0x225A2, the DAT's length).
// ============================================================================================
const int MercenaryNamesOffset = 0x1F8C6;
const int MercenaryNamesCount = 52;
const int MercenaryNameRecordLength = 20;
const int MercenaryBlockOffset = 0x1FCD6;
const int MercenaryTemplateCount = 201;
const int MercenaryRecordLength = 12;

var mercenaryNames = new string[MercenaryNamesCount];
for (var i = 0; i < MercenaryNamesCount; i++)
{
    var at = MercenaryNamesOffset + i * MercenaryNameRecordLength;
    var nul = Array.IndexOf(datBytes, (byte)0, at, MercenaryNameRecordLength);
    if (nul < 0)
        throw new InvalidOperationException($"Mercenary Label name {i} at DAT 0x{at:X} has no NUL inside its 20-byte record.");
    mercenaryNames[i] = System.Text.Encoding.ASCII.GetString(datBytes, at, nul - at);
    if (mercenaryNames[i].Length == 0)
        throw new InvalidOperationException($"Mercenary Label name {i} at DAT 0x{at:X} is empty.");
}

var mercenaryTemplates = new MercenaryTemplate[MercenaryTemplateCount];
var templateCityTiles = new HashSet<(int X, int Y)>();
for (var i = 0; i < MercenaryTemplateCount; i++)
{
    var at = MercenaryBlockOffset + i * MercenaryRecordLength;
    int ReadWord(int o) => BinaryPrimitives.ReadInt16LittleEndian(datBytes.AsSpan(at + o, 2));
    var x = ReadWord(0);
    var y = ReadWord(2);
    var label = ReadWord(4);
    var typeCode = ReadWord(6);
    var troopsBase = ReadWord(8);
    var qualityBase = ReadWord(10);

    if (label < 1 || label >= MercenaryNamesCount)
        throw new InvalidOperationException($"Mercenary template {i} carries Label {label}, outside the 1..{MercenaryNamesCount - 1} range of the 52-name table.");
    if (typeCode is < 0 or > 4)
        throw new InvalidOperationException($"Mercenary template {i} carries unit type code {typeCode}, outside 0..4.");
    if (troopsBase < 400 || troopsBase > 7000)
        throw new InvalidOperationException($"Mercenary template {i} carries troops base {troopsBase}, outside the report's 400..7,000 range.");
    if (qualityBase is < 5 or > 9)
        throw new InvalidOperationException($"Mercenary template {i} carries quality base {qualityBase}, outside 5..9.");

    mercenaryTemplates[i] = new MercenaryTemplate(
        X: x,
        Y: y,
        Label: label,
        UnitTypeId: UnitTypeIdFor((ushort)typeCode),
        TroopsBase: troopsBase,
        QualityBase: qualityBase);
    templateCityTiles.Add((x, y));
}

// Every template's (x, y) is a city tile, and four (x, y, Label, type) keys appear twice -- both
// [confirmed: DAT] by the report's own sweep. Checked here so a wrong offset cannot ship as a
// plausible-looking table of countryside coordinates.
var cityTiles = new HashSet<(int X, int Y)>(prefix.Cities.Select(c => ((int)c.X, (int)c.Y)));
if (!templateCityTiles.IsSubsetOf(cityTiles))
    throw new InvalidOperationException("Not every mercenary template (x, y) is a city tile -- the mercenary block offset must be wrong.");
var duplicateKeys = mercenaryTemplates
    .GroupBy(t => (t.X, t.Y, t.Label, t.UnitTypeId))
    .Where(g => g.Count() > 1)
    .ToList();
if (duplicateKeys.Count != 4)
    throw new InvalidOperationException($"Expected exactly 4 duplicated (x, y, Label, type) keys in the template table (report: 4); found {duplicateKeys.Count}.");
for (var i = MercenaryTemplateCount; i < MercenaryTemplateCount + 50; i++)
{
    var at = MercenaryBlockOffset + i * MercenaryRecordLength;
    var live = new int[6];
    for (var w = 0; w < 6; w++)
        live[w] = BinaryPrimitives.ReadInt16LittleEndian(datBytes.AsSpan(at + w * 2, 2));
    if (live[0] != 0 || live[1] != 0 || live[2] != 0 || live[3] != 0 || live[4] != -1 || live[5] != 0)
        throw new InvalidOperationException($"DAT live pool slot {i - MercenaryTemplateCount} is not the shipped (0,0,0,0,-1,0) empty record.");
}
Console.WriteLine($"Mercenary template table: {MercenaryTemplateCount} templates from DAT 0x{MercenaryBlockOffset:X}, all {templateCityTiles.Count} city tiles valid, 4 duplicated keys, {MercenaryNamesCount} Label names from DAT 0x{MercenaryNamesOffset:X}.");

// ============================================================================================
// 7b. The 20 weather centres (T81, bug #339): FUN_004481a0 reads 0x50 bytes into DAT_00479540, at DAT
//     0x1F876 -- the gap between the terrain/static tables and the mercenary name table at 0x1F8C6:
//     20 records of two signed 16-bit little-endian words (x, y). decompiled-map-code1-overlay.md §1
//     [confirmed: DAT bytes]; the SAV does not store them. The weekly overlay rolls around each, in order.
// ============================================================================================
const int WeatherCentreCount = 20;
const int WeatherCentreOffset = 0x1F876;
const int WeatherCentreRecordLength = 4;
const int WeatherCentreMapEdgeMargin = 10;

var weatherCentres = new WeatherCentre[WeatherCentreCount];
for (var i = 0; i < WeatherCentreCount; i++)
{
    var at = WeatherCentreOffset + i * WeatherCentreRecordLength;
    var x = BinaryPrimitives.ReadInt16LittleEndian(datBytes.AsSpan(at, 2));
    var y = BinaryPrimitives.ReadInt16LittleEndian(datBytes.AsSpan(at + 2, 2));
    // The report: all 20 lie at least 10 from every map edge, so the unclamped clear box never leaves the grid.
    if (x < WeatherCentreMapEdgeMargin || y < WeatherCentreMapEdgeMargin
        || x >= WorldPrefix.MapWidth - WeatherCentreMapEdgeMargin || y >= WorldPrefix.MapHeight - WeatherCentreMapEdgeMargin)
        throw new InvalidOperationException($"Weather centre {i} at DAT 0x{at:X} reads ({x}, {y}), within {WeatherCentreMapEdgeMargin} of the map edge -- the offset must be wrong.");
    weatherCentres[i] = new WeatherCentre(x, y);
}
Console.WriteLine($"Weather centres: {WeatherCentreCount} from DAT 0x{WeatherCentreOffset:X}, first ({weatherCentres[0].X}, {weatherCentres[0].Y}), last ({weatherCentres[^1].X}, {weatherCentres[^1].Y}).");

// ============================================================================================
// 8. Assemble the World. TurnOrder is the DAT's own nation-table order: the original shuffles it
//    at New Game (FUN_00448aa4), which this export does not reproduce -- [designed] default.
// ============================================================================================
var world = new World(
    SchemaVersion: GameDataSchema.CurrentVersion,
    Id: "classical-mediterranean",
    Name: "Classical Mediterranean",
    Width: WorldPrefix.MapWidth,
    Height: WorldPrefix.MapHeight,
    Terrain: terrainGrid,
    TileTypes: tileTypes,
    Nations: ValueList.Of(nationDefs),
    Cities: ValueList.Of(cityDefs),
    StartingArmies: ValueList.Of(startingArmies),
    StartingFleets: ValueList.Of(startingFleets),
    TurnOrder: ValueList.Of(nationIds),
    StartingRelations: startingRelations,
    StartingNews: startingNews,
    StartingNeighbours: startingNeighbours,
    MercenaryTemplates: ValueList.Of(mercenaryTemplates),
    WeatherCentres: ValueList.Of(weatherCentres),
    Provenance: ProvenanceMap.Of(
        ("width", "confirmed: WorldPrefix.MapWidth, T30's DAT parse -- 320x140, docs/investigations/dat-file-layout.md."),
        ("height", "confirmed: WorldPrefix.MapHeight, T30's DAT parse."),
        ("terrain", "confirmed for 44,466 of 44,800 cells: WorldPrefix.Parse's row-major decode of DAT bytes 0x0..0x15DFF, converted from the parser's x-major indexing to the schema's row-major one. The 15 starting-army and 2 starting-fleet tiles are restored from each unit's own CoveredCell field (docs/investigations/dat-file-layout.md) rather than the raw map array, which stores that unit's own rendering marker at its tile, not the terrain under it. The 334 city tiles are [designed] defaults (see tileTypes.plain's use below) -- no DAT field records the terrain a city overwrote."),
        ("tileTypes", "confirmed: the same 12-entry terrain table data/worlds/toy-3city.json ships, DAT offset 0x1F622 -- terrain-move-cost-table-in-dat.md."),
        ("nations", "confirmed: T30's DAT nation-table parse, DAT 0x1B100, cross-checked field-for-field against NationCatalog's ordered name list (16/16 match) -- docs/investigations/dat-file-layout.md, docs/task-catalogue.md T29 DoD 1."),
        ("cities", "confirmed: WorldPrefix.Parse's city table, DAT 0x15E00, 334 records -- docs/investigations/dat-file-layout.md."),
        ("startingArmies", "confirmed: T30's DAT army-table parse, DAT 0x18A5C, 15 fixed records, no count word -- docs/investigations/dat-file-layout.md, docs/task-catalogue.md T29 DoD 7."),
        ("startingFleets", "confirmed: T30's DAT fleet-table parse, DAT 0x1B0CC, 2 fixed records, no count word -- docs/investigations/dat-file-layout.md, docs/task-catalogue.md T29 DoD 7."),
        ("turnOrder", "designed: the DAT's own nation-table order (0..15), used as a default. TPremierForm_NewGame's FUN_00448aa4 shuffles the 16-entry turn order at New Game -- docs/investigations/dat-file-layout.md -- which this export does not reproduce; not DAT-derived play state."),
        ("startingRelations", "confirmed: T73's DAT nation-table parse (IC2.Data.SaveNationTable.Parse's Relations field), DAT nation record +0x0B, 16x16 shorts -- decompiled-diplomacy-peace-terms-and-instant-battles.md's 2026-09-24 addition, \"the starting matrix\": symmetric, zero diagonal, 5 wars, 13 trades, 4 alliances, no cooldowns."),
        ("startingNews", "confirmed: T73's DAT news-seed parse (IC2.Data.SaveNewsLog.Parse), the DAT's last 2,440 bytes -- news-log-format-and-messages.md §Q1: slots 0-26 are the scripted 272-271 BC history, kept byte-for-byte verbatim (no trim, no re-render), with the newest index set to 26 exactly as FUN_00448AA4 sets it at New Game."),
        ("startingNeighbours", "confirmed: T85's DAT nation-table parse (IC2.Data.NationRecord.NeighbourMask field), DAT nation record +0x2B (IC2.Data.DatLayout.NationNeighbourOffset), 16 words -- dat-neighbour-mask.md §2, \"The mask in the DAT\": symmetric, no self bit, 24 pairs across all 16 rows, matching all 101 local saves. Replaces the geometric derivation NeighbourGeography used before this field existed (dat-neighbour-mask.md §6/§7); that derivation reproduces all 24 of these pairs but adds 6 more (Rome-Greece, Thracia-Bithynia, Thracia-Seleucid, Seleucid-Macedonia, Seleucid-Greece, Ptolemaic-Greece) that this field does not carry."),
        ("mercenaryTemplates", "confirmed: T56's read of the DAT's fixed mercenary template table (decompiled-new-game-mercenary-fill.md §4): 201 records of six signed 16-bit little-endian words at DAT 0x1FCD6 (the first 201 of the 251-record block the loader reads into 0x0049D0A4; records 201-250 are the 50 live pool slots, checked here to ship as the empty (0,0,0,0,-1,0)), in DAT order and keyed by index -- four (x, y, Label, type) keys appear twice, and template 200 (Vologesias, light cavalry) is data the restock's Random(200) draw never selects but is carried anyway so the indices match. Every (x, y) is checked to be a city tile. The 52 Label names the Label field indexes live at DAT 0x1F8C6, 20-byte NUL-terminated: " + string.Join("; ", mercenaryNames.Select((n, i) => $"{i}={n}")) + ". The names are recorded here rather than as world data: Label round-trips as a number, and this model deliberately carries no display string for it."),
        ("weatherCentres", "confirmed: FUN_004481a0 reads the 20 centres of the weekly rough-sea overlay into DAT_00479540 from DAT 0x1F876, 20 records of two signed 16-bit little-endian words (x, y), in DAT order, which is the weekly roll's draw order -- decompiled-map-code1-overlay.md §1 (research 0d2674c). The saved game does not store them. The export checks that all 20 lie at least 10 tiles from every map edge, as the report states.")));

Console.WriteLine($"World assembled: {world.Nations.Count} nations, {world.Cities.Count} cities, {world.StartingArmies.Count} armies, {world.StartingFleets.Count} fleets.");

GameDataValidation.Validate("classical-mediterranean.json (in-memory)", world);
Console.WriteLine("World passes GameDataValidation.");

// ============================================================================================
// 9. Ruleset. Built from the toy ruleset's own already-reviewed confirmed constants (the same
//    game, so the same numbers), re-annotated so that every field this script can positively
//    match against a T04 fixtures-corpus id (tests/fixtures/corpus.json) cites that id, verified
//    against the corpus's own value where the corpus entry is itself numeric/boolean.
//    docs/task-catalogue.md T29 DoD 3: no value invented here that is not already in the corpus.
// ============================================================================================
var toyRulesetPath = Path.Combine(repoRoot, "data", "rulesets", "toy-ruleset.json");
var toyRulesetJson = File.ReadAllText(toyRulesetPath);
// T177: toy economy includes the five faithfulFleet support fields and their field-specific
// provenance, plus legacy army/designed-fleet autoResupply qualifications; preserve all when cloning.
var rulesetNode = JsonNode.Parse(toyRulesetJson, new JsonNodeOptions { PropertyNameCaseInsensitive = false })!.AsObject();

var corpusPath = Path.Combine(repoRoot, "tests", "fixtures", "corpus.json");
var corpusNode = JsonNode.Parse(File.ReadAllText(corpusPath))!.AsObject();
var corpusById = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
foreach (var entry in corpusNode["entries"]!.AsArray())
{
    var id = entry!["id"]!.GetValue<string>();
    corpusById[id] = entry["value"];
}

var mismatches = new List<string>();
var annotated = 0;
foreach (var (dotPath, corpusId) in RulesetCorpusMap.Entries)
{
    if (!corpusById.TryGetValue(corpusId, out var corpusValue))
        throw new InvalidOperationException($"Corpus id '{corpusId}' (mapped from '{dotPath}') is not in tests/fixtures/corpus.json.");

    // typeEffectiveness[row][col] and seasonValues[i] are raw scalar array elements (not an
    // object's named property), so NavigateToLeaf's "path ends in an array index" guard -- which
    // exists to force exactly this kind of path to a special case, the same way it already does
    // for terrain.moveCosts[i] and diplomacy.stateCodes -- would reject them. Index the array
    // directly instead; parentObj/leafKey are left unset and unused for these two prefixes, since
    // their annotation (below) targets the containing object, not the array element.
    JsonObject? parentObj;
    string? leafKey;
    JsonNode? leafValue;
    if (dotPath.StartsWith("combat.detailedResolver.typeEffectiveness.", StringComparison.Ordinal))
    {
        var idx = dotPath.Split('.');
        var row = int.Parse(idx[3]);
        var col = int.Parse(idx[4]);
        leafValue = rulesetNode["combat"]!["detailedResolver"]!["typeEffectiveness"]!.AsArray()[row]!.AsArray()[col];
        (parentObj, leafKey) = (null, null);
    }
    else if (dotPath.StartsWith("economy.supplyConsumption.seasonValues.", StringComparison.Ordinal))
    {
        var index = int.Parse(dotPath.Split('.')[3]);
        leafValue = rulesetNode["economy"]!["supplyConsumption"]!["seasonValues"]!.AsArray()[index];
        (parentObj, leafKey) = (null, null);
    }
    else
    {
        (parentObj, leafKey, leafValue) = NavigateToLeaf(rulesetNode, dotPath);
    }

    if (corpusValue is JsonValue cv && cv.TryGetValue<long>(out var corpusLong) &&
        leafValue is JsonValue lv && lv.TryGetValue<long>(out var leafLong))
    {
        if (corpusLong != leafLong)
            mismatches.Add($"{dotPath} = {leafLong} but corpus '{corpusId}' = {corpusLong}");
    }
    else if (corpusValue is JsonValue cvb && cvb.TryGetValue<bool>(out var corpusBool) &&
             leafValue is JsonValue lvb && lvb.TryGetValue<bool>(out var leafBool))
    {
        if (corpusBool != leafBool)
            mismatches.Add($"{dotPath} = {leafBool} but corpus '{corpusId}' = {corpusBool}");
    }
    // A non-scalar corpus entry (a formula string) documents the field without a numeric
    // cross-check; still cited below, just not diffed.

    // TerrainMoveCost (terrain.moveCosts[i]) carries no "_provenance" field of its own -- the
    // schema puts terrain provenance on the containing "terrain" object instead, keyed by a
    // bracketed path (mirroring how a hand-authored file would cite it; see toy-3city.json's own
    // convention of a bracketed key for a provenance note about one array element).
    if (dotPath.StartsWith("terrain.moveCosts.", StringComparison.Ordinal) && dotPath.EndsWith(".moveCost", StringComparison.Ordinal))
    {
        var index = dotPath.Split('.')[2];
        var terrainObj = rulesetNode["terrain"]!.AsObject();
        AnnotateProvenance(terrainObj, $"moveCosts[{index}].moveCost", $" T04 fixtures corpus id: '{corpusId}'.");
    }
    else if (dotPath.StartsWith("diplomacy.stateCodes.", StringComparison.Ordinal))
    {
        // RelationStateCodes (diplomacy.stateCodes) carries no "_provenance" field of its own --
        // same reasoning as terrain.moveCosts above.
        var suffix = dotPath["diplomacy.stateCodes.".Length..];
        var diplomacyObj = rulesetNode["diplomacy"]!.AsObject();
        AnnotateProvenance(diplomacyObj, $"stateCodes.{suffix}", $" T04 fixtures corpus id: '{corpusId}'.");
    }
    else if (dotPath.StartsWith("combat.detailedResolver.typeEffectiveness.", StringComparison.Ordinal))
    {
        // Same reasoning as terrain.moveCosts[i] above: the array element is a raw number with no
        // "_provenance" field of its own, so the citation lives on detailedResolver, bracketed by
        // [row][col] (#236 N1).
        var idx = dotPath.Split('.');
        var detailedResolverObj = rulesetNode["combat"]!["detailedResolver"]!.AsObject();
        AnnotateProvenance(detailedResolverObj, $"typeEffectiveness[{idx[3]}][{idx[4]}]", $" T04 fixtures corpus id: '{corpusId}'.");
    }
    else if (dotPath.StartsWith("economy.supplyConsumption.seasonValues.", StringComparison.Ordinal))
    {
        // Same reasoning again: seasonValues[i] is a raw number, cited on the containing object (#236 N1).
        var index = dotPath.Split('.')[3];
        var supplyConsumptionObj = rulesetNode["economy"]!["supplyConsumption"]!.AsObject();
        AnnotateProvenance(supplyConsumptionObj, $"seasonValues[{index}]", $" T04 fixtures corpus id: '{corpusId}'.");
    }
    else
    {
        AnnotateProvenance(parentObj!, leafKey!, $" T04 fixtures corpus id: '{corpusId}'.");
    }

    annotated++;
}

if (mismatches.Count > 0)
{
    throw new InvalidOperationException(
        "The following fields disagree with their mapped T04 fixtures-corpus entry -- fix RulesetCorpusMap or the ruleset, never the committed JSON by hand:\n  " +
        string.Join("\n  ", mismatches));
}
Console.WriteLine($"Ruleset: {annotated} field(s) cross-checked and annotated against the T04 fixtures corpus (of {RulesetCorpusMap.Entries.Length} mapped; not every ruleset constant has a distinct corpus id -- see the script's own report).");

rulesetNode["id"] = "classical-faithful";
rulesetNode["name"] = "Classical, faithful";
rulesetNode["description"] =
    "The shipped, historically-faithful preset: task T29's export of the classical-mediterranean " +
    "ruleset. Most confirmed constants start from toy-ruleset.json; later evidence-backed faithful " +
    "corrections are applied here, then checked against reports in the research repository and " +
    "cross-checked here against the T04 fixtures corpus (tests/fixtures/corpus.json) wherever the " +
    "corpus gives that constant its own id. Its flags reproduce the original faithfully; the " +
    "'improved' preset (task T36) keeps its explicit designed differences.";

// T213: Research PR69 corrected the original's resupply-city choice, not the separate
// automatic-transfer capacity. The toy/improved preset keeps its designed selector constants.
rulesetNode["ai"]!["resupplyStrengthTroopsDivisor"] = 1000;
var faithfulAiProvenance = (JsonObject)rulesetNode["ai"]!["_provenance"]!;
faithfulAiProvenance["resupplyStrengthTroopsDivisor"] =
    "confirmed: 2026-10-24-strategic-fidelity-pilot171.md, Research PR69 — FUN_0044e670 uses floor(troops / 1000) for city-choice stock eligibility; automatic transfer capacity separately uses /100.";
faithfulAiProvenance["resupplyCapitalPenalty"] =
    "confirmed: 2026-10-24-strategic-fidelity-pilot171.md, Research PR69 — original FUN_0044e670 minimizes adjusted distance after subtracting 20 for an own capital; the faithful maximized negative-distance scorer adds this value. The field name predates the correction.";
faithfulAiProvenance["resupplyForeignBonus"] =
    "confirmed: 2026-10-24-strategic-fidelity-pilot171.md, Research PR69 — original FUN_0044e670 adds 20 to a foreign city's distance cost; the faithful maximized negative-distance scorer subtracts this value. Foreign preference was source-backed but not independently isolated by the pilot's six own-city controls.";
faithfulAiProvenance["cityScoreRegionHalvingDenominator"] =
    "confirmed: 2026-10-24-city-army-selection187.md, Research PR75 — original EB9C halves the city score when the actor and city have different geographic region/coordinate-side pairs; faithful classical AI reads the interpreted static navigation table, while designed mode retains cityRegionById.";
faithfulAiProvenance["cityRegionById"] =
    "[designed]: empty for the shipped world. Faithful classical AI now uses the original static geographic boxes and coordinate-side splits for city-score halving; this list remains the designed/Improved scorer's configurable region map.";
faithfulAiProvenance["armyScoreThreshold"] =
    "confirmed: 2026-10-24-city-army-selection187.md, Research PR75 — original F31C treats an army score of exactly 100 as weak (signed JLE); faithful classical AI uses <= at this boundary while designed/Improved retains <. The numeric threshold remains 100.";
faithfulAiProvenance["cityScoreThreshold"] =
    "confirmed: 2026-10-24-city-army-selection187.md, Research PR75 — original F31C treats a city score of exactly 100 as out of reach (signed JLE), but its separate better-city predicate stays strictly >100. Faithful classical AI applies those distinct comparisons; designed/Improved retains its prior strict weak check.";

// ---- Bug #549, T115: the one flag whose value differs between toy-ruleset.json and this file. The
// toy ruleset is "refuse" (the CLI demo's orders must stay refused rather than put its only human seat
// into debt), classical-faithful is "allowDebt", so the exporter owns this value and its note exactly
// as it owns id/name/description above, and never copies the toy's.
rulesetNode["flags"]!["unaffordableRecruitAndFortify"] = "allowDebt";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["unaffordableRecruitAndFortify"] =
    "bug #549, T115, user's decision of 2026-10-01 (PR #550 comment): the original checks no balance for a " +
    "recruitment (TArmyRecruits.RecruitUnit 0x454E78, 2026-09-29-which-cities-may-recruit-and-troop-amounts.md §2) " +
    "or a fortification (the Fortify dialog's OK 0x4407E4, 2026-09-29-fortification-orders-cost-rate-and-the-100-bug.md §1) " +
    "[derived: decompiled], so classical-faithful allows the debt (allowDebt) and improved refuses an order the " +
    "treasury cannot cover (refuse). Only these two orders read this flag.";

// ---- Bug #756, T144: the toy ruleset keeps "againstNonHostileCity" (the CLI's and the tests' ruleset),
// classical-faithful is "never", so the exporter owns this value and its note and never copies the toy's.
rulesetNode["flags"]!["humanMoveResupply"] = "never";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["humanMoveResupply"] =
    "bug #756, the user's decision of 2026-10-05 (comment on #756), research report 2026-10-05-army-purse-writes-and-the-1000-cap.md 'Reachability of row 10' (research 9ae8924, provisional): in the original only the AI resupplies an army (FUN_0044F6D8 is called by the AI's per-army pass FUN_0044E41C and by the walk's tail FUN_0044D734, which a human click on a city marker never reaches) [derived: code]. classical-faithful runs no automatic resupply on a human army's move (never); improved keeps it against the first non-hostile adjacent city (againstNonHostileCity) [designed: a convenience, T23 Done-when 2]. Only GameSession's move reads this flag; the AI's resupply pass, buying supply and the Supply army dialog do not.";

// ---- T119 (#602): the toy ruleset keeps the world's order ("fixed"); classical-faithful shuffles it at New
// Game with the original's algorithm ("shuffle"), so the exporter owns this value and its note.
rulesetNode["flags"]!["newGameTurnOrder"] = "shuffle";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["newGameTurnOrder"] =
    "T119 (#602), the user's decision of 2026-10-02 (PR #601): classical-faithful shuffles the turn order at New Game with the original's algorithm (FUN_00448AA4, 16 draws of Random(16), each swapping its slot with the drawn one; not Fisher-Yates) [confirmed: code, 2026-10-03-new-game-turn-order-shuffle.md, research 871ca91]; the generator is the clone's own [designed: algorithm parity, not seed-for-seed parity]. improved keeps the world's fixed order. The research supports the algorithm only; searched design-audit.md, docs/game-design.md and the shuffle report for a preset policy or stream name and found none, so the policy rests on the user's decisions of 2026-10-02/03 (stream name new-game.turn-order is designed).";

// ---- T167 (#1043, bug #1038): the toy ruleset keeps the reconciling Balance sheet ("reconciling");
// classical-faithful plays the original's ("original"), so the exporter owns this value and its note.
rulesetNode["flags"]!["balanceSheetTotals"] = "original";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["balanceSheetTotals"] =
    "T167 (#1043, bug #1038), the user's decision of 2026-10-12 (PR #1041, question 3), research 89c37ff, 2026-10-11-g1-original-checks.md G2 [confirmed: Wine + code], TBalanceSheet_PaintBalance: the original's Balance sheet totals its Expenditure column including the Mercenary units line (55516, 55534), counts every owned fleet, finished or under construction, in its Fleet line (55471-55480), and shows the Debt limit rounded down (55541-55556; economy.balanceSheetDebtLimit* keys). classical-faithful plays that sheet (original); the other shipped rulesets keep the Total that reconciles with the quarter's treasury change (reconciling). No charge changes: only the sheet's figures.";

// ---- #1012: the toy ruleset keeps the straight line for terrain ("straightLine"); classical-faithful plays
// the original's lateral step ("lateralAlternatives"), so the exporter owns this value and its note.
rulesetNode["flags"]!["strategicStep"] = "lateralAlternatives";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["strategicStep"] =
    "#1012, confirmed, partial: source, bounded original-x86 controls and legacy Wine endpoints (2026-10-21-strategic-lateral-steps-and-callers.md, research f698190): each step prices the line's cell and two lateral alternatives (FUN_0044D420), leaves the line only for a strictly cheaper one, the first winning a tie, and enters the destination without the comparison; a city, army or fleet costs the blocked 10 (FUN_0044D31C), so the step goes around it. classical-faithful plays that step (lateralAlternatives); the other shipped rulesets keep the straight line for terrain but still step around a marker (straightLine), the user's decisions of 2026-10-12 and 2026-10-21.";

// ---- T240 (#1601), T244 (#1606): the toy ruleset closes the army and fleet tables at once ("inOrder");
// classical-faithful keeps the original's dead slots until the sweep ("swapRemoveSweep"), so the exporter owns this
// value and its note.
rulesetNode["flags"]!["unitTableCompaction"] = "swapRemoveSweep";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["unitTableCompaction"] =
    "T240 (#1601) and T244 (#1606), the owner's decisions of 2026-10-30, 2026-10-30-army-table-order-after-deaths117.md (research 325c94c, corrected version and addendum 4) and 2026-10-30-all-ashore-army-order1439.md (research 150d95d) [confirmed: code; the #232 campaigns and later runs]: the original leaves a dead army or fleet record in its slot, marked dead, and appends a new one after every slot, dead or alive; the sweep FUN_0044adb0 walks the army table from the last index down (FUN_0044abe0) and then, in the same call, the fleet table (FUN_0044ad7c), swap-removing each dead slot: the last record moves into it. The sweep runs at the start of FUN_00451fdc, when a human ends the turn, and before each AI seat. For armies, survivors kept their order in only 4 of 43 death turns and the sweep reproduces 42 of the 43; for fleets, 0 of 31 fleet-loss End turns kept their order and swap-remove reproduces 31 of 31. classical-faithful plays both tables this way (swapRemoveSweep); the other shipped rulesets close the gap at once and keep the survivors in order (inOrder). Only the order of armies and fleets changes. Renamed from armyTableCompaction by T244, values unchanged.";

// ---- T157 (#926): the toy ruleset keeps the designed AI economy ("designed"); classical-faithful plays the
// original's ("original"), so the exporter owns this value and its note and never copies the toy's.
rulesetNode["flags"]!["aiEconomy"] = "original";
((JsonObject)rulesetNode["flags"]!["_provenance"]!)["aiEconomy"] =
    "T157 (#926), the user's decisions of 2026-10-01 on 515 and 2026-10-09 on 910: the AI's economy is the original's (2026-10-07-strategic-ai-turn.md sections 2.1-2.3 [confirmed: decompile]): a threat budget, the week-11 tax policy, and no fortification orders. improved keeps the designed economy. Read only by the AI's economy phase.";

// ---- T163 (#1008): the city marker's four population tiers. The toy ruleset carries the same value; the
// exporter owns it explicitly so a re-run states it here rather than relying on the copy.
rulesetNode["mapMarkers"]!["cityPopulationTierThresholds"] = new JsonArray(25, 50, 100);
((JsonObject)rulesetNode["mapMarkers"]!["_provenance"]!)["cityPopulationTierThresholds"] =
    "confirmed: 2026-10-07-city-marker-variants.md [confirmed: decompile + saves] (rivers-and-map-markers.md 'City and unit overlays': map code = 20 + owner code + 16 x variant, 334/334 cities in the checked save). FUN_0044a794 writes variants 0-3 as population tiers on the city's population in thousands: under 25, 25-49, 50-99, 100 or more, so the thresholds are [25, 50, 100] and the comparison is 'under'; variant 4 is the national capital, written by the capital-relocation and rebirth paths, so a capital draws its own marker at any population. The pack carries four town keys (city.tier1-4) plus city.capital, so all five variants are drawn. DELIBERATE DIFFERENCE [designed], the user's decision of 2026-10-11 on bug #818: the original refreshes a town's tier only when the town changes owner, so it goes stale as the town grows; the clone recomputes the tier from the town's current population every time it is drawn (live tiers).";

// ---- Review round 1 B1, corrected by round 2 R1-B1: _provenance.id is the one provenance key
// that describes the file itself -- what ruleset this is and why it exists -- so, unlike every
// other provenance string, it genuinely cannot be written preset-neutrally: toy-ruleset.json's own
// id note correctly says "this is not one of the two shipped presets", which is true of
// toy-ruleset.json and false of classical-faithful.json. Rather than word around that, this is the
// rule's one stated exception: the exporter owns _provenance.id explicitly, exactly as it already
// owns id/name/description above, so the toy ruleset's identity note is never copied at all.
//
// R1-B1: round 1's first replacement text said this file is exported "directly from the original
// DAT", which is false -- only the WORLD (section 8 above) reads the DAT. The ruleset (section 9)
// loads toy-ruleset.json whole (every value, confirmed and designed alike) and cross-checks it
// against the T04 fixtures corpus wherever the corpus has a matching id; it never reads the DAT at
// all. The text below says that instead, matching what "description" (just above) already says.
// Naming toy-ruleset.json here is correct, not a #299 violation: this is the one key whose job is
// to describe the file's own nature, so FindToyProvenanceMentions below skips it (see that
// function's own remarks).
//
// R2-N2: round 2's text narrowed this to "toy-ruleset.json's own confirmed constants", which reads
// as though every value is confirmed and every value is cross-checked. Neither is true: the
// exporter copies toy-ruleset.json's designed placeholders too (see the RulesetCorpusMap remarks
// below -- ~94 of ~360 leaves have no corpus id at all), and only cross-checks the ones
// RulesetCorpusMap maps to an id. Reworded to say both plainly.
const string classicalFaithfulIdProvenance =
    "One of the two shipped presets (docs/game-design.md §'Two shipped presets'). Generated by " +
    "task T29's exporter from toy-ruleset.json (confirmed and designed values alike; see " +
    "'description' above) and cross-checked here against the T04 fixtures corpus wherever the " +
    "corpus has a matching id; not the small, hand-authored ruleset kept for unit tests to load.";
((JsonObject)rulesetNode["_provenance"]!)["id"] = classicalFaithfulIdProvenance;

// ---- #299 guard: THE RULE (stated once here; tests/IC2.Engine.Tests/Export/NoToyProvenanceWordingTests.cs
// repeats it verbatim in its own doc comment -- keep the two in sync) -- a "_provenance" string
// never describes the file it sits in, with exactly one exception: "_provenance.id", which is
// explicitly owned by the exporter above (the same way id/name/description are), precisely
// because describing the file it's in is that key's entire job. Naming a preset ("classical-faithful"
// or "improved") is fine as long as the statement is true of that flag's value in EITHER file --
// five notes do this today (flags._provenance.{combatOnDefeat,faithfulThawColumnBug},
// combat.scatteredDefeat._provenance.survivorCasualtyNumerator, victory._provenance.{defaultCondition,defaultTurnLimit})
// -- what the rule forbids is a claim that is only true of the file it happens to be copied into.
// This check is the rule's mechanical backstop for everything the exporter did NOT just overwrite:
// it catches a regression at the source (a future toy-ruleset.json field whose note says "toy"
// again) the same way the DoD 2 leaderName check below does. It cannot catch every way a note
// could violate the rule without using that word -- keeping toy-ruleset.json's wording
// preset-neutral at the source is what actually prevents that; this is the narrower safety net.
var toyMentions = FindToyProvenanceMentions(rulesetNode);
if (toyMentions.Count > 0)
{
    Console.Error.WriteLine(
        "The following _provenance strings mention \"toy\", which would ship a note written from " +
        "toy-ruleset.json's own point of view inside classical-faithful.json -- fix the wording in " +
        "toy-ruleset.json (the rule: a provenance note never describes the file it sits in, except " +
        "_provenance.id, which the exporter owns explicitly) and re-run the export, never hand-edit " +
        "the committed JSON:\n  " + string.Join("\n  ", toyMentions));
    Environment.ExitCode = 1;
    return;
}

var rulesetJsonText = rulesetNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
var ruleset = GameDataLoader.Load<Ruleset>("classical-faithful.json (in-memory)", rulesetJsonText);
Console.WriteLine("Ruleset round-trips through GameDataLoader/GameDataValidation with no schema errors.");

// ---- DoD 10 safety net: assert the ruleset's own season-name list already matches the calendar
// before this export ships it, so a future editor cannot silently commit a mismatched pair. This
// does not replace the loader-side check DoD 10 asks for (out of this task's Owns list -- see the
// PR body); it only guards this script's own output.
if (ruleset.NewsLog.SeasonNames.Count != ruleset.Calendar.SeasonsPerYear)
    throw new InvalidOperationException(
        $"newsLog.seasonNames has {ruleset.NewsLog.SeasonNames.Count} entries but calendar.seasonsPerYear is {ruleset.Calendar.SeasonsPerYear}.");

// T146: T29's old "DoD 2 safety net" forbade a DAT-sourced leader string; it is gone because the
// leader-name pool is now world data exported from DAT 0x2089A (see the nation block's own provenance
// and ExportedWorldTests' pool assertions). The human-player flag remains New Game state.

// ---- Review round 1 B1 safety net: _provenance.id round-trips to exactly the exporter-owned text
// set above, not toy-ruleset.json's own "not one of the two shipped presets" identity note (which
// contains no "toy" substring, so the general #299 guard above cannot catch it going missing).
// Checked on the fully round-tripped Ruleset, not the raw JsonNode, so this also proves
// GameDataLoader/GameJson preserve the string exactly.
if (ruleset.Provenance?.SourceFor("id") != classicalFaithfulIdProvenance)
    throw new InvalidOperationException(
        "ruleset._provenance.id is not the exporter-owned classical-faithful text -- got: " +
        $"\"{ruleset.Provenance?.SourceFor("id")}\"");

// ============================================================================================
// 10. Scenario: seats every nation (AI by default -- New Game assigns the human seats),
//     references the exported world and ruleset. Turn order and the per-nation leader DRAW are not
//     fixed here: the world now carries the leader-name pool (T146) and NewGameLeaders draws from it
//     when a game starts, exactly as the original's FUN_00448aa4 does.
// ============================================================================================
var seats = nationIds.Select(id => new Seat(Nation: id, Control: SeatControl.Ai, Personality: null)).ToArray();
var scenario = new Scenario(
    SchemaVersion: GameDataSchema.CurrentVersion,
    Id: "classical-mediterranean",
    Name: "Classical Mediterranean, 270 BC",
    WorldId: world.Id,
    RulesetId: ruleset.Id,
    Seats: ValueList.Of(seats),
    Victory: new VictoryCondition(VictoryConditionType.TotalConquest, Goal: null),
    TurnLimit: null,
    BlindHotseat: false,
    RandomSeed: 270,
    Provenance: ProvenanceMap.Of(
        ("seats", "designed: every nation defaults to AI control. The original assigns the human seat(s) and shuffles the turn order at New Game (TPremierForm_NewGame's FUN_00448aa4 -- docs/investigations/dat-file-layout.md); this scenario, loaded as-is, is an all-AI game."),
        ("victory", "confirmed: the original's only win condition is holding every city on the map -- corpus id victory.allCitiesThreshold (334)."),
        ("turnLimit", "designed: the original has no turn limit, only the hard end year (ruleset victory.hardEndYearBc) -- corpus id victory.yearLimitBC. Left unset (no additional cap) for the faithful preset."),
        ("randomSeed", "designed: a fixed seed so a load of this scenario is reproducible, per docs/game-design.md principle 4. The value (270, the campaign's start year BC) carries no meaning beyond that.")),
    Listed: true);

GameDataValidation.Validate("classical-mediterranean.json (scenario, in-memory)", scenario);
Console.WriteLine("Scenario passes GameDataValidation.");

// Sanity: the scenario must actually build a GameState against this world/ruleset. T75's own DoD 2
// checks are already exercised here, end to end: GameDataValidation.Validate(world) above (section 8)
// runs the load-time half (World.ValidateStartingRelationsShape/ValidateStartingNewsShape, wired into
// GameDataValidation.ValidateWorld), and this call runs the ruleset-dependent half
// (GameStateFactory's own value-range and message-length/printable-byte checks) -- so the DAT's own
// real startingRelations/startingNews are proven to pass every one of Done-when 2's checks, not just
// the synthetic ones in the test suite.
_ = GameStateFactory.CreateInitial(world, ruleset, scenario);
Console.WriteLine("Scenario + world + ruleset build an initial GameState with no errors (T75 DoD 2 checks included).");

// ============================================================================================
// 11. Write the four files, canonical form (GameJson.Serialize), UTF-8, no BOM, LF line endings
//     -- deterministic byte-for-byte given the same DAT (DoD 5).
//
//     T62: the world's terrain blob -- 44,800 cells, over 119,000 base64 characters, most of the
//     390 KB world.json -- ships as a sidecar file next to the world JSON instead of inline
//     "data", so reading the world to understand its shape no longer costs reading past a blob
//     that conveys nothing (docs/tasks/T62.md Scope). The bytes themselves are untouched: the
//     sidecar gets exactly the same base64 string `terrainGrid.Data` above already held; only the
//     world.json we write now points at it via "dataFile" instead of embedding it. GameDataLoader
//     resolves the sidecar back into TerrainGrid.Data at load time, so every reader downstream of
//     the loader -- including this same script's own validation just above -- sees the identical
//     value either way.
// ============================================================================================
const string terrainSidecarFileName = "classical-mediterranean.terrain.b64";
var terrainBase64 = world.Terrain.Data
                     ?? throw new InvalidOperationException("world.Terrain.Data was unexpectedly null before the T62 sidecar split.");
var worldForExport = world with { Terrain = world.Terrain with { Data = null, DataFile = terrainSidecarFileName } };

WriteCanonical(Path.Combine(outputRoot, "data", "worlds", "classical-mediterranean.json"), GameJson.Serialize(worldForExport));
WriteCanonical(Path.Combine(outputRoot, "data", "worlds", terrainSidecarFileName), terrainBase64);
WriteCanonical(Path.Combine(outputRoot, "data", "rulesets", "classical-faithful.json"), GameJson.Serialize(ruleset));
WriteCanonical(Path.Combine(outputRoot, "data", "scenarios", "classical-mediterranean.json"), GameJson.Serialize(scenario));

Console.WriteLine();
Console.WriteLine($"Wrote data/worlds/classical-mediterranean.json, data/worlds/{terrainSidecarFileName}, data/rulesets/classical-faithful.json, data/scenarios/classical-mediterranean.json.");

static void WriteCanonical(string path, string json)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var normalized = json.Replace("\r\n", "\n");
    if (!normalized.EndsWith('\n')) normalized += "\n";
    File.WriteAllText(path, normalized, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
}

static (JsonObject parent, string key, JsonNode? value) NavigateToLeaf(JsonObject root, string dotPath)
{
    var parts = dotPath.Split('.');
    JsonNode current = root;
    for (var i = 0; i < parts.Length - 1; i++)
    {
        current = int.TryParse(parts[i], out var index)
            ? current.AsArray()[index]!
            : current[parts[i]]!;
    }

    var lastKey = parts[^1];
    if (int.TryParse(lastKey, out _))
        throw new InvalidOperationException($"Path '{dotPath}' ends in an array index; provenance lives on the containing object, map the object's own scalar sibling instead.");
    var parentObj = current.AsObject();
    return (parentObj, lastKey, parentObj[lastKey]);
}

static void AnnotateProvenance(JsonObject parent, string key, string suffix)
{
    if (parent["_provenance"] is not JsonObject provenance)
    {
        provenance = new JsonObject();
        parent["_provenance"] = provenance;
    }

    // Bug #795: toy-ruleset.json's source note for a key may already carry this exact citation
    // (T146's three mercenary rows do), in which case appending it again would repeat it in the
    // regenerated classical-faithful.json. Only append a citation the existing text does not already
    // carry as a complete citation of its own; never reorder or rewrite an existing note.
    var citation = suffix.TrimStart();
    var existing = provenance[key]?.GetValue<string>();
    if (string.IsNullOrEmpty(existing))
        provenance[key] = citation;
    else if (!CarriesCompleteCitation(existing, citation))
        provenance[key] = existing + suffix;
}

/// <summary>
/// Whether <paramref name="note"/> already carries <paramref name="citation"/> as a citation of its
/// own: an occurrence bounded by the start/end of the note or whitespace. A note that merely contains
/// the citation's text inside a longer run of characters is not carrying it (bug #795 R1), so the
/// citation is still appended -- a plain <c>Contains</c> substring check would wrongly suppress that
/// append.
/// </summary>
static bool CarriesCompleteCitation(string note, string citation)
{
    var index = note.IndexOf(citation, StringComparison.Ordinal);
    while (index >= 0)
    {
        var startsAtBoundary = index == 0 || char.IsWhiteSpace(note[index - 1]);
        var end = index + citation.Length;
        var endsAtBoundary = end == note.Length || char.IsWhiteSpace(note[end]);
        if (startsAtBoundary && endsAtBoundary)
            return true;

        index = note.IndexOf(citation, index + 1, StringComparison.Ordinal);
    }

    return false;
}

static string FindThisFileDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
    Path.GetDirectoryName(path)!;

/// <summary>
/// T122: resolves the start save the nation battle-icon colours come from. Mirrors
/// <c>IC2.Inspect.CorpusFileLocator</c>'s documented search order (the three plain save folders, then
/// every <c>releases/&lt;tag&gt;/</c> subtree) rather than duplicating a private guess: this file-based
/// script declares only two project references and cannot take a third (the toy-guard test rewrites
/// exactly those two), so the locator cannot be referenced here.
/// </summary>
static string ResolveStartSave(AssetSettings settings, string fileName)
{
    foreach (var dir in new[] { "saves", "saves-processed", Path.Combine("saves-processed", "processed") })
    {
        var candidate = Path.Combine(settings.DirectoryPath, dir, fileName);
        if (File.Exists(candidate))
        {
            return candidate;
        }
    }

    var releases = Path.Combine(settings.DirectoryPath, "releases");
    if (Directory.Exists(releases))
    {
        foreach (var tagDir in Directory.GetDirectories(releases).OrderBy(d => d, StringComparer.Ordinal))
        {
            var hit = Directory.EnumerateFiles(tagDir, fileName, SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .FirstOrDefault();
            if (hit is not null)
            {
                return hit;
            }
        }
    }

    throw new InvalidOperationException(
        $"T122 needs the start save '{fileName}' for the nation battle colours, but it was not found " +
        $"under '{settings.DirectoryPath}' (the three documented save folders and releases/ were searched).");
}

/// <summary>
/// Recursively finds every string value inside an object literally named <c>_provenance</c>
/// (anywhere in the tree) that mentions "toy" case-insensitively -- the #299 guard. Returns each
/// hit as <c>"dotted.path.key: \"text\""</c> for a readable error.
/// </summary>
/// <remarks>
/// Skips the top-level <c>_provenance.id</c> key: it is the rule's one stated exception (owned
/// and overwritten by the exporter, right after <c>id</c>/<c>name</c>/<c>description</c>, so it
/// can describe -- and, for this ruleset, needs to name -- where the data actually comes from),
/// guarded instead by the dedicated round-trip assertion just after <c>GameDataLoader.Load</c>.
/// A nested <c>_provenance.id</c> anywhere else in the tree (none exist today) would still be
/// scanned normally; only the root document's own is exempt.
/// </remarks>
static List<string> FindToyProvenanceMentions(JsonNode? node, string path = "")
{
    var hits = new List<string>();
    switch (node)
    {
        case JsonObject obj:
            foreach (var (key, value) in obj)
            {
                var childPath = path.Length == 0 ? key : $"{path}.{key}";
                if (key == "_provenance" && value is JsonObject provenance)
                {
                    foreach (var (provenanceKey, provenanceValue) in provenance)
                    {
                        if (path.Length == 0 && provenanceKey == "id")
                        {
                            continue; // the exporter-owned exception; see the <remarks> above.
                        }

                        if (provenanceValue is JsonValue jv && jv.TryGetValue<string>(out var text) &&
                            text.Contains("toy", StringComparison.OrdinalIgnoreCase))
                        {
                            hits.Add($"{childPath}.{provenanceKey}: \"{text}\"");
                        }
                    }
                }
                else
                {
                    hits.AddRange(FindToyProvenanceMentions(value, childPath));
                }
            }
            break;
        case JsonArray arr:
            for (var i = 0; i < arr.Count; i++)
            {
                hits.AddRange(FindToyProvenanceMentions(arr[i], $"{path}[{i}]"));
            }
            break;
    }

    return hits;
}

/// <summary>
/// The dot-path (into <c>data/rulesets/toy-ruleset.json</c>'s own JSON shape, which
/// <c>classical-faithful.json</c> shares) to T04 fixtures-corpus id (<c>tests/fixtures/corpus.json</c>)
/// mapping this script uses to annotate and cross-check every field it can positively identify.
/// </summary>
/// <remarks>
/// <para>
/// Built by matching each ruleset leaf's field-name tokens against every corpus entry whose own
/// value agrees numerically, keeping only unambiguous matches, and then hand-correcting every case
/// where two different fields happen to share a value (several are called out by name in
/// <c>Ruleset.cs</c>'s own doc comments, e.g. <c>EconomyRules.TaxBaseContributionMultiplier</c>
/// against <c>TreasuryCreditTaxBaseQuarterShareDivisor</c>, both 4 but different fields) or where a
/// value collision made a positional match ambiguous (<c>terrain.moveCosts</c>, unit-type
/// <c>moves</c>/<c>shots</c>/<c>range</c>/<c>quarterlyPrice</c> — corrected here using the fixed,
/// known order of <c>toy-ruleset.json</c>'s own <c>terrain.moveCosts</c> and <c>unitTypes</c>
/// arrays, not by value).
/// </para>
/// <para>
/// A mapping to a corpus id whose own <c>value</c> is numeric or boolean is cross-checked by the
/// script (a mismatch aborts the export); a mapping to a corpus id whose <c>value</c> is a formula
/// string (e.g. <c>"fleet.moves.baseFormula"</c>) is cited but not diffed — the corpus does not
/// give that specific constant its own scalar id, only the formula it appears in.
/// </para>
/// <para>
/// <strong>This is not every ruleset field.</strong> ~94 of the ~360 numeric/boolean leaves in
/// <c>classical-faithful.json</c> have no confident match here (down from ~140 before T68 -- the
/// type-effectiveness matrix, the two caps and the four season values from #236 N1, the 12
/// formula-string citations review round 1 B2 added, and the 3 more review round 2 R1-B2 added)
/// — mostly designed placeholders (the scatter/detailed-resolver reserve
/// constants) or values the corpus documents only as part of a longer prose passage with no
/// isolable id. Those keep <c>toy-ruleset.json</c>'s original report-citation provenance, which is
/// still a valid citation per <c>Provenance.cs</c>'s format — just not corpus-id-traced. See T68's
/// PR body for the exact count and every remaining unmapped <c>confirmed</c> entry, each with the
/// reason no id fits.
/// </para>
/// </remarks>
internal static class RulesetCorpusMap
{
    public static readonly (string Path, string CorpusId)[] Entries =
    {
        ("armyManagement.maxArmies", "caps.maxArmies"),
        ("armyManagement.maxTroopsPerArmy", "caps.maxTroopsPerArmy"),
        ("armyManagement.maxUnitsPerArmy", "caps.maxUnitsPerArmy"),
        ("armyManagement.newArmyMorale", "supplyMorale.newArmyMorale"),
        ("calendar.cityUnitStateCodeCap", "calendar.stateCodeCap"),
        ("calendar.cityUnitStateCodeStep", "calendar.stateCodeIncrementPerWeek"),
        ("calendar.startSeasonIndex", "calendar.seasonWrapValue"),
        ("calendar.startWeek", "calendar.weekWrapValue"),
        ("calendar.startYearBc", "calendar.yearStartBC"),
        ("calendar.weekStep", "calendar.weekIncrementPerTurn"),
        ("capture.captureTreasuryCreditMultiplier", "capture.treasuryCreditMultiplier"),
        ("capture.captureUnityGain", "capture.unityGain"),
        ("capture.captureUnityLoss", "capture.unityLoss"),
        ("capture.cascadeAllegiantDefenseDivisor", "defection.rebelliousSympathyDivisor"),
        ("capture.cascadeDistanceMax", "defection.cascadeConditions"),
        ("capture.cascadeLoyaltyThreshold", "defection.cascadeConditions"),
        ("capture.cascadeUnityThreshold", "defection.cascadeConditions"),
        ("capture.defectionTreasuryCreditMultiplier", "defection.cascadeConditions"),
        ("capture.defectionUnityGain", "defection.unityGain"),
        ("capture.defectionUnityLoss", "defection.unityLoss"),
        // Review round 2 R1-B2: the corpus id is the exact observation the field's own note
        // quotes ("Galatia's unity read exactly 0 after its last city was lost (668 -> 0)"),
        // scalar, genuinely diffed (0 == 0).
        ("capture.eliminationUnityReset", "elimination.galatiaUnityAfter"),
        ("cityOrders.orders.0.inProgressEncodingRadix", "capture.siegeDefenderStrengthFormula"),
        // Review round 2 R1-B2: the corpus value IS the field's own quoted message verbatim
        // ("You cannot fortify a city which is under siege."). A string corpus value against a
        // boolean field is cited but not diffed, the same as every other formula-string citation.
        ("cityOrders.orders.0.refusedWhileUnderSiege", "error.citySiegeNoFortify"),
        ("combat.absorbedSupplyTroopDivisor", "battle.instantResolver.winnerSuppliesCap"),
        ("combat.autoPeaceChanceDenominator", "battle.instantResolver.reparationTriggerChance"),
        ("combat.autoPeaceChanceNumerator", "battle.instantResolver.reparationTriggerChance"),
        ("combat.autoPeaceLoserCityThreshold", "battle.instantResolver.reparationTriggerCityThreshold"),
        ("combat.autoPeaceLoserUnityThreshold", "battle.instantResolver.reparationTriggerUnityThreshold"),
        // Review round 1 B2: the field's own note already says "Transcribed in the T04 fixtures
        // corpus as siege.attritionFormula" -- cited as a formula string, not diffed (same
        // convention already used for combat.naval.winnerDamageDivisor below).
        ("combat.casualtyDivisorBase", "siege.attritionFormula"),
        ("combat.casualtyDivisorRandomSpan", "siege.attritionFormula"),
        // Review round 1 B2: battle.melee.powerFormula ("... / 2000 + 12") and the two
        // defender/attacker loss-cap formulas (both end "+ 1") are formula strings, cited but not
        // diffed, the same convention as naval.buildCostPerShip -> fleet.costFormula below.
        ("combat.detailedResolver.meleeBasePowerFloor", "battle.melee.powerFormula"),
        ("combat.detailedResolver.meleeLossCapOffset", "battle.melee.defenderLossCapFormula"),
        ("combat.detailedResolver.meleeLossCapPercent", "caps.meleeLossPercentOfOwnTroops"),
        ("combat.detailedResolver.meleeLossHardCap", "caps.meleeLossAbsoluteCap"),
        ("combat.detailedResolver.meleePowerDivisor", "battle.melee.powerFormula"),
        // The 25-value type-effectiveness matrix (#236 N1), in the recorded orientation: row =
        // attacker's unitTypes index, column = defender's, matching the corpus's own
        // matrix.<attacker>.vs.<defender> ids value-for-value (verified against toy-ruleset.json's
        // committed 5x5 array before this map was written -- see the PR body).
        ("combat.detailedResolver.typeEffectiveness.0.0", "matrix.lightInfantry.vs.lightInfantry"),
        ("combat.detailedResolver.typeEffectiveness.0.1", "matrix.lightInfantry.vs.heavyInfantry"),
        ("combat.detailedResolver.typeEffectiveness.0.2", "matrix.lightInfantry.vs.archers"),
        ("combat.detailedResolver.typeEffectiveness.0.3", "matrix.lightInfantry.vs.lightCavalry"),
        ("combat.detailedResolver.typeEffectiveness.0.4", "matrix.lightInfantry.vs.heavyCavalry"),
        ("combat.detailedResolver.typeEffectiveness.1.0", "matrix.heavyInfantry.vs.lightInfantry"),
        ("combat.detailedResolver.typeEffectiveness.1.1", "matrix.heavyInfantry.vs.heavyInfantry"),
        ("combat.detailedResolver.typeEffectiveness.1.2", "matrix.heavyInfantry.vs.archers"),
        ("combat.detailedResolver.typeEffectiveness.1.3", "matrix.heavyInfantry.vs.lightCavalry"),
        ("combat.detailedResolver.typeEffectiveness.1.4", "matrix.heavyInfantry.vs.heavyCavalry"),
        ("combat.detailedResolver.typeEffectiveness.2.0", "matrix.archers.vs.lightInfantry"),
        ("combat.detailedResolver.typeEffectiveness.2.1", "matrix.archers.vs.heavyInfantry"),
        ("combat.detailedResolver.typeEffectiveness.2.2", "matrix.archers.vs.archers"),
        ("combat.detailedResolver.typeEffectiveness.2.3", "matrix.archers.vs.lightCavalry"),
        ("combat.detailedResolver.typeEffectiveness.2.4", "matrix.archers.vs.heavyCavalry"),
        ("combat.detailedResolver.typeEffectiveness.3.0", "matrix.lightCavalry.vs.lightInfantry"),
        ("combat.detailedResolver.typeEffectiveness.3.1", "matrix.lightCavalry.vs.heavyInfantry"),
        ("combat.detailedResolver.typeEffectiveness.3.2", "matrix.lightCavalry.vs.archers"),
        ("combat.detailedResolver.typeEffectiveness.3.3", "matrix.lightCavalry.vs.lightCavalry"),
        ("combat.detailedResolver.typeEffectiveness.3.4", "matrix.lightCavalry.vs.heavyCavalry"),
        ("combat.detailedResolver.typeEffectiveness.4.0", "matrix.heavyCavalry.vs.lightInfantry"),
        ("combat.detailedResolver.typeEffectiveness.4.1", "matrix.heavyCavalry.vs.heavyInfantry"),
        ("combat.detailedResolver.typeEffectiveness.4.2", "matrix.heavyCavalry.vs.archers"),
        ("combat.detailedResolver.typeEffectiveness.4.3", "matrix.heavyCavalry.vs.lightCavalry"),
        ("combat.detailedResolver.typeEffectiveness.4.4", "matrix.heavyCavalry.vs.heavyCavalry"),
        // T122: the tactical battle's constants (2026-10-04-decompiled-tactical-battle-rules.md).
        ("combat.tactical.boardWidth", "tactical.board.width"),
        ("combat.tactical.boardHeight", "tactical.board.height"),
        ("combat.tactical.homeRows", "tactical.board.homeRows"),
        ("combat.tactical.copyInColumns", "tactical.board.copyInColumns"),
        ("combat.tactical.computerArmyMoraleBonus", "tactical.copyIn.computerArmyMoraleBonus"),
        ("combat.tactical.moraleQualityFactor", "tactical.copyIn.moraleQualityFactor"),
        ("combat.tactical.moraleMin", "tactical.copyIn.moraleMin"),
        ("combat.tactical.moraleMax", "tactical.copyIn.moraleMax"),
        ("combat.tactical.slowAdvanceMoves", "tactical.slowAdvance.moves"),
        ("combat.tactical.slowAdvanceMinDistance", "tactical.slowAdvance.minDistance"),
        ("combat.tactical.slowAdvanceHalfRounds", "tactical.slowAdvance.halfRounds"),
        ("combat.tactical.shotTroopsFactor", "tactical.shooting.troopsFactor"),
        ("combat.tactical.shotDivisorBase", "tactical.shooting.divisorBase"),
        ("combat.tactical.shotShooterTroopsDivisor", "tactical.shooting.shooterTroopsDivisor"),
        ("combat.tactical.shotTargetTroopsDivisor", "tactical.shooting.targetTroopsDivisor"),
        ("combat.tactical.shotMoraleNumerator", "tactical.shooting.moraleNumerator"),
        ("combat.tactical.shotMoraleCap", "tactical.shooting.moraleCap"),
        ("combat.tactical.meleeFocusCap", "tactical.melee.focusCap"),
        ("combat.tactical.meleeAttackerExchangeDivisor", "tactical.melee.attackerExchangeDivisor"),
        ("combat.tactical.meleeDefenderExchangeDivisor", "tactical.melee.defenderExchangeDivisor"),
        ("combat.tactical.moraleWinnerDelta", "tactical.melee.moraleWinnerDelta"),
        ("combat.tactical.moraleLoserDelta", "tactical.melee.moraleLoserDelta"),
        ("combat.tactical.moraleCap", "tactical.melee.moraleCap"),
        ("combat.tactical.routTroopsDivisor", "tactical.rout.troopsDivisor"),
        ("combat.tactical.routMoraleAutomatic", "tactical.rout.moraleAutomatic"),
        ("combat.tactical.routMoraleSafe", "tactical.rout.moraleSafe"),
        ("combat.tactical.routDrawThreshold", "tactical.rout.drawThreshold"),
        ("combat.tactical.routFriendPenalty", "tactical.rout.friendPenalty"),
        ("combat.tactical.routCascadeBelow", "tactical.rout.cascadeBelow"),
        ("combat.tactical.routEnemyBonus", "tactical.rout.enemyBonus"),
        // The computer general's table-valued rows: the corpus entry is an array (or an array of
        // objects), so it is cited on combat.tactical's _provenance but not diffed, the same
        // convention as every formula-string citation above.
        ("combat.tactical.placementFormations", "tactical.computerGeneral.placementFormations"),
        ("combat.tactical.typeOrder", "tactical.computerGeneral.typeOrder"),
        ("combat.tactical.targetPreferences", "tactical.computerGeneral.targetPreferences"),
        ("combat.tactical.scoreDivisor", "tactical.computerGeneral.scoreDivisor"),
        ("combat.tactical.claimLimit", "tactical.computerGeneral.claimLimit"),
        ("combat.tactical.archerEngageDistance", "tactical.computerGeneral.archerEngageDistance"),
        ("combat.tactical.approachBoxRadius", "tactical.computerGeneral.approachBoxRadius"),
        ("combat.tactical.flankFlipChanceDenominator", "tactical.computerGeneral.flankFlipChanceDenominator"),
        ("combat.tactical.dangerQualityDivisor", "tactical.computerGeneral.dangerQualityDivisor"),
        ("combat.naval.conditionDivisor", "battle.naval.strengthFormula"),
        // Review round 1 B2: all three fit battle.naval.winnerDamageFormula, the same corpus id
        // combat.naval.winnerDamageDivisor already cites below -- the formula string literally
        // contains "*100/", "d>70" and "d/250" for these three fields respectively.
        ("combat.naval.damageRatioScale", "battle.naval.winnerDamageFormula"),
        ("combat.naval.randomBandCount", "battle.naval.randomBonus"),
        ("combat.naval.randomBandPercent", "battle.naval.randomBonus"),
        ("combat.naval.unitLossDamageThreshold", "battle.naval.winnerDamageFormula"),
        ("combat.naval.unitLossDivisor", "battle.naval.winnerDamageFormula"),
        ("combat.naval.unitySwingShipDivisor", "battle.naval.unityChangeFormula"),
        ("combat.naval.winnerDamageDivisor", "battle.naval.winnerDamageFormula"),
        ("combat.powerDivisor", "battle.instantResolver.powerFormula"),
        ("combat.powerTroopDivisor", "battle.instantResolver.powerFormula"),
        ("combat.promotionChanceDenominator", "battle.instantResolver.promotionChance"),
        ("combat.qualityFloor", "battle.instantResolver.qualityFloor"),
        ("combat.unitySwing", "battle.instantResolver.unityWinnerDelta"),
        ("combat.winnerCasualtyNumerator", "battle.instantResolver.casualtyFormula"),
        ("diplomacy.aiOwnDiplomacy.allianceMaxPartnerWars", "diplomacy.aiOwnRule.allianceMaxPartnerWars"),
        ("diplomacy.aiOwnDiplomacy.allianceRollDenominator", "diplomacy.aiOwnRule.allianceRollDenominator"),
        ("diplomacy.aiOwnDiplomacy.busyMobilizationThreshold", "diplomacy.aiOwnRule.busyMobilizationThreshold"),
        ("diplomacy.aiOwnDiplomacy.powerUnityDivisor", "diplomacy.aiOwnRule.powerUnityDivisor"),
        ("diplomacy.aiOwnDiplomacy.powerWealthDivisor", "diplomacy.aiOwnRule.powerWealthDivisor"),
        ("diplomacy.aiOwnDiplomacy.warDeclareRollDenominator", "diplomacy.aiOwnRule.warDeclareRollDenominator"),
        ("diplomacy.aiOwnDiplomacy.warTargetRatioBase", "diplomacy.aiOwnRule.warTargetRatioBase"),
        ("diplomacy.aiOwnDiplomacy.warTargetRatioMultiplier", "diplomacy.aiOwnRule.warTargetRatioMultiplier"),
        ("diplomacy.cooldownAfterAllyPeace", "diplomacy.allyPostWarCooldown"),
        ("diplomacy.cooldownAfterBrokenAlliance", "diplomacy.cooldown.brokenAlliance"),
        ("diplomacy.cooldownAfterBrokenTrade", "diplomacy.cooldown.brokenTrade"),
        ("diplomacy.cooldownAfterEndedWar", "diplomacy.cooldown.endedWar"),
        ("diplomacy.faithfulThawColumnLimit", "diplomacy.thawBugColumnsProcessed"),
        ("diplomacy.maxTradePartners", "diplomacy.maxTradePartners"),
        ("diplomacy.offerRollDenominator", "diplomacy.offerRollDenominator"),
        ("diplomacy.reparationsPerCity", "reparation.formula"),
        ("diplomacy.reparationsWealthDivisor", "reparation.formula"),
        ("diplomacy.stateCodes.alliance", "diplomacy.relationState.alliance"),
        ("diplomacy.stateCodes.peace", "diplomacy.relationState.peace"),
        ("diplomacy.stateCodes.trade", "diplomacy.relationState.trade"),
        ("diplomacy.stateCodes.war", "diplomacy.relationState.war"),
        ("diplomacy.thawBonus", "diplomacy.thaw.bonusChance"),
        ("diplomacy.thawBonusChanceDenominator", "diplomacy.thaw.bonusChance"),
        ("diplomacy.thawPerQuarter", "diplomacy.thaw.stepPerQuarter"),
        ("economy.armySupplyTonsPerTroops", "supply.capacityFormula.army"),
        ("economy.autoResupplyPurseTopUpAmount", "autoResupply.ownCity.purseTopUpAmount"),
        ("economy.autoResupplyPurseTopUpThreshold", "autoResupply.ownCity.purseTopUpThreshold"),
        ("economy.citySupplyBaselineSeasonValue", "citySupply.baselineSeasonValue"),
        ("economy.citySupplyCapTonsPerPopulationThousand", "citySupply.capTonsPerPopulationThousand"),
        ("economy.citySupplyMobilizationDivisor", "citySupply.mobilizationDivisor"),
        ("economy.citySupplyProductionDivisor", "citySupply.productionDivisor"),
        ("economy.debtTreasuryFloor", "economy.debtTreasuryFloor"),
        ("economy.debtUnityThreshold", "economy.debtUnityThreshold"),
        ("economy.debtWealthDivisor", "economy.debtWealthDivisor"),
        ("economy.depositionRandomDivisor", "economy.depositionRandomDivisor"),
        ("economy.depositionTreasuryCredit", "economy.depositionTreasuryCredit"),
        ("economy.depositionUnityCeiling", "economy.depositionUnityCeiling"),
        ("economy.depositionUnityGainAmount", "economy.depositionUnityGainAmount"),
        ("economy.famineLoyaltyLossAmount", "citySupply.winterFamineLoyaltyLossAmount"),
        ("economy.famineLoyaltyLossProbabilityDenominator", "citySupply.winterFamineLoyaltyLossChance"),
        ("economy.fleetSupplyTonsPerShip", "supply.capacityFormula.fleet"),
        ("economy.lowTaxLoyaltyCityThreshold", "economy.lowTaxLoyaltyCityThreshold"),
        ("economy.lowTaxLoyaltyThresholdPercent", "economy.lowTaxLoyaltyThresholdPercent"),
        ("economy.loyaltyFallProbabilityDenominator", "economy.loyaltyFallProbabilityDenominator"),
        ("economy.loyaltyFallTaxDivisor", "economy.loyaltyFallTaxDivisor"),
        ("economy.loyaltyRiseRollBound", "economy.loyaltyRiseRollBound"),
        ("economy.mercenaryDesertionSupplyDivisor", "mercenary.upkeepFormula"),
        ("economy.mobilizationDecayPerQuarter", "economy.mobilizationDecayPerQuarter"),
        ("economy.populationGrowthConstantAddend", "economy.populationGrowthConstantAddend"),
        ("economy.populationGrowthGapDivisor", "economy.populationGrowthGapDivisor"),
        ("economy.populationGrowthMobilizationDivisor", "economy.populationGrowthMobilizationDivisor"),
        ("economy.populationGrowthTaxDivisor", "economy.populationGrowthTaxDivisor"),
        ("economy.purseCapPerUnit", "caps.maxPurseTalents"),
        ("economy.rebellionLoyaltyThreshold", "economy.rebellionLoyaltyThreshold"),
        ("economy.shipUpkeepPerQuarter", "economy.shipUpkeepPerQuarter"),
        ("economy.supplyConsumption.consumptionBaseValue", "supplyMorale.consumptionFormula"),
        ("economy.supplyConsumption.consumptionDivisor", "supplyMorale.consumptionDivisor"),
        ("economy.supplyConsumption.fleetEmbarkedDivisor", "supplyMorale.fleetEmbarkedConsumptionFormula"),
        // The four season values (#236 N1), indexed 0=Spring..3=Winter (calendar.startSeasonIndex's
        // own convention, per toy-ruleset.json's own economy.supplyConsumption._provenance note).
        ("economy.supplyConsumption.seasonValues.0", "supplyMorale.seasonTable.spring"),
        ("economy.supplyConsumption.seasonValues.1", "supplyMorale.seasonTable.summer"),
        ("economy.supplyConsumption.seasonValues.2", "supplyMorale.seasonTable.autumn"),
        ("economy.supplyConsumption.seasonValues.3", "supplyMorale.seasonTable.winter"),
        ("economy.supplyDialogArmyCapacityBonus", "supply.dialogCapacityBonus.army"),
        ("economy.supplyMorale.baseMovesMax", "supplyMorale.baseMovesFormula"),
        ("economy.supplyMorale.deadBandUpperPercent", "supplyMorale.deadBandUpperPercent"),
        ("economy.supplyMorale.decayAmount", "supplyMorale.decayAmount"),
        ("economy.supplyMorale.decayThresholdPercent", "supplyMorale.decayThresholdPercent"),
        ("economy.supplyMorale.moraleCeiling", "supplyMorale.ceiling"),
        ("economy.supplyMorale.moraleFloor", "supplyMorale.floor"),
        ("economy.supplyMorale.movesReductionCap", "supplyMorale.baseMovesFormula"),
        ("economy.supplyMorale.movesTroopDivisor", "supplyMorale.baseMovesFormula"),
        ("economy.supplyMorale.regenAmount", "supplyMorale.regenAmount"),
        ("economy.supplyTonsPerTalent", "supply.purchaseFormula"),
        ("economy.taxBaseContributionMultiplier", "capture.taxBaseMultiplier"),
        // Review round 2 R1-B2: the corpus value is the field's own cited formula
        // ("income = (nationTaxBase * taxRatePercent) / 100"), from the same report; formula
        // string, cited but not diffed, the exact convention round 1 B2 already established.
        ("economy.taxRateDivisor", "tax.incomeFormula"),
        ("economy.threatenedCityAdjacencyRadius", "economy.threatenedCityAdjacencyRadius"),
        ("economy.tradeIncomeTaxBaseDivisor", "economy.tradeIncomeTaxBaseDivisor"),
        ("economy.treasuryCreditPerCityUpkeep", "economy.treasuryCreditPerCityUpkeep"),
        ("economy.treasuryCreditTaxBaseQuarterShareDivisor", "economy.treasuryCreditTaxBaseQuarterShareDivisor"),
        ("economy.treasuryCreditWealthDivisor", "economy.treasuryCreditWealthDivisor"),
        ("economy.unityBaseGainPerQuarter", "economy.unityBaseGainPerQuarter"),
        ("economy.unityCap", "caps.maxUnity"),
        ("economy.unityFloor", "economy.unityFloor"),
        ("economy.unityMobilizationDivisor", "economy.unityMobilizationDivisor"),
        ("economy.unityTaxRateDivisor", "economy.unityTaxRateDivisor"),
        ("economy.wealthPerPopulationThousand", "economy.wealthPerPopulationThousand"),
        ("economy.weather.earlyLateWeekThreshold", "weather.oddsBySeasonWeek.springEarly"),
        ("economy.weather.clearRadiusTiles", "weather.overlay.clearRadius"),
        ("economy.weather.roughSeaMoveCost", "weather.overlay.roughSeaMoveCost"),
        ("loyalty.allegiantRecaptureTarget", "loyalty.target.recapture"),
        ("loyalty.defectionFloor", "loyalty.floor.defection"),
        ("loyalty.forcedCaptureFloor", "loyalty.floor.forcedCapture"),
        ("mapMarkers.armyTroopTierThresholds", "movement.blockingMarkerRange.army"),
        ("mapMarkers.fleetShipTierThresholds", "movement.blockingMarkerRange.fleet"),
        ("naval.buildCostPerShip", "fleet.costFormula"),
        ("naval.constructionTicks", "fleet.constructionTicks"),
        ("naval.damageSlowdownConditionThreshold", "fleet.condition.movePenaltyThreshold"),
        ("naval.deathConditionThreshold", "fleet.condition.deathThreshold"),
        ("naval.joinMaxShips", "fleet.joinMaxShips"),
        ("naval.launchConditionPercent", "fleet.launchState"),
        // Review round 1 B2: fleet.launchState's value literally contains "supplies 50", the same
        // corpus id naval.launchConditionPercent already cites above (formula/record string, not diffed).
        ("naval.launchSupplyTons", "fleet.launchState"),
        // Review round 1 B2: fleet.markerFormula ("marker = owner + (ships<25 ? 300 : ships<50 ?
        // 316 : 332)") describes both the tier-1 base (300) and the +16-per-tier step; cited but
        // not diffed, the same convention as naval.buildCostPerShip -> fleet.costFormula above.
        ("naval.markerBandBaseTier1", "fleet.markerFormula"),
        ("naval.markerBandStep", "fleet.markerFormula"),
        ("naval.movesBaseValue", "fleet.moves.baseFormula"),
        ("naval.movesCarriedArmyAddend", "fleet.moves.carriedArmyPenaltyFormula"),
        ("naval.movesCarriedArmyTroopDivisor", "fleet.moves.carriedArmyPenaltyFormula"),
        ("naval.movesShipDivisor", "fleet.moves.baseFormula"),
        ("naval.movesShipOffset", "fleet.moves.baseFormula"),
        ("naval.orderMaxShips", "fleet.maxShipsPerOrder"),
        ("naval.orderMinShips", "fleet.minShipsPerOrder"),
        ("naval.repairCostDivisor", "fleet.repairCostFormula"),
        ("naval.splitMinShips", "fleet.splitMinShips"),
        ("naval.stormAwayFromCoastDamageAddend", "fleet.storm.awayFromCoastMultiplier"),
        ("naval.stormAwayFromCoastDamageMultiplier", "fleet.storm.awayFromCoastMultiplier"),
        ("naval.stormDamageRandomDivisor", "fleet.storm.damagePercentDivisor"),
        ("naval.stormNearCoastDamageDivisor", "fleet.storm.nearCoastDamageDivisor"),
        ("naval.stormShipLossDamageThreshold", "fleet.storm.shipLossDamageThreshold"),
        ("naval.stormTripleDamageCap", "fleet.storm.coveredCellTripleCap"),
        ("naval.stormWinterDamageCap", "fleet.storm.winterDoublingCap"),
        ("naval.stormWinterSpikeChanceDenominator", "fleet.storm.winterAndAwayRareCatastrophe"),
        ("naval.stormWinterSpikeDamage", "fleet.storm.winterAndAwayRareCatastrophe"),
        ("naval.transportTroopsPerShip", "fleet.embarkCapacityPerShip"),
        ("naval.zeroSupplyMovesPenalty", "fleet.condition.zeroSupplyMovesLoss"),
        ("newsLog.messageByteLength", "newsMessage.weekHeader"),
        ("newsLog.ringBufferSlots", "caps.maxNewsSlots"),
        // T146 (T76 follow-up #774 item 3): the three T76-added recruitment constants that had a
        // corpus id but no map row, so the exporter cited their values but never cross-checked them.
        // The values already agree (50, 4, 1); these rows make the cross-check real.
        ("recruitment.mercenaryAiHireMinMoney", "mercenary.aiHireMoneyThreshold"),
        ("recruitment.mercenaryRestockEmptyRollDenominator", "mercenary.restock.emptyRollDenominator"),
        ("recruitment.mercenaryRestockEmptyRollRefillCeiling", "mercenary.restock.emptyRollRefillCeiling"),
        ("recruitment.mercenaryRestockReplaceRollDenominator", "mercenary.restock.replaceRollDenominator"),
        ("recruitment.mercenaryRestockReplaceRollFloor", "mercenary.restock.replaceRollFloor"),
        ("recruitment.mercenaryRestockTemplateDrawCount", "mercenary.restock.templateDrawCount"),
        ("recruitment.mercenaryRestockTroopsScaleNumerator", "mercenary.restock.troopsScaleNumerator"),
        ("recruitment.mercenaryRestockTroopsScaleDenominator", "mercenary.restock.troopsScaleDenominator"),
        ("recruitment.mercenaryRestockQualityFloor", "mercenary.restock.qualityFloor"),
        ("recruitment.mercenaryRestockQualityCeiling", "mercenary.restock.qualityCeiling"),
        ("recruitment.mercenaryRestockQualityRaise", "mercenary.restock.qualityRaise"),
        ("recruitment.mercenaryRestockQualityJitterSteps", "mercenary.restock.qualityJitterSteps"),
        ("recruitment.mercenaryHireRangeAiSeat", "mercenary.aiHireRadius"),
        ("recruitment.mercenaryHireRangeHumanSeat", "mercenary.playerHireRange"),
        ("recruitment.mercenaryHireTroopDivisor", "mercenary.hireCostFormula"),
        ("recruitment.mercenaryPoolSlots", "caps.maxMercenarySlots"),
        ("recruitment.mercenaryUpkeepQualityDivisor", "mercenary.upkeepFormula"),
        // Review round 1 B2: a same-named scalar corpus id exists (100 == 100); genuinely diffed.
        ("recruitment.mobilizationCapPercent", "recruitment.mobilizationCapPercent"),
        // T155 (#515, #904): the capital-or-75% recruitment gate's threshold (75); same-named scalar
        // corpus id, genuinely diffed (75 == 75).
        ("recruitment.recruitTownMinFortificationPercent", "recruitment.recruitTownMinFortificationPercent"),
        ("recruitment.troopsPerCostUnit", "recruitment.costFormula.initial"),
        ("siege.archerStrengthMultiplier", "capture.attackerSiegeStrengthArcherMultiplier"),
        ("siege.defenderFortificationWeight", "capture.siegeDefenderStrengthFormula"),
        ("siege.defenderLoyaltyWeight", "capture.siegeDefenderStrengthFormula"),
        ("siege.defenderNonAllegiantDenominator", "capture.nonAllegiantDefenderPenalty"),
        ("siege.defenderNonAllegiantNumerator", "capture.nonAllegiantDefenderPenalty"),
        ("siege.defenderPopulationWeight", "capture.siegeDefenderStrengthFormula"),
        ("siege.highLoyaltyBonusDenominator", "capture.fortBonusMultiplier"),
        ("siege.highLoyaltyBonusNumerator", "capture.fortBonusMultiplier"),
        ("siege.highLoyaltyThreshold", "capture.fortBonusThreshold"),
        ("siege.powerDivisor", "capture.siegeDefenderStrengthFormula"),
        ("terrain.moveCosts.0.moveCost", "terrain.moveCost.code0"),
        ("terrain.moveCosts.1.moveCost", "terrain.moveCost.code1"),
        ("terrain.moveCosts.10.moveCost", "terrain.moveCost.code10"),
        ("terrain.moveCosts.11.moveCost", "terrain.moveCost.code11"),
        ("terrain.moveCosts.2.moveCost", "terrain.moveCost.code2"),
        ("terrain.moveCosts.3.moveCost", "terrain.moveCost.code3"),
        ("terrain.moveCosts.4.moveCost", "terrain.moveCost.code4"),
        ("terrain.moveCosts.5.moveCost", "terrain.moveCost.code5"),
        ("terrain.moveCosts.6.moveCost", "terrain.moveCost.code6"),
        ("terrain.moveCosts.7.moveCost", "terrain.moveCost.code7"),
        ("terrain.moveCosts.8.moveCost", "terrain.moveCost.code8"),
        ("terrain.moveCosts.9.moveCost", "terrain.moveCost.code9"),
        ("unitTypes.0.combatPowerWeight", "unitType.lightInfantry.powerWeight"),
        ("unitTypes.0.moves", "unitType.lightInfantry.moves"),
        ("unitTypes.0.quarterlyPrice", "unitType.lightInfantry.recruitCostQuarterly"),
        ("unitTypes.0.range", "unitType.lightInfantry.range"),
        ("unitTypes.0.recruitCost", "unitType.lightInfantry.recruitCostInitial"),
        ("unitTypes.0.shots", "unitType.lightInfantry.shots"),
        ("unitTypes.0.standardBattalionSize", "unitType.lightInfantry.battalionSize"),
        ("unitTypes.1.combatPowerWeight", "unitType.heavyInfantry.powerWeight"),
        ("unitTypes.1.moves", "unitType.heavyInfantry.moves"),
        ("unitTypes.1.quarterlyPrice", "unitType.heavyInfantry.recruitCostQuarterly"),
        ("unitTypes.1.range", "unitType.heavyInfantry.range"),
        ("unitTypes.1.recruitCost", "unitType.heavyInfantry.recruitCostInitial"),
        ("unitTypes.1.shots", "unitType.heavyInfantry.shots"),
        ("unitTypes.1.standardBattalionSize", "unitType.heavyInfantry.battalionSize"),
        ("unitTypes.2.combatPowerWeight", "unitType.archers.powerWeight"),
        ("unitTypes.2.moves", "unitType.archers.moves"),
        ("unitTypes.2.quarterlyPrice", "unitType.archers.recruitCostQuarterly"),
        ("unitTypes.2.range", "unitType.archers.range"),
        ("unitTypes.2.recruitCost", "unitType.archers.recruitCostInitial"),
        ("unitTypes.2.shots", "unitType.archers.shots"),
        ("unitTypes.2.standardBattalionSize", "unitType.archers.battalionSize"),
        ("unitTypes.3.combatPowerWeight", "unitType.lightCavalry.powerWeight"),
        ("unitTypes.3.moves", "unitType.lightCavalry.moves"),
        ("unitTypes.3.quarterlyPrice", "unitType.lightCavalry.recruitCostQuarterly"),
        ("unitTypes.3.range", "unitType.lightCavalry.range"),
        ("unitTypes.3.recruitCost", "unitType.lightCavalry.recruitCostInitial"),
        ("unitTypes.3.shots", "unitType.lightCavalry.shots"),
        ("unitTypes.3.standardBattalionSize", "unitType.lightCavalry.battalionSize"),
        ("unitTypes.4.combatPowerWeight", "unitType.heavyCavalry.powerWeight"),
        ("unitTypes.4.moves", "unitType.heavyCavalry.moves"),
        ("unitTypes.4.quarterlyPrice", "unitType.heavyCavalry.recruitCostQuarterly"),
        ("unitTypes.4.range", "unitType.heavyCavalry.range"),
        ("unitTypes.4.recruitCost", "unitType.heavyCavalry.recruitCostInitial"),
        ("unitTypes.4.shots", "unitType.heavyCavalry.shots"),
        ("unitTypes.4.standardBattalionSize", "unitType.heavyCavalry.battalionSize"),
        // T122: the per-type shooting-vulnerability weight (+0x20), read by the tactical shot formula.
        ("unitTypes.0.shotVulnerability", "unitType.lightInfantry.shotVulnerability"),
        ("unitTypes.1.shotVulnerability", "unitType.heavyInfantry.shotVulnerability"),
        ("unitTypes.2.shotVulnerability", "unitType.archers.shotVulnerability"),
        ("unitTypes.3.shotVulnerability", "unitType.lightCavalry.shotVulnerability"),
        ("unitTypes.4.shotVulnerability", "unitType.heavyCavalry.shotVulnerability"),
        ("victory.hardEndYearBc", "victory.yearLimitBC"),
        ("victory.totalConquestRequiresEveryCity", "victory.allCitiesThreshold"),
    };
}
