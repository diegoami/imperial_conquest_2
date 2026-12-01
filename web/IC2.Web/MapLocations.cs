using IC2.Engine.Model;
using IC2.Engine.Movement;

namespace IC2.Web;

internal static class MapLocations
{
    public static CityState? NearbyCity(GameState state, string nation, GridPoint tile) => state.Cities
        .Where(city => Math.Abs(city.X - tile.X) <= 1 && Math.Abs(city.Y - tile.Y) <= 1)
        .OrderByDescending(city => (city.X, city.Y) == (tile.X, tile.Y))
        .ThenByDescending(city => city.Owner == nation)
        .ThenBy(city => city.Id, StringComparer.Ordinal)
        .FirstOrDefault();
}
