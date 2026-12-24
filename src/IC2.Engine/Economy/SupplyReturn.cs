namespace IC2.Engine.Economy;

/// <summary>
/// The give-back half of the Supply dialog's free path: the down arrows of the 10s and 100s columns next to
/// an own city, fleet or army (<c>docs</c> original manual, ch. 4, screenshots <c>M03_04</c>/<c>M03_05</c>;
/// issue #2195). The research pseudocode of <c>TAFSupply_ChangeSupply</c> lists only the <c>+</c> press, so the
/// clamp is this project's own: a return never moves more than the unit holds and never more than the
/// provider can take. Nothing is paid or refunded, as on every free path.
/// </summary>
public static class SupplyReturn
{
    /// <summary>The tons that actually move from the unit to its provider.</summary>
    /// <param name="requestedTons">Tons asked to go back; must be positive.</param>
    /// <param name="unitSupplyTons">What the army or fleet holds now.</param>
    /// <param name="providerRoomTons">What the provider can still take; never below 0 here.</param>
    /// <returns>A non-negative number of tons, at most the request.</returns>
    public static int Admit(int requestedTons, int unitSupplyTons, int providerRoomTons)
    {
        if (requestedTons <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requestedTons), requestedTons, "Must return a positive number of tons.");
        }

        return Math.Max(0, Math.Min(requestedTons, Math.Min(unitSupplyTons, providerRoomTons)));
    }
}
