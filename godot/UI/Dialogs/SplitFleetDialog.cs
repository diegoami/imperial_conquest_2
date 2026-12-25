using Godot;
using IC2.Engine.Model;
using IC2.Engine.Presentation;

namespace IC2.Slice.UI;

/// <summary>
/// The Fleet menu's <strong>Split fleet</strong> dialog — the original's <c>TFleetToFleet</c> form
/// titled <em>"Split fleet"</em>: two fleets' ships, supply and money, with 1s/10s arrows for ships and
/// 10s/100s for supply and money, the down arrows moving to the second fleet
/// <c>[Wine candidate: 2026-10-02-fleet-orders-live.md; docs/tasks/T141.md]</c>. It
/// needs at least 20 ships and no army aboard.
/// </summary>
/// <remarks>
/// All rules live in the Godot-free <see cref="SplitFleetModel"/>; this control owns only widgets and the
/// submit callback. <c>OK</c> composes exactly one <c>split-fleet</c> (T141's form, with
/// <c>supply=</c> and <c>money=</c>) and the engine places the new fleet one tile away on water;
/// <c>Cancel</c> submits nothing.
/// </remarks>
public partial class SplitFleetDialog : Control
{
    /// <summary>The session the dialog reads and submits to.</summary>
    public required GameSession Session { get; init; }

    /// <summary>The fleet being split (A).</summary>
    public required string FleetId { get; init; }

    /// <summary>The new fleet's id (B), chosen by the screen.</summary>
    public required string NewFleetId { get; init; }

    public bool SuggestBalanced { get; init; }

    /// <summary>Submits one composed line through the screen's path and returns the session's lines.</summary>
    public Func<DialogCommandDraft, string?, DialogEditResult> CommitEdits { get; init; } = (draft, final) => draft.Commit(final);

    /// <summary>Raised by OK and Cancel; <see cref="MainGameScreen"/> closes the overlay.</summary>
    public event Action? Closed;

    private SplitFleetModel _model = null!;
    private DialogCommandDraft _draft = null!;
    private FleetState _fleetStart = null!;
    private Label _selectedSummary = null!;
    private Label _newSummary = null!;
    private Label _refusalLabel = null!;
    private Label _replyLabel = null!;
    private Label _shipsLabel = null!;
    private Label _supplyLabel = null!;
    private Label _moneyLabel = null!;
    private Label _newFleetLabel = null!;
    private Button _okButton = null!;

    /// <summary>Both fleets' current and resulting figures, for a headless check.</summary>
    public string FiguresForCheck => $"Selected fleet\n{_selectedSummary.Text}\nNew fleet\n{_newSummary.Text}";

    /// <summary>The live model, exposed so a headless check can read the staging.</summary>
    public SplitFleetModel ModelForCheck => _model;

    /// <summary>The session's own reply line for the last command submitted from this dialog.</summary>
    public string ReplyForCheck => _replyLabel.Text;

    public override void _Ready()
    {
        var fleet = Session.State.FleetById(FleetId);
        if (fleet is null)
        {
            Closed?.Invoke();
            return;
        }

        _fleetStart = fleet;
        _model = SplitFleetModel.ForFleet(Session.State, fleet, Session.Ruleset, NewFleetId);
        if (SuggestBalanced) _model.ProposeBalanced();
        _draft = Session.BeginDialogEdit(DialogEditKind.Fleet);
        BuildUi();
        Refresh();
    }

    private void BuildUi()
    {
        var backdrop = new ColorRect { Color = AppTheme.Scrim, MouseFilter = MouseFilterEnum.Stop };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = UiKit.MakePanel(UiKit.PanelColor);
        panel.CustomMinimumSize = new Vector2(760, 0);
        center.AddChild(panel);

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        panel.AddChild(column);

        column.AddChild(UiKit.MakeLabel(SuggestBalanced ? "Split fleet in two" : "Split fleet", AppTheme.Header, UiKit.AccentColor));
        _refusalLabel = UiKit.MakeLabel(string.Empty, AppTheme.Body, UiKit.TextColor);
        _refusalLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_refusalLabel);

        var cards = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cards.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        column.AddChild(cards);
        _selectedSummary = AddSideCard(cards, "Selected fleet");
        _newSummary = AddSideCard(cards, "New fleet");

        _newFleetLabel = UiKit.MakeLabel(string.Empty, AppTheme.Note, UiKit.MutedTextColor);
        _newFleetLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_newFleetLabel);

        column.AddChild(new HSeparator());
        var groups = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        groups.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        column.AddChild(groups);

        groups.AddChild(BuildResourceGroup("Ships", SplitFleetModelSteps.ShipStep, SplitFleetModelSteps.ShipLargeStep,
            (int step) => _model.AdjustShips(step), out _shipsLabel));
        groups.AddChild(BuildResourceGroup("Supply", SplitFleetModelSteps.SupplyStep, SplitFleetModelSteps.SupplyLargeStep,
            (int step) => _model.AdjustSupply(step), out _supplyLabel));
        groups.AddChild(BuildResourceGroup("Money", SplitFleetModelSteps.MoneyStep, SplitFleetModelSteps.MoneyLargeStep,
            (int step) => _model.AdjustMoney(step), out _moneyLabel));

        column.AddChild(new HSeparator());
        _replyLabel = UiKit.MakeLabel(string.Empty, AppTheme.Body, UiKit.TextColor);
        _replyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_replyLabel);

        var buttons = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End,
        };
        buttons.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        column.AddChild(buttons);
        buttons.AddChild(UiKit.MakeButton("Cancel", Cancel));
        _okButton = UiKit.MakeButton("OK", Ok);
        buttons.AddChild(_okButton);
    }

    private static Label AddSideCard(Container parent, string caption)
    {
        var card = UiKit.MakePanel(UiKit.PanelColorRaised);
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        parent.AddChild(card);
        var content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 2);
        card.AddChild(content);
        content.AddChild(UiKit.MakeLabel(caption, AppTheme.Note, UiKit.MutedTextColor));
        var summary = UiKit.MakeLabel(string.Empty, AppTheme.Body, UiKit.TextColor);
        summary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        content.AddChild(summary);
        return summary;
    }

    private Control BuildResourceGroup(string caption, int step, int largeStep, Action<int> adjust, out Label status)
    {
        var group = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        group.AddThemeConstantOverride("separation", 2);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        group.AddChild(row);
        var name = UiKit.MakeLabel(caption, AppTheme.Body, UiKit.TextColor);
        name.CustomMinimumSize = new Vector2(70, 0);
        row.AddChild(name);
        row.AddChild(UiKit.MakeButton($"−{largeStep}", () =>
        {
            adjust(-largeStep);
            Refresh();
        }));
        row.AddChild(UiKit.MakeButton($"−{step}", () =>
        {
            adjust(-step);
            Refresh();
        }));
        status = UiKit.MakeLabel(string.Empty, AppTheme.Body, UiKit.TextColor);
        status.HorizontalAlignment = HorizontalAlignment.Center;
        status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(status);
        row.AddChild(UiKit.MakeButton($"+{step}", () =>
        {
            adjust(step);
            Refresh();
        }));
        row.AddChild(UiKit.MakeButton($"+{largeStep}", () =>
        {
            adjust(largeStep);
            Refresh();
        }));
        return group;
    }

    /// <summary>The dialog's OK, exactly as its button does.</summary>
    public void OkForCheck() => Ok();

    /// <summary>The dialog's Cancel, exactly as its button does.</summary>
    public void CancelForCheck() => Cancel();

    /// <summary>One press on the ship arrows.</summary>
    public void AdjustShipsForCheck(int delta)
    {
        _model.AdjustShips(delta);
        Refresh();
    }

    /// <summary>One press on the supply arrows.</summary>
    public void AdjustSupplyForCheck(int delta)
    {
        _model.AdjustSupply(delta);
        Refresh();
    }

    /// <summary>One press on the money arrows.</summary>
    public void AdjustMoneyForCheck(int delta)
    {
        _model.AdjustMoney(delta);
        Refresh();
    }

    private void Ok()
    {
        var line = _model.ComposeOk();
        if (line is null)
        {
            return;
        }

        var preview = _draft.ReplacePlan(new[] { line });
        var applied = preview.Accepted ? CommitEdits(_draft, null) : preview;
        _replyLabel.Text = UnitLabels.Readable(Session.State, CommandOutcomeWording.Apply(CommandOutcomeText.OutcomeBlock(applied.Output.Lines)));
        if (applied.Accepted) Closed?.Invoke();
    }

    private void Cancel()
    {
        _model.Cancel();
        _draft.Cancel();
        Closed?.Invoke();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Cancel();
        }
    }

    private void Refresh()
    {
        if (_model is null)
        {
            return;
        }

        var line = _model.ComposeOk();
        var preview = _draft.ReplacePlan(line is null ? Array.Empty<string>() : new[] { line });
        _refusalLabel.Text = UnitLabels.Readable(Session.State, _model.RefusalMessage ?? (preview.Accepted ? string.Empty
            : CommandOutcomeWording.Apply(CommandOutcomeText.OutcomeBlock(preview.Output.Lines))));
        _okButton.Disabled = !_model.CanSplit || line is null || !preview.Accepted;
        var parentBefore = _fleetStart;
        var parentAfter = _draft.WorkingState.FleetById(FleetId);
        var newAfter = _draft.WorkingState.FleetById(NewFleetId);
        var parentName = UnitLabels.Fleet(Session.State, FleetId);
        var newName = UnitLabels.Fleet(_draft.WorkingState, NewFleetId, parentBefore.Nation);
        if (!preview.Accepted || !_model.CanSplit)
        {
            _selectedSummary.Text = "No valid split preview.";
            _newSummary.Text = "No valid split preview.";
        }
        else
        {
            _selectedSummary.Text = SideSummary(parentName, parentBefore.Ships, parentAfter?.Ships ?? 0,
                parentBefore.SupplyTons, parentAfter?.SupplyTons ?? 0,
                parentBefore.Money, parentAfter?.Money ?? 0,
                parentBefore.ConditionPercent, parentAfter?.ConditionPercent ?? parentBefore.ConditionPercent);
            _newSummary.Text = SideSummary(newName, 0, newAfter?.Ships ?? 0,
                0, newAfter?.SupplyTons ?? 0, 0, newAfter?.Money ?? 0,
                parentBefore.ConditionPercent, newAfter?.ConditionPercent ?? parentBefore.ConditionPercent);
        }

        _newFleetLabel.Text = _model.CanSplit
            ? $"The engine places {newName} on a free water tile next to {parentName}." : string.Empty;
        _shipsLabel.Text = $"Ships: {_model.Ships} to the new fleet  ·  max {_model.MaxShips}";
        _supplyLabel.Text = $"Supply: {_model.Supply} t to the new fleet  ·  max {_model.MaxSupply} t";
        _moneyLabel.Text = $"Money: {_model.Money} to the new fleet  ·  max {_model.MaxMoney} talents";
    }

    private static string SideSummary(string name, int shipsBefore, int shipsAfter,
        int supplyBefore, int supplyAfter, int moneyBefore, int moneyAfter,
        int conditionBefore, int conditionAfter) =>
        $"{name}\nShips: {shipsBefore} → {shipsAfter}\nSupply: {supplyBefore} → {supplyAfter} t\n"
        + $"Money: {moneyBefore} → {moneyAfter} talents\nCondition: {conditionBefore}% → {conditionAfter}%";
}

/// <summary>The stepper steps the split dialog shows — the confirmed original arrows, as named
/// constants rather than scattered literals.</summary>
internal static class SplitFleetModelSteps
{
    public const int ShipStep = FleetCityDialogModels.ShipStep;
    public const int ShipLargeStep = FleetCityDialogModels.ShipLargeStep;
    public const int SupplyStep = FleetCityDialogModels.SupplyStepTons;
    public const int SupplyLargeStep = FleetCityDialogModels.SupplyLargeStepTons;
    public const int MoneyStep = FleetCityDialogModels.MoneyStepTalents;
    public const int MoneyLargeStep = FleetCityDialogModels.MoneyLargeStepTalents;
}
