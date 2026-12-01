using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace CrewlessLogistics.Belts.Tests;

/// <summary>Probes against the installed game: P1 patch targets + loader Harmony, §20 part-flow classification on real Data, rules R1.</summary>
public class GameTests
{
    static void Report(List<(bool Ok, string What)> results) => Probe.Run(check =>
    {
        foreach (var (ok, what) in results)
        {
            check(ok, what);
        }
    });

    [Fact]
    public void P1PatchesApplyVerifyAndRollBack() => Report(Env.SelfTest("Patcher"));

    /// <summary>C1 inheriting-part fixture; C2 hook output vs coverage-baseline.tsv (former generated rules) on vanilla + installed optional mods.</summary>
    [Fact]
    public void NetworkCoverageMatchesBaseline() => Report(Env.SelfTest("NetworkCoverage", Env.GameRoot, Env.ProjectRoot));

    /// <summary>T1 modded resource table + filter choices on a synthetic tree (Codex P1: icon inherited in the derived context).</summary>
    [Fact]
    public void ResourceTableBuildsTypesAndChoices() => Report(Env.SelfTest("ResourceTable", Env.ProjectRoot));

    [Fact]
    public void PartFlowClassifiesVanillaParts() => Report(Env.SelfTest("PartFlowProbe", Env.GameRoot));

    [Fact]
    public void PartRoomHandlesManualTransferReservationsOnRealEngineTypes()
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int MaxStack = 5;

        Assembly mod = Env.Mod();
        Type partRoomType = mod.GetType("CrewlessLogistics.Belts.PartRoom", true)!;
        ConstructorInfo partRoomCtor = partRoomType.GetConstructors(Any)[0];
        Assembly game = partRoomCtor.GetParameters()[0].ParameterType.Assembly;

        Type gameAppType = game.GetType("Cosmoteer.GameApp", true)!;
        Type assetsType = game.GetType("Cosmoteer.Data.Assets", true)!;
        Type rulesType = game.GetType("Cosmoteer.Data.Rules", true)!;
        Type resourceRulesType = game.GetType("Cosmoteer.Resources.ResourceRules", true)!;
        Type idOfResourceType = game.GetType("Cosmoteer.Data.ID`1", true)!.MakeGenericType(resourceRulesType);
        Type mpIntType = game.GetType("Cosmoteer.Game.Multiplayer.MPValue`1", true)!.MakeGenericType(typeof(int));
        Type mpBoolType = game.GetType("Cosmoteer.Game.Multiplayer.MPValue`1", true)!.MakeGenericType(typeof(bool));
        Type mpValueTypeEnum = game.GetType("Cosmoteer.Game.Multiplayer.MPValueType", true)!;
        object confirmed = Enum.Parse(mpValueTypeEnum, "Confirmed");
        Type simRootType = game.GetType("Cosmoteer.Simulation.SimRoot", true)!;
        Type simModeType = game.GetType("Cosmoteer.Modes.SimModeManager", true)!;
        Type shipType = game.GetType("Cosmoteer.Ships.Ship", true)!;
        Type shipMetaType = game.GetType("Cosmoteer.Ships.ShipMetadata", true)!;
        Type rmType = game.GetType("Cosmoteer.Ships.Resources.ResourceManager", true)!;
        Type perShipCountType = rmType.GetNestedType("PerShipCount", Any)!;
        Type partType = game.GetType("Cosmoteer.Ships.Parts.Part", true)!;
        Type consumerType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceConsumer", true)!;
        Type trgType = game.GetType("Cosmoteer.Ships.Parts.Resources.TypedResourceGrid", true)!;
        Type trgRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.TypedResourceGridRules", true)!;
        Type trgTileType = trgType.GetNestedType("ResourceTile", Any)!;
        Type frgType = game.GetType("Cosmoteer.Ships.Parts.Resources.FlexResourceGrid", true)!;
        Type frgRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.FlexResourceGridRules", true)!;
        Type frgTileType = frgType.GetNestedType("ResourceTile", Any)!;
        Type sinkIface = game.GetType("Cosmoteer.Ships.Resources.IResourceSink", true)!;
        Type jobType = game.GetType("Cosmoteer.Ships.Crew.Jobs.ResourceTransferJob", true)!;
        Type commandIdType = game.GetType("Cosmoteer.Ships.Commands.CommandID", true)!;

        MethodInfo canAccept = partRoomType.GetMethod("CanAccept", Any)!;
        MethodInfo put = partRoomType.GetMethod("Put", Any)!;
        MethodInfo findSupply = partRoomType.GetMethod("FindSupply", Any)!;
        MethodInfo take = partRoomType.GetMethod("Take", Any)!;
        MethodInfo indexOf = partRoomType.GetMethod("IndexOf", Any)!;
        MethodInfo getAnticipatedDelivery = rmType.GetMethod("GetAnticipatedDelivery", Any)!;
        MethodInfo getAnticipatedPickUp = rmType.GetMethod("GetAnticipatedPickUp", Any)!;
        MethodInfo getSinkInfo = rmType.GetMethod("GetSinkInfo", Any)!;
        MethodInfo getSourceInfo = rmType.GetMethod("GetSourceInfo", Any)!;
        MethodInfo registerSink = rmType.GetMethod("RegisterSink", Any)!;
        MethodInfo registerSource = rmType.GetMethod("RegisterSource", Any)!;
        MethodInfo sinkUpdateAnticipated = sinkIface.GetMethod("UpdateAnticipatedDelivery", Any)!;
        MethodInfo sinkGetResourceType = sinkIface.GetMethod("GetResourceType", Any)!;
        MethodInfo sinkGetSortPriority = sinkIface.GetMethod("GetSortPriority", Any)!;
        MethodInfo perShipAddCount = perShipCountType.GetMethod("AddCount", Any)!;

        object sinkJobsTable = jobType.GetField("s_sinkTransferJobs", Any)!.GetValue(null)!;
        object sourceJobsTable = jobType.GetField("s_sourceTransferJobs", Any)!.GetValue(null)!;
        MethodInfo sinkJobsAddOrUpdate = sinkJobsTable.GetType().GetMethod("AddOrUpdate", Any)!;
        MethodInfo sinkJobsRemove = sinkJobsTable.GetType().GetMethod("Remove", new[] { sinkIface })!;
        Type sourceIface = game.GetType("Cosmoteer.Ships.Resources.IResourceSource", true)!;
        MethodInfo sourceJobsAddOrUpdate = sourceJobsTable.GetType().GetMethod("AddOrUpdate", Any)!;
        MethodInfo sourceJobsRemove = sourceJobsTable.GetType().GetMethod("Remove", new[] { sourceIface })!;

        static void SetField(object target, string name, object? value)
        {
            for (Type? t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo? f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null)
                {
                    f.SetValue(target, value);
                    return;
                }
            }
            throw new MissingFieldException(target.GetType().FullName, name);
        }

        static void SetFieldAll(object target, string name, object? value)
        {
            int count = 0;
            for (Type? t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo? f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null)
                {
                    f.SetValue(target, value);
                    count++;
                }
            }
            if (count == 0)
            {
                throw new MissingFieldException(target.GetType().FullName, name);
            }
        }

        object NewMpInt(int v) => Activator.CreateInstance(mpIntType, v)!;
        object NewId(string s) => Activator.CreateInstance(idOfResourceType, s)!;

        object ironId = NewId("iron");
        object steelId = NewId("steel");
        int ironIdx = (int)indexOf.Invoke(null, new[] { ironId })!;
        int steelIdx = (int)indexOf.Invoke(null, new[] { steelId })!;
        Assert.True(ironIdx >= 0 && steelIdx >= 0 && ironIdx != steelIdx);

        FieldInfo assetsField = gameAppType.GetField("s_assets", Any)!;
        object? prevAssets = assetsField.GetValue(null);
        var trackedSinks = new List<object>();
        var trackedSources = new List<object>();

        try
        {
            // Minimal GameApp.Rules with iron & steel ResourceRules so MaxStackSize / IsStackable work natively.
            object assets = RuntimeHelpers.GetUninitializedObject(assetsType);
            object rules = RuntimeHelpers.GetUninitializedObject(rulesType);
            FieldInfo rulesMapField = rulesType.GetField("_resourceRulesById", Any)!;
            IDictionary rulesMap = (IDictionary)Activator.CreateInstance(rulesMapField.FieldType)!;
            foreach (object id in new[] { ironId, steelId })
            {
                object rr = RuntimeHelpers.GetUninitializedObject(resourceRulesType);
                SetField(rr, "ID", id);
                SetField(rr, "MaxStackSize", MaxStack);
                rulesMap.Add(id, rr);
            }
            rulesMapField.SetValue(rules, rulesMap);
            SetField(assets, "<Rules>k__BackingField", rules);
            assetsField.SetValue(null, assets);

            object sim = RuntimeHelpers.GetUninitializedObject(simRootType);
            object simMode = RuntimeHelpers.GetUninitializedObject(simModeType);
            SetField(simMode, "<Sim>k__BackingField", sim);
            SetField(sim, "<Mode>k__BackingField", simMode);

            object MakeShip(int playerIndex)
            {
                object ship = RuntimeHelpers.GetUninitializedObject(shipType);
                SetField(ship, "_root", sim);
                object meta = RuntimeHelpers.GetUninitializedObject(shipMetaType);
                SetField(meta, "<PlayerIndex>k__BackingField", playerIndex);
                SetField(ship, "<Metadata>k__BackingField", meta);

                object rm = RuntimeHelpers.GetUninitializedObject(rmType);
                SetFieldAll(rm, "<Ship>k__BackingField", ship);
                foreach (string dictOrList in new[]
                {
                    "_sinks",
                    "_sources",
                    "_prioritySearchQueue",
                    "_tileSources",
                    "_storedResourceTotals",
                    "_explicitCapacityTotals",
                    "_implicitCapacityTotals",
                    "_anticipatedResourceDeliveries",
                    "_anticipatedResourcePickups",
                })
                {
                    FieldInfo f = rmType.GetField(dictOrList, Any)!;
                    f.SetValue(rm, Activator.CreateInstance(f.FieldType));
                }
                SetField(ship, "<Resources>k__BackingField", rm);
                return ship;
            }

            object MakePart(object ship)
            {
                object part = RuntimeHelpers.GetUninitializedObject(partType);
                SetField(part, "p_ship", ship);
                return part;
            }

            object MakeTypedTile(object part, object resId, int initialResources, bool isConsumer, bool supplies)
            {
                object trgRules = RuntimeHelpers.GetUninitializedObject(trgRulesType);
                SetField(trgRules, "ResourceType", resId);
                SetField(trgRules, "SuppliesResources", supplies);
                SetField(trgRules, "ToggleOnResources", 1);

                object trg = RuntimeHelpers.GetUninitializedObject(trgType);
                SetField(trg, "<Part>k__BackingField", part);
                SetField(trg, "<Rules>k__BackingField", trgRules);
                SetField(trg, "<IsAutomaticSupplyEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { true }));
                SetField(trg, "_total", initialResources);
                if (isConsumer)
                {
                    SetField(trg, "<Consumer>k__BackingField", RuntimeHelpers.GetUninitializedObject(consumerType));
                }

                object tile = RuntimeHelpers.GetUninitializedObject(trgTileType);
                SetField(tile, "<Grid>k__BackingField", trg);
                SetField(tile, "<Resources>k__BackingField", initialResources);
                return tile;
            }

            object MakeFlexGrid(object part)
            {
                object frgRules = RuntimeHelpers.GetUninitializedObject(frgRulesType);
                object frg = RuntimeHelpers.GetUninitializedObject(frgType);
                SetField(frg, "<Part>k__BackingField", part);
                SetField(frg, "<Rules>k__BackingField", frgRules);
                SetField(frg, "<IsOperational>k__BackingField", true);
                FieldInfo totalsField = frgType.GetField("_totals", Any)!;
                totalsField.SetValue(frg, Activator.CreateInstance(totalsField.FieldType));
                return frg;
            }

            object MakeFlexTile(object rm, object frg)
            {
                object tile = RuntimeHelpers.GetUninitializedObject(frgTileType);
                SetField(tile, "<Grid>k__BackingField", frg);
                registerSink.Invoke(rm, new[] { tile });
                SetField(tile, "_isSinkRegistered", true);
                return tile;
            }

            int nextCmdSeq = 1;
            object MakeManualJob(object jobShip, object src, object sink, object resId, int requested, int anticipatedDelivery, int anticipatedPickUp)
            {
                object job = RuntimeHelpers.GetUninitializedObject(jobType);
                SetField(job, "<Ship>k__BackingField", jobShip);
                SetField(job, "<ManualID>k__BackingField", Activator.CreateInstance(commandIdType, null, nextCmdSeq++));
                SetField(job, "<Source>k__BackingField", src);
                SetField(job, "<Sink>k__BackingField", sink);
                SetField(job, "<ResourceType>k__BackingField", resId);
                SetField(job, "<ResourcesRequested>k__BackingField", NewMpInt(requested));
                SetField(job, "<AnticipatedDelivery>k__BackingField", anticipatedDelivery);
                SetField(job, "<AnticipatedPickUp>k__BackingField", anticipatedPickUp);
                return job;
            }

            IList NewJobList(object job)
            {
                IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(jobType))!;
                list.Add(job);
                return list;
            }

            void SetSinkManualReservation(object sink, object resId, int amount, object job, bool updateFlexTile = false)
            {
                object sinkInfo = getSinkInfo.Invoke(null, new[] { sink })!;
                SetField(sinkInfo, "AnticipatedDelivery", NewMpInt(amount));
                if (updateFlexTile)
                {
                    sinkUpdateAnticipated.Invoke(sink, new[] { resId, NewMpInt(amount) });
                }
                sinkJobsAddOrUpdate.Invoke(sinkJobsTable, new[] { sink, NewJobList(job) });
                trackedSinks.Add(sink);
            }

            void SetSourceManualReservation(object source, object perspectiveShip, int amount, object job)
            {
                object sourceInfo = getSourceInfo.Invoke(null, new[] { source })!;
                object psc = Activator.CreateInstance(perShipCountType)!;
                perShipAddCount.Invoke(psc, new[] { perspectiveShip, NewMpInt(amount) });
                SetField(sourceInfo, "AnticipatedPickUp", psc);
                sourceJobsAddOrUpdate.Invoke(sourceJobsTable, new[] { source, NewJobList(job) });
                trackedSources.Add(source);
            }

            int TileResources(object tile) => (int)tile.GetType().GetProperty("Resources", Any)!.GetValue(tile)!;

            object shipA = MakeShip(0);
            object shipB = MakeShip(0);
            object rmA = shipType.GetProperty("Resources", Any)!.GetValue(shipA)!;
            object partB = MakePart(shipB);
            object remoteSrc = MakeTypedTile(partB, ironId, MaxStack, isConsumer: false, supplies: true);
            object remoteSink = MakeTypedTile(partB, ironId, 0, isConsumer: true, supplies: false);

            // 1. Cross-ship manual transfer to factory input (TypedResourceGrid.ResourceTile) with 0 crew:
            // vanilla locks it out, yet PartRoom accepts and puts 1 iron.
            object part1 = MakePart(shipA);
            object factoryTile1 = MakeTypedTile(part1, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile1 });
            int rem1 = MaxStack - 1;
            object job1 = MakeManualJob(shipA, remoteSrc, factoryTile1, ironId, requested: rem1, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSinkManualReservation(factoryTile1, ironId, rem1, job1);
            Assert.Equal(rem1, (int)getAnticipatedDelivery.Invoke(rmA, new[] { factoryTile1, confirmed })!);
            object room1 = partRoomCtor.Invoke(new[] { part1, shipA });
            Assert.True((bool)canAccept.Invoke(room1, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room1, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(factoryTile1));

            // 2. Same-ship manual move (Source.Ship == Sink.Ship) on factory input stays reserved.
            object part2 = MakePart(shipA);
            object localSrc2 = MakeTypedTile(MakePart(shipA), ironId, MaxStack, isConsumer: false, supplies: true);
            object factoryTile2 = MakeTypedTile(part2, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile2 });
            object job2 = MakeManualJob(shipA, localSrc2, factoryTile2, ironId, requested: rem1, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSinkManualReservation(factoryTile2, ironId, rem1, job2);
            object room2 = partRoomCtor.Invoke(new[] { part2, shipA });
            Assert.False((bool)canAccept.Invoke(room2, new object[] { ironIdx })!);

            // 3. Cross-ship manual transfer with active crew (job.AnticipatedDelivery == remainingCap) stays reserved.
            object part3 = MakePart(shipA);
            object factoryTile3 = MakeTypedTile(part3, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile3 });
            object job3 = MakeManualJob(shipA, remoteSrc, factoryTile3, ironId, requested: rem1, anticipatedDelivery: rem1, anticipatedPickUp: rem1);
            SetSinkManualReservation(factoryTile3, ironId, rem1, job3);
            object room3 = partRoomCtor.Invoke(new[] { part3, shipA });
            Assert.False((bool)canAccept.Invoke(room3, new object[] { ironIdx })!);

            // 4. Cargo bay with two empty FlexResourceGrid.ResourceTiles:
            // Tile A reserved by unassigned cross-ship manual transfer for iron (registered first with higher vanilla priority),
            // Tile B completely free. Put(steel) picks Tile B first, then falls back to Tile A once Tile B is full.
            object cargoPart = MakePart(shipA);
            object cargoGrid = MakeFlexGrid(cargoPart);
            object tileA = MakeFlexTile(rmA, cargoGrid);
            object tileB = MakeFlexTile(rmA, cargoGrid);
            object job4 = MakeManualJob(shipA, remoteSrc, tileA, ironId, requested: MaxStack, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSinkManualReservation(tileA, ironId, MaxStack, job4, updateFlexTile: true);
            Assert.True((int)sinkGetSortPriority.Invoke(tileA, new[] { false, confirmed })! > 0);
            Assert.Equal(ironId, sinkGetResourceType.Invoke(tileA, new[] { confirmed }));
            Assert.Equal(0, (int)sinkGetSortPriority.Invoke(tileB, new[] { false, confirmed })!);

            object cargoRoom = partRoomCtor.Invoke(new[] { cargoPart, shipA });
            Assert.True((bool)put.Invoke(cargoRoom, new object[] { steelIdx })!);
            Assert.Equal(1, TileResources(tileB));
            Assert.Equal(0, TileResources(tileA));
            for (int i = 1; i < MaxStack; i++)
            {
                Assert.True((bool)put.Invoke(cargoRoom, new object[] { steelIdx })!);
            }
            Assert.Equal(MaxStack, TileResources(tileB));
            Assert.Equal(0, TileResources(tileA));
            Assert.True((bool)put.Invoke(cargoRoom, new object[] { steelIdx })!);
            Assert.Equal(1, TileResources(tileA));
            Assert.Equal(steelId, frgTileType.GetProperty("ResourceType", Any)!.GetValue(tileA));

            // 5. Source pickup (FindSupply / Take):
            // 5a. Unassigned cross-ship manual pickup -> FindSupply returns iron and Take decrements Resources by 1.
            object srcPartA = MakePart(shipA);
            object srcTileA = MakeTypedTile(srcPartA, ironId, initialResources: 3, isConsumer: false, supplies: true);
            registerSource.Invoke(rmA, new[] { srcTileA });
            object pickJobA = MakeManualJob(shipB, srcTileA, remoteSink, ironId, requested: 3, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSourceManualReservation(srcTileA, shipB, 3, pickJobA);
            Assert.Equal(3, (int)getAnticipatedPickUp.Invoke(rmA, new[] { srcTileA, confirmed })!);
            object srcRoomA = partRoomCtor.Invoke(new[] { srcPartA, shipA });
            Assert.Equal(ironIdx, (int)findSupply.Invoke(srcRoomA, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(srcRoomA, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(srcTileA));

            // 5b. Same-ship manual pickup (Source.Ship == Sink.Ship) -> FindSupply returns -1.
            object srcPartB = MakePart(shipA);
            object srcTileB = MakeTypedTile(srcPartB, ironId, initialResources: 3, isConsumer: false, supplies: true);
            registerSource.Invoke(rmA, new[] { srcTileB });
            object localSinkB = MakeTypedTile(MakePart(shipA), ironId, initialResources: 0, isConsumer: true, supplies: false);
            object pickJobB = MakeManualJob(shipA, srcTileB, localSinkB, ironId, requested: 3, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSourceManualReservation(srcTileB, shipA, 3, pickJobB);
            object srcRoomB = partRoomCtor.Invoke(new[] { srcPartB, shipA });
            Assert.Equal(-1, (int)findSupply.Invoke(srcRoomB, new object?[] { -1, null })!);

            // 5c. Cross-ship manual pickup with active crew (job.AnticipatedPickUp == src.Resources) -> FindSupply returns -1.
            object srcPartC = MakePart(shipA);
            object srcTileC = MakeTypedTile(srcPartC, ironId, initialResources: 3, isConsumer: false, supplies: true);
            registerSource.Invoke(rmA, new[] { srcTileC });
            object pickJobC = MakeManualJob(shipB, srcTileC, remoteSink, ironId, requested: 3, anticipatedDelivery: 3, anticipatedPickUp: 3);
            SetSourceManualReservation(srcTileC, shipB, 3, pickJobC);
            object srcRoomC = partRoomCtor.Invoke(new[] { srcPartC, shipA });
            Assert.Equal(-1, (int)findSupply.Invoke(srcRoomC, new object?[] { -1, null })!);
        }
        finally
        {
            foreach (object sink in trackedSinks)
            {
                sinkJobsRemove.Invoke(sinkJobsTable, new[] { sink });
            }
            foreach (object source in trackedSources)
            {
                sourceJobsRemove.Invoke(sourceJobsTable, new[] { source });
            }
            assetsField.SetValue(null, prevAssets);
        }
    }

    [Fact]
    public void R1NestedComponentIdsUnique()
    {
        Env.RequireGame();
        Probe.Run(check => RulesProbes.Run(check, Env.GameRoot, Env.ProjectRoot));
    }

    /// <summary>Runs without the game too (mod-local references only); with it, vanilla "./Data/" references as well.</summary>
    [Fact]
    public void R2RulesFileListsAndAssets() =>
        Probe.Run(check => RulesProbes.Assets(check, File.Exists(Path.Combine(Env.GameRoot, "Bin", "Cosmoteer.dll")) ? Env.GameRoot : null, Env.ProjectRoot));
}
