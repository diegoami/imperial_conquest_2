using IC2.Engine.Model;
using IC2.Host.Persistence;

namespace IC2.Experiments;

/// <summary>Collects display changes from the same state transitions that Verify checks.</summary>
internal sealed class ReplayCapture
{
    private sealed record City(string Id, string Name, int X, int Y, string Owner);
    private sealed record Ownership(string CityId, string Owner);
    private sealed record Force(string Id, string Nation, int X, int Y, bool Fleet);
    private sealed record FrameData(int Seq, int Round, int YearBc, int Week, string? Line, bool? Accepted,
        string? Code, string? StateHash, List<Ownership> Captures, Force[] Forces, string[] Removed);

    private City[] _cities = [];
    private readonly Dictionary<string, string> _owners = new(StringComparer.Ordinal);
    private Dictionary<string, Force> _forces = new(StringComparer.Ordinal);
    private readonly List<FrameData> _frames = [];

    public void Frame(GameState state, int round, JournalEntry entry)
    {
        if (_frames.Count == 0)
        {
            _cities = state.Cities.Select(c => new City(c.Id, c.Name, c.X, c.Y, c.Owner)).ToArray();
            foreach (var city in _cities)
            {
                _owners.Add(city.Id, city.Owner);
            }
        }

        var captures = new List<Ownership>();
        foreach (var city in state.Cities)
        {
            if (_owners[city.Id] != city.Owner)
            {
                _owners[city.Id] = city.Owner;
                captures.Add(new Ownership(city.Id, city.Owner));
            }
        }

        var forces = state.Armies.Where(a => !a.IsEmbarked).Select(a => new Force("army:" + a.Id, a.Nation, a.X, a.Y, false))
            .Concat(state.Fleets.Where(f => f.ConstructionTicksRemaining is null)
                .Select(f => new Force("fleet:" + f.Id, f.Nation, f.X, f.Y, true)))
            .ToDictionary(f => f.Id, StringComparer.Ordinal);
        var changed = forces.Values.Where(f => _forces.GetValueOrDefault(f.Id) != f).ToArray();
        var removed = _forces.Keys.Where(id => !forces.ContainsKey(id)).ToArray();
        _forces = forces;

        _frames.Add(new FrameData(entry.Seq, round, state.Calendar.YearBc, state.Calendar.Week,
            entry.Line, entry.Accepted, entry.Code, entry.StateHash, captures, changed, removed));
    }

    public void Write(string path, Manifest manifest, World world, Result result)
    {
        if (_frames[^1].StateHash != result.FinalStateHash ||
            _owners.Values.Count(owner => owner == manifest.Setup.Seat) != result.CitiesAtEnd)
        {
            throw new DivergedException("the visual replay's last frame does not match the verified result");
        }

        var template = File.ReadAllText(Path.Combine(Identity.Root, "tools", "Experiments", "Replay.html"));
        var data = Json.Compact(new
        {
            manifest.RunId,
            manifest.Setup,
            Result = new { result.Outcome, result.Winner, result.Rounds, result.FinalStateHash, result.CitiesAtEnd },
            WorldName = world.Name,
            world.Width,
            world.Height,
            Nations = world.Nations.Select(n => new { n.Id, n.Name }),
            Cities = _cities,
            Frames = _frames,
        }).Replace("<", "\\u003c", StringComparison.Ordinal);

        // Write only after verification passes, and keep any pre-existing export.
        var destination = Path.GetFullPath(path);
        if (File.Exists(destination))
        {
            throw new ArgumentException("Choose a new path for the visual replay.");
        }

        var staging = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(staging, template.Replace("<!-- REPLAY_DATA -->", data, StringComparison.Ordinal));
            File.Move(staging, destination);
        }
        finally
        {
            File.Delete(staging);
        }
    }
}
