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
/// A vanilla part as connector endpoint (§7): discovers direct physical storages on <c>Part.Components</c>
/// (<c>TypedResourceGrid</c>, <c>ResourceStorage</c>, <c>MultiResourceStorage</c>, <c>FlexResourceGrid</c>) independently of crew
/// <c>IsConsumptionEnabled</c>/<c>IsAutomaticSupplyEnabled</c> toggles, with fallback to <c>ResourceManager</c>
/// for wrapper/custom storages. Confirmed MP values only.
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

    private static bool IsSupplyToggleOn(BaseResourceStorage s) =>
        s._suppliesResourcesToggle == null || s._suppliesResourcesToggle.IsToggleOn;

    private static bool IsConsumerEligible(ResourceConsumer? c) =>
        c != null && (c.IsOperational || c.Rules.AllowNonOperationalMinPriorityDelivery);

    /// <summary>P2 gate: storages and grid tiles only; never construction/repair/status sinks, airlocks or energy-network storages.</summary>
    private static bool IsEndpoint(object o) =>
        o is TypedResourceGrid.ResourceTile or FlexResourceGrid.ResourceTile
            or (BaseResourceStorage and not BasePartNetworkResourceStorage);

    private static bool IsDirectStorage(IReadOnlyList<PartComponent> components, PartComponent c, bool forSink) =>
        c.GetType() == typeof(ResourceStorage)
        || (c.GetType() == typeof(MultiResourceStorage) && IsDirectMultiStorage(components, (MultiResourceStorage)c, forSink));

    private static bool WrapperMatchesRole(BaseResourceStorage wrapper, bool forSink) =>
        forSink ? wrapper.Consumer != null : wrapper.Rules.SuppliesResources;

    /// <summary>A MultiResourceStorage is handled directly only when every child is a plain leaf storage with no endpoint role of its own and no other wrapper.</summary>
    private static bool IsDirectMultiStorage(IReadOnlyList<PartComponent> components, MultiResourceStorage mrs, bool forSink)
    {
        List<IResourceStorage>? list = mrs._storages;
        if (list == null || list.Count == 0)
        {
            return false;
        }
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is not BaseResourceStorage child
                || (child.GetType() != typeof(ResourceStorage) && child.GetType() != typeof(TypedResourceGrid))
                || WrapperMatchesRole(child, forSink)
                || HasOtherWrapper(components, child, mrs))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>True when any wrapper component other than <paramref name="self"/> references <paramref name="storage"/> (regardless of role).</summary>
    private static bool HasOtherWrapper(IReadOnlyList<PartComponent> components, BaseResourceStorage storage, MultiResourceStorage self)
    {
        List<IAnticipatedResourceSource>? aliases = storage._anticipatedResourceSources;
        if (aliases != null)
        {
            for (int i = 0; i < aliases.Count; i++)
            {
                if (aliases[i] is MultiResourceStorage or ResourceStorageProxy or InlineResourceConverter
                    && !ReferenceEquals(aliases[i], self))
                {
                    return true;
                }
            }
        }
        for (int i = 0; i < components.Count; i++)
        {
            PartComponent c = components[i];
            if (ReferenceEquals(c, self))
            {
                continue;
            }
            if (c is MultiResourceStorage mrs)
            {
                List<IResourceStorage>? list = mrs._storages;
                if (list != null)
                {
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (ReferenceEquals(list[j], storage))
                        {
                            return true;
                        }
                    }
                }
            }
            else if (c is ResourceStorageProxy rsp && ReferenceEquals(rsp._proxy?.ProxiedComponent, storage))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>True when the direct Part.Components scan owns <paramref name="s"/> (exact partition with rm._sources fallback).</summary>
    private static bool IsDirectSource(IReadOnlyList<PartComponent> components, IResourceSource s) => s switch
    {
        TypedResourceGrid.ResourceTile tile => !IsWrappedStorage(components, tile.Grid, forSink: false),
        BaseResourceStorage rs when IsDirectStorage(components, rs, forSink: false) => !IsWrappedStorage(components, rs, forSink: false),
        FlexResourceGrid.ResourceTile => true,
        _ => false,
    };

    /// <summary>True when the direct Part.Components scan owns <paramref name="k"/> (exact partition with rm._sinks fallback).</summary>
    private static bool IsDirectSink(IReadOnlyList<PartComponent> components, IResourceSink k) => k switch
    {
        TypedResourceGrid.ResourceTile tile => tile.Grid.Consumer is TypedResourceGridConsumer && !IsWrappedStorage(components, tile.Grid, forSink: true),
        BaseResourceStorage rs when IsDirectStorage(components, rs, forSink: true) => !IsWrappedStorage(components, rs, forSink: true),
        FlexResourceGrid.ResourceTile => true,
        _ => false,
    };

    private static (string Key, int Y, int X) EndpointOrder(object o) => o switch
    {
        TypedResourceGrid.ResourceTile t => (t.Grid.Rules.SerialID, t.GridCell.Y, t.GridCell.X),
        FlexResourceGrid.ResourceTile f => (f.Grid.Rules.SerialID, f.GridCell.Y, f.GridCell.X),
        _ => (((PartComponent)o).Rules.SerialID, 0, 0),
    };

    /// <summary>True when any direct or transitive wrapper (same-part or cross-part alias) owns <paramref name="storage"/> for <paramref name="forSink"/> so direct scan must defer.</summary>
    private static bool IsWrappedStorage(IReadOnlyList<PartComponent> components, BaseResourceStorage storage, bool forSink, HashSet<BaseResourceStorage>? visited = null)
    {
        List<IAnticipatedResourceSource>? aliases = storage._anticipatedResourceSources;
        if (aliases != null)
        {
            for (int i = 0; i < aliases.Count; i++)
            {
                if (aliases[i] is (MultiResourceStorage or ResourceStorageProxy or InlineResourceConverter) and BaseResourceStorage wrapper
                    && CheckWrapper(storage, wrapper, components, forSink, ref visited))
                {
                    return true;
                }
            }
        }
        for (int i = 0; i < components.Count; i++)
        {
            PartComponent c = components[i];
            if (c is MultiResourceStorage mrs)
            {
                List<IResourceStorage>? list = mrs._storages;
                if (list != null)
                {
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (ReferenceEquals(list[j], storage))
                        {
                            if (CheckWrapper(storage, mrs, components, forSink, ref visited))
                            {
                                return true;
                            }
                            break;
                        }
                    }
                }
            }
            else if (c is ResourceStorageProxy rsp && ReferenceEquals(rsp._proxy?.ProxiedComponent, storage)
                && CheckWrapper(storage, rsp, components, forSink, ref visited))
            {
                return true;
            }
        }
        return false;
    }

    private static bool CheckWrapper(
        BaseResourceStorage storage,
        BaseResourceStorage wrapper,
        IReadOnlyList<PartComponent> fallbackComponents,
        bool forSink,
        ref HashSet<BaseResourceStorage>? visited)
    {
        if (WrapperMatchesRole(wrapper, forSink))
        {
            return true;
        }
        visited ??= new HashSet<BaseResourceStorage>(ReferenceEqualityComparer.Instance) { storage };
        return visited.Add(wrapper) && IsWrappedStorage(wrapper.Part?.Components ?? fallbackComponents, wrapper, forSink, visited);
    }

    private struct BestSinkState
    {
        public IResourceSink? Sink;
        public bool Fallback;
        public int Prio;
        public int Cap;
        public string? Key;
        public int Y;
        public int X;
    }

    private static int VanillaAnticipatedDelivery(IResourceSink k) =>
        ResourceManager.s_infosBySink.TryGetValue(k, out ResourceManager.SinkInfo? info) ? info.AnticipatedDelivery.Confirmed : 0;

    private int VanillaAnticipatedPickUp(IResourceSource s) =>
        ResourceManager.s_infosBySource.TryGetValue(s, out ResourceManager.SourceInfo? info)
            ? info.AnticipatedPickUp?.GetCount(_ship, MPValueType.Confirmed) ?? 0
            : 0;

    private IResourceSource? FindSource(int filter, IRoom? acceptor)
    {
        IResourceSource? best = null;
        string? bestKey = null;

        IReadOnlyList<PartComponent> components = _part.Components;
        for (int i = 0; i < components.Count; i++)
        {
            PartComponent c = components[i];
            if (c is TypedResourceGrid trg)
            {
                if (!trg.Rules.SuppliesResources || !IsSupplyToggleOn(trg) || trg.Resources <= 0 || IsWrappedStorage(components, trg, forSink: false))
                {
                    continue;
                }
                string key = trg.Rules.SerialID;
                if (bestKey != null && string.CompareOrdinal(key, bestKey) >= 0)
                {
                    continue;
                }
                int type = IndexOf(trg.ResourceType);
                if (type < 0 || (filter >= 0 && type != filter) || (acceptor != null && !acceptor.CanAccept(type)))
                {
                    continue;
                }
                int h = trg.GridHeight, w = trg.GridWidth;
                bool found = false;
                for (int y = 0; y < h && !found; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        TypedResourceGrid.ResourceTile tile = trg[x, y];
                        if (tile.MaxResources > 0 && tile.Resources > 0 && tile.Resources - EffectivePickUp(tile) > 0)
                        {
                            best = tile;
                            bestKey = key;
                            found = true;
                            break;
                        }
                    }
                }
            }
            else if (IsDirectStorage(components, c, forSink: false))
            {
                var rs = (BaseResourceStorage)c;
                if (!rs.Rules.SuppliesResources || !IsSupplyToggleOn(rs) || rs.Resources <= 0 || IsWrappedStorage(components, rs, forSink: false))
                {
                    continue;
                }
                string key = rs.Rules.SerialID;
                if (bestKey != null && string.CompareOrdinal(key, bestKey) >= 0)
                {
                    continue;
                }
                int type = IndexOf(rs.ResourceType);
                if (type < 0 || (filter >= 0 && type != filter) || rs.Resources - EffectivePickUp(rs) <= 0
                    || (acceptor != null && !acceptor.CanAccept(type)))
                {
                    continue;
                }
                best = rs;
                bestKey = key;
            }
            else if (c is FlexResourceGrid frg)
            {
                if (!frg.IsOperational)
                {
                    continue;
                }
                string key = frg.Rules.SerialID;
                if (bestKey != null && string.CompareOrdinal(key, bestKey) >= 0)
                {
                    continue;
                }
                int h = frg.GridHeight, w = frg.GridWidth;
                bool found = false;
                for (int y = 0; y < h && !found; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        FlexResourceGrid.ResourceTile tile = frg[x, y];
                        if (tile.Resources <= 0 || !tile.ResourceType.HasValue)
                        {
                            continue;
                        }
                        int type = IndexOf(tile.ResourceType.Value);
                        if (type < 0 || (filter >= 0 && type != filter) || tile.Resources - EffectivePickUp(tile) <= 0
                            || (acceptor != null && !acceptor.CanAccept(type)))
                        {
                            continue;
                        }
                        best = tile;
                        bestKey = key;
                        found = true;
                        break;
                    }
                }
            }
        }

        if (best != null)
        {
            return best;
        }

        int bestY = int.MaxValue, bestX = int.MaxValue;
        List<ResourceManager.SourceInfo> sources = _ship.Resources._sources;
        for (int i = 0; i < sources.Count; i++)
        {
            IResourceSource s = sources[i].Source;
            if (s.Part != _part || !IsEndpoint(s) || IsDirectSource(components, s) || !s.SuppliesResources)
            {
                continue;
            }
            (string key, int y, int x) = EndpointOrder(s);
            if (bestKey != null)
            {
                int cmp = string.CompareOrdinal(key, bestKey);
                if (cmp > 0 || (cmp == 0 && (y > bestY || (y == bestY && x >= bestX))))
                {
                    continue;
                }
            }
            int type = IndexOf(s.ResourceType);
            if (type < 0 || (filter >= 0 && type != filter) || s.Resources <= 0 || s.Resources - EffectivePickUp(s) <= 0
                || (acceptor != null && !acceptor.CanAccept(type)))
            {
                continue;
            }
            best = s;
            bestKey = key;
            bestY = y;
            bestX = x;
        }
        return best;
    }

    private int EffectivePickUp(IResourceSource s)
    {
        int vanilla = VanillaAnticipatedPickUp(s);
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
                    job.TradeType == TradeType.None,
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

    /// <summary>Vanilla GetAllAvailableResourceSinks gates; best = vanilla-compatible before fallback, then highest sort priority, then most room, then ordinal SerialID / (y, x).</summary>
    private IResourceSink? BestSink(int type)
    {
        ID<ResourceRules> id = Ids[type];
        SimRoot? sim = _ship.Sim;
        var best = new BestSinkState { Prio = int.MinValue };

        IReadOnlyList<PartComponent> components = _part.Components;
        for (int i = 0; i < components.Count; i++)
        {
            PartComponent c = components[i];
            if (c is TypedResourceGrid trg)
            {
                if (trg.ResourceType != id || trg.Consumer is not TypedResourceGridConsumer consumer
                    || !IsConsumerEligible(consumer) || IsWrappedStorage(components, trg, forSink: true))
                {
                    continue;
                }
                string key = trg.Rules.SerialID;
                int h = trg.GridHeight, w = trg.GridWidth;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        TypedResourceGrid.ResourceTile tile = trg[x, y];
                        if (tile.MaxResources > 0)
                        {
                            ConsiderSink(tile, id, sim, key, y, x, ref best);
                        }
                    }
                }
            }
            else if (IsDirectStorage(components, c, forSink: true))
            {
                var rs = (BaseResourceStorage)c;
                if (rs.ResourceType == id && IsConsumerEligible(rs.Consumer) && !IsWrappedStorage(components, rs, forSink: true))
                {
                    ConsiderSink(rs, id, sim, rs.Rules.SerialID, 0, 0, ref best);
                }
            }
            else if (c is FlexResourceGrid frg)
            {
                if (!frg.IsOperational)
                {
                    continue;
                }
                string key = frg.Rules.SerialID;
                int h = frg.GridHeight, w = frg.GridWidth;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        ConsiderSink(frg[x, y], id, sim, key, y, x, ref best);
                    }
                }
            }
        }

        List<ResourceManager.SinkInfo> sinks = _ship.Resources._sinks;
        for (int i = 0; i < sinks.Count; i++)
        {
            IResourceSink k = sinks[i].Sink;
            if (k.Part != _part || !IsEndpoint(k) || IsDirectSink(components, k))
            {
                continue;
            }
            (string key, int y, int x) = EndpointOrder(k);
            ConsiderSink(k, id, sim, key, y, x, ref best);
        }
        return best.Sink;
    }

    private static void ConsiderSink(
        IResourceSink k,
        ID<ResourceRules> id,
        SimRoot? sim,
        string key,
        int y,
        int x,
        ref BestSinkState best)
    {
        if (!k.CanReceive)
        {
            return;
        }
        int vanillaDelivery = VanillaAnticipatedDelivery(k);
        if (!TryEffectiveDelivery(k, id, sim, vanillaDelivery, out int effectiveDelivery, out bool isFallback))
        {
            return;
        }
        int cap = k.GetRemainingCapacity(id, false) - effectiveDelivery;
        int prio = k.GetSortPriority(false, MPValueType.Confirmed);
        if (TransferReservation.IsBetterSink(best.Sink != null, best.Fallback, best.Prio, best.Cap, isFallback, prio, cap, best.Key, best.Y, best.X, key, y, x))
        {
            best.Sink = k;
            best.Fallback = isFallback;
            best.Prio = prio;
            best.Cap = cap;
            best.Key = key;
            best.Y = y;
            best.X = x;
        }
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
                bool isNonTrade = job.TradeType == TradeType.None;
                int requested = job.ResourcesRequested.Confirmed;
                int anticipated = job.AnticipatedDelivery;
                if (emptyFlex && TransferReservation.KeepsDeliveryReservation(isManual, isNonTrade, inSim, requested, anticipated) && job.ResourceType != id)
                {
                    return false;
                }
                delta += TransferReservation.ManualDeliveryDelta(isManual, isNonTrade, inSim, requested, anticipated);
            }
        }
        if (emptyFlex)
        {
            // PreferredResourceType and kept reservations already matched id; any remaining type mismatch is solely an unassigned non-trade manual transfer.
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
