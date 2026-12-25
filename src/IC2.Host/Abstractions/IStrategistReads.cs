using IC2.Host.Observation;

namespace IC2.Host.Abstractions;

public interface IStrategistReads
{
    MapView Map(string seatToken, int x, int y, int width, int height);
    CampaignStatusView Status(string seatToken);
    IReadOnlyList<NationRow> Nations(string seatToken);
    IReadOnlyList<ArmyRow> Armies(string seatToken, string? nationId);
    IReadOnlyList<FleetRow> Fleets(string seatToken, string? nationId);
    NationView? Nation(string seatToken, string nationId);
    CityTable CityTable(string seatToken, CityQuery query);
    ForceView? Force(string seatToken, string unitId);
    PlanResult<MovesView> Moves(string seatToken, string unitId, bool compact = false);
}
