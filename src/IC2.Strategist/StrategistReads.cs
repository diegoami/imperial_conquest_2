using IC2.Engine.Model;
using IC2.Host.Abstractions;
using IC2.Host.Campaigns;
using IC2.Host.Observation;

namespace IC2.Experiments;

/// <summary>Project before building reports so power, odds and siege estimates use the same intelligence.</summary>
public sealed class StrategistReads(Func<CampaignSnapshot> source, string nationId, bool playerReports) : IStrategistReads
{
    private CampaignSnapshot? _raw;
    private CampaignSnapshot? _report;

    // One representative per InformationWords band, including the blank above the last adjective.
    public static int Unity(int value) => value < 500 ? 400 : value >= 1000 ? 1000 : value / 100 * 100 + 50;
    private static int Loyalty(int value) => value < 50 ? 35 : value >= 100 ? 100 : value / 10 * 10 + 5;
    private static int Morale(int value) => value < 55 ? 52 : value >= 75 ? 75 : (value - 55) / 4 * 4 + 57;

    private ArmyState Report(ArmyState army) => army.Nation == nationId
        ? army with { Morale = Morale(army.Morale) }
        : army with
        {
            Morale = 65, Moves = 0, Money = 0, SupplyTons = 0,
            // A synthetic row per type. Neither slot boundaries nor order may influence the estimate.
            Units = ValueList.From(army.Units.Where(u => u.Troops > 0).GroupBy(u => u.UnitTypeId)
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new UnitSlot(0, g.Key, g.Sum(u => u.Troops), 5, ""))),
        };

    private CampaignSnapshot Snapshot()
    {
        var current = source();
        if (!playerReports) return current;
        if (ReferenceEquals(current, _raw)) return _report!;
        var state = current.State;
        var view = state with
        {
            Nations = ValueList.From(state.Nations.Select(n => n with { Unity = Unity(n.Unity) })),
            Cities = ValueList.From(state.Cities.Select(c => c with
            {
                Loyalty = Loyalty(c.Loyalty), SupplyTons = c.Owner == nationId ? c.SupplyTons : 0,
            })),
            Armies = ValueList.From(state.Armies.Select(Report)),
        };
        _raw = current;
        return _report = current with { State = view };
    }

    public CampaignStatusView Status(string seatToken) => ReadViews.Status(Snapshot(), nationId);
    public MapView Map(string seatToken, int x, int y, int width, int height) => ReadViews.Map(Snapshot(), x, y, width, height);
    public IReadOnlyList<NationRow> Nations(string seatToken) => ReadViews.Nations(Snapshot(), nationId);
    public IReadOnlyList<ArmyRow> Armies(string seatToken, string? nationId) => ReadViews.Armies(Snapshot(), nationId);
    public IReadOnlyList<FleetRow> Fleets(string seatToken, string? nationId) => ReadViews.Fleets(Snapshot(), nationId);
    public NationView? Nation(string seatToken, string nationId) => ReadViews.Nation(Snapshot(), nationId);
    public CityTable CityTable(string seatToken, CityQuery query) => ReadViews.Cities(Snapshot(), nationId, query, _ => Snapshot().Seq);
    public ForceView? Force(string seatToken, string unitId) => ReadViews.Force(Snapshot(), unitId);

    public PlanResult<MovesView> Moves(string seatToken, string unitId, bool compact = false)
    {
        var plan = PlanViews.Moves(source(), nationId, unitId);
        return compact && plan.Value is { } moves ? plan with { Value = PlanViews.Compact(moves) } : plan;
    }
}
