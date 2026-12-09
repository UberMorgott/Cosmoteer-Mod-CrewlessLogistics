using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Halfling.ObjectText;

namespace CrewlessLogistics.Belts;

/// <summary>Headless coverage checks (belts/tests GameTests, called by reflection).</summary>
internal static partial class NetworkCoverage
{
    /// <summary>Optional Workshop mods whose parts the former generated coverage handled (checked when installed).</summary>
    public static readonly string[] EquivalenceMods = { "3602446152", "3541853292" };

    public static List<(bool Ok, string What)> SelfTest(string gameRoot, string projectRoot)
    {
        var r = new List<(bool, string)>();
        Fixture(r, projectRoot);
        string cwd = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = gameRoot; // OT resolves "./Data/..." lazily, against the game folder as in game
            Equivalence(r, gameRoot, projectRoot);
        }
        catch (Exception ex)
        {
            r.Add((false, "C2 threw " + ex));
        }
        finally
        {
            Environment.CurrentDirectory = cwd;
        }
        return r;
    }

    private static void Equivalence(List<(bool, string)> r, string gameRoot, string projectRoot)
    {
        string workshop = Path.GetFullPath(Path.Combine(gameRoot, "..", "..", "workshop", "content", "799600"));
        string[] mods = EquivalenceMods.Select(id => Path.Combine(workshop, id)).Append(Path.Combine(projectRoot, "mod")).ToArray();
        r.Add((true, "C2 mods: " + string.Join(", ", mods.Where(Directory.Exists).Select(Path.GetFileName))));
        OTFile hooked = BuildRoot(gameRoot, mods);
        Report report = Apply(hooked);
        r.Add((report.NotApplied == null && report.Covered.Values.Sum() > 50, "C2 " + report.Summary()));
        foreach (string s in report.Skipped)
        {
            r.Add((true, "C2 skipped " + s));
        }
        var actual = Fingerprint(hooked);
        string baselinePath = Path.Combine(projectRoot, "belts", "tests", "coverage-baseline.tsv");
        // Baseline: Fingerprint of the former generated rules (the retired PowerShell generator, removed once this
        // matched with 0 diffs). Hashes of resolved values only, so it is machine-independent.
        var expected = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        foreach (string[] f in File.ReadAllLines(baselinePath).Select(l => l.Split('\t')))
        {
            (expected.TryGetValue(f[0], out var c) ? c : expected[f[0]] = new(StringComparer.Ordinal))[f[1]] = f[2];
        }
        int compared = 0, covered = 0;
        var diffs = new List<string>();
        foreach (var (id, want) in expected)
        {
            if (!actual.TryGetValue(id, out var got))
            {
                r.Add((true, $"C2 baseline part {id} not registered here (optional mod absent)"));
                continue;
            }
            compared++;
            covered += want.Keys.Any(k => k.StartsWith("CrewlessLogisticsPort_", StringComparison.Ordinal)) ? 1 : 0;
            var keys = want.Keys.Union(got.Keys).Where(k => want.GetValueOrDefault(k) != got.GetValueOrDefault(k)).ToList();
            if (keys.Count > 0)
            {
                diffs.Add($"{id}: {string.Join(",", keys.Take(6))}");
            }
        }
        foreach (string extra in actual.Keys.Except(expected.Keys))
        {
            r.Add((true, $"C2 part {extra} not in the baseline (newly installed mod)"));
        }
        r.Add((diffs.Count == 0, $"C2 equivalence: {compared} parts compared, {covered} with sockets, {diffs.Count} diffs {string.Join("; ", diffs.Take(20))}"));
    }

    /// <summary>Synthetic registry: a consumer, a part inheriting it with a different size, one changing its storage, and a non-device inheriting it.</summary>
    private static void Fixture(List<(bool, string)> r, string projectRoot)
    {
        string dir = Path.Combine(Path.GetTempPath(), "cl-coverage-fixture-" + Environment.ProcessId);
        try
        {
            void Put(string rel, string text)
            {
                string path = Path.Combine(dir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }
            foreach (string t in new[] { "consumer_base.rules", "common.rules", "engine_room_power.rules", "source-components.rules", "capacitor.rules" })
            {
                Put("mod/" + t, File.ReadAllText(Path.Combine(projectRoot, "mod", t)));
            }
            Put("mod/cable.rules", "Part { ID = morgott.crewless_logistics.cable; Size = [1, 1]; Components { CrewlessLogisticsNode { Type = NetworkBasicNode } } }");
            Put("Data/cosmoteer.rules", "");
            Put("Data/ships/terran/terran.rules", "Terran { Parts [ &<a/a.rules>/Part, &<b/b.rules>/Part, &<c/c.rules>/Part, &<d/d.rules>/Part, &<f/f.rules>/Part, &<e/e.rules>/Part, &<g/g.rules>/Part, &<h/h.rules>/Part, &<r/r.rules>/Part, &<r2/r2.rules>/Part, &<s/s.rules>/Part, &<q/q.rules>/Part, &<mk1/mk1.rules>/Part, &<mk2/mk2.rules>/Part, &<mk3/mk3.rules>/Part, &<hub_ok/hub_ok.rules>/Part, &<recv_ok/recv_ok.rules>/Part, &<hub_bad/hub_bad.rules>/Part, &<recv_bad/recv_bad.rules>/Part, &<hub_lim/hub_lim.rules>/Part, &<recv_lim/recv_lim.rules>/Part, &<hub_pre/hub_pre.rules>/Part, &<recv_pre/recv_pre.rules>/Part, &<hub_self/hub_self.rules>/Part, &<hub_net/hub_net.rules>/Part, &<recv_net/recv_net.rules>/Part, &<net_big/net_big.rules>/Part, &<../../../mod/cable.rules>/Part ] }");
            // Codex review regressions. e: inherits consumer f but already has its own adapter child (kept; f must not leak).
            // g: reserve only inside a ToggledComponents branch. h: receiver pool with dynamic ViaBuffs members.
            // r: reactor whose producer has no OperationalToggle (network switch only); r2: producer toggle inside a branch.
            // s: overclock capacitor with a non-vanilla delivery heat; q: simple storage without overclock.
            // mk1->mk2->mk3: bias override on mk2 (M=4800, B=199) must reset to 999/999 on mk3 (M=6000).
            // hub_ok/recv_ok: generalized hub passes recipient check; hub_bad/recv_bad, hub_lim/recv_lim (narrowed proxy),
            // hub_pre/recv_pre (pre-existing RoomInlet) and hub_self (BuffsSelf) all downgrade to local Consumer.
            const string battery = "BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 2000 }";
            const string supplying = "BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 2000; SuppliesResources = true }";
            Put("Data/ships/terran/mk1/mk1.rules", "Part { ID = mk1; Size = [1, 1]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4000 } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage } } }");
            Put("Data/ships/terran/mk2/mk2.rules", "Part : <../mk1/mk1.rules>/Part { ID = mk2; Components : ^/0/Components { BatteryStorage : ^/0/BatteryStorage { MaxResources = 4800 } } }");
            Put("Data/ships/terran/mk3/mk3.rules", "Part : <../mk2/mk2.rules>/Part { ID = mk3; Components : ^/0/Components { BatteryStorage : ^/0/BatteryStorage { MaxResources = 6000 } } }");
            Put("Data/ships/terran/hub_ok/hub_ok.rules", "Part { ID = hub_ok; Size = [1, 1]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4800 } DistributePowerToggle { Type = UIToggle; ToggleID = \"hub_ok.on\" } PowerDistributionBuffProvider { Type = GridBuffProvider; BuffType = GoodPower; OperationalToggle = DistributePowerToggle } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage]; ViaBuffs { OutgoingBuffProviders = [PowerDistributionBuffProvider]; ComponentID = BatteryStorage } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/recv_ok/recv_ok.rules", "Part { ID = recv_ok; Size = [1, 1]; ReceivableBuffs = [GoodPower]; Components { " + battery + " BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage } } }");
            Put("Data/ships/terran/hub_bad/hub_bad.rules", "Part { ID = hub_bad; Size = [1, 1]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4000 } DistributePowerToggle { Type = UIToggle; ToggleID = \"hub_bad.on\" } PowerDistributionBuffProvider { Type = GridBuffProvider; BuffType = BadPower; OperationalToggle = DistributePowerToggle } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage]; ViaBuffs { OutgoingBuffProviders = [PowerDistributionBuffProvider]; ComponentIDs = [BatteryStorage] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/recv_bad/recv_bad.rules", "Part { ID = recv_bad; Size = [1, 1]; ReceivableBuffs = [BadPower]; Components { CustomBatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 2000 } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = CustomBatteryStorage } } }");
            Put("Data/ships/terran/hub_lim/hub_lim.rules", "Part { ID = hub_lim; Size = [1, 1]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4000 } DistributePowerToggle { Type = UIToggle; ToggleID = \"hub_lim.on\" } PowerDistributionBuffProvider { Type = GridBuffProvider; BuffType = LimPower; OperationalToggle = DistributePowerToggle } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage]; ViaBuffs { OutgoingBuffProviders = [PowerDistributionBuffProvider]; ComponentIDs = [LimitedProxy] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/recv_lim/recv_lim.rules", "Part { ID = recv_lim; Size = [1, 1]; ReceivableBuffs = [LimPower]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4800 } LimitedProxy { Type = ResourceStorageProxy; ResourceType = battery; ComponentID = BatteryStorage; LimitMaxResources = 1000 } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage } } }");
            Put("Data/ships/terran/hub_pre/hub_pre.rules", "Part { ID = hub_pre; Size = [1, 1]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4000 } DistributePowerToggle { Type = UIToggle; ToggleID = \"hub_pre.on\" } PowerDistributionBuffProvider { Type = GridBuffProvider; BuffType = PrePower; OperationalToggle = DistributePowerToggle } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage]; ViaBuffs { OutgoingBuffProviders = [PowerDistributionBuffProvider]; ComponentIDs = [BatteryStorage] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/recv_pre/recv_pre.rules", "Part { ID = recv_pre; Size = [1, 1]; ReceivableBuffs = [PrePower]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 2000 } CrewlessLogisticsRoomInlet { Type = ResourceStorageProxy; ResourceType = fake; ComponentID = BatteryStorage } } }");
            Put("Data/ships/terran/hub_self/hub_self.rules", "Part { ID = hub_self; Size = [1, 1]; ReceivableBuffs = [SelfPower]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4000 } DistributePowerToggle { Type = UIToggle; ToggleID = \"hub_self.on\" } PowerDistributionBuffProvider { Type = GridBuffProvider; BuffType = SelfPower; BuffsSelf = true; OperationalToggle = DistributePowerToggle } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage]; ViaBuffs { OutgoingBuffProviders = [PowerDistributionBuffProvider]; ComponentIDs = [BatteryStorage] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/hub_net/hub_net.rules", "Part { ID = hub_net; Size = [1, 1]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 4000 } DistributePowerToggle { Type = UIToggle; ToggleID = \"hub_net.on\" } PowerDistributionBuffProvider { Type = GridBuffProvider; BuffType = NetPower; OperationalToggle = DistributePowerToggle } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage]; ViaBuffs { OutgoingBuffProviders = [PowerDistributionBuffProvider]; ComponentIDs = [Extendable] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/recv_net/recv_net.rules", "Part { ID = recv_net; Size = [1, 1]; ReceivableBuffs = [netpower]; Components { Local { Type = ResourceStorage; ResourceType = battery; MaxResources = 4800 } RemoteBig { Type = ResourceStorageProxy; ResourceType = battery; PartLocation = [1, 0]; ComponentID = big; PartCriteria { ID = \"NET_BIG\" } } Extendable { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [Local, RemoteBig] } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Extendable } } }");
            Put("Data/ships/terran/net_big/net_big.rules", "Part { ID = net_big; Size = [1, 1]; Components { CrewlessLogisticsMarker { Type = UIToggle; ToggleID = \"net_big.m\" } Big { Type = ResourceStorage; ResourceType = battery; MaxResources = 2147483520 } } }");
            Put("Data/ships/terran/r2/r2.rules", "Part { ID = r2; Size = [1, 1]; TypeCategories = [reactor]; Components { " + supplying + " Lit { Type = UIToggle; ToggleID = \"r2.lit\" } Branch { Type = ToggledComponents; Toggle = Lit; Components { On { Type = UIToggle; ToggleID = \"r2.on\" } } } BatteryProducer { Type = ResourceConverter; OperationalToggle = On; ToStorage = BatteryStorage } } }");
            Put("Data/ships/terran/s/s.rules", "Part { ID = s; Size = [1, 1]; TypeCategories = [provides_power]; Components { " + supplying + " BatteryReceiverStorage { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [BatteryStorage] } ConsumptionToggle { Type = UIToggle; ToggleID = \"s.on\" } IsOverclocked { Type = UIToggle; ToggleID = \"s.oc\" } Overclock_DeliveryHeatProducer { Type = ResourceChange; ResourceStorage = BatteryStorage; Amount { BaseValue = 66; Modifiers [ { Type = ScaledEffectScale; ModificationMode = Multiply; Scale = 1 } ] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryReceiverStorage; OperationalToggle = ConsumptionToggle } } }");
            Put("Data/ships/terran/q/q.rules", "Part { ID = q; Size = [1, 1]; TypeCategories = [provides_power]; Components { " + supplying + " PowerToggle { Type = UIToggle; ToggleID = \"q.on\" } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage; OperationalToggle = PowerToggle } } }");
            Put("Data/ships/terran/f/f.rules", "Part { ID = f; Size = [1, 1]; Components { " + battery + " BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage } } }");
            Put("Data/ships/terran/e/e.rules", "Part : <../f/f.rules>/Part { ID = e; Components : ^/0/Components { CrewlessLogisticsToggle { Type = UIToggle; ToggleID = \"e.own\" } } }");
            Put("Data/ships/terran/g/g.rules", "Part { ID = g; Size = [1, 1]; Components { On { Type = UIToggle; ToggleID = \"g.on\" } Branch { Type = ToggledComponents; Toggle = On; Components { " + battery + " } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage } } }");
            Put("Data/ships/terran/h/h.rules", "Part { ID = h; Size = [1, 1]; Components { Reserve { Type = ResourceStorage; ResourceType = battery; MaxResources = 2000 } Provider { Type = GridBuffProvider; BuffType = Engine } Combined { Type = MultiResourceStorage; ResourceType = battery; ResourceStorages = [Reserve]; ViaBuffs { OutgoingBuffProviders = [Provider]; ComponentIDs = [Reserve] } } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Combined } } }");
            Put("Data/ships/terran/r/r.rules", "Part { ID = r; Size = [1, 1]; TypeCategories = [reactor]; Components { " + supplying + " BatteryProducer { Type = ResourceConverter; ToStorage = BatteryStorage } } }");
            Put("Data/ships/terran/a/a.rules", "Part { ID = a; Size = [2, 2]; Components { BatteryStorage { Type = ResourceStorage; ResourceType = battery; MaxResources = 2000 } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = BatteryStorage } } }");
            Put("Data/ships/terran/b/b.rules", "Part : <../a/a.rules>/Part { ID = b; Size = [1, 1] }");
            Put("Data/ships/terran/c/c.rules", "Part : <../a/a.rules>/Part { ID = c; Components : ^/0/Components { Reserve { Type = ResourceStorage; ResourceType = battery; MaxResources = 3000 } Proxy { Type = ResourceStorageProxy; ResourceType = battery; ComponentID = Reserve } BatteryConsumer { Type = ResourceConsumer; ResourceType = battery; Storage = Proxy } } }");
            Put("Data/ships/terran/d/d.rules", "Part : <../a/a.rules>/Part { ID = d; Components : ^/0/Components { BatteryConsumer; } }");
            var rollbackRoot = new OTFile(Path.Combine(dir, "Data", "cosmoteer.rules"));
            var before = Fingerprint(rollbackRoot);
            FailAfterEdits = 5;
            string? rollback = null;
            try
            {
                Apply(rollbackRoot);
            }
            catch (InvalidOperationException ex)
            {
                rollback = ex.Message;
            }
            finally
            {
                FailAfterEdits = -1;
            }
            var after = Fingerprint(rollbackRoot);
            r.Add((rollback?.Contains("5 edits rolled back", StringComparison.Ordinal) == true && before.Count == after.Count && before.All(p => p.Value.SequenceEqual(after[p.Key])),
                "C1 failure while applying rolls every edit back (rules identical to before): " + rollback));
            var root = new OTFile(Path.Combine(dir, "Data", "cosmoteer.rules"));
            Report first = Apply(root);
            r.Add((first.Covered.GetValueOrDefault(DeviceKind.Consumer) == 15 && first.Covered.GetValueOrDefault(DeviceKind.EngineRoom) == 1 && first.Covered.GetValueOrDefault(DeviceKind.Reactor) == 1 && first.Covered.GetValueOrDefault(DeviceKind.Capacitor) == 2 && first.Derived == 5,
                "C1 fixture " + first.Summary()));
            Dictionary<string, List<string>> Names() => Read(root, out _, out _).ToDictionary(e => e.Id, e => ((OTGroupNode)e.Part.FindAtPath("Components", e.Ctx, out OTContext? c)).GetChildrenWithContext(c)
                .Where(x => x.Child is not OTVoidNode).Select(x => x.Child.Name).Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).ToList());
            string Ports(List<string> n) => string.Join(",", n.Where(x => x.StartsWith("CrewlessLogisticsPort_", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
            var names = Names();
            r.Add((names.Values.All(n => n.Count == n.Distinct().Count()), "C1 no duplicated adapter children in any part"));
            r.Add((names["a"].Count(n => n.StartsWith("CrewlessLogisticsPort_", StringComparison.Ordinal)) == 8 && names["a"].Contains("CrewlessLogisticsToggle"), "C1 a (2x2 consumer): 8 sockets + adapter: " + Ports(names["a"])));
            r.Add((Ports(names["b"]) == "CrewlessLogisticsPort_Down_0_0,CrewlessLogisticsPort_Left_0_0,CrewlessLogisticsPort_Right_0_0,CrewlessLogisticsPort_Up_0_0" && names["b"].Contains("CrewlessLogisticsReceiver"),
                "C1 b (inherits a, 1x1): own 4 sockets, none of a's: " + Ports(names["b"])));
            string[]? agg(string id) => Read(root, out _, out _).Where(e => e.Id == id).Select(e => Try(e.Part, e.Ctx, "Components/CrewlessLogisticsReceivingAggregate/ResourceStorages", out string[]? v) ? v : null).Single();
            r.Add((string.Join(",", agg("c") ?? Array.Empty<string>()) == "Proxy,CrewlessLogisticsReceivingBias" && string.Join(",", agg("a") ?? Array.Empty<string>()) == "BatteryStorage,CrewlessLogisticsReceivingBias",
                $"C1 c (inherits a, own storage): receiver {string.Join(",", agg("c") ?? Array.Empty<string>())}; a keeps {string.Join(",", agg("a") ?? Array.Empty<string>())}"));
            r.Add((names["d"].Count == 0, "C1 d (inherits a, no consumer): no adapter children: " + string.Join(",", names["d"])));
            string Skip(string id) => first.Skipped.FirstOrDefault(s => s.StartsWith(id + " ", StringComparison.Ordinal) || s.StartsWith(id + ":", StringComparison.Ordinal)) ?? "(not skipped)";
            r.Add((names["f"].Count == 0 && names["e"].SequenceEqual(new[] { "CrewlessLogisticsToggle" }) && Skip("f").Contains("leak into e", StringComparison.Ordinal),
                "C1 e keeps its own adapter child, f is not covered: " + Skip("f")));
            r.Add((names["g"].Count == 0 && Skip("g").Contains("ToggledComponents", StringComparison.Ordinal), "C1 g (reserve in a branch) skipped: " + Skip("g")));
            r.Add((names["h"].Count == 0 && Skip("h").Contains("ViaBuffs", StringComparison.Ordinal), "C1 h (ViaBuffs pool) skipped: " + Skip("h")));
            T Field<T>(string id, string path) => Read(root, out _, out _).Where(e => e.Id == id).Select(e => Try(e.Part, e.Ctx, "Components/" + path, out T? v) ? v : default).Single()!;
            string Toggles(string id) => string.Join(",", Field<string[]>(id, "CrewlessLogisticsCanTransfer/Toggles") ?? Array.Empty<string>());
            r.Add((names["r"].Contains("CrewlessLogisticsSource") && Toggles("r") == "CrewlessLogisticsToggle", "C1 r (producer without OperationalToggle) covered, gated by the switch only: " + Toggles("r")));
            r.Add((names["r2"].Count == 0 && Skip("r2").Contains("ToggledComponents branch: On", StringComparison.Ordinal), "C1 r2 (conditional producer toggle) skipped: " + Skip("r2")));
            float heat = Field<float>("s", "CrewlessLogisticsDeliveryHeat/Amount/BaseValue"), scale = Field<float>("s", "CrewlessLogisticsDeliveryHeat/Amount/Modifiers/0/Scale");
            r.Add((heat == 66 && scale == 0 && Field<string>("s", "CrewlessLogisticsDeliveryHeat/Trigger") == "CrewlessLogisticsDeliveryTrigger" && Toggles("s") == "ConsumptionToggle,CrewlessLogisticsToggle",
                $"C1 s (overclock capacitor) own heat {heat} per network cell, scale {scale}, gate {Toggles("s")}"));
            r.Add((!names["q"].Contains("CrewlessLogisticsDeliveryHeat") && names["q"].Contains("CrewlessLogisticsCharge") && Toggles("q") == "PowerToggle,CrewlessLogisticsToggle"
                && Field<string>("q", "CrewlessLogisticsCells/FromStorage") == "BatteryStorage", "C1 q (simple storage) covered without overclock heat, gate " + Toggles("q")));
            int b1 = Field<int>("mk1", "CrewlessLogisticsReceivingBias/MaxResources"), b2 = Field<int>("mk2", "CrewlessLogisticsReceivingBias/MaxResources"), b3 = Field<int>("mk3", "CrewlessLogisticsReceivingBias/MaxResources");
            int s2 = Field<int>("mk2", "CrewlessLogisticsReceivingBias/StartingResources"), s3 = Field<int>("mk3", "CrewlessLogisticsReceivingBias/StartingResources");
            r.Add((b1 == 999 && b2 == 199 && s2 == 199 && b3 == 999 && s3 == 999,
                $"C1 bias inheritance mk1->mk2->mk3: max=({b1},{b2},{b3}) start=({s2},{s3})"));
            r.Add((names["hub_ok"].Contains("CrewlessLogisticsEngineRoomDistribution") && Field<int>("hub_ok", "CrewlessLogisticsReceivingBias/MaxResources") == 199,
                "C1 hub_ok keeps EngineRoom distribution and bias 199"));
            r.Add((names["hub_bad"].Contains("CrewlessLogisticsToggle") && !names["hub_bad"].Contains("CrewlessLogisticsEngineRoomDistribution")
                && first.Notes.Any(n => n.Contains("downgraded hub_bad to Consumer", StringComparison.Ordinal) && n.Contains("recv_bad", StringComparison.Ordinal)),
                "C1 hub_bad downgraded to Consumer on recipient mismatch"));
            r.Add((names["hub_lim"].Contains("CrewlessLogisticsToggle") && !names["hub_lim"].Contains("CrewlessLogisticsEngineRoomDistribution")
                && first.Notes.Any(n => n.Contains("downgraded hub_lim to Consumer", StringComparison.Ordinal) && n.Contains("recv_lim", StringComparison.Ordinal)),
                "C1 hub_lim downgraded to Consumer when ViaBuffs proxy narrows LimitMaxResources"));
            r.Add((names["hub_pre"].Contains("CrewlessLogisticsToggle") && !names["hub_pre"].Contains("CrewlessLogisticsEngineRoomDistribution")
                && first.Notes.Any(n => n.Contains("downgraded hub_pre to Consumer", StringComparison.Ordinal) && n.Contains("recv_pre", StringComparison.Ordinal)),
                "C1 hub_pre downgraded to Consumer when recipient already has CrewlessLogisticsRoomInlet"));
            r.Add((names["hub_self"].Contains("CrewlessLogisticsToggle") && !names["hub_self"].Contains("CrewlessLogisticsEngineRoomDistribution")
                && first.Notes.Any(n => n.Contains("downgraded hub_self to Consumer", StringComparison.Ordinal) && n.Contains("hub_self", StringComparison.Ordinal)),
                "C1 hub_self downgraded to Consumer on BuffsSelf + ReceivableBuffs"));
            r.Add((names["hub_net"].Contains("CrewlessLogisticsToggle") && !names["hub_net"].Contains("CrewlessLogisticsEngineRoomDistribution")
                && first.Notes.Any(n => n.Contains("downgraded hub_net to Consumer", StringComparison.Ordinal) && n.Contains("recv_net", StringComparison.Ordinal)),
                "C1 hub_net downgraded to Consumer when Networked neighbor holds huge remote bank (case-insensitive IDs)"));
            Report second = Apply(root);
            r.Add((second.Covered.Count == 0 && second.Derived == 0 && Names().All(p => p.Value.SequenceEqual(names[p.Key])), "C1 second run changes nothing (idempotent)"));
        }
        catch (Exception ex)
        {
            r.Add((false, "C1 fixture threw " + ex));
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// Effective adapter fingerprint per registered part: one hash per CrewlessLogistics* component of the fully
    /// resolved (inheritance + context) Components tree, plus "#names" over every effective component name, so a
    /// leaked or duplicated child shows up. Order-insensitive within groups; paths never enter the hash.
    /// </summary>
    public static SortedDictionary<string, SortedDictionary<string, string>> Fingerprint(OTFile root)
    {
        var result = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        foreach (Entry e in Read(root, out _, out _))
        {
            if (e.Part.FindAtPath("Components", e.Ctx, out OTContext? cc) is not OTGroupNode components)
            {
                continue;
            }
            var children = components.GetChildrenWithContext(cc).Where(x => x.Child is not OTVoidNode).ToList();
            var parts = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["#names"] = Hash(string.Join(",", children.Select(x => x.Child.Name).Order(StringComparer.Ordinal))),
            };
            foreach (var (child, c) in children.Where(x => x.Child.Name.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                var sb = new StringBuilder();
                Flat(child, c, sb, 0);
                parts[child.Name] = Hash(sb.ToString());
            }
            result[e.Id] = parts;
        }
        return result;
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16];

    private static void Flat(IOTNode node, OTContext? ctx, StringBuilder sb, int depth)
    {
        if (depth > 64)
        {
            throw new InvalidOperationException("Reference depth exceeded at " + node.PathWithFile);
        }
        switch (node)
        {
            case OTVoidNode:
                sb.Append(';');
                break;
            case OTFieldNode f:
                sb.Append('=').Append(f.Value);
                break;
            case OTReferenceNode r:
                Flat(r.FindFinalTarget(ctx, out OTContext? rc), rc, sb, depth + 1);
                break;
            case OTGroupNode g:
                sb.Append('{');
                foreach (var (child, c) in g.GetChildrenWithContext(ctx).OrderBy(x => x.Child.Name, StringComparer.Ordinal))
                {
                    sb.Append(child.Name);
                    Flat(child, c, sb, depth + 1);
                    sb.Append(';');
                }
                sb.Append('}');
                break;
            case OTListNode l:
                sb.Append('[');
                foreach (var (child, c) in l.GetChildrenWithContext(ctx))
                {
                    Flat(child, c, sb, depth + 1);
                    sb.Append(',');
                }
                sb.Append(']');
                break;
        }
    }

    /// <summary>
    /// Game rules root with the given mod folders' native actions applied in ModInfo.LoadMods order (ordinal mod ID),
    /// the same ApplyAction calls the game makes. Never loads mod DLLs.
    /// </summary>
    public static OTFile BuildRoot(string gameRoot, IEnumerable<string> modFolders)
    {
        string cwd = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = gameRoot; // "./Data/..." paths resolve against the game folder, as in game
            Halfling.App.ObjectTextSerializer ??= S;
            var mods = new List<(string Id, OTFile Manifest)>();
            foreach (string folder in modFolders.Where(Directory.Exists))
            {
                string? manifest = Cosmoteer.Mods.ModInfo.GetModInfoPath(new Halfling.IO.AbsolutePath(folder))?.ToString();
                if (manifest != null)
                {
                    var file = new OTFile(manifest);
                    mods.Add((S.ReadFromPath<string>(file, "ID"), file));
                }
            }
            var root = new OTFile(Path.Combine(gameRoot, "Data", "cosmoteer.rules"));
            foreach (OTFile manifest in mods.OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => m.Manifest))
            {
                if (S.HasPath(manifest, "Actions"))
                {
                    foreach (Cosmoteer.Mods.ModAction action in S.ReadFromPath<List<Cosmoteer.Mods.ModAction>>(manifest, "Actions"))
                    {
                        action.ApplyAction(root);
                    }
                }
            }
            return root;
        }
        finally
        {
            Environment.CurrentDirectory = cwd;
        }
    }
}
