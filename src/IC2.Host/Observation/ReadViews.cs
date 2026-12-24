using System.Globalization;
using System.Text;
using IC2.Engine.Armies;
using IC2.Engine.Battle.Commands;
using IC2.Engine.Economy;
using IC2.Engine.Model;
using IC2.Engine.Naval;
using IC2.Engine.Recruitment;
using IC2.Engine.Strength;
using IC2.Host.Campaigns;

namespace IC2.Host.Observation;

public static class ReadViews
{
    public const int MaximumMapWidth = 80;
    public const int MaximumMapHeight = 50;

    private static readonly Dictionary<string, char> Glyphs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sea"] = '~',
        ["Plain"] = '.',
        ["Desert"] = ',',
        ["Forest"] = '"',
        ["Mountains"] = '^',
        ["River"] = '=',
    };

    public static CampaignStatusView Status(CampaignSnapshot snapshot, string nationId)
    {
        var state = snapshot.State;
        var nation = state.NationById(nationId);
        var calendar = state.Calendar;
        var decisions = new List<DecisionView>();
        if (snapshot.PendingPeaceOffers.TryGetValue(nationId, out var peace))
        {
            decisions.Add(new DecisionView("peace_treaty", $"{peace.WinnerNationId}:{peace.LoserNationId}", string.Join(" ", peace.Lines)));
        }

        if (snapshot.ActiveNationId == nationId && snapshot.PendingOffer is { } offer)
        {
            decisions.Add(new DecisionView(
                "diplomatic_offer",
                offer.ProposingNationId,
                $"{Name(state, offer.ProposingNationId)} proposes {RelationName(snapshot.Ruleset, offer.ProposedRelationCode)}."));
        }

        return new CampaignStatusView(
            snapshot.CampaignId,
            state.ScenarioId,
            snapshot.Seq,
            new CalendarView(calendar.TurnIndex, calendar.Week, calendar.SeasonIndex, calendar.YearBc),
            snapshot.ActiveNationId,
            snapshot.IsGameOver,
            snapshot.OpenBattle is not null,
            Summarize(snapshot, nationId),
            snapshot.Seats.Values
                .Where(seat => seat.Kind != SeatKind.Computer || state.NationById(seat.NationId) is { Eliminated: false })
                .OrderBy(seat => seat.NationId, StringComparer.Ordinal)
                .Select(seat => new SeatView(seat.NationId, Name(state, seat.NationId), seat.Kind, seat.IsActive, seat.HasFallen))
                .ToArray(),
            decisions);
    }

    public static SeatSummaryView Summarize(CampaignSnapshot snapshot, string nationId)
    {
        var state = snapshot.State;
        var nation = state.NationById(nationId);
        return new SeatSummaryView(
            nationId,
            nation?.Name ?? nationId,
            nation?.CapitalCityId,
            nation?.Treasury ?? 0,
            nation?.Unity ?? 0,
            nation?.TaxRatePercent ?? 0,
            nation?.TaxBase ?? 0,
            state.Cities.Count(city => city.Owner == nationId),
            state.Armies.Count(army => army.Nation == nationId),
            state.Fleets.Count(fleet => fleet.Nation == nationId),
            state.Armies.Count(army => army.Nation == nationId && army.Moves > 0),
            state.Fleets.Count(fleet => fleet.Nation == nationId && fleet.Moves > 0 && !fleet.IsUnderConstruction));
    }

    public static MapView Map(CampaignSnapshot snapshot, int x, int y, int width, int height)
    {
        var world = snapshot.World;
        var state = snapshot.State;
        x = Math.Clamp(x, 0, Math.Max(0, world.Width - 1));
        y = Math.Clamp(y, 0, Math.Max(0, world.Height - 1));
        width = Math.Clamp(width <= 0 ? MaximumMapWidth : width, 1, Math.Min(MaximumMapWidth, world.Width - x));
        height = Math.Clamp(height <= 0 ? MaximumMapHeight : height, 1, Math.Min(MaximumMapHeight, world.Height - y));

        var (rows, legend) = TerrainRows(world, x, y, width, height);

        var markers = new List<MapMarker>();
        foreach (var city in state.Cities.Where(city => Inside(city.X, city.Y, x, y, width, height)))
        {
            markers.Add(new MapMarker(city.X, city.Y, "city", city.Id, city.Owner));
        }

        foreach (var army in state.Armies.Where(army => Inside(army.X, army.Y, x, y, width, height)))
        {
            markers.Add(new MapMarker(army.X, army.Y, "army", army.Id, army.Nation));
        }

        foreach (var fleet in state.Fleets.Where(fleet => !fleet.IsUnderConstruction && Inside(fleet.X, fleet.Y, x, y, width, height)))
        {
            markers.Add(new MapMarker(fleet.X, fleet.Y, "fleet", fleet.Id, fleet.Nation));
        }

        return new MapView(
            x,
            y,
            width,
            height,
            world.Width,
            world.Height,
            rows,
            legend,
            markers.OrderBy(marker => marker.Y).ThenBy(marker => marker.X).ThenBy(marker => marker.Kind, StringComparer.Ordinal).ToArray());
    }

    public static MapView Terrain(CampaignSnapshot snapshot)
    {
        var (rows, legend) = TerrainRows(snapshot.World, 0, 0, snapshot.World.Width, snapshot.World.Height);
        return new MapView(
            0, 0, snapshot.World.Width, snapshot.World.Height, snapshot.World.Width, snapshot.World.Height, rows, legend, Array.Empty<MapMarker>());
    }

    private static (string[] Rows, string[] Legend) TerrainRows(World world, int x, int y, int width, int height)
    {
        var cells = world.Terrain.Decode(world.Width, world.Height);
        var glyphByCode = GlyphMap(world);
        var idsByGlyph = new Dictionary<char, string>();
        var rows = new List<string>(height);
        for (var row = y; row < y + height; row++)
        {
            var line = new StringBuilder(width);
            for (var column = x; column < x + width; column++)
            {
                var glyph = '?';
                if (world.TileTypeByCode(cells[(row * world.Width) + column]) is { } tileType)
                {
                    glyph = glyphByCode[tileType.Code];
                    if (!idsByGlyph.ContainsKey(glyph))
                    {
                        idsByGlyph[glyph] = tileType.Id;
                    }
                }

                line.Append(glyph);
            }

            rows.Add(line.ToString());
        }

        return (rows.ToArray(), idsByGlyph.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} {pair.Value}").ToArray());
    }

    public static IReadOnlyList<NationRow> Nations(CampaignSnapshot snapshot, string viewerNationId) =>
        snapshot.State.Nations
            .OrderBy(nation => nation.Id, StringComparer.Ordinal)
            .Select(nation => Row(snapshot, nation, viewerNationId))
            .ToArray();

    public static IReadOnlyList<ArmyRow> Armies(CampaignSnapshot snapshot, string? nationId) =>
        snapshot.State.Armies
            .Where(army => nationId is null || army.Nation == nationId)
            .OrderBy(army => army.Nation, StringComparer.Ordinal).ThenBy(army => army.Id, StringComparer.Ordinal)
            .Select(army => new ArmyRow(
                army.Id, army.Nation, army.X, army.Y, army.Moves, army.Morale, army.TotalTroops, army.Units.Count,
                army.SupplyTons, army.Money, army.AboardFleetId is not null, army.AboardFleetId,
                ArmyPower.Compute(army.Units, army.Morale, snapshot.Ruleset), Siege(army, snapshot.Ruleset)))
            .ToArray();

    public static IReadOnlyList<FleetRow> Fleets(CampaignSnapshot snapshot, string? nationId) =>
        snapshot.State.Fleets
            .Where(fleet => nationId is null || fleet.Nation == nationId)
            .OrderBy(fleet => fleet.Nation, StringComparer.Ordinal).ThenBy(fleet => fleet.Id, StringComparer.Ordinal)
            .Select(fleet => new FleetRow(
                fleet.Id, fleet.Nation, fleet.X, fleet.Y, fleet.Moves, fleet.Ships, fleet.ConditionPercent,
                fleet.SupplyTons, fleet.Money, fleet.IsUnderConstruction, fleet.BuildCityId, fleet.CarriedArmyId))
            .ToArray();

    public static IReadOnlyList<CityRow> Cities(CampaignSnapshot snapshot, string? nationId)
    {
        var state = snapshot.State;
        return state.Cities
            .Where(city => nationId is null || city.Owner == nationId)
            .OrderBy(city => city.Owner, StringComparer.Ordinal).ThenBy(city => city.Id, StringComparer.Ordinal)
            .Select(city => City(state, city))
            .ToArray();
    }

    public static NationView? Nation(CampaignSnapshot snapshot, string nationId)
    {
        var state = snapshot.State;
        if (state.NationById(nationId) is not { } nation)
        {
            return null;
        }

        var sheet = BalanceSheet.For(state, nationId, snapshot.Ruleset);
        return new NationView(
            Row(snapshot, nation, nationId),
            nation.TaxRatePercent,
            nation.CapitalCityId,
            sheet.TaxIncome,
            sheet.TaxBaseQuarterShare,
            sheet.TradeIncome,
            sheet.CityAndWealthUpkeep,
            sheet.ShipUpkeep,
            sheet.RecruitmentSlotUpkeep,
            sheet.RegularsUpkeep,
            sheet.MercenariesPay,
            sheet.DebtLimit,
            state.Nations
                .Where(other => other.Id != nationId)
                .OrderBy(other => other.Id, StringComparer.Ordinal)
                .Select(other => new RelationView(other.Id, other.Name, Relation(state, snapshot.Ruleset, nationId, other.Id) ?? "none"))
                .ToArray(),
            nation.RecruitmentSlots.Select((slot, index) => Training(snapshot, nation, slot, index)).ToArray(),
            state.MercenaryPool
                .Where(slot => !string.IsNullOrEmpty(slot.UnitTypeId))
                .Select(slot => new MercenaryView(slot.SlotIndex, slot.X, slot.Y, slot.UnitTypeId, slot.Troops, slot.Quality))
                .ToArray());
    }

    public static CityView? City(CampaignSnapshot snapshot, string cityId, string viewerNationId)
    {
        var state = snapshot.State;
        if (state.CityById(cityId) is not { } city)
        {
            return null;
        }

        return new CityView(
            City(state, city),
            CoastalCity.IsCoastal(city, snapshot.World),
            IC2.Slice.UI.FortifyCityModel.ForCity(state, city, snapshot.Ruleset).CurrentPercent,
            city.Garrison.Select(Unit).ToArray(),
            state.Nations
                .SelectMany(nation => nation.RecruitmentSlots.Select((slot, index) => (nation, slot, index)))
                .Where(entry => entry.slot.TargetCityId == cityId)
                .Select(entry => Training(snapshot, entry.nation, entry.slot, entry.index))
                .ToArray(),
            SiegeDefence.Of(state, snapshot.Ruleset, city, viewerNationId));
    }

    public static ForceView? Force(CampaignSnapshot snapshot, string unitId)
    {
        var state = snapshot.State;
        if (state.ArmyById(unitId) is { } army)
        {
            return new ForceView("army", army.Id, army.Nation, army.X, army.Y, army.Moves, army.Units.Select(Unit).ToArray(),
                army.Morale, ArmyPower.Compute(army.Units, army.Morale, snapshot.Ruleset), Siege(army, snapshot.Ruleset));
        }

        if (state.FleetById(unitId) is { } fleet)
        {
            return new ForceView("fleet", fleet.Id, fleet.Nation, fleet.X, fleet.Y, fleet.Moves, Array.Empty<UnitView>(), null, null, null);
        }

        return null;
    }

    /// <summary>The columns of a compact city row. Ids hold no comma.</summary>
    public const string CityColumns = "id,owner,x,y,populationThousands,fortificationCode,loyalty,supplyTons,garrison,defenceStrength,capital";

    public static string CompactCity(CampaignSnapshot snapshot, CityState city, string viewerNationId)
    {
        var row = City(snapshot.State, city);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{row.Id},{row.Owner},{row.X},{row.Y},{row.PopulationThousands},{row.FortificationCode},{row.Loyalty},{row.SupplyTons},{row.Garrison},{SiegeDefence.Of(snapshot.State, snapshot.Ruleset, city, viewerNationId)},{(row.Capital ? 1 : 0)}");
    }

    public static CityTable Cities(
        CampaignSnapshot snapshot, string viewerNationId, CityQuery query, Func<string, int> changedAtSeq)
    {
        var state = snapshot.State;
        (int X, int Y)? centre = null;
        if (query.Near is { } near)
        {
            centre = state.ArmyById(near) is { } army ? (army.X, army.Y)
                : state.FleetById(near) is { } fleet ? (fleet.X, fleet.Y)
                : state.CityById(near) is { } city ? (city.X, city.Y)
                : throw new ArgumentException($"'near': no army, fleet or city has the id '{near}'.");
        }

        var chosen = state.Cities
            .Where(city => query.NationId is null || city.Owner == query.NationId)
            .Where(city => centre is not { } at || Math.Max(Math.Abs(city.X - at.X), Math.Abs(city.Y - at.Y)) <= query.Within)
            .Where(city => query.ChangedSinceSeq is not { } since || changedAtSeq(city.Id) > since)
            .OrderBy(city => city.Owner, StringComparer.Ordinal).ThenBy(city => city.Id, StringComparer.Ordinal);
        return query.Compact
            ? new CityTable(snapshot.Seq, [], CityColumns, chosen.Select(city => CompactCity(snapshot, city, viewerNationId)).ToArray())
            : new CityTable(snapshot.Seq, chosen.Select(city => City(state, city)).ToArray(), null, null);
    }

    private static int? Siege(ArmyState army, Ruleset ruleset) =>
        BattleCommandRuleset.ArcherUnitTypeIdIn(ruleset) is { } archers
            ? SiegeStrength.Attacker(army.Units, army.Morale, ruleset, archers)
            : null;

    private static TrainingView Training(CampaignSnapshot snapshot, NationState nation, RecruitmentSlot slot, int index)
    {
        var ruleset = snapshot.Ruleset;
        var needed = MobilizationReadiness.MinStateCode(nation.Control, ruleset.Recruitment, ruleset.Flags.SeatAsymmetry);
        var joins = snapshot.State.CityById(slot.TargetCityId) is { } city
            ? MobilizationReceivingArmy.Find(snapshot.State, city, nation, ruleset, slot.Troops)?.Army.Id
            : null;
        return new TrainingView(
            index, slot.UnitTypeId, slot.Troops, slot.StateCode, slot.TargetCityId, needed, slot.StateCode >= needed, joins);
    }

    internal static string? RelationTo(GameState state, Ruleset ruleset, string from, string to) => Relation(state, ruleset, from, to);

    private static NationRow Row(CampaignSnapshot snapshot, NationState nation, string viewerNationId)
    {
        var state = snapshot.State;
        return new NationRow(
            nation.Id,
            nation.Name,
            nation.Control != SeatControl.Human,
            nation.Eliminated,
            state.Cities.Count(city => city.Owner == nation.Id),
            state.Armies.Count(army => army.Nation == nation.Id),
            state.Fleets.Count(fleet => fleet.Nation == nation.Id),
            nation.Treasury,
            nation.Unity,
            nation.Id == viewerNationId ? null : Relation(state, snapshot.Ruleset, viewerNationId, nation.Id));
    }

    private static CityRow City(GameState state, CityState city)
    {
        var capital = state.Nations.Any(nation => nation.CapitalCityId == city.Id);
        return new CityRow(
            city.Id, city.Name, city.Owner, city.X, city.Y, city.PopulationThousands, city.FortificationCode,
            city.SupplyTons, city.Loyalty, capital, city.Garrison.Count);
    }

    private static UnitView Unit(UnitSlot unit) =>
        new(unit.UnitTypeId, unit.Troops, unit.Quality, unit.Name, unit.MercenaryLabel != 0);

    private static string Name(GameState state, string nationId) => state.NationById(nationId)?.Name ?? nationId;

    private static string? Relation(GameState state, Ruleset ruleset, string from, string to)
    {
        var relations = state.Relations;
        if (relations.IndexOf(from) < 0 || relations.IndexOf(to) < 0)
        {
            return null;
        }

        return RelationName(ruleset, relations.Get(from, to));
    }

    private static string? RelationName(Ruleset ruleset, int code)
    {
        var codes = ruleset.Diplomacy.StateCodes;
        return code switch
        {
            var value when value == codes.Peace => "peace",
            var value when value == codes.Trade => "trade",
            var value when value == codes.Alliance => "alliance",
            var value when value == codes.War => "war",
            var value when value < 0 => "cooldown",
            _ => code.ToString(CultureInfo.InvariantCulture),
        };
    }

    private static Dictionary<int, char> GlyphMap(World world)
    {
        var map = new Dictionary<int, char>();
        var taken = new HashSet<char>();
        var spare = new Queue<char>("123456789");
        foreach (var tileType in world.TileTypes.OrderBy(type => type.Code))
        {
            var glyph = GlyphFor(tileType);
            if (!taken.Add(glyph))
            {
                glyph = spare.TryDequeue(out var digit) ? digit : glyph;
            }

            map[tileType.Code] = glyph;
        }

        return map;
    }

    private static char GlyphFor(TileType tileType) =>
        Glyphs.TryGetValue(tileType.Name, out var glyph)
            ? glyph
            : tileType.Name.Length > 0 ? char.ToLowerInvariant(tileType.Name[0]) : '?';

    private static bool Inside(int x, int y, int left, int top, int width, int height) =>
        x >= left && x < left + width && y >= top && y < top + height;
}
