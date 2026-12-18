using IC2.Engine.Model;
using IC2.Slice.Assets;
using IC2.Slice.Screens;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class TacticalBoard
{
    private static readonly string[] PieceKeys = BattleAssetKeys.UnitTypes.Concat(["light_chariot", "heavy_chariot"])
        .SelectMany(type => Enumerable.Range(0, BattleAssetKeys.Sizes.Count).Select(size => BattleAssetKeys.UnitIcon(type, size)))
        .ToArray();

    [Parameter] public World? World { get; set; }

    private (World? World, string Attacker, string Defender)? _artSource;
    private Dictionary<string, string> _pieceArt = new(StringComparer.Ordinal);

    private async Task UpdateBattleArt()
    {
        var view = Board.Model.View;
        var source = (World, view.AttackerNationId, view.DefenderNationId);
        if (_artSource == source)
            return;

        _artSource = source;
        try
        {
            var palette = new[]
            {
                Replacements(BattleIconTint.ForNation(World, source.AttackerNationId)),
                Replacements(BattleIconTint.ForNation(World, source.DefenderNationId))
            };
            var images = await BattleArtJs.InvokeAsync<Dictionary<string, string>>("ic2BattleArt.prepare", PieceKeys, palette);
            if (_artSource == source)
            {
                _pieceArt = images;
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (JSException)
        {
            // Text counters remain available if the browser cannot decode an image.
        }
    }

    private static Dictionary<int, int> Replacements(BattleIconColors? palette)
    {
        static int Rgb((byte R, byte G, byte B) color) => (color.R << 16) | (color.G << 8) | color.B;

        return palette is { } colors ? new Dictionary<int, int>
        {
            [Rgb(BattleIconTint.PurpleMarker)] = Rgb(colors.First),
            [Rgb(BattleIconTint.WhiteMarker)] = Rgb(colors.Second),
            [Rgb(BattleIconTint.BlueMarker)] = Rgb(colors.Third)
        } : [];
    }

    private string? PieceArt(BattleCellView cell) => cell.IconKey is { } key
        ? _pieceArt.GetValueOrDefault($"{cell.TintSide}:{key}")
        : null;
}
