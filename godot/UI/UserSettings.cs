using System.Text.Json;
using System.Text.Json.Serialization;
using IC2.Engine.Model;
using IC2.Slice.Screens;

namespace IC2.Slice.UI;

/// <summary>Null nations means All; an empty list deliberately watches none. UI preferences only.</summary>
public sealed record ObserverWatchPreference(string WorldId, ValueList<string>? Nations);

/// <summary>
/// The player's global settings, remembered across launches in <c>user://settings.json</c>.
/// Display settings never change rules; T207's opt-in automation issues ordinary player commands
/// before a confirmed End turn and can therefore change outcomes. No value is in a native save or ruleset.
/// Godot-free so the tests can link it; <see cref="SettingsScreen"/> applies it.
/// </summary>
public sealed record UserSettings
{
    public int ObserverBattleSpeedPercent { get; init; } = 50;
    public int ObserverSpeedPercent { get; init; } = 50;
    public bool ObserverFollowMoves { get; init; } = true;
    public bool StrategistImprovedGeneral { get; init; } = true;
    public bool ImprovedDelegatedGeneral { get; init; }
    public bool ComputerBattlesOnMap { get; init; }
    public bool ObserverComputerBattlesOnMap { get; init; } = true;
    public bool? RepeatInterruptedTurn { get; init; }
    public bool ObserverRepeatTurn { get; init; }
    public bool ObserverTacticalBattles { get; init; } = true;
    public ValueList<ObserverWatchPreference> ObserverWatchPreferences { get; init; } = ValueList<ObserverWatchPreference>.Empty;

    public ValueList<string>? WatchedNationsFor(string world) =>
        ObserverWatchPreferences.LastOrDefault(p => p.WorldId == world)?.Nations;

    public UserSettings WithWatchedNations(string world, IEnumerable<string>? nations) => this with
    {
        ObserverWatchPreferences = ValueList.From(ObserverWatchPreferences.Where(p => p.WorldId != world)
            .Append(new(world, nations is null ? null : ValueList.From(nations.Distinct(StringComparer.Ordinal)))))
    };
    /// <summary>The settings file's schema; a file with another number is read as far as it matches.</summary>
    public const int CurrentSchema = 3;

    public const int MaxAutoPurseTargetTalents = 100_000;
    public const int MaxAutoTreasuryReserveTalents = 1_000_000_000;

    /// <summary>The smallest and largest text size, in percent.</summary>
    public const int MinTextScalePercent = 80, MaxTextScalePercent = 160;

    public int Schema { get; init; } = CurrentSchema;

    /// <summary>The asset pack; <see langword="null"/> keeps the loader's default.</summary>
    public string? PackId { get; init; }

    /// <summary>T292d: the folder of the player's own installation, for the local original-assets cache; never uploaded or logged.</summary>
    public string? OriginalInstallPath { get; init; }

    /// <summary>Which artwork the game uses: the authored set (default) or the one built from the player's own installation.</summary>
    public bool UseOriginalAssets { get; init; }

    public bool SoundEnabled { get; init; } = true;

    /// <summary>The master volume, 0 to 100.</summary>
    public int VolumePercent { get; init; } = 100;

    /// <summary>T127's pause after a shot, on <see cref="BattlePauses"/>'s grid.</summary>
    public double BattleShotDelaySeconds { get; init; } = 0.1;

    /// <summary>T127's pause after a melee attack, on <see cref="BattlePauses"/>'s grid.</summary>
    public double BattleAttackDelaySeconds { get; init; } = 0.2;

    /// <summary>One of <see cref="ColorSchemes.All"/>' ids.</summary>
    public string ColorScheme { get; init; } = ColorSchemes.DefaultId;

    /// <summary>One of <see cref="UiFonts.All"/>' ids.</summary>
    public string Font { get; init; } = UiFonts.DefaultId;

    /// <summary>The whole interface's size, in percent (the window's content scale).</summary>
    public int TextScalePercent { get; init; } = 100;

    public bool Fullscreen { get; init; }

    /// <summary>#1280 F7: whether battles between two computer nations pop up a report (T25's default).</summary>
    public bool ShowOtherBattleReports { get; init; } = true;

    /// <summary>#1280 F2: a move click only marks its destination; a second click on it moves. Off by default (the original moves at once).</summary>
    public bool ConfirmMoves { get; init; }

    /// <summary>T280 opt-in: ordinary army clicks remember unfinished journeys.</summary>
    public bool RememberArmyDestinations { get; init; }

    /// <summary>Visibility only. Fresh/legacy preferences hide experimental QOL; saved choices still apply.</summary>
    public bool ShowExperimentalQolSettings { get; init; }

    /// <summary>Opt-in army supply at human turn start, during travel and before End turn.</summary>
    public bool AutoSupplyArmies { get; init; }

    /// <summary>Opt-in quarterly-cost army funding at human turn start, during travel and before End turn.</summary>
    public bool AutoFundArmies { get; init; }

    /// <summary>Opt-in town-to-fleet supply at human turn start, during travel and before End turn.</summary>
    public bool AutoSupplyFleets { get; init; }

    /// <summary>Opt-in fleet purse top-up to quarterly ship upkeep, using ordinary treasury rules.</summary>
    public bool AutoFundFleets { get; init; }

    /// <summary>T208: opt-in repair of eligible fleets beside owned towns.</summary>
    public bool AutoRepairFleets { get; init; }

    /// <summary>T209: opt-in mobilization of every ready slot before confirmed End turn.</summary>
    public bool AutoMobilizeReady { get; init; }

    /// <summary>Obsolete T210 compatibility shape; ignored and never executed (T227).</summary>
    [JsonIgnore]
    public bool AutoRecruitEnabled { get; init; }

    /// <summary>Obsolete compatibility shape; plans are discarded and omitted on write.</summary>
    [JsonIgnore]
    public ValueList<AutoRecruitCityPlan> AutoRecruitPlans { get; init; } = ValueList<AutoRecruitCityPlan>.Empty;

    /// <summary>Legacy preference only; T228 always supplies to maximum.</summary>
    public int AutoSupplyTargetPercent { get; init; } = 100;

    /// <summary>Legacy preference only; T228 derives nominal quarterly regular+mercenary upkeep.</summary>
    public int AutoPurseTargetTalents { get; init; } = 1_000;

    /// <summary>Legacy preference only; T228 imposes no treasury reserve.</summary>
    public int AutoTreasuryReserveTalents { get; init; } = 1_000;

    /// <summary>Legacy preference only; T228 always supplies fleets to maximum.</summary>
    public int AutoFleetSupplyTargetPercent { get; init; } = 100;

    /// <summary>Legacy preference only; T228 repairs to the loaded maximum condition.</summary>
    public int AutoFleetRepairTargetPercent { get; init; } = 100;

    /// <summary>One of <see cref="MapStyles.All"/>' ids: the map drawn as tiles (the default) or painted.</summary>
    public string MapStyle { get; init; } = MapStyles.DefaultId;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// The settings in <paramref name="path"/>, normalised; the defaults when the file is missing or is
    /// not a settings object. Never throws: settings must not stop the game from starting.
    /// </summary>
    public static UserSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new UserSettings();
            }

            return (JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(path), Json) ?? new UserSettings()).Normalized();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return new UserSettings();
        }
    }

    /// <summary>Writes the normalised settings to <paramref name="path"/>; false when it could not.</summary>
    public bool TrySave(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(Normalized(), Json));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Every value clamped or snapped into range; unknown ids and malformed colours fall back.</summary>
    public UserSettings Normalized() => this with
    {
        Schema = CurrentSchema,
        ObserverBattleSpeedPercent = Math.Clamp(ObserverBattleSpeedPercent, 25, 800),
        ObserverSpeedPercent = Math.Clamp(ObserverSpeedPercent, 25, 800),
        ObserverWatchPreferences = ValueList.From((ObserverWatchPreferences ?? ValueList<ObserverWatchPreference>.Empty)
            .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.WorldId)).GroupBy(p => p.WorldId)
            .Select(g => g.Last())),
        PackId = string.IsNullOrWhiteSpace(PackId) ? null : PackId.Trim(),
        OriginalInstallPath = string.IsNullOrWhiteSpace(OriginalInstallPath) ? null : OriginalInstallPath.Trim(),
        VolumePercent = Math.Clamp(VolumePercent, 0, 100),
        BattleShotDelaySeconds = BattlePauses.SnapShot(BattleShotDelaySeconds),
        BattleAttackDelaySeconds = BattlePauses.SnapAttack(BattleAttackDelaySeconds),
        ColorScheme = ColorSchemes.ById(ColorScheme).Id,
        Font = UiFonts.ById(Font).Id,
        TextScalePercent = Math.Clamp(TextScalePercent, MinTextScalePercent, MaxTextScalePercent),
        MapStyle = MapStyles.ById(MapStyle).Id,
        AutoSupplyTargetPercent = Math.Clamp(AutoSupplyTargetPercent, 0, 100),
        AutoPurseTargetTalents = Math.Clamp(AutoPurseTargetTalents, 0, MaxAutoPurseTargetTalents),
        AutoTreasuryReserveTalents = Math.Clamp(AutoTreasuryReserveTalents, 0, MaxAutoTreasuryReserveTalents),
        AutoFleetSupplyTargetPercent = Math.Clamp(AutoFleetSupplyTargetPercent, 0, 100),
        AutoFleetRepairTargetPercent = Math.Clamp(AutoFleetRepairTargetPercent, 0, 100),
        AutoRecruitEnabled = false,
        AutoRecruitPlans = ValueList<AutoRecruitCityPlan>.Empty,
    };

    /// <summary>The <see cref="BattleSpeed"/> preset these pauses match, or <see langword="null"/> for custom values.</summary>
    public BattleSpeed? BattleSpeedPreset => BattleSpeeds.Match(BattleShotDelaySeconds, BattleAttackDelaySeconds);

    /// <summary>These settings with <paramref name="speed"/>'s pauses.</summary>
    public UserSettings WithBattleSpeed(BattleSpeed speed) =>
        this with { BattleShotDelaySeconds = speed.ShotSeconds, BattleAttackDelaySeconds = speed.AttackSeconds };

    /// <summary>
    /// The colours the interface is drawn with: the chosen scheme's. The custom background and text colours were
    /// removed (the owner's decision of 2026-10-22); an older settings file's values for them are ignored on load.
    /// </summary>
    public ColorScheme ResolvedColors() => ColorSchemes.ById(ColorScheme);
}

public sealed record AutoRecruitCityPlan(string WorldId, string CityId, string UnitTypeId,
    int Troops, int TargetQueued);

/// <summary>How the strategic map draws its terrain.</summary>
public sealed record MapStyle(string Id, string Name);

/// <summary>
/// The owner's request of 2026-10-21: "Classic tiles" lays one patterned 32-px tile per cell, as the
/// original draws its map, and is the default; "Painted" is T148's blended surface. [designed]
/// </summary>
public static class MapStyles
{
    public const string Tiles = "tiles";
    public const string Painted = "painted";
    public const string DefaultId = Tiles;

    public static readonly IReadOnlyList<MapStyle> All = new[]
    {
        new MapStyle(Tiles, "Classic tiles"),
        new MapStyle(Painted, "Painted"),
    };

    /// <summary>The style with <paramref name="id"/>, or the default.</summary>
    public static MapStyle ById(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];
}

/// <summary>A named battle-speed preset over T127's two pauses.</summary>
public sealed record BattleSpeed(string Id, string Name, double ShotSeconds, double AttackSeconds);

/// <summary>#1293: Slow / Normal / Fast / Instant over T127's pause grid. [designed]</summary>
public static class BattleSpeeds
{
    public static readonly IReadOnlyList<BattleSpeed> All = new[]
    {
        new BattleSpeed("slow", "Slow", 0.3, 0.5),
        new BattleSpeed("normal", "Normal", 0.1, 0.2),
        new BattleSpeed("fast", "Fast", 0.03, 0.05),
        new BattleSpeed("instant", "Instant", 0.0, 0.0),
    };

    /// <summary>The preset with exactly these pauses, or <see langword="null"/>.</summary>
    public static BattleSpeed? Match(double shotSeconds, double attackSeconds) =>
        All.FirstOrDefault(s => Math.Abs(s.ShotSeconds - shotSeconds) < 0.000001 && Math.Abs(s.AttackSeconds - attackSeconds) < 0.000001);
}

/// <summary>
/// One interface colour scheme, as <c>#RRGGBB</c> per role of <c>AppTheme.tres</c>'s <c>App/colors</c>:
/// <see cref="Background"/> behind every screen, <see cref="Panel"/> and <see cref="Raised"/> for
/// panels and buttons, <see cref="Text"/>, <see cref="Muted"/> for secondary text, <see cref="Accent"/>
/// for headings, borders and focus.
/// </summary>
public sealed record ColorScheme(string Id, string Name, string Background, string Panel, string Raised, string Text, string Muted, string Accent);

/// <summary>
/// #1293: the curated colour schemes. "Dark" is <c>AppTheme.tres</c>'s own palette; Parchment is the default
/// (the owner's decision of 2026-10-22). [designed]
/// </summary>
public static class ColorSchemes
{
    public const string DefaultId = "parchment";

    /// <summary>The scheme whose colours <c>AppTheme.tres</c> itself carries.</summary>
    public const string ThemePaletteId = "dark";

    public static readonly IReadOnlyList<ColorScheme> All = new[]
    {
        new ColorScheme(DefaultId, "Parchment (default)", "#E8DCC0", "#F3EAD3", "#DCCBA6", "#2A2016", "#433728", "#8A4B12"),
        new ColorScheme("dark", "Dark", "#14110D", "#1E1912", "#2C251B", "#EDE3CC", "#B8AB8E", "#D9A55B"),
        new ColorScheme("contrast", "High contrast", "#000000", "#101010", "#262626", "#FFFFFF", "#E0E0E0", "#FFD23F"),
        new ColorScheme("slate", "Slate blue", "#11161F", "#1A2230", "#263247", "#E3E9F2", "#A5B2C6", "#6FB3E8"),
    };

    /// <summary>The scheme with <paramref name="id"/>, or the default.</summary>
    public static ColorScheme ById(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];

    /// <summary><c>#RRGGBB</c> in upper case for a 6-digit hex colour (the <c>#</c> optional), else <see langword="null"/>.</summary>
    public static string? NormalizeHex(string? hex)
    {
        var text = hex?.Trim().TrimStart('#');
        return text is { Length: 6 } && text.All(Uri.IsHexDigit) ? "#" + text.ToUpperInvariant() : null;
    }
}

/// <summary>A bundled interface font: its id, its caption and its file under <c>res://Assets/Fonts</c>.</summary>
public sealed record UiFont(string Id, string Name, string ResourcePath);

/// <summary>
/// #1293: the curated body fonts, all bundled under the SIL Open Font License 1.1. Atkinson Hyperlegible is the
/// default (the owner's decision of 2026-10-22).
/// </summary>
public static class UiFonts
{
    public const string DefaultId = "atkinson";

    public static readonly IReadOnlyList<UiFont> All = new[]
    {
        new UiFont(DefaultId, "Atkinson Hyperlegible (default, easy reading)", "res://Assets/Fonts/AtkinsonHyperlegible/AtkinsonHyperlegible-Regular.ttf"),
        new UiFont("source-sans", "Source Sans 3", "res://Assets/Fonts/SourceSans3/SourceSans3-wght.ttf"),
        new UiFont("garamond", "EB Garamond (classical serif)", "res://Assets/Fonts/EBGaramond/EBGaramond-Regular.ttf"),
    };

    /// <summary>The font with <paramref name="id"/>, or the default.</summary>
    public static UiFont ById(string? id) => All.FirstOrDefault(f => f.Id == id) ?? All[0];
}
