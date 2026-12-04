using IC2.Engine.Core;

namespace IC2.Engine.Diplomacy.Commands;

/// <summary>Explicitly dismiss the active human seat's pending trade or alliance offer.</summary>
public sealed record DeclinePendingOfferCommand(string IssuingNationId) : ICommand
{
    public string Kind => "diplomacy.decline-pending-offer";
}

[CommandHandler]
public sealed class DeclinePendingOfferCommandHandler : ICommandHandler<DeclinePendingOfferCommand>
{
    public CommandOutcome Handle(DeclinePendingOfferCommand command, CommandContext context)
    {
        if (context.State.PendingOffer is not { } offer)
            return CommandOutcome.Reject(AcceptPendingOfferRejections.NoPendingOffer, "There is no pending offer to decline.");

        context.Events.Publish(new PendingDiplomaticOfferDeclined(offer.ProposingNationId, command.IssuingNationId));
        return CommandOutcome.Accept(context.State with { PendingOffer = null });
    }
}
