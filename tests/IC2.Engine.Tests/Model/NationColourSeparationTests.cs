using IC2.Engine.Model;
using IC2.Engine.Serialization;
using IC2.Slice.Assets;
using Xunit;
using ModelTestPaths = IC2.Engine.Tests.Model.TestPaths;

namespace IC2.Engine.Tests.Model;

/// <summary>
/// #2177: the authored worlds' own hues sat too close together to tell two nations apart (Epirus and Rome in
/// Mediterranean, 280 BC, the scenario's two antagonists). Every authored world now takes the browser's v0.13.0
/// sixteen-swatch palette, the one built and checked for colour-vision separation, and this test is the gate:
/// any two nations' field colours stay at least 8 apart in OKLab under normal vision and under simulated
/// protanopia and deuteranopia (Machado, Oliveira and Fernandes 2009), the threshold that palette was checked
/// against, and each nation's figure is the desktop's contrast ink for its field with the battle triple
/// (field, white, figure).
/// </summary>
/// <remarks>
/// The original-derived <c>classical-mediterranean</c> world keeps the original's colours and is not gated:
/// two of its pairs share a background, as in the original. <c>scripts/recolour-authored-worlds.mjs</c>
/// writes the palette and checks the same rule.
/// </remarks>
public sealed class NationColourSeparationTests
{
    private const double Minimum = 8;
    private const string OriginalWorldId = "classical-mediterranean";

    private static readonly GameDataRepository Shipped = GameDataRepository.Load(ModelTestPaths.DataRoot);

    private static readonly double[][][] Conditions =
    [
        [[1, 0, 0], [0, 1, 0], [0, 0, 1]],
        [[.152286, 1.052583, -.204868], [.114503, .786281, .099216], [-.003882, -.048116, 1.051998]],
        [[.367322, .860646, -.227968], [.280085, .672501, .047413], [-.011820, .042940, .968881]]
    ];

    [Fact]
    public void Every_authored_world_keeps_its_nations_apart()
    {
        var worlds = Shipped.Worlds.Where(world => world.Id != OriginalWorldId).ToArray();
        Assert.True(worlds.Length >= 20, $"the shipped data holds {worlds.Length} authored worlds");

        foreach (var world in worlds)
        {
            for (var i = 0; i < world.Nations.Count; i++)
            {
                for (var j = i + 1; j < world.Nations.Count; j++)
                {
                    var first = world.Nations[i];
                    var second = world.Nations[j];
                    var distance = Distance(first.ColorHex!, second.ColorHex!);
                    Assert.True(distance >= Minimum,
                        $"{world.Id}: {first.Id} ({first.ColorHex}) and {second.Id} ({second.ColorHex}) are {distance:F2} apart; the minimum is {Minimum}");
                }
            }
        }
    }

    [Fact]
    public void Every_authored_nation_draws_its_figure_in_the_contrast_ink_of_its_field()
    {
        foreach (var world in Shipped.Worlds.Where(world => world.Id != OriginalWorldId))
        {
            foreach (var nation in world.Nations)
            {
                var background = MarkerTint.TryParseHtml(nation.ColorHex);
                Assert.NotNull(background);
                var ink = MarkerTint.FallbackForeground(background.Value);
                var expected = $"#{(int)Math.Round(ink.Red * 255):X2}{(int)Math.Round(ink.Green * 255):X2}{(int)Math.Round(ink.Blue * 255):X2}";

                if (nation.GlyphColorHex is not null)
                {
                    Assert.Equal(expected, nation.GlyphColorHex, ignoreCase: true);
                }

                if (nation.BattleColorsHex is not null)
                {
                    Assert.Equal(3, nation.BattleColorsHex.Count);
                    Assert.Equal(nation.ColorHex, nation.BattleColorsHex[0], ignoreCase: true);
                    Assert.Equal("#FFFFFF", nation.BattleColorsHex[1], ignoreCase: true);
                    Assert.Equal(expected, nation.BattleColorsHex[2], ignoreCase: true);
                }
            }
        }
    }

    private static double Distance(string first, string second) => Conditions.Min(matrix =>
        Math.Sqrt(Oklab(Simulate(matrix, first)).Zip(Oklab(Simulate(matrix, second)), (a, b) => (a - b) * (a - b)).Sum()) * 100);

    private static double[] Simulate(double[][] matrix, string hex) =>
        matrix.Select(row => Math.Clamp(Dot(row, Channels(hex).Select(Linear).ToArray()), 0, 1)).ToArray();

    private static double[] Channels(string hex) =>
        new[] { 0, 2, 4 }.Select(index => Convert.ToInt32(hex.TrimStart('#').Substring(index, 2), 16) / 255.0).ToArray();

    private static double Linear(double channel) =>
        channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);

    private static double Dot(double[] row, double[] colour) => row.Zip(colour, (a, b) => a * b).Sum();

    private static double[] Oklab(double[] rgb)
    {
        double[][] toResponses =
        [
            [.4122214708, .5363325363, .0514459929],
            [.2119034982, .6806995451, .1073969566],
            [.0883024619, .2817188376, .6299787005]
        ];
        double[][] toLab =
        [
            [.2104542553, .7936177850, -.0040720468],
            [1.9779984951, -2.4285922050, .4505937099],
            [.0259040371, .7827717662, -.8086757660]
        ];
        var responses = toResponses.Select(row => Math.Cbrt(Dot(row, rgb))).ToArray();
        return toLab.Select(row => Dot(row, responses)).ToArray();
    }
}
