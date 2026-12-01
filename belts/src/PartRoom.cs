using System.Collections.Generic;
using Cosmoteer.Data;
using Cosmoteer.Game.Multiplayer;
using Cosmoteer.Resources;
using Cosmoteer.Ships;
using Cosmoteer.Ships.Crew.Jobs;
using Cosmoteer.Ships.Networks;
using Cosmoteer.Ships.Parts;
using Cosmoteer.Ships.Parts.Resources;
using Cosmoteer.Ships.Resources;
using Cosmoteer.Simulation;

namespace CrewlessLogistics.Belts;

/// <summary>
/// A vanilla part as connector endpoint via its registered crew sources/sinks (§7). No cache: the live ship registry is
/// scanned per transfer (cargo tiles and launcher modes (un)register endpoints). Confirmed MP values only.
/// </summary>
internal sealed class PartRoom : IRoom
{
    /// <summary>Engine IDs of <see cref="BeltTypes.Ids"/>, rebuilt when a rules load replaces the table.</summary>
    private sealed record Table(string[] Src, ID<ResourceRules>[] Ids, Dictionary<ID<ResourceRules>, int> Index);

    private static Table? _cache;

    private readonly Part _part;
    private readonly Ship _ship;

    public PartRoom(Part part, Ship ship)
    {
        _part = part;
        _ship = ship;
    }

    private static Table Cache()
    {
        Table? c = _cache;
        if (c == null || c.Src != BeltTypes.Ids)
        {
            ID<ResourceRules>[] ids = System.Array.ConvertAll(BeltTypes.Ids, s => new ID<ResourceRules>(s));
            var index = new Dictionary<ID<ResourceRules>, int>();
            for (int i = 0; i < ids.Length; i++)
            {
                index[ids[i]] = i;
            }
            _cache = c = new Table(BeltTypes.Ids, ids, index);
        }
        return c;
    }

    public static ID<ResourceRules>[] Ids => Cache().Ids;

    public static int IndexOf(ID<ResourceRules> id) => Cache().Index.TryGetValue(id, out int i) ? i : -1;

    /// <summary>P2 gate: storages and grid tiles only; never construction/repair/status sinks, airlocks or energy-network storages.</summary>
    private static bool IsEndpoint(object o) =>
        o is TypedResourceGrid.ResourceTile or FlexResourceGrid.ResourceTile
        || (o is BaseResourceStorage and not BasePartNetworkResourceStorage and not TypedResourceGrid);

    private IResourceSource? FindSource(int filter, IRoom? acceptor)
    {
        ResourceManager rm = _ship.Resources;
        foreach (ResourceManager.SourceInfo si in rm._sources)
        {
            IResourceSource s = si.Source;
            if (s.Part != _part || !IsEndpoint(s) || !s.SuppliesResources)
            {
                continue;
            }
            int type = IndexOf(s.ResourceType);
            if (type < 0 || (filter >= 0 && type != filter) || s.Resources <= 0 || s.Resources - EffectivePickUp(rm, s) <= 0
                || (acceptor != null && !acceptor.CanAccept(type)))
            {
                continue;
            }
            return s;
        }
        return null;
    }

    private static bool IsCrossShipNonTrade(ResourceTransferJob job) =>
        job.TradeType == TradeType.None && job.Source?.Ship != null && job.Sink?.Ship != null && job.Source.Ship != job.Sink.Ship;

    private int EffectivePickUp(ResourceManager rm, IResourceSource s)
    {
        int vanilla = rm.GetAnticipatedPickUp(s, MPValueType.Confirmed);
        SimRoot? sim = _ship.Sim;
        if (sim == null || !ResourceTransferJob.s_sourceTransferJobs.TryGetValue(s, out List<ResourceTransferJob>? jobs))
        {
            return vanilla;
        }
        // Order of s_sourceTransferJobs is non-deterministic: sum only order-independent integer deltas.
        int delta = 0;
        lock (jobs)
        {
            for (int i = 0; i < jobs.Count; i++)
            {
                ResourceTransferJob job = jobs[i];
                bool countsForShip = job.Ship != null && !job.Ship.IsEnemiesWith(_ship);
                delta += TransferReservation.ManualPickUpDelta(
                    job.IsManual,
                    IsCrossShipNonTrade(job),
                    job.Sim == sim,
                    countsForShip,
                    job.ResourcesRequested.Confirmed,
                    job.ResourcesInHand,
                    job.AnticipatedPickUp);
            }
        }
        return vanilla - delta;
    }

    public int FindSupply(int filter, IRoom? acceptor) => FindSource(filter, acceptor) is { } s ? IndexOf(s.ResourceType) : -1;

    public bool Take(int type) => FindSource(type, null)?.SubtractResources(1) == 1;

    /// <summary>Vanilla GetAllAvailableResourceSinks gates; best = vanilla-compatible before fallback, then highest sort priority, then most room.</summary>
    private IResourceSink? BestSink(int type)
    {
        ID<ResourceRules> id = Ids[type];
        ResourceManager rm = _ship.Resources;
        SimRoot? sim = _ship.Sim;
        IResourceSink? best = null;
        bool bestFallback = false;
        int bestPrio = int.MinValue, bestCap = 0;
        foreach (ResourceManager.SinkInfo si in rm._sinks)
        {
            IResourceSink k = si.Sink;
            if (k.Part != _part || !IsEndpoint(k) || !k.CanReceive)
            {
                continue;
            }
            int vanillaDelivery = rm.GetAnticipatedDelivery(k, MPValueType.Confirmed);
            if (!TryEffectiveDelivery(k, id, sim, vanillaDelivery, out int effectiveDelivery, out bool isFallback))
            {
                continue;
            }
            int cap = k.GetRemainingCapacity(id, false) - effectiveDelivery;
            int prio = k.GetSortPriority(false, MPValueType.Confirmed);
            if (TransferReservation.IsBetterSink(best != null, bestFallback, bestPrio, bestCap, isFallback, prio, cap))
            {
                best = k;
                bestFallback = isFallback;
                bestPrio = prio;
                bestCap = cap;
            }
        }
        return best;
    }

    private static bool TryEffectiveDelivery(IResourceSink k, ID<ResourceRules> id, SimRoot? sim, int vanillaDelivery, out int effectiveDelivery, out bool isFallback)
    {
        effectiveDelivery = vanillaDelivery;
        isFallback = false;
        bool emptyFlex = k is FlexResourceGrid.ResourceTile tile && !tile.ResourceType.HasValue;
        if (emptyFlex)
        {
            ID<ResourceRules>? pref = ((FlexResourceGrid.ResourceTile)k).PreferredResourceType.Confirmed;
            if (pref.HasValue && pref.Value != id)
            {
                return false;
            }
        }
        else
        {
            ID<ResourceRules> t = k.GetResourceType(MPValueType.Confirmed);
            if (t != id && t != default)
            {
                return false;
            }
        }
        if (vanillaDelivery <= 0 || sim == null || !ResourceTransferJob.s_sinkTransferJobs.TryGetValue(k, out List<ResourceTransferJob>? jobs))
        {
            if (emptyFlex)
            {
                ID<ResourceRules> t = k.GetResourceType(MPValueType.Confirmed);
                return t == default || t == id;
            }
            return true;
        }
        // Order of s_sinkTransferJobs is non-deterministic: compute only order-independent sum + existence check.
        int delta = 0;
        lock (jobs)
        {
            for (int i = 0; i < jobs.Count; i++)
            {
                ResourceTransferJob job = jobs[i];
                bool inSim = job.Sim == sim;
                bool isManual = job.IsManual;
                bool isCrossShipNonTrade = IsCrossShipNonTrade(job);
                int requested = job.ResourcesRequested.Confirmed;
                int anticipated = job.AnticipatedDelivery;
                if (emptyFlex && TransferReservation.KeepsDeliveryReservation(isManual, isCrossShipNonTrade, inSim, requested, anticipated) && job.ResourceType != id)
                {
                    return false;
                }
                delta += TransferReservation.ManualDeliveryDelta(isManual, isCrossShipNonTrade, inSim, requested, anticipated);
            }
        }
        if (emptyFlex)
        {
            // PreferredResourceType and kept reservations already matched id; any remaining type mismatch is solely an unassigned cross-ship manual transfer.
            ID<ResourceRules> t = k.GetResourceType(MPValueType.Confirmed);
            isFallback = t != default && t != id;
        }
        effectiveDelivery = vanillaDelivery - delta;
        return true;
    }

    public bool CanAccept(int type) => BestSink(type) != null;

    // Returned quantity decides (TypedResourceGrid.ReceiveResources does not check type; gates above do).
    public bool Put(int type) => BestSink(type)?.ReceiveResources(Ids[type], 1, isCrewDelivery: false, sticky: false, playSound: false) == 1;
}
