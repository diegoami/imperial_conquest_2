using Godot;

namespace IC2.Slice.UI;

public partial class MainGameScreen
{
    private bool _showObserverToolbar = true;
    private readonly MenuButton _observerMenu = new() { Name = "StrategistMenu", Text = "Strategist", SwitchOnHover = true };

    private void BuildObserverMenu()
    {
        MenuBar.AddChild(_observerMenu);
        var menu = _observerMenu.GetPopup();
        menu.AddCheckItem("Show playback toolbar", 0);
        menu.AddItem("Play", 1);
        menu.AddItem("Pause", 2);
        menu.AddItem("Next round", 3);
        menu.AddItem("Skip current activity", 4);
        menu.AddItem("Latest battles", 5);
        menu.AddSeparator();
        void Choice(string label, OptionButton source)
        {
            var sub = new PopupMenu();
            menu.AddSubmenuNodeItem(label, sub);
            var index = menu.ItemCount - 1;
            menu.AboutToPopup += () => menu.SetItemDisabled(index, source.Disabled);
            void Populate()
            {
                sub.Clear();
                for (int i = 0; i < source.ItemCount; i++)
                {
                    sub.AddRadioCheckItem(source.GetItemText(i), i);
                    sub.SetItemChecked(i, source.Selected == i);
                }
            }
            Populate();
            menu.AboutToPopup += Populate;
            sub.IdPressed += id =>
            {
                if (source.Disabled) return;
                source.Select((int)id);
                source.EmitSignal(OptionButton.SignalName.ItemSelected, id);
            };
        }
        Choice("Campaign speed", ObserverSpeedChoice);
        Choice("Battle speed", ObserverBattleSpeedChoice);
        menu.AddCheckItem("Follow moves", 20);
        menu.AddItem("Watch civilizations…", 21);
        menu.AddCheckItem("Continuous loop", 22);
        menu.AddSeparator();
        if (Session.ObserverStrategistNationId is not null) Choice("Strategist battles", ObserverBattleChoice);
        Choice("Computer battles", _computerMode);
        if (Session.ObserverStrategistNationId is not null) menu.AddCheckItem(_repeatTurn.Text, 23);
        var actions = new[] { ObserverPlayButton, ObserverPauseButton, ObserverRoundButton, ObserverSkipButton, ObserverReportsButton };
        menu.AboutToPopup += () =>
        {
            menu.SetItemChecked(0, _showObserverToolbar);
            for (int i = 0; i < actions.Length; i++) menu.SetItemDisabled(i + 1, actions[i].Disabled);
            menu.SetItemDisabled(menu.GetItemIndex(21), ObserverWatchButton.Disabled);
            foreach (var (id, box) in new[] { (20, ObserverFollowChoice), (22, ObserverLoopChoice), (23, _repeatTurn) })
            {
                var index = menu.GetItemIndex(id);
                if (index < 0) continue;
                menu.SetItemChecked(index, box.ButtonPressed);
                menu.SetItemDisabled(index, box.Disabled);
            }
        };
        menu.IdPressed += id =>
        {
            if (id == 0) { _showObserverToolbar = !_showObserverToolbar; RefreshObserverControls(); }
            else if (id is >= 1 and <= 5) actions[id - 1].EmitSignal(BaseButton.SignalName.Pressed);
            else if (id == 20) ObserverFollowChoice.ButtonPressed = !ObserverFollowChoice.ButtonPressed;
            else if (id == 21) OpenObserverWatchChooser();
            else if (id == 22) ObserverLoopChoice.ButtonPressed = !ObserverLoopChoice.ButtonPressed;
            else if (id == 23) _repeatTurn.ButtonPressed = !_repeatTurn.ButtonPressed;
        };
    }
}
