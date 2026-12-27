using Godot;

namespace IC2.Slice.UI;

/// <summary>Independent presentation clocks. Neither changes orders or simulation time.</summary>
public static class ObserverPlaybackControls
{
    private static int Percent(bool tactical) => tactical
        ? SettingsScreen.Current.ObserverBattleSpeedPercent : SettingsScreen.Current.ObserverSpeedPercent;

    public static void Synchronize(OptionButton speed, bool tactical = false)
    {
        var percent = Percent(tactical);
        for (var i = 0; i < speed.ItemCount; i++)
            if (speed.GetItemId(i) == percent) { speed.Select(i); return; }
        speed.AddItem($"{percent / 100.0:0.##}x", percent);
        speed.Select(speed.ItemCount - 1);
    }

    public static OptionButton SpeedChoice(bool tactical = false)
    {
        var speed = new OptionButton { Name = tactical ? "ObserverBattleSpeed" : "ObserverSpeed" };
        foreach (var percent in new[] { 25, 50, 100, 200, 400, 800 }.Append(Percent(tactical)).Distinct().Order())
            speed.AddItem($"{percent / 100.0:0.##}x", percent);
        Synchronize(speed, tactical);
        speed.TooltipText = tactical ? "Tactical battle speed" : "Campaign map speed";
        speed.ItemSelected += index =>
        {
            var value = speed.GetItemId((int)index);
            var current = SettingsScreen.Current;
            SettingsScreen.Commit(tactical ? current with { ObserverBattleSpeedPercent = value }
                : current with { ObserverSpeedPercent = value });
        };
        return speed;
    }
}
