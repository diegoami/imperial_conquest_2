using IC2.Engine.Model;
using IC2.Engine.Battle.Tactical.General;
using IC2.Experiments;
var sizes = new Dictionary<string,int> { ["heavy_infantry"]=6000, ["light_infantry"]=15000, ["archers"]=3500, ["heavy_cavalry"]=2500, ["light_cavalry"]=7000 };
string[] mixed = ["heavy_infantry","archers","light_infantry","heavy_cavalry","light_cavalry"];
string[] armored = ["heavy_infantry","heavy_infantry","heavy_cavalry","archers","heavy_infantry"];
ArmyState Army(ArmyState army, string[] units) => army with
{
    Units = ValueList.From(units.Select((type,i) => new UnitSlot(0,type,sizes[type],5,$"Unit {i}"))),
    SupplyTons = units.Sum(t=>sizes[t])/100
};
using var file = new StreamWriter(new FileStream(args[0], FileMode.CreateNew));
file.WriteLine("seed,attacking,core,enemy,count,added,won,start,lost");
foreach (var attack in new[]{true,false})
foreach (var core in new[]{mixed,armored})
foreach (var enemy in new[]{mixed,armored})
foreach (var count in new[]{6,8,10})
foreach (var seed in Enumerable.Range(71001,24))
foreach (var kind in sizes.Keys.Prepend("none"))
{
    var match = new TacticalArena.Match("development",(ulong)seed,"mixed","mixed",100);
    var state = TacticalArena.Prepare(match);
    var mine = state.Armies[attack?0:1].Nation;
    var own = kind=="none" ? core : core.Append(kind).ToArray();
    var foe = enemy.Concat(enemy).Take(count).ToArray();
    state = state with
    {
        Nations = ValueList.From(state.Nations.Select(n=>n with { Control=n.Id==mine ? SeatControl.Human : SeatControl.Ai })),
        Armies = ValueList.From(state.Armies.Select(a=>Army(a,a.Nation==mine?own:foe)))
    };
    var focus = new FocusV3(true);
    var ai = new ComputerGeneral();
    var r = TacticalArena.PlayTactical(match,state,attack?focus:ai,attack?ai:focus,1000);
    if(r.Outcome=="watchdog") throw new Exception("incomplete");
    var won = (r.Outcome=="attacker")==attack;
    file.WriteLine($"{seed},{attack},{(core==mixed?"mixed":"armored")},{(enemy==mixed?"mixed":"armored")},{count},{kind},{(won?1:0)},{own.Sum(k=>sizes[k])},{(attack?r.AttackerLost:r.DefenderLost)}");
}
