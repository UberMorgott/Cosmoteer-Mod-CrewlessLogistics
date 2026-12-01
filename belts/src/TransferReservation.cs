using System;

namespace CrewlessLogistics.Belts;

/// <summary>Headless projection of a vanilla <c>ResourceTransferJob</c> for reservation math tests.</summary>
internal readonly record struct TransferJobSample(
    bool IsManual,
    bool IsCrossShipNonTrade,
    bool InSim,
    bool CountsForShip,
    int RequestedConfirmed,
    int InHand,
    int AnticipatedDelivery,
    int AnticipatedPickUp,
    int ResourceType);

/// <summary>
/// Effective belt reservations when vanilla manual transfers exist on a shared endpoint.
/// Vanilla adds confirmed <c>ResourcesRequested</c> (delivery) and <c>max(ResourcesRequested - ResourcesInHand, 0)</c>
/// (pickup) to <c>ResourceManager</c> anticipated totals for manual jobs even when zero crew are assigned, while keeping
/// crew-assigned amounts on <c>job.AnticipatedDelivery</c>/<c>job.AnticipatedPickUp</c>. For cross-ship non-trade manual
/// jobs (<c>TradeType.None</c> with distinct source/sink ships), belts subtract the signed difference so unassigned manual
/// orders do not stall conveyors while active crew transfers (including <c>MinPickUp</c> rounding), same-ship manual moves,
/// and trades stay reserved.
/// </summary>
internal static class TransferReservation
{
    public static int ManualDeliveryDelta(bool isManual, bool isCrossShipNonTrade, bool inSim, int requestedConfirmed, int anticipatedDelivery)
        => isManual && isCrossShipNonTrade && inSim && requestedConfirmed > 0 ? requestedConfirmed - anticipatedDelivery : 0;

    public static int ManualPickUpDelta(bool isManual, bool isCrossShipNonTrade, bool inSim, bool countsForShip, int requestedConfirmed, int inHand, int anticipatedPickUp)
    {
        if (!isManual || !isCrossShipNonTrade || !inSim || !countsForShip || requestedConfirmed <= 0)
        {
            return 0;
        }
        int vanilla = requestedConfirmed > inHand ? requestedConfirmed - inHand : 0;
        return vanilla - anticipatedPickUp;
    }

    public static bool KeepsDeliveryReservation(bool isManual, bool isCrossShipNonTrade, bool inSim, int requestedConfirmed, int anticipatedDelivery)
    {
        if (!inSim)
        {
            return false;
        }
        if (!isManual)
        {
            return anticipatedDelivery > 0;
        }
        return isCrossShipNonTrade ? requestedConfirmed > 0 && anticipatedDelivery > 0 : requestedConfirmed > 0;
    }

    /// <summary>
    /// Sink ranking for <c>PartRoom.BestSink</c>: non-fallback sinks always beat fallback sinks (empty flex tiles
    /// reserved only by an unassigned cross-ship manual transfer of another type); within a tier, highest priority then most room.
    /// </summary>
    public static bool IsBetterSink(bool hasBest, bool bestFallback, int bestPrio, int bestCap, bool fallback, int prio, int cap)
    {
        if (cap <= 0)
        {
            return false;
        }
        if (!hasBest)
        {
            return true;
        }
        if (fallback != bestFallback)
        {
            return !fallback;
        }
        return prio > bestPrio || (prio == bestPrio && cap > bestCap);
    }

    public static int EffectiveDelivery(int vanillaAnticipatedDelivery, ReadOnlySpan<TransferJobSample> jobs)
    {
        if (vanillaAnticipatedDelivery <= 0)
        {
            return vanillaAnticipatedDelivery;
        }
        int delta = 0;
        for (int i = 0; i < jobs.Length; i++)
        {
            ref readonly TransferJobSample j = ref jobs[i];
            delta += ManualDeliveryDelta(j.IsManual, j.IsCrossShipNonTrade, j.InSim, j.RequestedConfirmed, j.AnticipatedDelivery);
        }
        return vanillaAnticipatedDelivery - delta;
    }

    public static int EffectivePickUp(int vanillaAnticipatedPickUp, ReadOnlySpan<TransferJobSample> jobs)
    {
        int delta = 0;
        for (int i = 0; i < jobs.Length; i++)
        {
            ref readonly TransferJobSample j = ref jobs[i];
            delta += ManualPickUpDelta(j.IsManual, j.IsCrossShipNonTrade, j.InSim, j.CountsForShip, j.RequestedConfirmed, j.InHand, j.AnticipatedPickUp);
        }
        return vanillaAnticipatedPickUp - delta;
    }

    /// <summary>
    /// Empty <c>FlexResourceGrid.ResourceTile</c> type compatibility: respects confirmed <paramref name="preferredType"/>
    /// (<c>&lt; 0</c> = none) and every kept positive delivery reservation, ignoring unassigned cross-ship non-trade manual transfers.
    /// </summary>
    public static bool CanAcceptEmptyFlexTile(int candidateType, int preferredType, int vanillaAnticipatedDelivery, ReadOnlySpan<TransferJobSample> jobs)
    {
        if (preferredType >= 0 && preferredType != candidateType)
        {
            return false;
        }
        if (vanillaAnticipatedDelivery <= 0)
        {
            return true;
        }
        for (int i = 0; i < jobs.Length; i++)
        {
            ref readonly TransferJobSample j = ref jobs[i];
            if (KeepsDeliveryReservation(j.IsManual, j.IsCrossShipNonTrade, j.InSim, j.RequestedConfirmed, j.AnticipatedDelivery) && j.ResourceType != candidateType)
            {
                return false;
            }
        }
        return true;
    }
}
