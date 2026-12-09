using CrewlessLogistics.Belts;
using Xunit;

namespace CrewlessLogistics.Belts.Tests;

/// <summary>Pure coverage logic: perimeter sockets (cases ported from the retired PowerShell perimeter self-test) and structural classification.</summary>
public class CoverageTests
{
    static readonly string[] Default = { "default" };

    static List<PortEdge> Edges(int w, int h, CellRect? physical = null, (string, CellRect)[]? rects = null, int above = 0, int below = 0, int left = 0, int right = 0, string[]? prohibits = null, string[]? cableBy = null)
    {
        var all = new List<(string, CellRect)>(rects ?? Array.Empty<(string, CellRect)>());
        all.AddRange(PortGeometry.SideRects(w, h, left, right, above, below, prohibits ?? Default));
        return PortGeometry.Perimeter(w, h, physical, all, cableBy ?? Default);
    }

    [Theory]
    [InlineData("square", 8)]
    [InlineData("small laser", 5)]
    [InlineData("thruster", 6)]
    [InlineData("category-filtered custom part", 9)]
    public void PerimeterCountsAndRotationMirrorInvariance(string name, int expected)
    {
        var (w, h, physical, rects) = Case(name);
        var edges = PortGeometry.Perimeter(w, h, physical, rects, Default);
        Assert.Equal(expected, edges.Count);
        Assert.Equal(edges.Count, edges.Distinct().Count());
        Assert.All(edges, e => Assert.False(new CellRect(0, 0, w, h).Contains(Neighbor(e).X, Neighbor(e).Y)));
        for (int rot = 0; rot < 4; rot++)
        {
            foreach (bool flip in new[] { false, true })
            {
                int tw = rot % 2 == 1 ? h : w, th = rot % 2 == 1 ? w : h;
                CellRect? tp = physical is { } p ? TransformRect(p, w, h, rot, flip) : null;
                var tr = rects.Select(x => (x.Category, TransformRect(x.Rect, w, h, rot, flip))).ToList();
                var actual = PortGeometry.Perimeter(tw, th, tp, tr, Default).Select(Key).Order().ToList();
                var want = edges.Select(e =>
                {
                    var loc = TransformCell(e.X, e.Y, w, h, rot, flip);
                    var n = Neighbor(e);
                    var nb = TransformCell(n.X, n.Y, w, h, rot, flip);
                    int dx = nb.X - loc.X, dy = nb.Y - loc.Y;
                    return Key(new PortEdge(loc.X, loc.Y, dx == -1 ? "Left" : dx == 1 ? "Right" : dy == -1 ? "Up" : "Down"));
                }).Order().ToList();
                Assert.Equal(want, actual);
            }
        }
    }

    /// <summary>Side prohibitions expanded to rectangles first, as PartRules does, so rotation transforms them like explicit rects.</summary>
    static (int W, int H, CellRect? Physical, List<(string Category, CellRect Rect)> Rects) Case(string name) => name switch
    {
        "square" => (2, 2, null, new()),
        "small laser" => (1, 3, new CellRect(0, 1, 1, 2), PortGeometry.SideRects(1, 3, 0, 0, 1, 0, Default)),
        "thruster" => (2, 3, new CellRect(0, 0, 2, 2), PortGeometry.SideRects(2, 3, 0, 0, 0, 7, Default)),
        _ => (3, 2, null, new() { ("default", new CellRect(-1, 0, 1, 1)), ("special", new CellRect(3, 0, 1, 2)) }),
    };

    static string Key(PortEdge e) => $"{e.X},{e.Y}/{e.Direction}";

    static (int X, int Y) Neighbor(PortEdge e) => e.Direction switch
    {
        "Up" => (e.X, e.Y - 1),
        "Down" => (e.X, e.Y + 1),
        "Left" => (e.X - 1, e.Y),
        _ => (e.X + 1, e.Y),
    };

    static (int X, int Y) TransformCell(int x, int y, int w, int h, int rot, bool flip)
    {
        if (flip)
        {
            x = w - 1 - x;
        }
        return rot switch
        {
            0 => (x, y),
            1 => (h - 1 - y, x),
            2 => (w - 1 - x, h - 1 - y),
            _ => (y, w - 1 - x),
        };
    }

    static CellRect TransformRect(CellRect r, int w, int h, int rot, bool flip)
    {
        var pts = new[] { (r.X, r.Y), (r.X + r.W - 1, r.Y), (r.X, r.Y + r.H - 1), (r.X + r.W - 1, r.Y + r.H - 1) }.Select(p => TransformCell(p.Item1, p.Item2, w, h, rot, flip)).ToList();
        int x0 = pts.Min(p => p.X), y0 = pts.Min(p => p.Y);
        return new CellRect(x0, y0, pts.Max(p => p.X) - x0 + 1, pts.Max(p => p.Y) - y0 + 1);
    }

    [Fact]
    public void CableProhibitionCategoriesAndSides()
    {
        var special = new[] { ("special", new CellRect(0, -1, 2, 1)) };
        Assert.Equal(6, Edges(2, 2, rects: special, cableBy: new[] { "special" }).Count);
        Assert.Equal(8, Edges(2, 2, rects: special, cableBy: Array.Empty<string>()).Count);
        Assert.Empty(Edges(2, 2, left: 1, right: 2, above: 3, below: 4));
    }

    [Fact]
    public void InvalidGeometryRejected()
    {
        Assert.Throws<ArgumentException>(() => Edges(2, 2, physical: new CellRect(1, 0, 2, 2)));
        Assert.Throws<ArgumentException>(() => PortGeometry.SideRects(2, 2, 0, 0, 1, 0, null));
        Assert.Throws<ArgumentException>(() => Edges(0, 2));
    }

    // ---- classification ----

    static DeviceComponent C(string id, string type, string? resource = "battery", int? max = null, string[]? storages = null, int[]? at = null, double? scale = null, params (string, string)[] refs)
    {
        var c = new DeviceComponent { Id = id, Type = type, ResourceType = resource, MaxResources = max, ResourceStorages = storages, PartLocation = at, QuantityScale = scale };
        foreach (var (k, v) in refs)
        {
            c.Refs[k] = v;
        }
        return c;
    }

    static DeviceDecision Classify(string[] categories, params DeviceComponent[] c) => DeviceClassifier.Classify(categories, c.ToDictionary(x => x.Id), null);

    static DeviceComponent Consumer(string storage) => C("BatteryConsumer", "ResourceConsumer", refs: ("Storage", storage));

    [Fact]
    public void ConsumerUsesUniqueVerifiedLocalStorage()
    {
        var d = Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 2000), Consumer("BatteryStorage"));
        Assert.Equal(new DeviceDecision(DeviceKind.Consumer, null, "BatteryStorage", "BatteryStorage", ReceivingBias: 999), d);
        Assert.Equal(DeviceKind.None, Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 2000)).Kind);
        Assert.NotNull(Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 500), Consumer("BatteryStorage")).Skip);
        Assert.NotNull(Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 2000), Consumer("BatteryStorage"), C("Second", "ResourceConsumer", refs: ("Storage", "BatteryStorage"))).Skip);
        Assert.NotNull(Classify(Array.Empty<string>(), C("S", "ResourceStorage", max: 2000), C("P", "ResourceStorageProxy", scale: 2, refs: ("ComponentID", "S")), Consumer("P")).Skip);
        var unreadable = C("P", "ResourceStorageProxy", refs: ("ComponentID", "S"));
        unreadable.QuantityScaleUnreadable = true;
        Assert.NotNull(Classify(Array.Empty<string>(), C("S", "ResourceStorage", max: 2000), unreadable, Consumer("P")).Skip);
        Assert.NotNull(DeviceClassifier.Classify(Array.Empty<string>(), new[] { C("S", "ResourceStorage", max: 2000), Consumer("S") }.ToDictionary(x => x.Id), "bad schema").Skip);
    }

    [Fact]
    public void AcceptGateMirrorsCrewDeliveryRule()
    {
        var consumer = Consumer("BatteryStorage");
        consumer.AllowNonOperationalMinPriorityDelivery = false;
        consumer.Refs["OperationalToggle"] = "FtlDrive";
        var d = Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 6000), consumer, C("FtlDrive", "ModeToggle", null));
        Assert.Equal("FtlDrive", d.AcceptToggle);
        var (_, children) = DeviceClassifier.Adapter(d, new[] { new PortEdge(0, 0, "Up") }, p => p);
        Assert.Equal(new[] { "CrewlessLogisticsAcceptGate", "CrewlessLogisticsReceiver", "CrewlessLogisticsRoomInlet", "CrewlessLogisticsPort_Up_0_0" }, children.Select(c => c.Name));
        Assert.Contains("OperationalToggle = CrewlessLogisticsAcceptGate", children[1].Text);
        Assert.StartsWith("CrewlessLogisticsReceiver : <consumer_base.rules>/Components/CrewlessLogisticsReceiver", children[1].Text);
        Assert.Equal("CrewlessLogisticsPort_Up_0_0 : <common.rules>/ConsumerElectricPort { Location = [0, 0]; Direction = Up }", children[3].Text);
    }

    [Fact]
    public void RocketAggregateCollapsesToItsOneDirectReserve()
    {
        DeviceComponent[] rocket =
        {
            C("LocalBatteryStorage", "ResourceStorage", max: 2000),
            C("LeftBatteryStorage", "ResourceStorageProxy", at: new[] { -1, 0 }, refs: ("ComponentID", "LocalBatteryStorage")),
            C("ExtendableBatteryStorage", "MultiResourceStorage", storages: new[] { "LocalBatteryStorage", "LeftBatteryStorage" }),
            Consumer("ExtendableBatteryStorage"),
        };
        var d = Classify(Array.Empty<string>(), rocket);
        Assert.Equal((DeviceKind.Consumer, null, "LocalBatteryStorage", "LocalBatteryStorage"), (d.Kind, d.Skip, d.Backing, d.Receiver));
        var (template, children) = DeviceClassifier.Adapter(d, Array.Empty<PortEdge>(), p => p);
        Assert.Equal("<consumer_base.rules>/Components", template);
        Assert.Equal("CrewlessLogisticsReceivingAggregate : <consumer_base.rules>/Components/CrewlessLogisticsReceivingAggregate { ResourceStorages = [LocalBatteryStorage, CrewlessLogisticsReceivingBias] }", children.Single().Text);
        // Ambiguous: two direct reserves -> no collapse; the neighbor proxy then fails local-storage verification.
        rocket[2] = C("ExtendableBatteryStorage", "MultiResourceStorage", storages: new[] { "LocalBatteryStorage", "Other", "LeftBatteryStorage" });
        Assert.NotNull(Classify(Array.Empty<string>(), rocket.Append(C("Other", "ResourceStorage", max: 1000)).ToArray()).Skip);
    }

    [Fact]
    public void EngineRoomContractIsStructural()
    {
        DeviceComponent[] room =
        {
            C("Reserve", "ResourceStorage", max: 4000),
            C("Hub", "GridBuffProvider", null, refs: ("OperationalToggle", "CanShare")),
            C("Combined", "MultiResourceStorage", storages: new[] { "Reserve" }),
            Consumer("Combined"),
            C("CanShare", "MultiToggle", null),
        };
        room[1].BuffType = "EnginePowerDistribution";
        room[2].HasViaBuffs = true;
        room[2].OutgoingBuffProviders = new[] { "Hub" };
        room[2].ViaBuffsComponentIds = new[] { "BatteryStorage", "ExtendableBatteryStorage" };
        var d = Classify(Array.Empty<string>(), room);
        Assert.Equal((DeviceKind.EngineRoom, (string?)null, "Reserve", "Hub", "CanShare", 999, "EnginePowerDistribution"),
            (d.Kind, d.Skip, d.Backing, d.Provider, d.ProviderToggle, d.ReceivingBias, d.BuffType));
        Assert.Equal(new[] { "BatteryStorage", "ExtendableBatteryStorage" }, d.ViaBuffsComponentIds);
        var names = DeviceClassifier.Adapter(d, Array.Empty<PortEdge>(), p => p).Children.Select(c => c.Name);
        Assert.Equal(new[] { "CrewlessLogisticsReceivingAggregate", "CrewlessLogisticsEngineRoomSupplyCells", "CrewlessLogisticsEngineRoomRecipients", "CrewlessLogisticsEngineRoomCanDistribute" }, names);
        room[2].OutgoingBuffProviders = null;
        Assert.NotNull(Classify(Array.Empty<string>(), room).Skip);
    }

    [Fact]
    public void NonMultipleReceivingBiasAndThresholds()
    {
        var d4800 = Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 4800), Consumer("BatteryStorage"));
        Assert.Null(d4800.Skip);
        Assert.Equal(199, d4800.ReceivingBias);
        Assert.Equal("CrewlessLogisticsReceivingBias : <consumer_base.rules>/Components/CrewlessLogisticsReceivingBias { MaxResources = 199; StartingResources = 199 }",
            Text(d4800, "CrewlessLogisticsReceivingBias"));

        var d1999 = Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 1999), Consumer("BatteryStorage"));
        Assert.Null(d1999.Skip);
        Assert.Equal(0, d1999.ReceivingBias);
        Assert.Equal("CrewlessLogisticsReceivingBias : <consumer_base.rules>/Components/CrewlessLogisticsReceivingBias { MaxResources = 0; StartingResources = 0 }",
            Text(d1999, "CrewlessLogisticsReceivingBias"));

        // Exact 1000-multiple omits bias override (uses template 999/999).
        var d4000 = Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 4000), Consumer("BatteryStorage"));
        Assert.Equal(999, d4000.ReceivingBias);
        Assert.Empty(DeviceClassifier.Adapter(d4000, Array.Empty<PortEdge>(), p => p).Children);

        // < 1000 rejected for both Consumer and Reactor.
        Assert.Contains("< 1000", Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 500), Consumer("BatteryStorage")).Skip);
        var smallReactor = Reactor();
        smallReactor[0].MaxResources = 500;
        Assert.Contains("< 1000", Classify(new[] { "reactor" }, smallReactor).Skip);

        // Reactor >= 1000 works verbatim without ReceivingBias.
        var oddReactor = Reactor();
        oddReactor[0].MaxResources = 4800;
        var dr = Classify(new[] { "reactor" }, oddReactor);
        Assert.Null(dr.Skip);
        Assert.Null(dr.ReceivingBias);

        // Toggled single-store proxy with M = 4800 gets bias 199.
        var proxy = C("Gated", "ResourceStorageProxy", refs: new[] { ("ComponentID", "Real"), ("ProxyToggle", "CanCharge") });
        var dp = Classify(Array.Empty<string>(), C("Real", "ResourceStorage", max: 4800), proxy, Consumer("Gated"), C("CanCharge", "UIToggle", null));
        Assert.Null(dp.Skip);
        Assert.Equal(199, dp.ReceivingBias);
    }

    [Fact]
    public void MultiStoreToggledBiasAndLimitMaxResources()
    {
        DeviceDecision Cap(int staticMax, int toggledMax, bool firstToggled = false, int? proxyLimit = null, int? multiLimit = null, bool unreadableLimit = false)
        {
            var s1 = Supplier("S1", "ResourceStorage", null);
            s1.MaxResources = staticMax;
            var s2 = Supplier("S2", "ResourceStorage", null);
            s2.MaxResources = toggledMax;
            var p1 = C("P1", "ResourceStorageProxy", refs: new[] { ("ComponentID", "S1"), ("ProxyToggle", "T1") });
            var p2 = C("P2", "ResourceStorageProxy", refs: new[] { ("ComponentID", "S2"), ("ProxyToggle", "T2") });
            p2.LimitMaxResources = proxyLimit;
            var pool = C("Pool", "MultiResourceStorage", storages: new[] { firstToggled ? "P1" : "S1", "P2" });
            pool.LimitMaxResources = multiLimit;
            pool.LimitMaxResourcesUnreadable = unreadableLimit;
            return Classify(new[] { "provides_power" }, s1, s2, p1, p2, pool, Consumer("Pool"), C("T1", "UIToggle", null), C("T2", "UIToggle", null));
        }

        // Static non-1000 (4800) + toggled 1000-multiple (2000) -> accepted, bias = 199.
        var ok = Cap(4800, 2000);
        Assert.Null(ok.Skip);
        Assert.Equal(199, ok.ReceivingBias);

        // Toggled non-1000 in multi-store -> rejected (toggling shifts M % 1000).
        Assert.Contains("toggled non-1000-multiple", Cap(4000, 1500).Skip);
        Assert.Contains("toggled non-1000-multiple", Cap(4800, 2000, firstToggled: true).Skip);

        // Both toggled 1000-multiples -> accepted, bias = 999.
        var bothEven = Cap(4000, 2000, firstToggled: true);
        Assert.Null(bothEven.Skip);
        Assert.Equal(999, bothEven.ReceivingBias);

        // LimitMaxResources narrowing capacity or unreadable -> rejected; >= capacity -> accepted.
        Assert.Contains("LimitMaxResources", Cap(4000, 2000, proxyLimit: 1500).Skip);
        Assert.Null(Cap(4000, 2000, proxyLimit: 2000).Skip);
        Assert.Contains("LimitMaxResources", Cap(4000, 2000, multiLimit: 5000).Skip);
        Assert.Null(Cap(4000, 2000, multiLimit: 6000).Skip);
        Assert.Contains("LimitMaxResources", Cap(4000, 2000, unreadableLimit: true).Skip);

        // MultiResourceStorage sum exceeding int.MaxValue (direct stores, no proxy) -> rejected (implicit engine cap).
        var big1 = Supplier("B1", "ResourceStorage", null);
        big1.MaxResources = 1_500_000_000;
        var big2 = Supplier("B2", "ResourceStorage", null);
        big2.MaxResources = 1_500_000_000;
        Assert.Contains("int.MaxValue", Classify(new[] { "provides_power" }, big1, big2, C("BigPool", "MultiResourceStorage", storages: new[] { "B1", "B2" }), Consumer("BigPool")).Skip);

        // ResourceStorageProxy over > 2^24 (float32 exact integer limit) -> rejected in Classify.
        var hugeProxy = C("HugeProxy", "ResourceStorageProxy", refs: ("ComponentID", "Huge"));
        Assert.Contains("2^24", Classify(Array.Empty<string>(), C("Huge", "ResourceStorage", max: 16_779_200), hugeProxy, Consumer("HugeProxy")).Skip);

        // Two proxies pointing to the same physical store with different casing (Battery vs battery) -> rejected as overlapping alias.
        var pUpper = C("P1", "ResourceStorageProxy", refs: ("ComponentID", "Battery"));
        var pLower = C("P2", "ResourceStorageProxy", refs: ("ComponentID", "battery"));
        Assert.Contains("overlapping storage alias", Classify(new[] { "provides_power" }, Supplier("Battery", "ResourceStorage", null), pUpper, pLower, C("AliasPool", "MultiResourceStorage", storages: new[] { "P1", "P2" }), Consumer("AliasPool")).Skip);
    }

    [Theory]
    [InlineData("FactoryPowerDistribution")]
    [InlineData("WeaponPowerDistribution")]
    [InlineData("SensorPowerDistribution")]
    public void GeneralizedPowerDistributionHubs(string buffType)
    {
        // Scaled overclock proxy + normal proxy -> CombinedBatteryStorage (factory/weapon room layout) with non-1000 reserve.
        var reserve = C("BatteryStorage", "ResourceStorage", max: 4800);
        var provider = C("PowerDistributionBuffProvider", "GridBuffProvider", null, refs: ("OperationalToggle", "DistributePowerToggle"));
        provider.BuffType = buffType;
        var combined = C("CombinedBatteryStorage", "MultiResourceStorage", storages: new[] { "BatteryStorage" });
        combined.HasViaBuffs = true;
        combined.OutgoingBuffProviders = new[] { "PowerDistributionBuffProvider" };
        combined.ViaBuffsComponentIds = new[] { "BatteryStorage", "ExtendableBatteryStorage" };
        var normalProxy = C("CombinedBatteryStorageProxy", "ResourceStorageProxy", refs: new[] { ("ComponentID", "CombinedBatteryStorage"), ("ProxyToggle", "IsOverclocked") });
        var scaledProxy = C("Overclock_CombinedBatteryStorageProxy", "ResourceStorageProxy", scale: 1.0 / 1.5, refs: new[] { ("ComponentID", "CombinedBatteryStorage"), ("ProxyToggle", "IsOverclocked") });
        var dist = C("BatteryDistributionStorage", "MultiResourceStorage", storages: new[] { "CombinedBatteryStorageProxy", "Overclock_CombinedBatteryStorageProxy" });
        var toggle = C("DistributePowerToggle", "MultiToggle", null);

        var viaScaled = Classify(Array.Empty<string>(), reserve, provider, combined, normalProxy, scaledProxy, dist, Consumer("BatteryDistributionStorage"), toggle);
        Assert.Equal((DeviceKind.EngineRoom, (string?)null, "BatteryStorage", buffType, 199), (viaScaled.Kind, viaScaled.Skip, viaScaled.Backing, viaScaled.BuffType, viaScaled.ReceivingBias));
        Assert.Contains("MaxResources = 199; StartingResources = 199", Text(viaScaled, "CrewlessLogisticsReceivingBias"));

        // Direct BatteryConsumer -> CombinedBatteryStorage (sensor array layout).
        var direct = Classify(Array.Empty<string>(), reserve, provider, combined, Consumer("CombinedBatteryStorage"), toggle);
        Assert.Equal((DeviceKind.EngineRoom, (string?)null, "BatteryStorage", buffType, 199), (direct.Kind, direct.Skip, direct.Backing, direct.BuffType, direct.ReceivingBias));

        // 0-receiver hub does not crash (receivers[0] OOB guard) and is DeviceKind.None.
        var noReceiver = Classify(Array.Empty<string>(), reserve, provider, combined, toggle);
        Assert.Equal(DeviceKind.None, noReceiver.Kind);

        // InvertOperationalToggle = true on provider is rejected.
        provider.InvertOperationalToggle = true;
        Assert.NotNull(Classify(Array.Empty<string>(), reserve, provider, combined, Consumer("CombinedBatteryStorage"), toggle).Skip);

        // ViaBuffs with IncomingBuffTypes is not an outgoing hub.
        provider.InvertOperationalToggle = false;
        combined.HasIncomingBuffs = true;
        var incoming = Classify(Array.Empty<string>(), reserve, provider, combined, Consumer("CombinedBatteryStorage"), toggle);
        Assert.Equal(DeviceKind.Consumer, incoming.Kind);
        Assert.Contains("ViaBuffs", incoming.Skip);
    }

    [Fact]
    public void HubRecipientValidationMatchesNativeStoragePaths()
    {
        // Standard consumer: direct Receiver match.
        var std = new[] { C("BatteryStorage", "ResourceStorage", max: 2000), Consumer("BatteryStorage") }.ToDictionary(x => x.Id);
        Assert.True(DeviceClassifier.IsValidHubRecipient(std, DeviceClassifier.Classify(Array.Empty<string>(), std, null), new[] { "BatteryStorage" }));
        Assert.False(DeviceClassifier.IsValidHubRecipient(std, DeviceClassifier.Classify(Array.Empty<string>(), std, null), new[] { "OtherStorage" }));

        // Boost thruster: toggled proxy BatteryStorage is the Receiver.
        var boost = new[]
        {
            C("RealBatteryStorage", "ResourceStorage", max: 6000),
            C("BatteryStorage", "ResourceStorageProxy", refs: new[] { ("ComponentID", "RealBatteryStorage"), ("ProxyToggle", "CanReceivePower") }),
            Consumer("BatteryStorage"),
            C("CanReceivePower", "MultiToggle", null),
        }.ToDictionary(x => x.Id);
        Assert.True(DeviceClassifier.IsValidHubRecipient(boost, DeviceClassifier.Classify(Array.Empty<string>(), boost, null), new[] { "BatteryStorage", "ExtendableBatteryStorage" }));

        // Rocket module: Receiver collapsed to LocalBatteryStorage; acyclic 2-hop DAG (Battery -> Nozzle/Extender -> Battery.Local) passes.
        var leftBat = C("LeftBatteryStorage", "ResourceStorageProxy", at: new[] { -1, 0 }, refs: ("ComponentID", "LocalBatteryStorage"));
        leftBat.PartCriteriaIds = new[] { "rocket_battery" };
        var rightBat = C("RightBatteryStorage", "ResourceStorageProxy", at: new[] { 3, 0 }, refs: ("ComponentID", "LocalBatteryStorage"));
        rightBat.PartCriteriaIds = new[] { "rocket_battery" };
        var nozzle = new[]
        {
            C("LocalBatteryStorage", "ResourceStorage", max: 2000),
            leftBat, rightBat,
            C("ExtendableBatteryStorage", "MultiResourceStorage", storages: new[] { "LocalBatteryStorage", "LeftBatteryStorage", "RightBatteryStorage" }),
            Consumer("ExtendableBatteryStorage"),
        }.ToDictionary(x => x.Id);
        var leftExt = C("LeftExtendableBatteryStorage", "ResourceStorageProxy", at: new[] { -1, 0 }, refs: ("ComponentID", "ExtendableBatteryStorage"));
        leftExt.PartCriteriaIds = new[] { "rocket_nozzle" };
        var rightExt = C("RightExtendableBatteryStorage", "ResourceStorageProxy", at: new[] { 1, 0 }, refs: ("ComponentID", "ExtendableBatteryStorage"));
        rightExt.PartCriteriaIds = new[] { "rocket_nozzle" };
        var batteryPart = new[]
        {
            C("LocalBatteryStorage", "ResourceStorage", max: 4000),
            leftExt, rightExt,
            C("ExtendableBatteryStorage", "MultiResourceStorage", storages: new[] { "LocalBatteryStorage", "LeftExtendableBatteryStorage", "RightExtendableBatteryStorage" }),
            Consumer("ExtendableBatteryStorage"),
        }.ToDictionary(x => x.Id);
        var rocketWorld = new Dictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>(DeviceClassifier.IdComparer)
        {
            ["rocket_nozzle"] = nozzle,
            ["rocket_battery"] = batteryPart,
        };
        var nozzleDec = DeviceClassifier.Classify(Array.Empty<string>(), nozzle, null);
        var batteryDec = DeviceClassifier.Classify(Array.Empty<string>(), batteryPart, null);
        Assert.True(DeviceClassifier.IsValidHubRecipient(nozzle, nozzleDec, new[] { "BatteryStorage", "ExtendableBatteryStorage" }, "rocket_nozzle", rocketWorld));
        Assert.True(DeviceClassifier.IsValidHubRecipient(batteryPart, batteryDec, new[] { "BatteryStorage", "ExtendableBatteryStorage" }, "rocket_battery", rocketWorld));
        // Mixed-case IDs (Cosmoteer ID<T> is InvariantCultureIgnoreCase).
        Assert.True(DeviceClassifier.IsValidHubRecipient(nozzle, nozzleDec, new[] { "extendablebatterystorage" }, "ROCKET_NOZZLE", rocketWorld));
        // Unproven without closed world (allParts == null) or when a candidate part failed to scan (null) -> rejected.
        Assert.False(DeviceClassifier.IsValidHubRecipient(nozzle, nozzleDec, new[] { "ExtendableBatteryStorage" }, "rocket_nozzle", null));
        var failedScanWorld = new Dictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>(DeviceClassifier.IdComparer)
        {
            ["rocket_nozzle"] = nozzle,
            ["rocket_battery"] = null,
        };
        Assert.False(DeviceClassifier.IsValidHubRecipient(nozzle, nozzleDec, new[] { "ExtendableBatteryStorage" }, "rocket_nozzle", failedScanWorld));

        // Remote proxy pointing to huge neighbor (2_147_483_520) with mixed-case IDs + local 4800 -> rejected.
        var remoteHugeProxy = C("RemoteHuge", "ResourceStorageProxy", at: new[] { 1, 0 }, refs: ("ComponentID", "hugereserve"));
        remoteHugeProxy.PartCriteriaIds = new[] { "HUGE_NEIGHBOR" };
        var partWithHugeRemote = new[]
        {
            C("Local", "ResourceStorage", max: 4800),
            remoteHugeProxy,
            C("Agg", "MultiResourceStorage", storages: new[] { "Local", "RemoteHuge" }),
            Consumer("Agg"),
        }.ToDictionary(x => x.Id);
        var hugeNeighbor = new[] { C("HugeReserve", "ResourceStorage", max: 2_147_483_520) }.ToDictionary(x => x.Id);
        var hugeWorld = new Dictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>(DeviceClassifier.IdComparer)
        {
            ["local_part"] = partWithHugeRemote,
            ["huge_neighbor"] = hugeNeighbor,
        };
        Assert.False(DeviceClassifier.IsValidHubRecipient(partWithHugeRemote, DeviceClassifier.Classify(Array.Empty<string>(), partWithHugeRemote, null), new[] { "agg" }, "local_part", hugeWorld));

        // Cyclic remote proxy (A.Agg -> B.Agg -> A.Agg) -> rejected.
        var toB = C("ToB", "ResourceStorageProxy", at: new[] { 1, 0 }, refs: ("ComponentID", "Agg"));
        toB.PartCriteriaIds = new[] { "part_b" };
        var toA = C("ToA", "ResourceStorageProxy", at: new[] { -1, 0 }, refs: ("ComponentID", "Agg"));
        toA.PartCriteriaIds = new[] { "part_a" };
        var partA = new[]
        {
            C("Local", "ResourceStorage", max: 2000),
            toB,
            C("Agg", "MultiResourceStorage", storages: new[] { "Local", "ToB" }),
            Consumer("Agg"),
        }.ToDictionary(x => x.Id);
        var partB = new[]
        {
            C("Local", "ResourceStorage", max: 2000),
            toA,
            C("Agg", "MultiResourceStorage", storages: new[] { "Local", "ToA" }),
            Consumer("Agg"),
        }.ToDictionary(x => x.Id);
        var cycleWorld = new Dictionary<string, IReadOnlyDictionary<string, DeviceComponent>?>(DeviceClassifier.IdComparer)
        {
            ["part_a"] = partA,
            ["part_b"] = partB,
        };
        Assert.False(DeviceClassifier.IsValidHubRecipient(partA, DeviceClassifier.Classify(Array.Empty<string>(), partA, null), new[] { "Agg" }, "part_a", cycleWorld));

        // Local ResourceStorageProxy with PartCriteria -> rejected in Classify and IsValidHubRecipient.
        var localCritProxy = C("CritProxy", "ResourceStorageProxy", refs: ("ComponentID", "BatteryStorage"));
        localCritProxy.HasPartCriteria = true;
        Assert.Contains("PartCriteria", Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 4000), localCritProxy, Consumer("CritProxy")).Skip);
        var critMap = new[] { C("BatteryStorage", "ResourceStorage", max: 4000), localCritProxy, Consumer("BatteryStorage") }.ToDictionary(x => x.Id);
        Assert.False(DeviceClassifier.IsValidHubRecipient(critMap, DeviceClassifier.Classify(Array.Empty<string>(), critMap, null), new[] { "CritProxy" }));

        // Narrowed LimitMaxResources, scaled, toggled, ProxyableComponents, or ViaBuffs aliases != Receiver must fail.
        var reserve = C("BatteryStorage", "ResourceStorage", max: 4800);
        var limited = C("LimitedProxy", "ResourceStorageProxy", refs: ("ComponentID", "BatteryStorage"));
        limited.LimitMaxResources = 1000;
        var scaled = C("ScaledProxy", "ResourceStorageProxy", scale: 0.5, refs: ("ComponentID", "BatteryStorage"));
        var toggled = C("ToggledProxy", "ResourceStorageProxy", refs: new[] { ("ComponentID", "BatteryStorage"), ("ProxyToggle", "On") });
        var multiTarget = C("MultiProxy", "ResourceStorageProxy", refs: ("ComponentID", "BatteryStorage"));
        multiTarget.HasProxyableComponents = true;
        var viaBuffs = C("ViaBuffsPool", "MultiResourceStorage", storages: new[] { "BatteryStorage" });
        viaBuffs.HasViaBuffs = true;
        var map = new[] { reserve, limited, scaled, toggled, multiTarget, viaBuffs, Consumer("BatteryStorage"), C("On", "UIToggle", null) }.ToDictionary(x => x.Id);
        var rec = DeviceClassifier.Classify(Array.Empty<string>(), map, null);
        Assert.False(DeviceClassifier.IsValidHubRecipient(map, rec, new[] { "LimitedProxy" }));
        Assert.False(DeviceClassifier.IsValidHubRecipient(map, rec, new[] { "ScaledProxy" }));
        Assert.False(DeviceClassifier.IsValidHubRecipient(map, rec, new[] { "ToggledProxy" }));
        Assert.False(DeviceClassifier.IsValidHubRecipient(map, rec, new[] { "MultiProxy" }));
        Assert.False(DeviceClassifier.IsValidHubRecipient(map, rec, new[] { "ViaBuffsPool" }));

        // Two-bank 4800 + 4800 MultiResourceStorage with LimitMaxResources = 4800 (< 9600 sum) must fail; >= 9600 passes.
        var bank2 = C("Bank2", "ResourceStorage", max: 4800);
        var cappedPool = C("CappedPool", "MultiResourceStorage", storages: new[] { "BatteryStorage", "Bank2" });
        cappedPool.LimitMaxResources = 4800;
        var twoBank = new[] { reserve, bank2, cappedPool, Consumer("BatteryStorage") }.ToDictionary(x => x.Id);
        var twoBankRec = DeviceClassifier.Classify(Array.Empty<string>(), twoBank, null);
        Assert.False(DeviceClassifier.IsValidHubRecipient(twoBank, twoBankRec, new[] { "CappedPool" }));
        cappedPool.LimitMaxResources = 9600;
        Assert.True(DeviceClassifier.IsValidHubRecipient(twoBank, twoBankRec, new[] { "CappedPool" }));

        // MultiResourceStorage with [4800, int.MaxValue] and NO LimitMaxResources still caps at int.MaxValue -> fails.
        var maxBank = C("MaxBank", "ResourceStorage", max: int.MaxValue);
        var overflowPool = C("OverflowPool", "MultiResourceStorage", storages: new[] { "BatteryStorage", "MaxBank" });
        var overflowMap = new[] { reserve, maxBank, overflowPool, Consumer("BatteryStorage") }.ToDictionary(x => x.Id);
        Assert.False(DeviceClassifier.IsValidHubRecipient(overflowMap, DeviceClassifier.Classify(Array.Empty<string>(), overflowMap, null), new[] { "OverflowPool" }));

        // ResourceStorageProxy over > 2^24 (16_779_200) must fail IsValidHubRecipient too.
        var huge = C("BatteryStorage", "ResourceStorage", max: 16_779_200);
        var hugeProxy = C("HugeProxy", "ResourceStorageProxy", refs: ("ComponentID", "BatteryStorage"));
        var hugeMap = new[] { huge, hugeProxy, Consumer("BatteryStorage") }.ToDictionary(x => x.Id);
        Assert.False(DeviceClassifier.IsValidHubRecipient(hugeMap, DeviceClassifier.Classify(Array.Empty<string>(), hugeMap, null), new[] { "HugeProxy" }));
    }

    [Fact]
    public void ProxyableComponentsAndTogglePolarityAreChecked()
    {
        // ProxyableComponents overrides inherited ComponentID: rejected in Resolve and FindHubAggregates.
        var pMulti = C("P", "ResourceStorageProxy", refs: ("ComponentID", "BatteryStorage"));
        pMulti.HasProxyableComponents = true;
        Assert.Contains("ProxyableComponents", Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 2000), pMulti, Consumer("P")).Skip);

        var prov = C("Hub", "GridBuffProvider", null, refs: ("OperationalToggle", "CanShare"));
        prov.BuffType = "CustomPower";
        var comb = C("Combined", "MultiResourceStorage", storages: new[] { "BatteryStorage" });
        comb.HasViaBuffs = true;
        comb.OutgoingBuffProviders = new[] { "Hub" };
        comb.ViaBuffsComponentIds = new[] { "BatteryStorage" };
        var pHub = C("HubProxy", "ResourceStorageProxy", refs: ("ComponentID", "Combined"));
        pHub.HasProxyableComponents = true;
        var hubRes = Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 4000), prov, comb, pHub, Consumer("HubProxy"), C("CanShare", "UIToggle", null));
        Assert.NotNull(hubRes.Skip);
        Assert.Contains("ProxyableComponents", hubRes.Skip);

        // AllowNonOperationalMinPriorityDelivery = false + InvertOperationalToggle = true -> skipped.
        var invConsumer = Consumer("BatteryStorage");
        invConsumer.AllowNonOperationalMinPriorityDelivery = false;
        invConsumer.InvertOperationalToggle = true;
        invConsumer.Refs["OperationalToggle"] = "FtlDrive";
        Assert.Contains("inverted OperationalToggle", Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 4000), invConsumer, C("FtlDrive", "UIToggle", null)).Skip);

        // Reactor & Capacitor with InvertOperationalToggle = true -> skipped.
        var invReactor = Reactor(("OperationalToggle", "IsOperational"));
        invReactor[1].InvertOperationalToggle = true;
        Assert.Contains("InvertOperationalToggle", Classify(new[] { "reactor" }, invReactor.Append(C("IsOperational", "UIToggle", null)).ToArray()).Skip);

        var invCapConsumer = Consumer("BatteryStorage");
        invCapConsumer.Refs["OperationalToggle"] = "PowerToggle";
        invCapConsumer.InvertOperationalToggle = true;
        Assert.Contains("InvertOperationalToggle", Classify(new[] { "provides_power" }, Supplier("BatteryStorage", "ResourceStorage", "PowerToggle"), invCapConsumer, C("PowerToggle", "UIToggle", null)).Skip);

        // SupplyGate with InvertProxyToggle = true: opposite polarity rejected, matching polarity accepted, canGate won't add inverted toggle.
        var supProxy = C("SupProxy", "ResourceStorageProxy", refs: new[] { ("ComponentID", "Reserve"), ("ProxyToggle", "Link") });
        supProxy.InvertProxyToggle = true;
        var capCons = Consumer("Reserve");
        capCons.Refs["OperationalToggle"] = "Link";
        Assert.Contains("not implied", Classify(new[] { "provides_power" }, C("Reserve", "ResourceStorage", max: 2000), supProxy, C("Link", "UIToggle", null), Supplier("Pickup", "MultiResourceStorage", null, "SupProxy"), capCons).Skip);
        Assert.Contains("not implied", Classify(new[] { "reactor" }, C("Reserve", "ResourceStorage", max: 2000), supProxy, C("Link", "UIToggle", null), Supplier("Pickup", "MultiResourceStorage", null, "SupProxy"), C("Prod", "ResourceConverter", null, refs: ("ToStorage", "Reserve"))).Skip);

        // Read proxy also has InvertProxyToggle = true -> (!Link) implies (!Link), accepted!
        var readProxy = C("ReadProxy", "ResourceStorageProxy", refs: new[] { ("ComponentID", "Reserve"), ("ProxyToggle", "Link") });
        readProxy.InvertProxyToggle = true;
        Assert.Null(Classify(new[] { "provides_power" }, C("Reserve", "ResourceStorage", max: 2000), readProxy, supProxy, C("Link", "UIToggle", null), Supplier("Pickup", "MultiResourceStorage", null, "SupProxy"), Consumer("ReadProxy")).Skip);
    }

    /// <summary>Codex review regressions: conditional branch members, dynamic ViaBuffs pools, and the reactor's own producer toggle.</summary>
    [Fact]
    public void AdapterReferencesMustBeStaticAndPresent()
    {
        var nested = C("BatteryStorage", "ResourceStorage", max: 2000);
        nested.Conditional = true;
        Assert.Contains("ToggledComponents", Classify(Array.Empty<string>(), nested, Consumer("BatteryStorage")).Skip);
        var conditionalConsumer = Consumer("BatteryStorage");
        conditionalConsumer.Conditional = true; // vanilla thrusters: the crew consumer sits in a branch, the adapter never references it
        Assert.Null(Classify(Array.Empty<string>(), C("BatteryStorage", "ResourceStorage", max: 2000), conditionalConsumer).Skip);
        var pooled = C("Combined", "MultiResourceStorage", storages: new[] { "Reserve" });
        pooled.HasViaBuffs = true;
        pooled.OutgoingBuffProviders = new[] { "Provider" };
        var d = Classify(Array.Empty<string>(), C("Reserve", "ResourceStorage", max: 2000), pooled, Consumer("Combined"));
        Assert.Equal(DeviceKind.Consumer, d.Kind);
        Assert.Contains("ViaBuffs", d.Skip);
        // A reactor's producer gate must be its own present, unconditional toggle.
        var gate = C("IsOperational", "MultiToggle", null);
        gate.Conditional = true;
        Assert.Contains("ToggledComponents branch: IsOperational", Classify(new[] { "reactor" }, Reactor(("OperationalToggle", "IsOperational")).Append(gate).ToArray()).Skip);
        Assert.Contains("missing component: Gone", Classify(new[] { "reactor" }, Reactor(("OperationalToggle", "Gone"))).Skip);
        var unreadable = Reactor();
        unreadable[1].UnreadableRefs.Add("OperationalToggle");
        Assert.Contains("not a single component reference", Classify(new[] { "reactor" }, unreadable).Skip);
    }

    /// <summary>Battery store + producer; <paramref name="producerRefs"/> beyond ToStorage.</summary>
    static DeviceComponent[] Reactor(params (string, string)[] producerRefs)
    {
        var store = C("BatteryStorage", "ResourceStorage", max: 3000);
        store.SuppliesResources = true;
        return new[] { store, C("Producer", "ResourceConverter", null, refs: producerRefs.Append(("ToStorage", "BatteryStorage")).ToArray()) };
    }

    static string Text(DeviceDecision d, string name) => DeviceClassifier.Adapter(d, Array.Empty<PortEdge>(), p => p).Children.Single(c => c.Name == name).Text;

    [Fact]
    public void ReactorGatesOnItsOwnToggles()
    {
        var vanilla = Classify(new[] { "reactor", "provides_power" }, Reactor(("OperationalToggle", "IsOperational")).Append(C("IsOperational", "MultiToggle", null)).ToArray());
        Assert.Equal((DeviceKind.Reactor, (string?)null, "BatteryStorage", "IsOperational"), (vanilla.Kind, vanilla.Skip, vanilla.Backing, vanilla.Gates));
        Assert.Equal("CrewlessLogisticsCanTransfer : <source-components.rules>/Components/CrewlessLogisticsCanTransfer { Toggles = [IsOperational, CrewlessLogisticsToggle] }", Text(vanilla, "CrewlessLogisticsCanTransfer"));
        // No producer toggle at all (Extended Tech Tree reactors): the network switch alone, template default.
        var bare = Classify(new[] { "reactor" }, Reactor());
        Assert.Equal((DeviceKind.Reactor, (string?)null, (string?)null), (bare.Kind, bare.Skip, bare.Gates));
        Assert.Empty(DeviceClassifier.Adapter(bare, Array.Empty<PortEdge>(), p => p).Children);
        Assert.NotNull(Classify(new[] { "reactor" }, C("BatteryStorage", "ResourceStorage", max: 3000)).Skip);
        // A store nobody may pick up from never supplies the network either.
        var silent = Reactor();
        silent[0].SuppliesResources = null;
        Assert.Contains("supplied by no storage", Classify(new[] { "reactor" }, silent).Skip);
    }

    static DeviceComponent Logic(string id, string mode, params (string Toggle, bool Invert)[] entries)
    {
        var t = C(id, "MultiToggle", null);
        t.Mode = mode;
        t.Entries = entries.ToList();
        return t;
    }

    static DeviceComponent Supplier(string id, string type, string? toggle, params string[] members)
    {
        var s = C(id, type, max: type == "ResourceStorage" ? 2000 : null, storages: members.Length > 0 ? members : null);
        s.SuppliesResources = true;
        if (toggle != null)
        {
            s.Refs["SuppliesResourcesToggle"] = toggle;
        }
        return s;
    }

    [Fact]
    public void ReactorRespectsSupplyToggles()
    {
        DeviceComponent[] Parts(string? storeToggle, params DeviceComponent[] extra)
        {
            var p = Reactor(("OperationalToggle", "IsOperational"));
            p[0] = Supplier("BatteryStorage", "ResourceStorage", storeToggle);
            return p.Append(C("IsOperational", "UIToggle", null)).Concat(extra).ToArray();
        }
        string?[] R(DeviceDecision d) => new[] { d.Skip == null ? null : "skip", d.Gates };
        Assert.Equal("IsOperational, Discharge", Classify(new[] { "reactor" }, Parts("Discharge", C("Discharge", "UIToggle", null))).Gates);
        Assert.Contains("missing component: Discharge", Classify(new[] { "reactor" }, Parts("Discharge")).Skip);
        // Vanilla large reactor: normal pickup while not overclocked, the overclock provider aliasing the same store otherwise.
        var provider = Supplier("Overclock_BatteryProviderStorage", "MultiResourceStorage", "IsOverclocked", "BatteryStorage");
        var oc = C("IsOverclocked", "UIToggle", null);
        Assert.Equal(new string?[] { null, "IsOperational" }, R(Classify(new[] { "reactor" }, Parts("Normal", provider, Logic("Normal", "None", ("IsOverclocked", false)), oc))));
        // Codex P2 1: Invert (entry or top level) or ViaBuffs inputs break the complement; never drop the gate then.
        Assert.Contains("not implied", Classify(new[] { "reactor" }, Parts("Normal", provider, Logic("Normal", "None", ("IsOverclocked", true)), oc)).Skip);
        var inverted = Logic("Normal", "None", ("IsOverclocked", false));
        inverted.Invert = true;
        Assert.Contains("not implied", Classify(new[] { "reactor" }, Parts("Normal", provider, inverted, oc)).Skip);
        var buffed = Logic("Normal", "None", ("IsOverclocked", false));
        buffed.HasViaBuffs = true;
        Assert.Contains("not implied", Classify(new[] { "reactor" }, Parts("Normal", provider, buffed, oc)).Skip);
        Assert.Contains("not implied", Classify(new[] { "reactor" }, Parts("Normal", provider, Logic("Normal", "All", ("IsOverclocked", false)), oc)).Skip);
        // Codex P2 2: a branch supplier never lifts or completes the permanent store's gate.
        var branchFree = Supplier("Extra", "MultiResourceStorage", null, "BatteryStorage");
        branchFree.Conditional = true;
        Assert.Contains("ToggledComponents branch: Extra", Classify(new[] { "reactor" }, Parts("Discharge", C("Discharge", "UIToggle", null), branchFree)).Skip);
        provider.Conditional = true;
        Assert.Contains("ToggledComponents branch: Overclock_BatteryProviderStorage", Classify(new[] { "reactor" }, Parts("Normal", provider, Logic("Normal", "None", ("IsOverclocked", false)), oc)).Skip);
        var branchToggle = Logic("Normal", "None", ("IsOverclocked", false));
        branchToggle.Conditional = true;
        provider.Conditional = false;
        Assert.Contains("ToggledComponents branch: Normal", Classify(new[] { "reactor" }, Parts("Normal", provider, branchToggle, oc)).Skip);
    }

    [Fact]
    public void CapacitorContracts()
    {
        // Vanilla Power Capacitor: normal and overclock pickup toggles, each ConsumptionToggle and an overclock state.
        var capacitor = new List<DeviceComponent>
        {
            Supplier("BatteryStorage", "ResourceStorage", "PowerToggleNonOverclocked"),
            C("BatteryReceiverStorage", "MultiResourceStorage", storages: new[] { "BatteryStorage" }),
            Supplier("Overclock_BatteryProviderStorage", "MultiResourceStorage", "PowerToggleOverclocked", "BatteryStorage"),
            Consumer("BatteryReceiverStorage"),
            C("IsOverclocked", "UIToggle", null),
            Logic("ConsumptionToggle", "All", ("PowerToggle", false), ("ScorchedToggle", false)),
            Logic("PowerToggleNonOverclocked", "All", ("ConsumptionToggle", false), ("IsOverclocked", true)),
            Logic("PowerToggleOverclocked", "All", ("ConsumptionToggle", false), ("IsOverclocked", false)),
        };
        capacitor[3].Refs["OperationalToggle"] = "ConsumptionToggle";
        // Overclock mechanic without its delivery heat producer: skipped.
        Assert.Contains("missing component: Overclock_DeliveryHeatProducer", Classify(new[] { "provides_power" }, capacitor.ToArray()).Skip);
        capacitor.Add(C(DeviceClassifier.HeatProducer, "ResourceChange", null));
        var vanilla = Classify(new[] { "provides_power" }, capacitor.ToArray());
        Assert.Equal(new DeviceDecision(DeviceKind.Capacitor, null, "BatteryReceiverStorage", "BatteryReceiverStorage", Gates: "ConsumptionToggle", Heat: DeviceClassifier.HeatProducer, ReceivingBias: 999), vanilla);
        Assert.Equal(new[] { "CrewlessLogisticsCanTransfer", "CrewlessLogisticsDeliveryTrigger", "CrewlessLogisticsDeliveryHeat" }, DeviceClassifier.Adapter(vanilla, Array.Empty<PortEdge>(), p => p).Children.Select(c => c.Name));
        Assert.StartsWith("CrewlessLogisticsDeliveryHeat : Overclock_DeliveryHeatProducer { Trigger = CrewlessLogisticsDeliveryTrigger; Amount : ^/0/Amount", Text(vanilla, "CrewlessLogisticsDeliveryHeat"));
        // Simple storage (Extended Tech Tree _q/a parts): consumer straight into a physical store, no overclock.
        var simpleConsumer = Consumer("BatteryStorage");
        simpleConsumer.Refs["OperationalToggle"] = "PowerToggle";
        var simple = Classify(new[] { "provides_power" }, Supplier("BatteryStorage", "ResourceStorage", "PowerToggle"), simpleConsumer, C("PowerToggle", "UIToggle", null));
        Assert.Equal((DeviceKind.Capacitor, (string?)null, "PowerToggle", (string?)null), (simple.Kind, simple.Skip, simple.Gates, simple.Heat));
        Assert.Equal(new[] { "CrewlessLogisticsCells", "CrewlessLogisticsReceivingAggregate", "CrewlessLogisticsCanTransfer" }, DeviceClassifier.Adapter(simple, Array.Empty<PortEdge>(), p => p).Children.Select(c => c.Name));
        Assert.Contains("ResourceStorages = [BatteryStorage, CrewlessLogisticsReceivingBias]", Text(simple, "CrewlessLogisticsReceivingAggregate"));
        Assert.Contains("missing component: PowerToggle", Classify(new[] { "provides_power" }, Supplier("BatteryStorage", "ResourceStorage", "PowerToggle"), simpleConsumer).Skip);
        // Codex P2 3: may charge but must not discharge (supply toggle beyond the consumer gate): skipped, never discharged.
        Assert.Contains("not implied", Classify(new[] { "provides_power" }, Supplier("BatteryStorage", "ResourceStorage", "Discharge"), simpleConsumer, C("PowerToggle", "UIToggle", null), C("Discharge", "UIToggle", null)).Skip);
    }

    /// <summary>Codex P2: suppliers of different stores are never ORed; each store read needs its own permission.</summary>
    [Fact]
    public void EveryReadStoreNeedsItsOwnSupplyPermission()
    {
        var consumer = Consumer("Pool");
        consumer.Refs["OperationalToggle"] = "Charge";
        DeviceComponent[] Pool(params DeviceComponent[] extra) => new[]
        {
            Supplier("A", "ResourceStorage", null),
            Supplier("B", "ResourceStorage", "DischargeB"),
            C("Pool", "MultiResourceStorage", storages: new[] { "A", "B" }),
            consumer, C("Charge", "UIToggle", null), C("DischargeB", "UIToggle", null),
        }.Concat(extra).ToArray();
        var d = Classify(new[] { "provides_power" }, Pool());
        Assert.Contains("battery store B are not implied", d.Skip);
        Assert.Contains("battery store B are not implied", Classify(new[] { "reactor" }, Pool(C("Producer", "ResourceConverter", null, refs: ("ToStorage", "Pool")))).Skip);
        // An unconditional alternative supplier of B itself permits it.
        Assert.Null(Classify(new[] { "provides_power" }, Pool(Supplier("BPickup", "MultiResourceStorage", null, "B"))).Skip);
        // Vanilla overclock reserve, read through a proxy only while overclocked, is supplied through the overclock provider.
        var proxy = C("OcProxy", "ResourceStorageProxy", refs: new[] { ("ComponentID", "Oc"), ("ProxyToggle", "IsOverclocked") });
        var vanilla = new[]
        {
            Supplier("A", "ResourceStorage", "Charge"), C("Oc", "ResourceStorage", max: 1000), proxy,
            C("Pool", "MultiResourceStorage", storages: new[] { "A", "OcProxy" }),
            Supplier("Provider", "MultiResourceStorage", "OcSupply", "A", "OcProxy"),
            consumer, C("Charge", "UIToggle", null), C("IsOverclocked", "UIToggle", null),
            Logic("OcSupply", "All", ("Charge", false), ("IsOverclocked", false)), C(DeviceClassifier.HeatProducer, "ResourceChange", null),
        };
        Assert.Null(Classify(new[] { "provides_power" }, vanilla).Skip);
        vanilla[4] = Supplier("Provider", "MultiResourceStorage", "OcSupply", "A");
        Assert.Contains("supplied by no storage: Oc", Classify(new[] { "provides_power" }, vanilla).Skip);
    }

    /// <summary>Codex P2: a supplier proxy grants permission only on a verified path (local, unconditional, readable static toggle).</summary>
    [Fact]
    public void SupplierProxyPathIsVerified()
    {
        DeviceComponent[] Parts(string[] categories, Action<DeviceComponent> broken)
        {
            var proxy = C("Remote", "ResourceStorageProxy", refs: new[] { ("ComponentID", "Reserve"), ("ProxyToggle", "Link") });
            broken(proxy);
            var parts = new List<DeviceComponent>
            {
                C("Reserve", "ResourceStorage", max: 2000), proxy, C("Link", "UIToggle", null),
                Supplier("Pickup", "MultiResourceStorage", null, "Remote"),
            };
            if (categories.Contains("reactor"))
            {
                parts.Add(C("Producer", "ResourceConverter", null, refs: ("ToStorage", "Reserve")));
            }
            else
            {
                var consumer = Consumer("Reserve");
                consumer.Refs["OperationalToggle"] = "Link";
                parts.Add(consumer);
            }
            return parts.ToArray();
        }
        foreach (string[] kind in new[] { new[] { "reactor" }, new[] { "provides_power" } })
        {
            Assert.Equal(new string?[] { null, "Link" }, Classify(kind, Parts(kind, _ => { })) is var ok ? new[] { ok.Skip, ok.Gates } : null); // local proxy: valid supplier path, gated by its toggle
            Assert.Contains("targets another part", Classify(kind, Parts(kind, p => p.PartLocation = new[] { 1, 0 })).Skip);
            Assert.Contains("ToggledComponents branch: Remote", Classify(kind, Parts(kind, p => p.Conditional = true)).Skip);
            Assert.Contains("not a single component reference: Remote", Classify(kind, Parts(kind, p => { p.Refs.Remove("ProxyToggle"); p.UnreadableRefs.Add("ProxyToggle"); })).Skip);
            Assert.Contains("missing component: Gone", Classify(kind, Parts(kind, p => p.Refs["ProxyToggle"] = "Gone")).Skip);
        }
    }
}