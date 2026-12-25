using Godot;
using IC2.Engine.Model;
using IC2.Engine.Presentation;

namespace IC2.Slice.UI;

/// <summary>
/// The Fleet menu's <strong>Transfer ships</strong> dialog — the original's <c>TFleetToFleet</c> window
/// titled <em>"Fleet to fleet transfer"</em>, the naval twin of <c>TArmyToArmy</c>: ships, supply and
/// money, either direction, between the selected fleet and the game's own adjacent partner
/// <c>[confirmed: decompiled-unit-map-orders-and-record-fields.md; Wine candidate:
/// 2026-10-02-fleet-orders-live.md]</c>.
/// </summary>
/// <remarks>
/// All rules live in the Godot-free <see cref="FleetTransferModel"/>; this control owns only widgets and
/// the submit callback. <c>OK</c> composes one <c>fleet-transfer</c> per direction staged (two when the
/// player staged both ways) and <c>Cancel</c> submits nothing. With no own fleet at distance one, the
/// screen opens no dialog at all and shows the no-partner message.
/// </remarks>
public partial class FleetTransferDialog : Control
{
    /// <summary>The session the dialog reads and submits to.</summary>
    public required GameSession Session { get; init; }

    /// <summary>A, the selected fleet.</summary>
    public required string FleetId { get; init; }

    /// <summary>B, the game-picked partner.</summary>
    public required string PartnerId { get; init; }

    /// <summary>Submits one composed line through the screen's path and returns the session's lines.</summary>
    public Func<DialogCommandDraft, string?, DialogEditResult> CommitEdits { get; init; } = (draft, final) => draft.Commit(final);

    /// <summary>Raised by OK and Cancel; <see cref="MainGameScreen"/> closes the overlay.</summary>
    public event Action? Closed;

    private FleetTransferModel _model = null!;
    private DialogCommandDraft _draft = null!;
    private FleetState _selectedStart = null!;
    private FleetState _partnerStart = null!;
    private Label _selectedSummary = null!;
    private Label _partnerSummary = null!;
    private Label _replyLabel = null!;
    private Label _shipsLabel = null!;
    private Label _supplyLabel = null!;
    private Label _moneyLabel = null!;

    /// <summary>Both fleets' current and projected figures, for a headless check.</summary>
    public string FiguresForCheck => $"{_selectedSummary.Text}\n{_partnerSummary.Text}";

    /// <summary>The live model, exposed so a headless check can read the staging.</summary>
    public FleetTransferModel ModelForCheck => _model;

    /// <summary>The session's own reply line for the last command submitted from this dialog.</summary>
    public string ReplyForCheck => _replyLabel.Text;

    public override void _Ready()
    {
        var selected = Session.State.FleetById(FleetId);
        var partner = Session.State.FleetById(PartnerId);
        if (selected is null || partner is null)
        {
            Closed?.Invoke();
            return;
        }

        _selectedStart = selected;
        _partnerStart = partner;
        _model = FleetTransferModel.ForFleets(selected, partner, Session.Ruleset);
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
        panel.CustomMinimumSize = new Vector2(780, 0);
        center.AddChild(panel);

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        panel.AddChild(column);

        column.AddChild(UiKit.MakeLabel("Fleet transfer", AppTheme.Header, UiKit.AccentColor));
        var legend = UiKit.MakeLabel(
            "Move ships, supply and money between the two fleets. The right-pointing buttons move to the partner; the left-pointing buttons move back to the selected fleet.",
            AppTheme.Note, UiKit.MutedTextColor);
        legend.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(legend);

        var cards = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cards.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        column.AddChild(cards);
        _selectedSummary = AddSideCard(cards, "Selected fleet");
        _partnerSummary = AddSideCard(cards, "Partner fleet");

        column.AddChild(new HSeparator());
        var groups = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        groups.AddThemeConstantOverride("separation", AppTheme.DialogGap);
        column.AddChild(groups);

        groups.AddChild(BuildResourceGroup("Ships", 1, 10,
            delta => { _model.AdjustShips(delta); Refresh(); }, out _shipsLabel));
        groups.AddChild(BuildResourceGroup("Supply", FleetCityDialogModels.SupplyStepTons, FleetCityDialogModels.SupplyLargeStepTons,
            delta => { _model.AdjustSupply(delta); Refresh(); }, out _supplyLabel));
        groups.AddChild(BuildResourceGroup("Money", FleetCityDialogModels.MoneyStepTalents, FleetCityDialogModels.MoneyLargeStepTalents,
            delta => { _model.AdjustMoney(delta); Refresh(); }, out _moneyLabel));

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
        buttons.AddChild(UiKit.MakeButton("OK", Ok));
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
        row.AddChild(UiKit.MakeButton($"← {largeStep}", () => adjust(-largeStep)));
        row.AddChild(UiKit.MakeButton($"← {step}", () => adjust(-step)));
        status = UiKit.MakeLabel(string.Empty, AppTheme.Body, UiKit.TextColor);
        status.HorizontalAlignment = HorizontalAlignment.Center;
        status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(status);
        row.AddChild(UiKit.MakeButton($"{step} →", () => adjust(step)));
        row.AddChild(UiKit.MakeButton($"{largeStep} →", () => adjust(largeStep)));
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
        var lines = _model.ComposeOk();
        if (lines.Count == 0)
        {
            // Nothing to submit: show the model's own refusal (the no-partner, carrying-army, cap or
            // last-ship line) instead of silently ignoring the press.
            _replyLabel.Text = _model.RefusalMessage ?? string.Empty;
            return;
        }

        var preview = _draft.ReplacePlan(lines);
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

        var preview = _draft.ReplacePlan(_model.ComposeOk());
        var refusal = _model.RefusalMessage;
        _replyLabel.Text = UnitLabels.Readable(Session.State, refusal ?? (preview.Accepted ? string.Empty
            : CommandOutcomeWording.Apply(CommandOutcomeText.OutcomeBlock(preview.Output.Lines))));
        var valid = preview.Accepted && refusal is null;
        var selectedName = UnitLabels.Fleet(Session.State, FleetId);
        var partnerName = UnitLabels.Fleet(Session.State, PartnerId);
        if (!valid)
        {
            _selectedSummary.Text = "No valid transfer preview.";
            _partnerSummary.Text = "No valid transfer preview.";
        }
        else
        {
            _selectedSummary.Text = SideSummary(selectedName,
                _selectedStart, _draft.WorkingState.FleetById(FleetId), $"merged into the other fleet ({partnerName})");
            _partnerSummary.Text = SideSummary(partnerName,
                _partnerStart, _draft.WorkingState.FleetById(PartnerId), $"merged into the other fleet ({selectedName})");
        }

        _shipsLabel.Text = Net("Ships", _model.ShipsNet, _model.MaxShipsToPartner, _model.MaxShipsBack);
        _supplyLabel.Text = Net("Supply", _model.SupplyNet, _model.MaxSupplyToPartner, _model.MaxSupplyBack);
        _moneyLabel.Text = Net("Money", _model.MoneyNet, _model.MaxMoneyToPartner, _model.MaxMoneyBack);
    }

    private static string SideSummary(string name, FleetState before, FleetState? after, string merged)
    {
        if (after is null)
        {
            return $"{name}\nShips: {before.Ships} → {merged}\nSupply: {before.SupplyTons} → {merged}\n"
                + $"Money: {before.Money} → {merged}\nCondition: {before.ConditionPercent}% → {merged}";
        }

        return $"{name}\nShips: {before.Ships} → {after.Ships}\nSupply: {before.SupplyTons} → {after.SupplyTons} t\n"
            + $"Money: {before.Money} → {after.Money} talents\nCondition: {before.ConditionPercent}% → {after.ConditionPercent}%";
    }

    private static string Net(string resource, int net, int maxToPartner, int maxBack) => net switch
    {
        > 0 => $"{resource}: {net} → partner  ·  max {maxToPartner}",
        < 0 => $"{resource}: {-net} → selected  ·  max {maxBack}",
        _ => $"{resource}: none  ·  max {maxToPartner} → partner / {maxBack} → selected",
    };
}
