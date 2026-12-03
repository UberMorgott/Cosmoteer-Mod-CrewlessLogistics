using Xunit;

namespace CrewlessLogistics.Belts.Tests;

/// <summary>Manual-transfer reservation math and empty flex-tile compatibility used by <c>PartRoom</c>.</summary>
public sealed class TransferReservationTests
{
    private const int Steel = 0;
    private const int Iron = 1;
    private const int NoPref = -1;

    private static TransferJobSample Auto(int requested, int inHand, int anticipatedDelivery, int anticipatedPickUp, int type = Steel, bool inSim = true, bool countsForShip = true)
        => new(IsManual: false, IsNonTrade: true, InSim: inSim, CountsForShip: countsForShip, RequestedConfirmed: requested, InHand: inHand, AnticipatedDelivery: anticipatedDelivery, AnticipatedPickUp: anticipatedPickUp, ResourceType: type);

    private static TransferJobSample Manual(int requested, int inHand, int anticipatedDelivery, int anticipatedPickUp, int type = Steel, bool nonTrade = true, bool inSim = true, bool countsForShip = true)
        => new(IsManual: true, IsNonTrade: nonTrade, InSim: inSim, CountsForShip: countsForShip, RequestedConfirmed: requested, InHand: inHand, AnticipatedDelivery: anticipatedDelivery, AnticipatedPickUp: anticipatedPickUp, ResourceType: type);

    private static int VanillaDelivery(ReadOnlySpan<TransferJobSample> jobs)
    {
        int sum = 0;
        for (int i = 0; i < jobs.Length; i++)
        {
            if (jobs[i].InSim)
            {
                sum += jobs[i].IsManual ? jobs[i].RequestedConfirmed : jobs[i].AnticipatedDelivery;
            }
        }
        return sum;
    }

    private static int VanillaPickUp(ReadOnlySpan<TransferJobSample> jobs)
    {
        int sum = 0;
        for (int i = 0; i < jobs.Length; i++)
        {
            if (jobs[i].InSim && jobs[i].CountsForShip)
            {
                sum += jobs[i].IsManual ? Math.Max(jobs[i].RequestedConfirmed - jobs[i].InHand, 0) : jobs[i].AnticipatedPickUp;
            }
        }
        return sum;
    }

    [Fact]
    public void UnassignedManualTransferDoesNotBlockBelts()
    {
        TransferJobSample[] jobs = { Manual(requested: 20, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0) };
        Assert.Equal(20, VanillaDelivery(jobs));
        Assert.Equal(20, VanillaPickUp(jobs));
        Assert.Equal(0, TransferReservation.EffectiveDelivery(VanillaDelivery(jobs), jobs));
        Assert.Equal(0, TransferReservation.EffectivePickUp(VanillaPickUp(jobs), jobs));
    }

    [Fact]
    public void AssignedManualTransferKeepsActiveCrewReservations()
    {
        // 10 requested: 2 already in crew hands + 3 crew on the way to pick up => 5 anticipated delivery, 3 anticipated pickup.
        TransferJobSample[] jobs = { Manual(requested: 10, inHand: 2, anticipatedDelivery: 5, anticipatedPickUp: 3) };
        Assert.Equal(10, VanillaDelivery(jobs));
        Assert.Equal(8, VanillaPickUp(jobs));
        Assert.Equal(5, TransferReservation.EffectiveDelivery(VanillaDelivery(jobs), jobs));
        Assert.Equal(3, TransferReservation.EffectivePickUp(VanillaPickUp(jobs), jobs));
    }

    [Fact]
    public void UnconfirmedManualTransferIsIgnored()
    {
        // Local MP display-only manual command has RequestedConfirmed == 0; even if transient crew state exists, delta is 0.
        TransferJobSample[] jobs = { Manual(requested: 0, inHand: 2, anticipatedDelivery: 2, anticipatedPickUp: 0) };
        Assert.Equal(0, TransferReservation.EffectiveDelivery(VanillaDelivery(jobs), jobs));
        Assert.Equal(0, TransferReservation.EffectivePickUp(VanillaPickUp(jobs), jobs));
    }

    [Fact]
    public void MinPickUpRoundingKeepsFullSignedReservation()
    {
        // MinPickUp = 2 with 1 requested: RefreshAnticipated sets AnticipatedPickUp = 2, AnticipatedDelivery = 2.
        TransferJobSample[] rounded = { Manual(requested: 1, inHand: 0, anticipatedDelivery: 2, anticipatedPickUp: 2) };
        Assert.Equal(2, TransferReservation.EffectiveDelivery(VanillaDelivery(rounded), rounded));
        Assert.Equal(2, TransferReservation.EffectivePickUp(VanillaPickUp(rounded), rounded));

        // Crew waiting at source holding 1 of MinPickUp = 2: vanilla CalculatePickUp(1, 1) == 0, AnticipatedPickUp == 1.
        TransferJobSample[] waiting = { Manual(requested: 1, inHand: 1, anticipatedDelivery: 2, anticipatedPickUp: 1) };
        Assert.Equal(0, VanillaPickUp(waiting));
        Assert.Equal(1, TransferReservation.EffectivePickUp(VanillaPickUp(waiting), waiting));
        Assert.Equal(2, TransferReservation.EffectiveDelivery(VanillaDelivery(waiting), waiting));
    }

    [Fact]
    public void MixedJobsPreserveAutoTradeAlliedAndIgnoreEnemyAndOtherSim()
    {
        TransferJobSample[] jobs =
        {
            Auto(requested: 5, inHand: 1, anticipatedDelivery: 4, anticipatedPickUp: 3),                                      // kept: del +4, pick +3
            Manual(requested: 10, inHand: 2, anticipatedDelivery: 4, anticipatedPickUp: 2, nonTrade: true),                   // non-trade manual (cross-ship/nugget/same-ship) kept active only: del +4, pick +2
            Manual(requested: 6, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, nonTrade: true, countsForShip: true), // allied unassigned non-trade manual: del +0, pick +0
            Manual(requested: 7, inHand: 1, anticipatedDelivery: 0, anticipatedPickUp: 0, nonTrade: false),                   // trade manual: del +7, pick +6
            Manual(requested: 9, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, nonTrade: true, countsForShip: false), // enemy ship: included in sink, excluded in PerShipCount
            Manual(requested: 8, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, nonTrade: true, inSim: false),      // other sim: excluded from vanilla and delta
        };

        int vanillaDel = VanillaDelivery(jobs);
        int vanillaPick = VanillaPickUp(jobs);
        Assert.Equal(4 + 10 + 6 + 7 + 9, vanillaDel);
        Assert.Equal(3 + 8 + 6 + 6, vanillaPick);
        Assert.Equal(4 + 4 + 0 + 7 + 0, TransferReservation.EffectiveDelivery(vanillaDel, jobs));
        Assert.Equal(3 + 2 + 0 + 6, TransferReservation.EffectivePickUp(vanillaPick, jobs));
    }

    [Fact]
    public void AllPermutationsProduceIdenticalResults()
    {
        TransferJobSample[] items =
        {
            Auto(requested: 4, inHand: 1, anticipatedDelivery: 3, anticipatedPickUp: 2, type: Steel),
            Manual(requested: 10, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, type: Iron),
            Manual(requested: 1, inHand: 0, anticipatedDelivery: 2, anticipatedPickUp: 2, type: Steel),
            Manual(requested: 5, inHand: 1, anticipatedDelivery: 0, anticipatedPickUp: 0, type: Steel, nonTrade: false),
            Manual(requested: 6, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, type: Iron, countsForShip: false),
        };
        int vanillaDel = VanillaDelivery(items);
        int vanillaPick = VanillaPickUp(items);
        int expectedDel = TransferReservation.EffectiveDelivery(vanillaDel, items);
        int expectedPick = TransferReservation.EffectivePickUp(vanillaPick, items);
        bool expectedSteel = TransferReservation.CanAcceptEmptyFlexTile(Steel, NoPref, vanillaDel, items);
        bool expectedIron = TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, vanillaDel, items);

        int count = 0;
        var buf = (TransferJobSample[])items.Clone();
        void Permute(int start)
        {
            if (start == buf.Length)
            {
                count++;
                Assert.Equal(expectedDel, TransferReservation.EffectiveDelivery(vanillaDel, buf));
                Assert.Equal(expectedPick, TransferReservation.EffectivePickUp(vanillaPick, buf));
                Assert.Equal(expectedSteel, TransferReservation.CanAcceptEmptyFlexTile(Steel, NoPref, vanillaDel, buf));
                Assert.Equal(expectedIron, TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, vanillaDel, buf));
                return;
            }
            for (int i = start; i < buf.Length; i++)
            {
                (buf[start], buf[i]) = (buf[i], buf[start]);
                Permute(start + 1);
                (buf[start], buf[i]) = (buf[i], buf[start]);
            }
        }
        Permute(0);
        Assert.Equal(120, count);
    }

    [Fact]
    public void EmptyFlexTileCompatibilityRespectsPreferenceAndKeptReservations()
    {
        // Preferred type match / mismatch with no jobs.
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Steel, Steel, 0, ReadOnlySpan<TransferJobSample>.Empty));
        Assert.False(TransferReservation.CanAcceptEmptyFlexTile(Iron, Steel, 0, ReadOnlySpan<TransferJobSample>.Empty));
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, 0, ReadOnlySpan<TransferJobSample>.Empty));

        // Unassigned non-trade manual transfer (cross-ship, nugget, or same-ship) of another type does NOT block empty flex tile.
        TransferJobSample[] unassignedManualSteel = { Manual(requested: 8, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, type: Steel) };
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, VanillaDelivery(unassignedManualSteel), unassignedManualSteel));
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Iron, Iron, VanillaDelivery(unassignedManualSteel), unassignedManualSteel));
        Assert.False(TransferReservation.CanAcceptEmptyFlexTile(Iron, Steel, VanillaDelivery(unassignedManualSteel), unassignedManualSteel));

        // Active crew on non-trade manual transfer of another type DOES block; same type allowed.
        TransferJobSample[] activeManualSteel = { Manual(requested: 8, inHand: 2, anticipatedDelivery: 2, anticipatedPickUp: 0, type: Steel) };
        Assert.False(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, VanillaDelivery(activeManualSteel), activeManualSteel));
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Steel, NoPref, VanillaDelivery(activeManualSteel), activeManualSteel));

        // Active auto transfer of another type DOES block; same type allowed.
        TransferJobSample[] activeAutoSteel = { Auto(requested: 4, inHand: 0, anticipatedDelivery: 2, anticipatedPickUp: 2, type: Steel) };
        Assert.False(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, VanillaDelivery(activeAutoSteel), activeAutoSteel));
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Steel, NoPref, VanillaDelivery(activeAutoSteel), activeAutoSteel));

        // Unassigned trade manual transfer of another type DOES block; same type allowed.
        TransferJobSample[] tradeManualSteel = { Manual(requested: 4, inHand: 0, anticipatedDelivery: 0, anticipatedPickUp: 0, type: Steel, nonTrade: false) };
        Assert.False(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, VanillaDelivery(tradeManualSteel), tradeManualSteel));
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Steel, NoPref, VanillaDelivery(tradeManualSteel), tradeManualSteel));

        // Out-of-sim job does not block.
        TransferJobSample[] otherSimSteel = { Manual(requested: 4, inHand: 2, anticipatedDelivery: 2, anticipatedPickUp: 0, type: Steel, inSim: false) };
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, 4, otherSimSteel));
    }

    [Fact]
    public void TradeManualTransferStaysFullyReserved()
    {
        TransferJobSample[] trade = { Manual(requested: 12, inHand: 3, anticipatedDelivery: 0, anticipatedPickUp: 0, type: Steel, nonTrade: false) };
        int vanillaDel = VanillaDelivery(trade);
        int vanillaPick = VanillaPickUp(trade);

        Assert.Equal(12, vanillaDel);
        Assert.Equal(9, vanillaPick);
        Assert.Equal(0, TransferReservation.ManualDeliveryDelta(isManual: true, isNonTrade: false, inSim: true, requestedConfirmed: 12, anticipatedDelivery: 0));
        Assert.Equal(0, TransferReservation.ManualPickUpDelta(isManual: true, isNonTrade: false, inSim: true, countsForShip: true, requestedConfirmed: 12, inHand: 3, anticipatedPickUp: 0));
        Assert.True(TransferReservation.KeepsDeliveryReservation(isManual: true, isNonTrade: false, inSim: true, requestedConfirmed: 12, anticipatedDelivery: 0));
        Assert.Equal(12, TransferReservation.EffectiveDelivery(vanillaDel, trade));
        Assert.Equal(9, TransferReservation.EffectivePickUp(vanillaPick, trade));
        Assert.False(TransferReservation.CanAcceptEmptyFlexTile(Iron, NoPref, vanillaDel, trade));
        Assert.True(TransferReservation.CanAcceptEmptyFlexTile(Steel, NoPref, vanillaDel, trade));
    }

    [Fact]
    public void FreeTileBeatsHigherPriorityUnassignedManualFallbackTile()
    {
        const int freePrio = 0;
        const int fallbackPrio = 131072 + 10;
        const int cap = 20;

        // Order 1: fallback tile seen first, then free tile -> free tile wins despite lower sort priority.
        Assert.True(TransferReservation.IsBetterSink(hasBest: false, bestFallback: false, bestPrio: int.MinValue, bestCap: 0, fallback: true, prio: fallbackPrio, cap: cap));
        Assert.True(TransferReservation.IsBetterSink(hasBest: true, bestFallback: true, bestPrio: fallbackPrio, bestCap: cap, fallback: false, prio: freePrio, cap: cap));

        // Order 2: free tile seen first, then fallback tile -> free tile stays winner.
        Assert.True(TransferReservation.IsBetterSink(hasBest: false, bestFallback: false, bestPrio: int.MinValue, bestCap: 0, fallback: false, prio: freePrio, cap: cap));
        Assert.False(TransferReservation.IsBetterSink(hasBest: true, bestFallback: false, bestPrio: freePrio, bestCap: cap, fallback: true, prio: fallbackPrio, cap: cap));

        // Only fallback tile exists -> fallback tile wins when cap > 0, rejected when cap <= 0.
        Assert.True(TransferReservation.IsBetterSink(hasBest: false, bestFallback: false, bestPrio: int.MinValue, bestCap: 0, fallback: true, prio: fallbackPrio, cap: 1));
        Assert.False(TransferReservation.IsBetterSink(hasBest: false, bestFallback: false, bestPrio: int.MinValue, bestCap: 0, fallback: true, prio: fallbackPrio, cap: 0));

        // Within the same tier, rank by priority then remaining capacity.
        Assert.True(TransferReservation.IsBetterSink(hasBest: true, bestFallback: true, bestPrio: 131072 + 5, bestCap: 20, fallback: true, prio: fallbackPrio, cap: 10));
        Assert.True(TransferReservation.IsBetterSink(hasBest: true, bestFallback: false, bestPrio: freePrio, bestCap: 10, fallback: false, prio: freePrio, cap: 20));
        Assert.False(TransferReservation.IsBetterSink(hasBest: true, bestFallback: false, bestPrio: freePrio, bestCap: 20, fallback: false, prio: freePrio, cap: 20));

        // Deterministic tie-break on equal (fallback, prio, cap): ordinal SerialID, then grid (y, x).
        Assert.True(TransferReservation.IsBetterSink(true, false, freePrio, 20, false, freePrio, 20, "StorageB", 0, 0, "StorageA", 0, 0));
        Assert.False(TransferReservation.IsBetterSink(true, false, freePrio, 20, false, freePrio, 20, "StorageA", 0, 0, "StorageB", 0, 0));
        Assert.True(TransferReservation.IsBetterSink(true, false, freePrio, 20, false, freePrio, 20, "Grid", 1, 0, "Grid", 0, 3));
        Assert.True(TransferReservation.IsBetterSink(true, false, freePrio, 20, false, freePrio, 20, "Grid", 0, 2, "Grid", 0, 1));
        Assert.False(TransferReservation.IsBetterSink(true, false, freePrio, 20, false, freePrio, 20, "Grid", 0, 1, "Grid", 0, 2));
    }
}
