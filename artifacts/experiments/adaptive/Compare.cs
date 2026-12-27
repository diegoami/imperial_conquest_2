using IC2.Engine.Model;
using IC2.Engine.Battle.Tactical.General;
using IC2.Experiments;
using System.Text.Json;

var sizes = new Dictionary<string,int> { ["heavy_infantry"]=6000, ["light_infantry"]=15000, ["archers"]=3500, ["heavy_cavalry"]=2500, ["light_cavalry"]=7000 };
string[] mixed = ["heavy_infantry","archers","light_infantry","heavy_cavalry","light_cavalry"];
string[] armored = ["heavy_infantry","heavy_infantry","heavy_cavalry","archers","heavy_infantry"];
using var file = new StreamWriter(new FileStream(args[1], FileMode.CreateNew));
file.WriteLine("pair,seed,attacking,enemy,formation,won,start,lost");
foreach (var line in File.ReadLines(args[0]))
{
    using var record = JsonDocument.Parse(line);
    var root = record.RootElement;
    var id = root.GetProperty("pair").GetInt32();
    var slots = Math.Clamp(root.GetProperty("field").GetArrayLength(),6,14);
    foreach (var attack in new[]{true,false})
    foreach (var enemy in new[]{mixed,armored})
    foreach (var seed in Enumerable.Range(74001,8))
    {
        var match = new TacticalArena.Match("development",(ulong)seed,"mixed","mixed",100);
        var state = TacticalArena.Prepare(match);
        var mine = state.Armies[attack?0:1].Nation;
        var foe = Enumerable.Range(0,slots).Select(i=>enemy[i%enemy.Length])
            .Select((t,i)=>new UnitSlot(0,t,sizes[t],5,$"Enemy {i}")).ToArray();
        if (foe.Sum(x=>x.Troops)>100000) throw new Exception("opponent over capacity");
        foreach (var group in new[]{"field","train","afterField","afterTrain"})
        {
            var own = root.GetProperty(group).EnumerateArray().Select((u,i)=>new UnitSlot(u.GetProperty("Mercenary").GetBoolean()?11:0,
                u.GetProperty("UnitTypeId").GetString()!,u.GetProperty("Troops").GetInt32(),u.GetProperty("Quality").GetInt32(),$"Unit {i}")).ToArray();
            ArmyState Army(ArmyState army, UnitSlot[] units) => army with
            {
                Units = ValueList.From(units),
                SupplyTons = units.Sum(t=>t.Troops)/100
            };
            var game = state with
            {
                Nations = ValueList.From(state.Nations.Select(n=>n with { Control=n.Id==mine ? SeatControl.Human : SeatControl.Ai })),
                Armies = ValueList.From(state.Armies.Select(a=>Army(a,a.Nation==mine?own:foe)))
            };
            var focus = new FocusV3(true);
            var ai = new ComputerGeneral();
            var r = TacticalArena.PlayTactical(match,game,attack?focus:ai,attack?ai:focus,1000);
            if(r.Outcome=="watchdog") throw new Exception("incomplete");
            var won = (r.Outcome=="attacker")==attack;
            file.WriteLine($"{id},{seed},{attack},{(enemy==mixed?"mixed":"armored")},{group},{(won?1:0)},{own.Sum(k=>k.Troops)},{(attack?r.AttackerLost:r.DefenderLost)}");
        }
    }
    file.Flush();
}
