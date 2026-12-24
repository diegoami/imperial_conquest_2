using System.Text.Json.Nodes;
using IC2.Host.Orders;
using IC2.Slice.UI;

namespace IC2.Host.Observation;

public sealed record CalendarView(int TurnIndex, int Week, int Season, int YearBc);

public sealed record SeatView(string NationId, string Name, SeatKind Kind, bool Active, bool Fallen);

public sealed record SeatSummaryView(
    string NationId,
    string Name,
    string? CapitalCityId,
    int Treasury,
    int Unity,
    int TaxRatePercent,
    int TaxBase,
    int Cities,
    int Armies,
    int Fleets,
    int IdleArmies,
    int IdleFleets);

public sealed record DecisionView(string Kind, string Id, string Text);

public sealed record CampaignStatusView(
    string CampaignId,
    string ScenarioId,
    int Seq,
    CalendarView Calendar,
    string? ActiveNationId,
    bool IsGameOver,
    bool BattleOpen,
    SeatSummaryView You,
    IReadOnlyList<SeatView> Seats,
    IReadOnlyList<DecisionView> Decisions);

public sealed record MapMarker(int X, int Y, string Kind, string Id, string Nation);

public sealed record MapView(
    int X,
    int Y,
    int Width,
    int Height,
    int WorldWidth,
    int WorldHeight,
    IReadOnlyList<string> Rows,
    IReadOnlyList<string> Legend,
    IReadOnlyList<MapMarker> Markers);

public sealed record NationRow(
    string Id,
    string Name,
    bool Computer,
    bool Eliminated,
    int Cities,
    int Armies,
    int Fleets,
    int Treasury,
    int Unity,
    string? RelationToYou);

public sealed record UnitView(string UnitTypeId, int Troops, int Quality, string? Name, bool Mercenary);

public sealed record ArmyRow(
    string Id, string Nation, int X, int Y, int Moves, int Morale, int Troops, int Units,
    int SupplyTons, int Money, bool Aboard, string? AboardFleetId, int FieldStrength, int? SiegeStrength);

public sealed record FleetRow(
    string Id, string Nation, int X, int Y, int Moves, int Ships, int ConditionPercent,
    int SupplyTons, int Money, bool UnderConstruction, string? BuildCityId, string? CarriedArmyId);

public sealed record CityRow(
    string Id, string Name, string Owner, int X, int Y, int PopulationThousands, int FortificationCode,
    int SupplyTons, int Loyalty, bool Capital, int Garrison);

public sealed record CityQuery(string? NationId = null, bool Compact = false, string? Near = null, int Within = 0, int? ChangedSinceSeq = null);

public sealed record CityTable(int Seq, IReadOnlyList<CityRow> Cities, string? Columns, IReadOnlyList<string>? Rows);

public sealed record RelationView(string NationId, string Name, string Relation);

public sealed record TrainingView(
    int SlotIndex, string UnitTypeId, int Troops, int StateCode, string CityId, int ReadyAtStateCode, bool Ready, string? JoinsArmyId);

public sealed record MercenaryView(int SlotIndex, int X, int Y, string UnitTypeId, int Troops, int Quality);

public sealed record NationView(
    NationRow Nation,
    int TaxRatePercent,
    string? CapitalCityId,
    int TaxIncome,
    int TaxBaseQuarterShare,
    int TradeIncome,
    int CityAndWealthUpkeep,
    int ShipUpkeep,
    int RecruitmentSlotUpkeep,
    int RegularsUpkeep,
    int MercenariesPay,
    int DebtLimit,
    IReadOnlyList<RelationView> Relations,
    IReadOnlyList<TrainingView> Training,
    IReadOnlyList<MercenaryView> Mercenaries);

public sealed record CityView(CityRow City, bool Coastal, int FortificationPercent, IReadOnlyList<UnitView> Garrison, IReadOnlyList<TrainingView> Training, int? DefenceStrength);

public sealed record ForceView(string Kind, string Id, string Nation, int X, int Y, int Moves, IReadOnlyList<UnitView> Units,
    int? Morale, int? FieldStrength, int? SiegeStrength);

public sealed record EventView(int Seq, string Kind, IReadOnlyDictionary<string, string> Properties);

public sealed record EventsView(int SinceSeq, int NextSeq, IReadOnlyList<EventView> Events, IReadOnlyList<string> News, int HeldAfterSeq);

public sealed record NumberChange(int From, int To);

public sealed record CityOwnerChange(string CityId, string From, string To);

public sealed record DigestBattle(
    int Seq, string Kind, string AttackerId, string AttackerNationId, string DefenderId, string DefenderNationId,
    int AttackerPower, int DefenderPower, string WinnerNationId);

public sealed record ForceMark(int X, int Y, int Size, int Condition);

public sealed record ForceChange(string Id, ForceMark? From, ForceMark? To);

public sealed record RelationChange(string NationId, string From, string To);

public sealed record TurnDigestView(
    int FromSeq,
    int ToSeq,
    int FromTurnIndex,
    int ToTurnIndex,
    bool Complete,
    NumberChange Treasury,
    NumberChange Unity,
    NumberChange CitiesHeld,
    IReadOnlyList<CityOwnerChange> CityOwners,
    IReadOnlyList<DigestBattle> Battles,
    IReadOnlyList<ForceChange> Armies,
    IReadOnlyList<ForceChange> Fleets,
    IReadOnlyList<RelationChange> Relations,
    IReadOnlyList<int> TrainingReady,
    IReadOnlyList<string> NationsEliminated,
    IReadOnlyList<string> News);

public sealed record SubmittedOrder(
    int Seq, int TurnIndex, string? RequestId, string? Verb, string? Line, bool Executed, bool Accepted, string? Code, string? Message);

public sealed record SubmittedOrdersView(int Seq, int SinceSeq, IReadOnlyList<SubmittedOrder> Orders);

public sealed record PlanRefusal(string Code, string Message);

public sealed record MoveOption(int X, int Y, int Cost);

public sealed record MovesView(string UnitId, string Kind, int MovesLeft, IReadOnlyList<MoveOption> Tiles, IReadOnlyList<string>? Rows = null);

public sealed record AttackOption(
    string TargetId,
    string Kind,
    string TargetNation,
    bool Legal,
    string? Code,
    string? Message,
    int? AttackerStrength,
    int? DefenderStrength,
    bool DeclaresWar,
    IReadOnlyList<string> WarBeginsWith,
    IReadOnlyList<string> AgreementsEnded,
    bool OpensBattle);

public sealed record AttackOptionsView(string AttackerId, string Kind, IReadOnlyList<AttackOption> Options);

public sealed record FortifyQuote(int CurrentPercent, int MaxPercent, int MaxPoints, int CostPerPoint, string? Refusal);

public sealed record RecruitQuote(string UnitTypeId, int MinTroops, int MaxTroops, int CostForMax, int QuarterlyForMax, string? Refusal);

public sealed record FleetQuote(int MinShips, int MaxShips, int CostPerShip, string? BuildCityId, string? Refusal);

public sealed record CityOrdersView(string CityId, FortifyQuote Fortify, IReadOnlyList<RecruitQuote> Recruit, FleetQuote Fleet);

public sealed record TaxPreviewView(int Rate, int Income, int Treasury, int TaxBase);

public sealed record RulesView(string Topic, IReadOnlyList<HowToPlaySection>? Sections, IReadOnlyList<OrderReferenceView>? Orders, JsonObject? Facts);

public sealed record OrderReferenceView(string Verb, IReadOnlyList<OrderShape> Arguments);

public sealed record PlanResult<T>(T? Value, PlanRefusal? Refusal);
