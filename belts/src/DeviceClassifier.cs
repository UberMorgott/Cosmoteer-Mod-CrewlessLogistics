using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewlessLogistics.Belts;

/// <summary>Effective (inheritance-resolved) facts of one part component that classification needs.</summary>
internal sealed class DeviceComponent
{
    public string Id = "";
    public string Type = "";
    public string? ResourceType;
    /// <summary>Single-name references: Storage, ResourceStorage, FromStorage, ToStorage, ComponentID, ProxyToggle, OperationalToggle, SuppliesResourcesToggle.</summary>
    public Dictionary<string, string> Refs = new(StringComparer.Ordinal);
    /// <summary>Reference fields that are declared but do not read as one component name.</summary>
    public HashSet<string> UnreadableRefs = new(StringComparer.Ordinal);
    public bool? SuppliesResources;
    /// <summary>MultiToggle Mode, top-level Invert and Toggles entries (null when absent or unreadable).</summary>
    public string? Mode;
    public bool Invert;
    public List<(string Toggle, bool Invert)>? Entries;
    public string[]? ResourceStorages;
    public int[]? PartLocation;
    public bool HasPartCriteria;
    public string[]? PartCriteriaIds;
    public double? QuantityScale;
    public bool QuantityScaleUnreadable;
    public int? LimitMaxResources;
    public bool LimitMaxResourcesUnreadable;
    public bool HasProxyableComponents;
    public bool InvertProxyToggle;
    public bool InvertOperationalToggle;
    public bool BuffsSelf { get; set; }
    public bool? AllowNonOperationalMinPriorityDelivery;
    public int? MaxResources;
    public string? BuffType;
    public string[]? OutgoingBuffProviders;
    public string[]? ViaBuffsComponentIds;
    /// <summary>Has a ViaBuffs block: an aggregate whose members are discovered at run time on other parts.</summary>
    public bool HasViaBuffs;
    /// <summary>ViaBuffs declares IncomingBuffTypes (pulls from upstream providers rather than pushing via outgoing ones).</summary>
    public bool HasIncomingBuffs;
    /// <summary>Declared only inside a ToggledComponents branch: absent from the part while the branch is off.</summary>
    public bool Conditional;
}

internal enum DeviceKind
{
    None,
    Consumer,
    EngineRoom,
    Reactor,
    Capacitor,
}

/// <summary>
/// Classification result. <see cref="Skip"/> is the logged reason an electrical-looking part gets no adapter. <see cref="Gates"/>:
/// the part's own toggles (comma-separated) its source transfer needs besides the network switch; <see cref="Heat"/>: its overclock delivery heat producer.
/// </summary>
internal sealed record DeviceDecision(DeviceKind Kind, string? Skip = null, string? Backing = null, string? Receiver = null, string? AcceptToggle = null, string? Provider = null, string? ProviderToggle = null, string? Gates = null, string? Heat = null, int? ReceivingBias = null, string? BuffType = null, string[]? ViaBuffsComponentIds = null);

/// <summary>
/// Structural classification of a part's battery graph (pure; ported from prototypes/whole-cell-native
/// NativeDeviceCatalog.cs). Contracts, never part IDs: unique crew battery consumer -> verified local storage;
/// power-distribution hub = single crew consumer reaching a local ViaBuffs battery aggregate backed by one
/// GridBuffProvider and one local physical battery; reactor = reactor category + battery-producing converter;
/// capacitor = provides_power + crew battery receiver, either the native overclock contract (IsOverclocked +
/// delivery heat producer) or a simple storage without overclock.
/// </summary>
internal static class DeviceClassifier
{
    /// <summary>Native overclock storage heat per crew-delivered battery (base_part_overclock power storage contract).</summary>
    public const string HeatProducer = "Overclock_DeliveryHeatProducer";

    /// <summary>Cosmoteer <c>ID&lt;T&gt;</c> comparison semantics (ID.cs:22).</summary>
    internal static readonly StringComparer IdComparer = StringComparer.InvariantCultureIgnoreCase;

    private sealed class PairIdEqualityComparer : IEqualityComparer<(string Part, string Comp)>
    {
        public static readonly PairIdEqualityComparer Instance = new();
        public bool Equals((string Part, string Comp) x, (string Part, string Comp) y) =>
            IdComparer.Equals(x.Part, y.Part) && IdComparer.Equals(x.Comp, y.Comp);
        public int GetHashCode((string Part, string Comp) obj) =>
            HashCode.Combine(IdComparer.GetHashCode(obj.Part), IdComparer.GetHashCode(obj.Comp));
    }

    private static bool TryGetComp(IReadOnlyDictionary<string, DeviceComponent> comps, string id, out DeviceComponent comp)
    {
        if (comps.TryGetValue(id, out comp!))
        {
            return true;
        }
        foreach (var kv in comps)
        {
            if (IdComparer.Equals(kv.Key, id))
            {
                comp = kv.Value;
                return true;
            }
        }
        return false;
    }

    public static DeviceDecision Classify(string[] categories, IReadOnlyDictionary<string, DeviceComponent> c, string? scanError)
    {
        DeviceComponent[] receivers = c.Values.Where(x => x.Type == "ResourceConsumer" && x.ResourceType == "battery" && x.Refs.ContainsKey("Storage")).ToArray();
        string? receiving = receivers.Length > 0 ? receivers[0].Refs["Storage"] : null;
        DeviceComponent[] hubAggregates = receivers.Length == 1 ? FindHubAggregates(c, receiving!) : Array.Empty<DeviceComponent>();
        DeviceComponent? provider = null;
        DeviceKind kind;
        string? backing = null, receiver = null, providerToggle = null, heat = null, buffType = null;
        string[]? viaBuffsComponentIds = null;
        var gates = new List<string>();
        string? gateError = null;
        if (categories.Contains("reactor"))
        {
            kind = DeviceKind.Reactor;
            DeviceComponent? producer = c.Values.FirstOrDefault(x => x.Type == "ResourceConverter" && x.Refs.TryGetValue("ToStorage", out string? s) && TryGetComp(c, s, out var v) && v.ResourceType == "battery");
            if (producer == null)
            {
                return Skip(kind, scanError ?? "No native battery-producing converter target was found.");
            }
            backing = producer.Refs["ToStorage"];
            gateError = Gate(producer, "OperationalToggle", gates);
        }
        else if (hubAggregates.Length > 0)
        {
            kind = DeviceKind.EngineRoom;
            DeviceComponent? agg = hubAggregates.Length == 1 && !hubAggregates[0].Conditional ? hubAggregates[0] : null;
            string[]? outProviders = agg?.OutgoingBuffProviders?.Distinct(IdComparer).ToArray();
            provider = outProviders?.Length == 1 && TryGetComp(c, outProviders[0], out var p) && p.Type == "GridBuffProvider" && !string.IsNullOrEmpty(p.BuffType) ? p : null;
            string[] physical = agg != null ? DirectPhysical(c, agg) : Array.Empty<string>();
            viaBuffsComponentIds = agg?.ViaBuffsComponentIds?.Where(s => !string.IsNullOrEmpty(s)).ToArray();
            if (provider == null || physical.Length != 1 || viaBuffsComponentIds is not { Length: > 0 }
                || provider.UnreadableRefs.Contains("OperationalToggle")
                || !provider.Refs.TryGetValue("OperationalToggle", out providerToggle)
                || provider.InvertOperationalToggle)
            {
                return Skip(kind, scanError ?? "Power distribution hub via ViaBuffs needs one battery aggregate with one GridBuffProvider, one local physical battery, ViaBuffs ComponentIDs, and a non-inverted provider OperationalToggle.");
            }
            backing = receiver = physical[0];
            buffType = provider.BuffType;
        }
        else if (receiving != null && categories.Contains("provides_power"))
        {
            kind = DeviceKind.Capacitor;
            backing = receiver = receiving;
            gateError = Gate(receivers[0], "OperationalToggle", gates);
            // Overclock mechanic present: keep its limits and heat via the part's own producer; absent: simple storage.
            heat = TryGetComp(c, "IsOverclocked", out _) || TryGetComp(c, HeatProducer, out _) ? HeatProducer : null;
        }
        else if (receiving != null)
        {
            kind = DeviceKind.Consumer;
            backing = receiver = receiving;
            // Rocket-style extendable stores alias neighboring parts: expose the unique directly-owned physical
            // reserve once, not the aggregate's overlapping capacity or scaled proxies.
            if (TryGetComp(c, receiving, out var aggregate) && aggregate.Type == "MultiResourceStorage" && !aggregate.HasViaBuffs && aggregate.ResourceStorages is { } members)
            {
                string[] direct = DirectPhysical(c, aggregate);
                var others = members.Where(n => !direct.Contains(n, IdComparer)).Select(n => TryGetComp(c, n, out var m) ? m : null).ToArray();
                if (direct.Length == 1 && others.Length > 0 && others.All(x => x?.Type == "ResourceStorageProxy" && x.PartLocation != null))
                {
                    backing = receiver = direct[0];
                }
            }
        }
        else
        {
            return new DeviceDecision(DeviceKind.None);
        }
        if (scanError != null)
        {
            return Skip(kind, scanError);
        }
        var resolved = new ResolveState();
        string? error = gateError ?? Resolve(c, backing, resolved, Array.Empty<(string, bool)>(), false, out _);
        if (error == null && receivers.Length > 1 && kind is not DeviceKind.Reactor)
        {
            error = "Multiple distinct crew battery receivers need explicit selection.";
        }
        if (error == null && resolved.Physical.Count == 0)
        {
            error = "No physical battery storage was resolved.";
        }
        if (error == null && kind is DeviceKind.Consumer or DeviceKind.EngineRoom && resolved.Physical.Count != 1)
        {
            error = "Consumer requires exactly one independent physical battery store.";
        }
        int? receivingBias = null;
        if (error == null && kind is DeviceKind.Consumer or DeviceKind.EngineRoom or DeviceKind.Capacitor)
        {
            if (resolved.Physical.Count > 1 && resolved.HasToggledNonMultiple)
            {
                error = "Multi-store receiver with a toggled non-1000-multiple battery requires explicit mapping.";
            }
            else
            {
                int bias = 999 - (int)((resolved.StaticUnits > 0 ? resolved.StaticUnits : resolved.TotalUnits) % 1000);
                if (resolved.TotalUnits + bias > int.MaxValue)
                {
                    error = "Battery storage capacity plus receiving bias exceeds int.MaxValue and requires explicit mapping.";
                }
                else
                {
                    receivingBias = bias;
                }
            }
        }
        // Every component the adapter template or its overrides reference must exist on the part at all times.
        error ??= Required(kind, receiver, backing, provider?.Id, providerToggle).Concat(gates).Concat(heat != null ? new[] { "IsOverclocked", heat } : Array.Empty<string>())
            .Select(n => Static(c, n)).FirstOrDefault(m => m != null);
        if (error == null && kind is DeviceKind.Reactor or DeviceKind.Capacitor)
        {
            // A capacitor charges and discharges through one transfer gate: a discharge-only toggle cannot join it.
            error = SupplyGate(c, resolved.Physical, gates, kind == DeviceKind.Reactor);
        }
        if (error != null)
        {
            return Skip(kind, error);
        }
        // Mirror the vanilla crew consumer: AllowNonOperationalMinPriorityDelivery = false means crew deliver only
        // while its OperationalToggle is on (hyperdrives: FtlDrive spool-up).
        string? accept = null;
        if (kind is DeviceKind.Consumer or DeviceKind.EngineRoom && receivers.Length > 0 && receivers[0].AllowNonOperationalMinPriorityDelivery == false)
        {
            if (receivers[0].InvertOperationalToggle)
            {
                return Skip(kind, "Crew battery consumer gates delivery on an inverted OperationalToggle.");
            }
            if (!receivers[0].Refs.TryGetValue("OperationalToggle", out accept) || !TryGetComp(c, accept, out var gate) || gate.Conditional)
            {
                return Skip(kind, "Crew battery consumer gates delivery on a missing or conditional OperationalToggle.");
            }
        }
        return new DeviceDecision(kind, null, backing, receiver, accept, provider?.Id, providerToggle, gates.Count > 0 ? string.Join(", ", gates) : null, heat, receivingBias, buffType, viaBuffsComponentIds);
    }

    private static DeviceDecision Skip(DeviceKind kind, string reason) => new(kind, reason);

    /// <summary>Adds the toggle <paramref name="field"/> names; truly absent adds nothing, declared but unreadable or inverted is an error.</summary>
    private static string? Gate(DeviceComponent x, string field, List<string> gates)
    {
        if (x.Refs.TryGetValue(field, out string? toggle))
        {
            if (field == "OperationalToggle" && x.InvertOperationalToggle)
            {
                return $"{x.Id}.{field} is inverted (InvertOperationalToggle = true) and requires explicit mapping.";
            }
            gates.Add(toggle);
        }
        return x.UnreadableRefs.Contains(field) ? $"{x.Id}.{field} is not a single component reference." : null;
    }

    private static string? Static(IReadOnlyDictionary<string, DeviceComponent> c, string n) => !TryGetComp(c, n, out var x) ? "Adapter needs missing component: " + n
        : x.Conditional ? "Adapter needs a component that exists only inside a ToggledComponents branch: " + n : null;

    /// <summary>
    /// Generation or charging allowed is not output allowed. The adapter reads every physical store of the backing graph,
    /// so each store needs its own crew supply permission implied by the transfer gates plus the proxy toggles on its read
    /// path: alternative suppliers of the same store are ORed (vanilla: normal vs overclock pickup), different stores never.
    /// A supplier without SuppliesResourcesToggle permits its store. Where <paramref name="canGate"/> and the graph is one
    /// store with one direct supply toggle, that toggle joins the gates; anything else is skipped.
    /// </summary>
    private static string? SupplyGate(IReadOnlyDictionary<string, DeviceComponent> c, IReadOnlyDictionary<string, (string Toggle, bool Invert)[]> physical, List<string> gates, bool canGate)
    {
        foreach (var (store, path) in physical)
        {
            // shortcut: the store itself, an aggregate listing it, or an aggregate listing a proxy of it; deeper chains are not seen.
            var terms = new List<(string Toggle, bool Invert)[]>();
            foreach (DeviceComponent x in c.Values.Where(x => x.ResourceType == "battery" && x.SuppliesResources == true))
            {
                DeviceComponent? proxy = x.ResourceStorages?.Select(m => TryGetComp(c, m, out var p) ? p : null).FirstOrDefault(p => p?.Type == "ResourceStorageProxy" && IdComparer.Equals(p.Refs.GetValueOrDefault("ComponentID"), store));
                if (!IdComparer.Equals(x.Id, store) && x.ResourceStorages?.Contains(store, IdComparer) != true && proxy == null)
                {
                    continue;
                }
                var via = Array.Empty<(string Toggle, bool Invert)>();
                if (proxy != null)
                {
                    // The supplier path must be as verified as the read path: same proxy checks, unconditional, static toggle.
                    if ((ProxyError(proxy) ?? (proxy.Conditional ? "Battery supplier proxy exists only inside a ToggledComponents branch: " + proxy.Id : null)
                        ?? (proxy.Refs.GetValueOrDefault("ProxyToggle") is { } toggle ? Static(c, toggle) : null)) is { } bad)
                    {
                        return "Unsupported battery supplier path via " + proxy.Id + ": " + bad;
                    }
                    via = proxy.Refs.GetValueOrDefault("ProxyToggle") is { } pt ? new[] { (pt, proxy.InvertProxyToggle) } : via;
                }
                if (x.Conditional)
                {
                    return "Battery supplier exists only inside a ToggledComponents branch: " + x.Id;
                }
                if (x.UnreadableRefs.Contains("SuppliesResourcesToggle"))
                {
                    return x.Id + ".SuppliesResourcesToggle is not a single component reference.";
                }
                if (x.Refs.TryGetValue("SuppliesResourcesToggle", out string? t) && Static(c, t) is { } missing)
                {
                    return missing;
                }
                terms.Add(t != null ? via.Append((t, false)).ToArray() : via);
            }
            if (terms.Count == 0)
            {
                return "Battery store is supplied by no storage: " + store;
            }
            if (Implies(c, gates.Select(g => (g, false)).Concat(path).ToArray(), terms) == true)
            {
                continue;
            }
            if (canGate && physical.Count == 1 && terms is [[(var only, false)]])
            {
                gates.Add(only);
                continue;
            }
            return "Supply toggles of battery store " + store + " are not implied by the transfer gates; needs explicit mapping.";
        }
        return null;
    }
    /// <summary>
    /// Whether All(<paramref name="premise"/>) implies Any over the All-terms of <paramref name="conclusion"/> in every state, evaluating local
    /// MultiToggles natively (Mode, per-entry and top-level Invert). Any other toggle, a MultiToggle with ViaBuffs inputs,
    /// unreadable entries or a branch component is an independent free input. Null when undecidable (cycle, too many inputs).
    /// </summary>
    internal static bool? Implies(IReadOnlyDictionary<string, DeviceComponent> c, IReadOnlyList<(string Toggle, bool Invert)> premise, IReadOnlyList<IReadOnlyList<(string Toggle, bool Invert)>> conclusion)
    {
        DeviceComponent? Logic(string n) => TryGetComp(c, n, out var t) && t.Type == "MultiToggle" && !t.HasViaBuffs && !t.Conditional && t.Entries != null && t.Mode is "All" or "Any" or "One" or "None" ? t : null;
        var inputs = new List<string>();
        var path = new HashSet<string>(IdComparer);
        bool Collect(string n)
        {
            if (Logic(n) is not { } g)
            {
                if (!inputs.Any(k => IdComparer.Equals(k, n)))
                {
                    inputs.Add(n);
                }
                return true;
            }
            bool ok = path.Add(g.Id) && g.Entries!.All(e => Collect(e.Toggle));
            path.Remove(g.Id);
            return ok;
        }
        if (!premise.Concat(conclusion.SelectMany(t => t)).Select(e => e.Toggle).All(Collect) || inputs.Count > 16)
        {
            return null;
        }
        for (int state = 0; state < 1 << inputs.Count; state++)
        {
            bool On(string n)
            {
                if (Logic(n) is not { } g)
                {
                    return (state >> inputs.FindIndex(k => IdComparer.Equals(k, n)) & 1) == 1;
                }
                int on = g.Entries!.Count(e => On(e.Toggle) != e.Invert);
                bool v = g.Mode switch { "All" => on == g.Entries!.Count, "Any" => on > 0, "One" => on == 1, _ => on == 0 };
                return v != g.Invert;
            }
            if (premise.All(e => On(e.Toggle) != e.Invert) && !conclusion.Any(t => t.All(e => On(e.Toggle) != e.Invert)))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Part components each adapter references by name (templates in mod/, overrides in <see cref="Adapter"/>), besides gates and heat.</summary>
    private static IEnumerable<string> Required(DeviceKind kind, string? receiver, string? backing, string? provider, string? providerToggle) => kind switch
    {
        DeviceKind.Consumer => new[] { receiver! },
        DeviceKind.EngineRoom => new[] { receiver!, provider!, providerToggle! },
        DeviceKind.Reactor => new[] { backing! },
        _ => new[] { receiver! },
    };

    private static string[] DirectPhysical(IReadOnlyDictionary<string, DeviceComponent> c, DeviceComponent aggregate) =>
        (aggregate.ResourceStorages ?? Array.Empty<string>()).Select(n => TryGetComp(c, n, out var x) && x.Type == "ResourceStorage" && x.ResourceType == "battery" ? x.Id : null).Where(id => id != null).Select(id => id!).ToArray();

    /// <summary>
    /// Walks local battery MultiResourceStorage / ResourceStorageProxy links from <paramref name="start"/> (allowing
    /// scaled proxies strictly for reachability) to find ViaBuffs aggregates fed by outgoing GridBuffProviders.
    /// </summary>
    private static DeviceComponent[] FindHubAggregates(IReadOnlyDictionary<string, DeviceComponent> c, string start)
    {
        var found = new List<DeviceComponent>();
        var seen = new HashSet<string>(IdComparer);
        void Walk(string id)
        {
            if (!TryGetComp(c, id, out var x) || !seen.Add(x.Id) || x.ResourceType != "battery")
            {
                return;
            }
            if (x.Type == "ResourceStorageProxy")
            {
                if (!x.HasProxyableComponents && !x.HasPartCriteria && x.PartLocation?.Any(v => v != 0) != true && x.Refs.TryGetValue("ComponentID", out string? target))
                {
                    Walk(target);
                }
                return;
            }
            if (x.Type == "MultiResourceStorage")
            {
                if (x.HasViaBuffs && !x.HasIncomingBuffs && x.OutgoingBuffProviders is { Length: > 0 }
                    && x.OutgoingBuffProviders.Any(p => TryGetComp(c, p, out var gp) && gp.Type == "GridBuffProvider" && !string.IsNullOrEmpty(gp.BuffType)))
                {
                    found.Add(x);
                }
                if (x.ResourceStorages != null)
                {
                    foreach (string member in x.ResourceStorages)
                    {
                        Walk(member);
                    }
                }
            }
        }
        Walk(start);
        return found.ToArray();
    }

    /// <summary>
    /// Whether a covered recipient part has at least one static battery component listed in the hub's
    /// <c>ViaBuffs.ComponentIDs</c> that either is its exact receiver or reaches its physical backing via untoggled,
    /// unscaled, non-ViaBuffs, non-narrowed links (with <c>Receiver == Backing</c> and bounded remote proxies).
    /// </summary>
    internal static bool IsValidHubRecipient(
        IReadOnlyDictionary<string, DeviceComponent> comps,
        DeviceDecision recipient,
        string[] viaBuffsComponentIds,
        string partId = "",
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>? allParts = null)
    {
        bool directPhysical = recipient.Receiver != null && IdComparer.Equals(recipient.Receiver, recipient.Backing)
            && TryGetComp(comps, recipient.Backing!, out var backingComp) && backingComp.Type == "ResourceStorage";
        foreach (string id in viaBuffsComponentIds)
        {
            if (!TryGetComp(comps, id, out var comp) || comp.Conditional || comp.ResourceType != "battery")
            {
                continue;
            }
            if (IdComparer.Equals(id, recipient.Receiver))
            {
                return true;
            }
            if (directPhysical && ReachesBackingUntoggledLocal(partId, comps, comp.Id, recipient.Backing!, allParts, new HashSet<string>(IdComparer)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Largest exact integer in float32; ResourceStorageProxy casts through float even at QuantityScale = 1.</summary>
    private const int ProxyExactFloatMax = 1 << 24;

    private static bool ReachesBackingUntoggledLocal(
        string partId,
        IReadOnlyDictionary<string, DeviceComponent> comps,
        string id,
        string backing,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>? allParts,
        HashSet<string> seen)
    {
        if (!TryGetComp(comps, id, out var x) || !seen.Add(x.Id) || x.Conditional || x.ResourceType != "battery")
        {
            return false;
        }
        return x.Type switch
        {
            "ResourceStorage" => IdComparer.Equals(x.Id, backing),
            "ResourceStorageProxy" => !x.HasProxyableComponents
                && !x.HasPartCriteria
                && x.PartLocation?.Any(v => v != 0) != true
                && !x.Refs.ContainsKey("ProxyToggle") && !x.UnreadableRefs.Contains("ProxyToggle")
                && !x.QuantityScaleUnreadable && x.QuantityScale is null or 1
                && !x.LimitMaxResourcesUnreadable
                && x.Refs.TryGetValue("ComponentID", out string? target)
                && TryMaxCapacity(partId, target, comps, allParts, new HashSet<(string, string)>(PairIdEqualityComparer.Instance) { (partId, x.Id) }, out long targetCap)
                && targetCap <= ProxyExactFloatMax
                && (x.LimitMaxResources ?? int.MaxValue) >= targetCap
                && ReachesBackingUntoggledLocal(partId, comps, target, backing, allParts, seen),
            "MultiResourceStorage" => !x.HasViaBuffs
                && !x.LimitMaxResourcesUnreadable
                && x.ResourceStorages != null
                && AggregateFitsLimit(partId, x, comps, allParts)
                && x.ResourceStorages.Any(m => ReachesBackingUntoggledLocal(partId, comps, m, backing, allParts, seen)),
            _ => false,
        };
    }

    private static bool AggregateFitsLimit(
        string partId,
        DeviceComponent x,
        IReadOnlyDictionary<string, DeviceComponent> comps,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>? allParts)
    {
        long cap = x.LimitMaxResources ?? int.MaxValue;
        long sum = 0;
        var active = new HashSet<(string, string)>(PairIdEqualityComparer.Instance) { (partId, x.Id) };
        foreach (string member in x.ResourceStorages!)
        {
            if (!TryMaxCapacity(partId, member, comps, allParts, active, out long partCap))
            {
                return false;
            }
            sum += partCap;
            if (sum > cap)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Closed-world cycle-safe upper bound on a battery storage component's MaxResources (following local and remote
    /// ResourceStorageProxies across <paramref name="allParts"/>). Uses <paramref name="active"/> as a DFS recursion
    /// stack so acyclic DAG diamonds succeed while true cycles fail; null entries in <paramref name="allParts"/>
    /// (failed scans) are treated as unbounded.
    /// </summary>
    private static bool TryMaxCapacity(
        string partId,
        string compId,
        IReadOnlyDictionary<string, DeviceComponent> comps,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>? allParts,
        HashSet<(string, string)> active,
        out long capacity)
    {
        capacity = 0;
        if (!TryGetComp(comps, compId, out var x) || x.Conditional || x.ResourceType != "battery" || !active.Add((partId, x.Id)))
        {
            return false;
        }
        try
        {
            switch (x.Type)
            {
                case "ResourceStorage":
                    if (x.MaxResources is not { } units || units < 0)
                    {
                        return false;
                    }
                    capacity = units;
                    return true;
                case "ResourceStorageProxy":
                    if (x.HasProxyableComponents || x.QuantityScaleUnreadable || x.QuantityScale is not (null or 1)
                        || x.LimitMaxResourcesUnreadable || !x.Refs.TryGetValue("ComponentID", out string? target))
                    {
                        return false;
                    }
                    if (x.PartLocation?.Any(v => v != 0) != true)
                    {
                        if (x.HasPartCriteria || !TryMaxCapacity(partId, target, comps, allParts, active, out long inner) || inner > ProxyExactFloatMax)
                        {
                            return false;
                        }
                        capacity = Math.Min(inner, x.LimitMaxResources ?? int.MaxValue);
                        return true;
                    }
                    if (allParts == null)
                    {
                        return false;
                    }
                    long maxRemote = 0;
                    foreach (var (cid, ccomps) in allParts)
                    {
                        if (x.PartCriteriaIds is { Length: > 0 } filter && !filter.Contains(cid, IdComparer))
                        {
                            continue;
                        }
                        if (ccomps == null)
                        {
                            return false;
                        }
                        if (!TryGetComp(ccomps, target, out var targetComp))
                        {
                            continue;
                        }
                        if (!TryMaxCapacity(cid, targetComp.Id, ccomps, allParts, active, out long rcap) || rcap > ProxyExactFloatMax)
                        {
                            return false;
                        }
                        if (rcap > maxRemote)
                        {
                            maxRemote = rcap;
                        }
                    }
                    capacity = Math.Min(maxRemote, x.LimitMaxResources ?? int.MaxValue);
                    return true;
                case "MultiResourceStorage":
                    if (x.HasViaBuffs || x.LimitMaxResourcesUnreadable || x.ResourceStorages == null)
                    {
                        return false;
                    }
                    long sum = 0;
                    foreach (string member in x.ResourceStorages)
                    {
                        if (!TryMaxCapacity(partId, member, comps, allParts, active, out long mCap))
                        {
                            return false;
                        }
                        sum += mCap;
                        if (sum > int.MaxValue)
                        {
                            sum = int.MaxValue;
                        }
                    }
                    capacity = Math.Min(sum, x.LimitMaxResources ?? int.MaxValue);
                    return true;
                default:
                    return false;
            }
        }
        finally
        {
            active.Remove((partId, x.Id));
        }
    }

    /// <summary>A battery proxy is verified only when single-target, local (PartLocation 0,0, no PartCriteria), unscaled and with a readable ProxyToggle.</summary>
    private static string? ProxyError(DeviceComponent x) =>
        x.HasProxyableComponents ? "Multi-target battery proxy (ProxyableComponents) requires explicit mapping: " + x.Id
        : x.PartLocation?.Any(v => v != 0) == true ? "Battery proxy targets another part and requires explicit local-storage mapping: " + x.Id
        : x.HasPartCriteria ? "Local battery proxy with PartCriteria requires explicit mapping: " + x.Id
        : x.UnreadableRefs.Contains("ProxyToggle") ? "Battery proxy toggle is not a single component reference: " + x.Id
        : x.QuantityScaleUnreadable ? "Battery proxy scale could not be resolved: " + x.Id
        : x.QuantityScale is { } scale && scale != 1 ? "Scaled battery proxy requires explicit energy-safe mapping: " + x.Id
        : null;

    private sealed class ResolveState
    {
        public readonly SortedDictionary<string, (string Toggle, bool Invert)[]> Physical = new(IdComparer);
        public readonly HashSet<string> Seen = new(IdComparer);
        public long TotalUnits;
        public long StaticUnits;
        public bool HasToggledNonMultiple;
    }

    private static string? Resolve(IReadOnlyDictionary<string, DeviceComponent> c, string? name, ResolveState state, (string Toggle, bool Invert)[] path, bool toggled, out long branchUnits)
    {
        branchUnits = 0;
        if (name == null || !TryGetComp(c, name, out var x))
        {
            return "Referenced battery storage is absent: " + name;
        }
        if (!state.Seen.Add(x.Id))
        {
            return "Cyclic or overlapping storage alias: " + x.Id;
        }
        if (x.ResourceType != "battery")
        {
            return "Storage is not standard battery resource: " + x.Id;
        }
        switch (x.Type)
        {
            case "ResourceStorage":
                state.Physical[x.Id] = path; // proxy toggles the adapter's read passes through
                if (x.MaxResources is not { } units)
                {
                    return "Physical battery capacity could not be resolved as an integer: " + name;
                }
                if (units < 1000)
                {
                    return "Battery capacity is smaller than one whole cell (< 1000): " + name;
                }
                branchUnits = units;
                state.TotalUnits += units;
                if (toggled)
                {
                    if (units % 1000 != 0)
                    {
                        state.HasToggledNonMultiple = true;
                    }
                }
                else
                {
                    state.StaticUnits += units;
                }
                return null;
            case "ResourceStorageProxy":
                if (ProxyError(x) is { } invalid)
                {
                    return invalid;
                }
                if (x.LimitMaxResourcesUnreadable)
                {
                    return "Battery proxy LimitMaxResources could not be resolved: " + name;
                }
                if (!x.Refs.TryGetValue("ComponentID", out string? target))
                {
                    return "Dynamic multi-target battery proxy requires explicit mapping: " + name;
                }
                bool proxyToggled = toggled || x.Refs.ContainsKey("ProxyToggle");
                (string Toggle, bool Invert)[] nextPath = x.Refs.TryGetValue("ProxyToggle", out string? pt) ? path.Append((pt, x.InvertProxyToggle)).ToArray() : path;
                if (Resolve(c, target, state, nextPath, proxyToggled, out branchUnits) is { } proxyError)
                {
                    return proxyError;
                }
                if (branchUnits > ProxyExactFloatMax)
                {
                    return "Battery proxy capacity exceeds exact float32 integer range (2^24) and requires explicit mapping: " + name;
                }
                long proxyCap = x.LimitMaxResources ?? int.MaxValue;
                return proxyCap < branchUnits
                    ? "Battery storage capacity exceeds LimitMaxResources or int.MaxValue and requires explicit mapping: " + name
                    : null;
            case "MultiResourceStorage" when x.HasViaBuffs:
                return "Aggregate with dynamic ViaBuffs members can include other parts' storage: " + name;
            case "MultiResourceStorage" when x.ResourceStorages != null:
                if (x.LimitMaxResourcesUnreadable)
                {
                    return "Battery aggregate LimitMaxResources could not be resolved: " + name;
                }
                long sum = 0;
                foreach (string member in x.ResourceStorages)
                {
                    if (Resolve(c, member, state, path, toggled, out long memberUnits) is { } error)
                    {
                        return error;
                    }
                    sum += memberUnits;
                }
                long cap = x.LimitMaxResources ?? int.MaxValue;
                if (cap < sum)
                {
                    return "Battery storage capacity exceeds LimitMaxResources or int.MaxValue and requires explicit mapping: " + name;
                }
                branchUnits = sum;
                return null;
            default:
                return "Unsupported battery storage type: " + x.Type + " (" + name + ")";
        }
    }

    /// <summary>
    /// Adapter for a classified part: the template group (relative to the mod folder) and the local children added to
    /// the part's own Components overlay, in fixed order. <paramref name="path"/> maps a mod-relative rules path to the
    /// absolute OT path the game root resolves. Overrides inherit explicit template children, never <c>^/0</c>: the
    /// overlay's own inheritance index 0 is the part's original base.
    /// </summary>
    public static (string Template, List<(string Name, string Text)> Children) Adapter(DeviceDecision d, IReadOnlyList<PortEdge> ports, Func<string, string> path)
    {
        string template = d.Kind switch
        {
            DeviceKind.Consumer => "<consumer_base.rules>/Components",
            DeviceKind.EngineRoom => "<engine_room_power.rules>/Components",
            DeviceKind.Reactor => "<source-components.rules>/Components",
            DeviceKind.Capacitor => "<capacitor.rules>/Components",
            _ => throw new ArgumentException("No adapter for " + d.Kind),
        };
        string t = path(template);
        var children = new List<(string, string)>();
        void Add(string name, string body) => children.Add((name, name + body));
        if (d.Kind is DeviceKind.Consumer or DeviceKind.EngineRoom or DeviceKind.Capacitor && d.ReceivingBias is { } bias && bias != 999)
        {
            Add("CrewlessLogisticsReceivingBias", string.Create(CultureInfo.InvariantCulture, $" : {t}/CrewlessLogisticsReceivingBias {{ MaxResources = {bias}; StartingResources = {bias} }}"));
        }
        if (d.Kind is DeviceKind.Consumer or DeviceKind.EngineRoom && d.Receiver != "BatteryStorage")
        {
            Add("CrewlessLogisticsReceivingAggregate", $" : {t}/CrewlessLogisticsReceivingAggregate {{ ResourceStorages = [{d.Receiver}, CrewlessLogisticsReceivingBias] }}");
        }
        if (d.Kind == DeviceKind.EngineRoom)
        {
            if (d.Backing != "BatteryStorage")
            {
                Add("CrewlessLogisticsEngineRoomSupplyCells", $" : {path("<common.rules>/CellView")} {{ FromStorage = {d.Backing} }}");
            }
            if (d.Provider != "PowerDistributionBuffProvider")
            {
                Add("CrewlessLogisticsEngineRoomRecipients", $" : {t}/CrewlessLogisticsEngineRoomRecipients {{ ViaBuffs {{ OutgoingBuffProviders = [{d.Provider}]; ComponentIDs = [CrewlessLogisticsRoomInlet] }} }}");
            }
            if (d.ProviderToggle != "DistributePowerToggle")
            {
                Add("CrewlessLogisticsEngineRoomCanDistribute", $" : {t}/CrewlessLogisticsEngineRoomCanDistribute {{ Toggles = [CrewlessLogisticsToggle, {d.ProviderToggle}] }}");
            }
        }
        if (d.Kind == DeviceKind.Reactor && d.Backing != "BatteryStorage" || d.Kind == DeviceKind.Capacitor && d.Backing != "BatteryReceiverStorage")
        {
            Add("CrewlessLogisticsCells", $" : {t}/CrewlessLogisticsCells {{ FromStorage = {d.Backing} }}");
        }
        if (d.Kind == DeviceKind.Capacitor && d.Receiver != "BatteryReceiverStorage")
        {
            Add("CrewlessLogisticsReceivingAggregate", $" : {t}/CrewlessLogisticsReceivingAggregate {{ ResourceStorages = [{d.Receiver}, CrewlessLogisticsReceivingBias] }}");
        }
        if (d.Kind is DeviceKind.Reactor or DeviceKind.Capacitor && d.Gates != null)
        {
            Add("CrewlessLogisticsCanTransfer", $" : {t}/CrewlessLogisticsCanTransfer {{ Toggles = [{d.Gates}, CrewlessLogisticsToggle] }}");
        }
        if (d.Heat != null)
        {
            // Network charges skip the crew-only receiving trigger: count each network-delivered cell while overclocked
            // with the part's own per-battery heat. Converter trigger events have effect scale zero: normalize to one battery.
            Add("CrewlessLogisticsDeliveryTrigger", " { Type = MultiTrigger; OperationalToggle = IsOverclocked; Triggers = [CrewlessLogisticsCharge] }");
            Add("CrewlessLogisticsDeliveryHeat", $" : {d.Heat} {{ Trigger = CrewlessLogisticsDeliveryTrigger; Amount : ^/0/Amount {{ Modifiers [ {{ Type = ScaledEffectScale; ModificationMode = Multiply; Scale = 0; Basis = 1 }} ] }} }}");
        }
        if (d.AcceptToggle != null)
        {
            Add("CrewlessLogisticsAcceptGate", $" {{ Type = MultiToggle; Mode = All; Toggles = [CrewlessLogisticsToggle, {d.AcceptToggle}] }}");
            Add("CrewlessLogisticsReceiver", $" : {t}/CrewlessLogisticsReceiver {{ OperationalToggle = CrewlessLogisticsAcceptGate }}");
            Add("CrewlessLogisticsRoomInlet", $" : {t}/CrewlessLogisticsRoomInlet {{ ProxyToggle = CrewlessLogisticsAcceptGate }}");
        }
        string port = path(d.Kind is DeviceKind.Consumer or DeviceKind.EngineRoom ? "<common.rules>/ConsumerElectricPort" : "<common.rules>/BusElectricPort");
        foreach (PortEdge e in ports)
        {
            Add(e.Name, string.Create(CultureInfo.InvariantCulture, $" : {port} {{ Location = [{e.X}, {e.Y}]; Direction = {e.Direction} }}"));
        }
        return (t, children);
    }
}
