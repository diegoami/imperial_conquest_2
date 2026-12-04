using IC2.Engine.Economy;
using IC2.Engine.Model;

namespace IC2.Slice.UI;

/// <summary>
/// The Taxation dialog's Godot-free model — the slider's inclusive bounds, the new rate and the
/// income the preview shows, and the <c>set-tax</c> line the OK button submits. The Godot control
/// (<see cref="TaxationDialog"/>) owns widgets and the page-key handler; this type owns every value
/// the dialog renders.
/// </summary>
/// <remarks>
/// <para>
/// The two inclusive bounds live in the ruleset's <c>economy</c> block
/// (<see cref="EconomyRules.TaxRateMinPercent"/> and <see cref="EconomyRules.TaxRateMaxPercent"/>);
/// <see cref="IC2.Engine.Economy.Commands.SetTaxRateCommandHandler"/> reads them from there, the
/// dialog reads them from the same place, so the slider and the engine's range check can never
/// disagree.
/// </para>
/// <para>
/// <strong>The preview is the engine's own <see cref="TaxIncome"/>.</strong> The original's
/// <c>TChangeTax_PrintNewNumbers</c> shows <c>taxBase × taxRate / 100</c>
/// <strong>[confirmed: <c>decompiled-fleet-tax-and-mercenary-formulas.md</c>]</strong>; the dialog's
/// preview calls <see cref="TaxIncome.Compute"/> rather than restating the formula, so a ruleset
/// change to <see cref="EconomyRules.TaxRateDivisor"/> moves the engine and the preview together.
/// </para>
/// </remarks>
public sealed class TaxationDialogModel
{
    public const int ArrowStep = 1;
    public const int PageStep = 5;
    public const string SetTaxCommandVerb = "set-tax";

    private readonly Ruleset _ruleset;

    private TaxationDialogModel(GameState state, Ruleset ruleset)
    {
        _ruleset = ruleset;
        State = state;
        Nation = state.NationById(state.ActiveNationId)
            ?? throw new ArgumentException(
                $"Active nation '{state.ActiveNationId}' is not in the state.", nameof(state));
    }

    /// <summary>The Taxation dialog's model for the active seat's nation.</summary>
    /// <exception cref="ArgumentException">The state's active nation is not a known nation.</exception>
    public static TaxationDialogModel ForActiveNation(GameState state, Ruleset ruleset)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ruleset);
        return new TaxationDialogModel(state, ruleset);
    }

    /// <summary>The state the model was built against — for downstream UI calls.</summary>
    public GameState State { get; }

    /// <summary>The nation whose tax rate the dialog edits — the active seat, never a foreign nation.</summary>
    public NationState Nation { get; }

    /// <summary>The slider's minimum — the ruleset's <see cref="EconomyRules.TaxRateMinPercent"/>.</summary>
    public int MinimumRate => _ruleset.Economy.TaxRateMinPercent;

    /// <summary>The slider's maximum — the ruleset's <see cref="EconomyRules.TaxRateMaxPercent"/>.</summary>
    public int MaximumRate => _ruleset.Economy.TaxRateMaxPercent;

    /// <summary>The nation's current rate, exactly as the engine stored it.</summary>
    public int CurrentRate => Nation.TaxRatePercent;

    /// <summary>
    /// The income the slider's "current" row shows — <see cref="TaxIncome.Compute"/> for the
    /// nation's own tax base and the ruleset's own divisor. The original's preview prints this same
    /// figure on entry; the dialog recomputes it on every rate change so the "new" row updates with
    /// the slider.
    /// </summary>
    public int CurrentIncome => TaxIncome.Compute(Nation.TaxBase, CurrentRate, _ruleset);

    /// <summary>The income the "new" row would show for <paramref name="rate"/>.</summary>
    public int IncomeFor(int rate) => TaxIncome.Compute(Nation.TaxBase, rate, _ruleset);

    /// <summary>
    /// Clamps <paramref name="rate"/> to the ruleset's inclusive <c>[min, max]</c> range, exactly as
    /// the slider does at value-set time. A page key that would move the rate past a bound stops at
    /// the bound (Done-when 3).
    /// </summary>
    public int Clamp(int rate) => Math.Clamp(rate, MinimumRate, MaximumRate);

    /// <summary>
    /// The command line the OK button submits, in the form <c>"set-tax &lt;percent&gt;"</c> — the
    /// engine's own <see cref="IC2.Engine.Economy.Commands.SetTaxRateCommandHandler"/> reads the rate
    /// back from the second token and range-checks it against the same ruleset bounds.
    /// </summary>
    public string SetTaxLine(int rate) =>
        $"{SetTaxCommandVerb} {Clamp(rate).ToString(System.Globalization.CultureInfo.InvariantCulture)}";
}
