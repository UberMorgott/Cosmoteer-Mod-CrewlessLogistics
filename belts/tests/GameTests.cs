using System.Collections;
using System.Numerics;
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
        Type partRulesType = game.GetType("Cosmoteer.Ships.Parts.PartRules", true)!;
        Type consumerType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceConsumer", true)!;
        Type consumerRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceConsumerRules", true)!;
        Type trgConsumerType = game.GetType("Cosmoteer.Ships.Parts.Resources.TypedResourceGridConsumer", true)!;
        Type trgConsumerRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.TypedResourceGridConsumerRules", true)!;
        Type storageType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorage", true)!;
        Type storageRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorageRules", true)!;
        Type multiStorageType = game.GetType("Cosmoteer.Ships.Parts.Resources.MultiResourceStorage", true)!;
        Type multiStorageRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.MultiResourceStorageRules", true)!;
        Type multiStorageModeType = game.GetType("Cosmoteer.Ships.Parts.Resources.MultiResourceStorageMode", true)!;
        Type converterType = game.GetType("Cosmoteer.Ships.Parts.Resources.InlineResourceConverter", true)!;
        Type converterRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.InlineResourceConverterRules", true)!;
        Type proxyType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorageProxy", true)!;
        Type proxyRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorageProxyRules", true)!;
        Type fastRandType = game.GetType("Cosmoteer.Ships.Ship", true)!.GetProperty("Rand", Any)!.PropertyType;
        Type trgType = game.GetType("Cosmoteer.Ships.Parts.Resources.TypedResourceGrid", true)!;
        Type trgRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.TypedResourceGridRules", true)!;
        Type trgTileType = trgType.GetNestedType("ResourceTile", Any)!;
        Type frgType = game.GetType("Cosmoteer.Ships.Parts.Resources.FlexResourceGrid", true)!;
        Type frgRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.FlexResourceGridRules", true)!;
        Type frgTileType = frgType.GetNestedType("ResourceTile", Any)!;
        Type nuggetType = game.GetType("Cosmoteer.Resources.Nugget", true)!;
        Type sinkIface = game.GetType("Cosmoteer.Ships.Resources.IResourceSink", true)!;
        Type jobType = game.GetType("Cosmoteer.Ships.Crew.Jobs.ResourceTransferJob", true)!;
        Type commandIdType = game.GetType("Cosmoteer.Ships.Commands.CommandID", true)!;

        FieldInfo partComponentsField = partType.GetField("_components", Any)!;
        FieldInfo trgGridField = trgType.GetField("_grid", Any)!;
        FieldInfo frgGridField = frgType.GetField("_grid", Any)!;

        static void SetGridCell(object grid, int x, int y, object value)
        {
            Type t = grid.GetType();
            int width = (int)t.GetField("_width", Any)!.GetValue(grid)!;
            ((Array)t.GetField("_array", Any)!.GetValue(grid)!).SetValue(value, y * width + x);
        }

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
        MethodInfo addAnticipatedSource = storageType.BaseType!.GetMethod("AddAnticipatedResourceSource", Any)!;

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
        object uraniumId = NewId("uranium");
        object bulletId = NewId("bullet");
        object nukeId = NewId("missile_part_nuke");
        object heId = NewId("missile_part_he");
        object thermalId = NewId("missile_part_thermal");
        int ironIdx = (int)indexOf.Invoke(null, new[] { ironId })!;
        int steelIdx = (int)indexOf.Invoke(null, new[] { steelId })!;
        int uraniumIdx = (int)indexOf.Invoke(null, new[] { uraniumId })!;
        int bulletIdx = (int)indexOf.Invoke(null, new[] { bulletId })!;
        int nukeIdx = (int)indexOf.Invoke(null, new[] { nukeId })!;
        int heIdx = (int)indexOf.Invoke(null, new[] { heId })!;
        int thermalIdx = (int)indexOf.Invoke(null, new[] { thermalId })!;
        Assert.True(ironIdx >= 0 && steelIdx >= 0 && ironIdx != steelIdx);
        Assert.True(uraniumIdx >= 0 && bulletIdx >= 0 && nukeIdx >= 0 && heIdx >= 0 && thermalIdx >= 0);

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
            foreach (object id in new[] { ironId, steelId, uraniumId, bulletId, nukeId, heId, thermalId })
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
                SetField(ship, "<Rand>k__BackingField", Activator.CreateInstance(fastRandType, new object[] { 1UL }));
                return ship;
            }

            object defaultPartRules = RuntimeHelpers.GetUninitializedObject(partRulesType);
            object MakePart(object ship)
            {
                object part = RuntimeHelpers.GetUninitializedObject(partType);
                SetField(part, "p_ship", ship);
                SetField(part, "<Rules>k__BackingField", defaultPartRules);
                partComponentsField.SetValue(part, Activator.CreateInstance(partComponentsField.FieldType));
                return part;
            }

            void AddComponent(object part, object component) => ((IList)partComponentsField.GetValue(part)!).Add(component);

            int nextSerialSeq = 1;
            string NextSerialId(string prefix) => $"{prefix}{nextSerialSeq++:D4}";

            object MakeConsumer(bool isOperational = true, bool allowNonOp = false, bool isConsumptionEnabled = true, bool isGridConsumer = false)
            {
                object cRules = RuntimeHelpers.GetUninitializedObject(isGridConsumer ? trgConsumerRulesType : consumerRulesType);
                SetField(cRules, "AllowNonOperationalMinPriorityDelivery", allowNonOp);
                object consumer = RuntimeHelpers.GetUninitializedObject(isGridConsumer ? trgConsumerType : consumerType);
                SetField(consumer, "<Rules>k__BackingField", cRules);
                SetField(consumer, "<IsOperational>k__BackingField", isOperational);
                SetField(consumer, "<IsConsumptionEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { isConsumptionEnabled }));
                return consumer;
            }

            object MakeTypedTile(
                object part,
                object resId,
                int initialResources,
                bool isConsumer,
                bool supplies,
                bool consumerOperational = true,
                bool consumerAllowNonOp = false,
                bool consumerEnabled = true,
                bool autoSupplyEnabled = true,
                object? suppliesToggle = null,
                bool useGridConsumer = true,
                string? serialId = null)
            {
                object trgRules = RuntimeHelpers.GetUninitializedObject(trgRulesType);
                SetField(trgRules, "<SerialID>k__BackingField", serialId ?? NextSerialId("Trg"));
                SetField(trgRules, "ResourceType", resId);
                SetField(trgRules, "SuppliesResources", supplies);
                SetField(trgRules, "ToggleOnResources", 1);

                object trg = RuntimeHelpers.GetUninitializedObject(trgType);
                SetField(trg, "<Part>k__BackingField", part);
                SetField(trg, "<Rules>k__BackingField", trgRules);
                SetField(trg, "<IsAutomaticSupplyEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { autoSupplyEnabled }));
                SetField(trg, "_suppliesResourcesToggle", suppliesToggle);
                SetField(trg, "_total", initialResources);
                if (isConsumer)
                {
                    SetField(trg, "<Consumer>k__BackingField", MakeConsumer(consumerOperational, consumerAllowNonOp, consumerEnabled, isGridConsumer: useGridConsumer));
                }

                object tile = RuntimeHelpers.GetUninitializedObject(trgTileType);
                SetField(tile, "<Grid>k__BackingField", trg);
                SetField(tile, "<Resources>k__BackingField", initialResources);

                object grid = Activator.CreateInstance(trgGridField.FieldType, 1, 1)!;
                SetGridCell(grid, 0, 0, tile);
                trgGridField.SetValue(trg, grid);
                AddComponent(part, trg);
                return tile;
            }

            object MakeStorage(
                object part,
                object resId,
                int initialResources,
                int maxResources,
                bool isConsumer,
                bool supplies,
                bool consumerOperational = true,
                bool consumerEnabled = true,
                bool autoSupplyEnabled = true,
                string? serialId = null)
            {
                object sRules = RuntimeHelpers.GetUninitializedObject(storageRulesType);
                SetField(sRules, "<SerialID>k__BackingField", serialId ?? NextSerialId("Storage"));
                SetField(sRules, "ResourceType", resId);
                SetField(sRules, "MaxResources", maxResources);
                SetField(sRules, "SuppliesResources", supplies);
                SetField(sRules, "ToggleOnResources", 1);

                object storage = RuntimeHelpers.GetUninitializedObject(storageType);
                SetField(storage, "<Part>k__BackingField", part);
                SetField(storage, "<Rules>k__BackingField", sRules);
                SetField(storage, "<Resources>k__BackingField", initialResources);
                SetField(storage, "<IsAutomaticSupplyEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { autoSupplyEnabled }));
                if (isConsumer)
                {
                    SetField(storage, "<Consumer>k__BackingField", MakeConsumer(consumerOperational, allowNonOp: false, consumerEnabled));
                }
                AddComponent(part, storage);
                return storage;
            }

            object MakeMultiStorage(
                object part,
                object resId,
                object[] innerStorages,
                bool isConsumer,
                bool supplies,
                string? serialId = null,
                bool consumerEnabled = true,
                bool autoSupplyEnabled = true,
                string addMode = "PrioritizeLeastEmptyCapacity",
                string removeMode = "PrioritizeMostEmptyCapacity",
                bool wireEvents = false)
            {
                object mRules = RuntimeHelpers.GetUninitializedObject(multiStorageRulesType);
                SetField(mRules, "<SerialID>k__BackingField", serialId ?? NextSerialId("Multi"));
                SetField(mRules, "ResourceType", resId);
                SetField(mRules, "SuppliesResources", supplies);
                SetField(mRules, "ToggleOnResources", 1);
                SetField(mRules, "LimitMaxResources", int.MaxValue);
                SetField(mRules, "AddMode", Enum.Parse(multiStorageModeType, addMode));
                SetField(mRules, "RemoveMode", Enum.Parse(multiStorageModeType, removeMode));

                object multi = RuntimeHelpers.GetUninitializedObject(multiStorageType);
                SetField(multi, "<Part>k__BackingField", part);
                SetField(multi, "<Rules>k__BackingField", mRules);
                SetField(multi, "<IsAutomaticSupplyEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { autoSupplyEnabled }));
                FieldInfo deltasField = multiStorageType.GetField("_cachedAnticipatedResourceDeltas", Any)!;
                deltasField.SetValue(multi, Activator.CreateInstance(deltasField.FieldType));
                FieldInfo storagesField = multiStorageType.GetField("_storages", Any)!;
                IList list = (IList)Activator.CreateInstance(storagesField.FieldType)!;
                EventInfo resChangedEv = storageType.BaseType!.GetEvent("ResourcesChanged", Any)!;
                MethodInfo onChildChanged = multiStorageType.GetMethod("OnStorageResourcesChanged", Any)!;
                Delegate? handler = wireEvents ? Delegate.CreateDelegate(resChangedEv.EventHandlerType!, multi, onChildChanged) : null;
                foreach (object s in innerStorages)
                {
                    list.Add(s);
                    if (wireEvents)
                    {
                        resChangedEv.AddEventHandler(s, handler);
                        addAnticipatedSource.Invoke(s, new[] { multi });
                    }
                }
                storagesField.SetValue(multi, list);
                if (isConsumer)
                {
                    SetField(multi, "<Consumer>k__BackingField", MakeConsumer(isOperational: true, allowNonOp: false, isConsumptionEnabled: consumerEnabled));
                }
                AddComponent(part, multi);
                return multi;
            }

            object MakeConverter(object part, object resId, object fromStorage, int fromQty, int toQty, bool isConsumer = false, bool supplies = false, string? serialId = null)
            {
                object cRules = RuntimeHelpers.GetUninitializedObject(converterRulesType);
                SetField(cRules, "<SerialID>k__BackingField", serialId ?? NextSerialId("Splitter"));
                SetField(cRules, "ResourceType", resId);
                SetField(cRules, "FromQuantity", fromQty);
                SetField(cRules, "ToQuantity", toQty);
                SetField(cRules, "SuppliesResources", supplies);
                SetField(cRules, "ToggleOnResources", 1);

                object conv = RuntimeHelpers.GetUninitializedObject(converterType);
                SetField(conv, "<Part>k__BackingField", part);
                SetField(conv, "<Rules>k__BackingField", cRules);
                SetField(conv, "_fromStorage", fromStorage);
                SetField(conv, "<IsAutomaticSupplyEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { true }));
                if (isConsumer)
                {
                    SetField(conv, "<Consumer>k__BackingField", MakeConsumer(isOperational: true, allowNonOp: false, isConsumptionEnabled: true));
                }
                addAnticipatedSource.Invoke(fromStorage, new[] { conv });
                AddComponent(part, conv);
                return conv;
            }

            object MakeToggle(bool isOn)
            {
                object toggle = RuntimeHelpers.GetUninitializedObject(storageType);
                SetField(toggle, "<IsToggleOn>k__BackingField", isOn);
                return toggle;
            }

            object MakeFlexGrid(object part, int width, int height, bool isOperational = true, string? serialId = null)
            {
                object frgRules = RuntimeHelpers.GetUninitializedObject(frgRulesType);
                SetField(frgRules, "<SerialID>k__BackingField", serialId ?? NextSerialId("Flex"));
                object frg = RuntimeHelpers.GetUninitializedObject(frgType);
                SetField(frg, "<Part>k__BackingField", part);
                SetField(frg, "<Rules>k__BackingField", frgRules);
                SetField(frg, "<IsOperational>k__BackingField", isOperational);
                FieldInfo totalsField = frgType.GetField("_totals", Any)!;
                totalsField.SetValue(frg, Activator.CreateInstance(totalsField.FieldType));
                frgGridField.SetValue(frg, Activator.CreateInstance(frgGridField.FieldType, width, height));
                AddComponent(part, frg);
                return frg;
            }

            object MakeFlexTile(object? rm, object frg, int x, int y, object? initialResId = null, int initialResources = 0)
            {
                object tile = RuntimeHelpers.GetUninitializedObject(frgTileType);
                SetField(tile, "<Grid>k__BackingField", frg);
                if (initialResources > 0 && initialResId != null)
                {
                    SetField(tile, "<Resources>k__BackingField", initialResources);
                    SetField(tile, "<ResourceType>k__BackingField", initialResId);
                }
                SetGridCell(frgGridField.GetValue(frg)!, x, y, tile);
                if (rm != null)
                {
                    registerSink.Invoke(rm, new[] { tile });
                    SetField(tile, "_isSinkRegistered", true);
                }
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

            // 2. Same-ship manual move (Source.Ship == Sink.Ship): 0-crew is bypassed (S4a), assigned crew stays reserved.
            object part2 = MakePart(shipA);
            object localSrc2 = MakeTypedTile(MakePart(shipA), ironId, MaxStack, isConsumer: false, supplies: true);
            object factoryTile2 = MakeTypedTile(part2, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile2 });
            object job2 = MakeManualJob(shipA, localSrc2, factoryTile2, ironId, requested: rem1, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSinkManualReservation(factoryTile2, ironId, rem1, job2);
            object room2 = partRoomCtor.Invoke(new[] { part2, shipA });
            Assert.True((bool)canAccept.Invoke(room2, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room2, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(factoryTile2));

            object part2b = MakePart(shipA);
            object factoryTile2b = MakeTypedTile(part2b, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile2b });
            object job2b = MakeManualJob(shipA, localSrc2, factoryTile2b, ironId, requested: rem1, anticipatedDelivery: rem1, anticipatedPickUp: rem1);
            SetSinkManualReservation(factoryTile2b, ironId, rem1, job2b);
            object room2b = partRoomCtor.Invoke(new[] { part2b, shipA });
            Assert.False((bool)canAccept.Invoke(room2b, new object[] { ironIdx })!);

            // 3. Cross-ship manual transfer with active crew (job.AnticipatedDelivery == remainingCap) stays reserved.
            object part3 = MakePart(shipA);
            object factoryTile3 = MakeTypedTile(part3, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile3 });
            object job3 = MakeManualJob(shipA, remoteSrc, factoryTile3, ironId, requested: rem1, anticipatedDelivery: rem1, anticipatedPickUp: rem1);
            SetSinkManualReservation(factoryTile3, ironId, rem1, job3);
            object room3 = partRoomCtor.Invoke(new[] { part3, shipA });
            Assert.False((bool)canAccept.Invoke(room3, new object[] { ironIdx })!);

            // 3b. Nugget (Source.Ship == null) manual transfer with 0 crew is bypassed (S3); active crew stays reserved.
            object nuggetSrc = RuntimeHelpers.GetUninitializedObject(nuggetType);
            object part3b = MakePart(shipA);
            object factoryTile3b = MakeTypedTile(part3b, ironId, initialResources: 1, isConsumer: true, supplies: false);
            registerSink.Invoke(rmA, new[] { factoryTile3b });
            object job3b = MakeManualJob(shipA, nuggetSrc, factoryTile3b, ironId, requested: rem1, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSinkManualReservation(factoryTile3b, ironId, rem1, job3b);
            object room3b = partRoomCtor.Invoke(new[] { part3b, shipA });
            Assert.True((bool)canAccept.Invoke(room3b, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room3b, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(factoryTile3b));

            // 4. Cargo bay with two empty FlexResourceGrid.ResourceTiles:
            // Tile A reserved by unassigned cross-ship manual transfer for iron (registered first with higher vanilla priority),
            // Tile B completely free. Put(steel) picks Tile B first, then falls back to Tile A once Tile B is full.
            object cargoPart = MakePart(shipA);
            object cargoGrid = MakeFlexGrid(cargoPart, width: 2, height: 1);
            object tileA = MakeFlexTile(rmA, cargoGrid, 0, 0);
            object tileB = MakeFlexTile(rmA, cargoGrid, 1, 0);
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

            // 5b. Same-ship manual pickup (Source.Ship == Sink.Ship): 0-crew is bypassed (S4a), active crew stays reserved.
            object srcPartB = MakePart(shipA);
            object srcTileB = MakeTypedTile(srcPartB, ironId, initialResources: 3, isConsumer: false, supplies: true);
            registerSource.Invoke(rmA, new[] { srcTileB });
            object localSinkB = MakeTypedTile(MakePart(shipA), ironId, initialResources: 0, isConsumer: true, supplies: false);
            object pickJobB = MakeManualJob(shipA, srcTileB, localSinkB, ironId, requested: 3, anticipatedDelivery: 0, anticipatedPickUp: 0);
            SetSourceManualReservation(srcTileB, shipA, 3, pickJobB);
            object srcRoomB = partRoomCtor.Invoke(new[] { srcPartB, shipA });
            Assert.Equal(ironIdx, (int)findSupply.Invoke(srcRoomB, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(srcRoomB, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(srcTileB));

            object srcPartB2 = MakePart(shipA);
            object srcTileB2 = MakeTypedTile(srcPartB2, ironId, initialResources: 3, isConsumer: false, supplies: true);
            registerSource.Invoke(rmA, new[] { srcTileB2 });
            object pickJobB2 = MakeManualJob(shipA, srcTileB2, localSinkB, ironId, requested: 3, anticipatedDelivery: 3, anticipatedPickUp: 3);
            SetSourceManualReservation(srcTileB2, shipA, 3, pickJobB2);
            object srcRoomB2 = partRoomCtor.Invoke(new[] { srcPartB2, shipA });
            Assert.Equal(-1, (int)findSupply.Invoke(srcRoomB2, new object?[] { -1, null })!);

            // 5c. Cross-ship manual pickup with active crew (job.AnticipatedPickUp == src.Resources) -> FindSupply returns -1.
            object srcPartC = MakePart(shipA);
            object srcTileC = MakeTypedTile(srcPartC, ironId, initialResources: 3, isConsumer: false, supplies: true);
            registerSource.Invoke(rmA, new[] { srcTileC });
            object pickJobC = MakeManualJob(shipB, srcTileC, remoteSink, ironId, requested: 3, anticipatedDelivery: 3, anticipatedPickUp: 3);
            SetSourceManualReservation(srcTileC, shipB, 3, pickJobC);
            object srcRoomC = partRoomCtor.Invoke(new[] { srcPartC, shipA });
            Assert.Equal(-1, (int)findSupply.Invoke(srcRoomC, new object?[] { -1, null })!);

            // 6. Physical port discovery on fresh ship with EMPTY rm._sinks and EMPTY rm._sources (S4b).
            object shipC = MakeShip(0);
            object rmC = shipType.GetProperty("Resources", Any)!.GetValue(shipC)!;
            IList rmCSinks = (IList)rmType.GetField("_sinks", Any)!.GetValue(rmC)!;
            IList rmCSources = (IList)rmType.GetField("_sources", Any)!.GetValue(rmC)!;
            Assert.Empty(rmCSinks);
            Assert.Empty(rmCSources);

            // 6a. TypedResourceGrid input with IsConsumptionEnabled == false, not in rm._sinks -> CanAccept & Put succeed.
            object part6a = MakePart(shipC);
            object tile6a = MakeTypedTile(part6a, ironId, initialResources: 1, isConsumer: true, supplies: false, consumerOperational: true, consumerEnabled: false);
            object room6a = partRoomCtor.Invoke(new[] { part6a, shipC });
            Assert.True((bool)canAccept.Invoke(room6a, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room6a, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(tile6a));

            // 6b. TypedResourceGrid output with IsAutomaticSupplyEnabled == false, not in rm._sources -> FindSupply & Take succeed.
            object part6b = MakePart(shipC);
            object tile6b = MakeTypedTile(part6b, ironId, initialResources: 3, isConsumer: false, supplies: true, autoSupplyEnabled: false);
            object room6b = partRoomCtor.Invoke(new[] { part6b, shipC });
            Assert.Equal(ironIdx, (int)findSupply.Invoke(room6b, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(room6b, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(tile6b));

            // 6c. TypedResourceGrid output with SuppliesResourcesToggle OFF -> FindSupply returns -1.
            object part6c = MakePart(shipC);
            MakeTypedTile(part6c, ironId, initialResources: 3, isConsumer: false, supplies: true, suppliesToggle: MakeToggle(isOn: false));
            object room6c = partRoomCtor.Invoke(new[] { part6c, shipC });
            Assert.Equal(-1, (int)findSupply.Invoke(room6c, new object?[] { -1, null })!);

            // 6d. TypedResourceGrid input with IsOperational == false && AllowNonOperationalMinPriorityDelivery == false -> CanAccept false;
            // with AllowNonOperationalMinPriorityDelivery == true -> CanAccept true.
            object part6d = MakePart(shipC);
            MakeTypedTile(part6d, ironId, initialResources: 1, isConsumer: true, supplies: false, consumerOperational: false, consumerAllowNonOp: false, consumerEnabled: false);
            object room6d = partRoomCtor.Invoke(new[] { part6d, shipC });
            Assert.False((bool)canAccept.Invoke(room6d, new object[] { ironIdx })!);

            object part6d2 = MakePart(shipC);
            MakeTypedTile(part6d2, ironId, initialResources: 1, isConsumer: true, supplies: false, consumerOperational: false, consumerAllowNonOp: true, consumerEnabled: false);
            object room6d2 = partRoomCtor.Invoke(new[] { part6d2, shipC });
            Assert.True((bool)canAccept.Invoke(room6d2, new object[] { ironIdx })!);

            // 6e. Direct ResourceStorage with crew toggles disabled and empty rm registries -> Put & Take succeed.
            object part6e = MakePart(shipC);
            object storage6e = MakeStorage(part6e, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: true, supplies: true, consumerEnabled: false, autoSupplyEnabled: false);
            object room6e = partRoomCtor.Invoke(new[] { part6e, shipC });
            Assert.True((bool)canAccept.Invoke(room6e, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room6e, new object[] { ironIdx })!);
            Assert.Equal(3, TileResources(storage6e));
            Assert.Equal(ironIdx, (int)findSupply.Invoke(room6e, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(room6e, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(storage6e));

            // 6f. FlexResourceGrid operational, empty rm._sinks / rm._sources -> Put & Take succeed; non-operational -> false / -1.
            Assert.Empty(rmCSinks);
            Assert.Empty(rmCSources);
            object part6fPut = MakePart(shipC);
            object grid6fPut = MakeFlexGrid(part6fPut, width: 1, height: 1, isOperational: true);
            object tile6fPut = MakeFlexTile(rm: null, grid6fPut, 0, 0);
            object room6fPut = partRoomCtor.Invoke(new[] { part6fPut, shipC });
            Assert.True((bool)canAccept.Invoke(room6fPut, new object[] { steelIdx })!);
            Assert.True((bool)put.Invoke(room6fPut, new object[] { steelIdx })!);
            Assert.Equal(1, TileResources(tile6fPut));

            object shipD = MakeShip(0);
            object rmD = shipType.GetProperty("Resources", Any)!.GetValue(shipD)!;
            Assert.Empty((IList)rmType.GetField("_sinks", Any)!.GetValue(rmD)!);
            Assert.Empty((IList)rmType.GetField("_sources", Any)!.GetValue(rmD)!);
            object part6fTake = MakePart(shipD);
            object grid6fTake = MakeFlexGrid(part6fTake, width: 1, height: 1, isOperational: true);
            object tile6fTake = MakeFlexTile(rm: null, grid6fTake, 0, 0, initialResId: steelId, initialResources: 2);
            object room6fTake = partRoomCtor.Invoke(new[] { part6fTake, shipD });
            Assert.Equal(steelIdx, (int)findSupply.Invoke(room6fTake, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(room6fTake, new object[] { steelIdx })!);
            Assert.Equal(1, TileResources(tile6fTake));

            object part6fOff = MakePart(shipD);
            object grid6fOff = MakeFlexGrid(part6fOff, width: 1, height: 1, isOperational: false);
            MakeFlexTile(rm: null, grid6fOff, 0, 0, initialResId: steelId, initialResources: 2);
            object room6fOff = partRoomCtor.Invoke(new[] { part6fOff, shipD });
            Assert.False((bool)canAccept.Invoke(room6fOff, new object[] { steelIdx })!);
            Assert.Equal(-1, (int)findSupply.Invoke(room6fOff, new object?[] { -1, null })!);

            // 6g. TypedResourceGrid with a plain ResourceConsumer (not TypedResourceGridConsumer) is NOT bypassed directly.
            object part6g = MakePart(shipD);
            object tile6g = MakeTypedTile(part6g, ironId, initialResources: 1, isConsumer: true, supplies: false, consumerOperational: true, consumerEnabled: false, useGridConsumer: false);
            object trg6g = trgTileType.GetProperty("Grid", Any)!.GetValue(tile6g)!;
            object room6g = partRoomCtor.Invoke(new[] { part6g, shipD });
            Assert.False((bool)canAccept.Invoke(room6g, new object[] { ironIdx })!);
            // When registered in rm._sinks with a full active reservation on the grid itself, tiles are still not bypassed.
            registerSink.Invoke(rmD, new[] { trg6g });
            object job6g = MakeManualJob(shipD, remoteSrc, trg6g, ironId, requested: rem1, anticipatedDelivery: rem1, anticipatedPickUp: rem1);
            SetSinkManualReservation(trg6g, ironId, rem1, job6g);
            Assert.False((bool)canAccept.Invoke(room6g, new object[] { ironIdx })!);

            // 6h. ResourceStorage backing a MultiResourceStorage is NOT taken or fed directly when the wrapper holds active reservations.
            object part6h = MakePart(shipD);
            object inner6h = MakeStorage(part6h, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: true, supplies: true, serialId: "InnerStorage");
            object multi6h = MakeMultiStorage(part6h, ironId, new[] { inner6h }, isConsumer: true, supplies: true, serialId: "MultiWrapper");
            registerSource.Invoke(rmD, new[] { multi6h });
            registerSink.Invoke(rmD, new[] { multi6h });
            object pickJob6h = MakeManualJob(shipB, multi6h, remoteSink, ironId, requested: 2, anticipatedDelivery: 2, anticipatedPickUp: 2);
            SetSourceManualReservation(multi6h, shipB, 2, pickJob6h);
            object delJob6h = MakeManualJob(shipD, remoteSrc, multi6h, ironId, requested: MaxStack - 2, anticipatedDelivery: MaxStack - 2, anticipatedPickUp: MaxStack - 2);
            SetSinkManualReservation(multi6h, ironId, MaxStack - 2, delJob6h);
            object room6h = partRoomCtor.Invoke(new[] { part6h, shipD });
            Assert.Equal(-1, (int)findSupply.Invoke(room6h, new object?[] { -1, null })!);
            Assert.False((bool)canAccept.Invoke(room6h, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(inner6h));

            // 6i. Reversing _part.Components order chooses the exact same source and sink deterministically by SerialID.
            object part6iFwd = MakePart(shipD);
            object fwdAlpha = MakeStorage(part6iFwd, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: true, supplies: true, serialId: "AlphaStorage");
            object fwdBeta = MakeStorage(part6iFwd, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: true, supplies: true, serialId: "BetaStorage");
            object room6iFwd = partRoomCtor.Invoke(new[] { part6iFwd, shipD });
            Assert.True((bool)take.Invoke(room6iFwd, new object[] { ironIdx })!);
            Assert.Equal(1, TileResources(fwdAlpha));
            Assert.Equal(2, TileResources(fwdBeta));
            SetField(fwdAlpha, "<Resources>k__BackingField", 2);
            Assert.True((bool)put.Invoke(room6iFwd, new object[] { ironIdx })!);
            Assert.Equal(3, TileResources(fwdAlpha));
            Assert.Equal(2, TileResources(fwdBeta));

            object part6iRev = MakePart(shipD);
            object revBeta = MakeStorage(part6iRev, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: true, supplies: true, serialId: "BetaStorage");
            object revAlpha = MakeStorage(part6iRev, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: true, supplies: true, serialId: "AlphaStorage");
            object room6iRev = partRoomCtor.Invoke(new[] { part6iRev, shipD });
            Assert.True((bool)take.Invoke(room6iRev, new object[] { ironIdx })!);
            Assert.Equal(1, TileResources(revAlpha));
            Assert.Equal(2, TileResources(revBeta));
            SetField(revAlpha, "<Resources>k__BackingField", 2);
            Assert.True((bool)put.Invoke(room6iRev, new object[] { ironIdx })!);
            Assert.Equal(3, TileResources(revAlpha));
            Assert.Equal(2, TileResources(revBeta));

            // 6j. cannon_large pattern: TypedResourceGrid.ResourceTile whose Grid is wrapped in MultiResourceStorage
            // (and registered in rm._sinks) is NOT dropped by fallback; same for a ResourceTile without TypedResourceGridConsumer;
            // while an unwrapped non-operational TypedResourceGrid is NOT re-admitted by fallback.
            object part6j = MakePart(shipD);
            object tile6j = MakeTypedTile(part6j, ironId, initialResources: 1, isConsumer: true, supplies: false, serialId: "AmmoStorage");
            object trg6j = trgTileType.GetProperty("Grid", Any)!.GetValue(tile6j)!;
            object multi6j = MakeMultiStorage(part6j, ironId, new[] { trg6j }, isConsumer: false, supplies: false, serialId: "AmmoPrereq");
            addAnticipatedSource.Invoke(trg6j, new[] { multi6j });
            registerSink.Invoke(rmD, new[] { tile6j });
            object room6j = partRoomCtor.Invoke(new[] { part6j, shipD });
            Assert.True((bool)canAccept.Invoke(room6j, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room6j, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(tile6j));

            object part6jNoConsumer = MakePart(shipD);
            object tile6jNoConsumer = MakeTypedTile(part6jNoConsumer, ironId, initialResources: 1, isConsumer: false, supplies: false, serialId: "NoConsumerGrid");
            registerSink.Invoke(rmD, new[] { tile6jNoConsumer });
            object room6jNoConsumer = partRoomCtor.Invoke(new[] { part6jNoConsumer, shipD });
            Assert.True((bool)canAccept.Invoke(room6jNoConsumer, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(room6jNoConsumer, new object[] { ironIdx })!);
            Assert.Equal(2, TileResources(tile6jNoConsumer));

            object part6jNonOp = MakePart(shipD);
            object tile6jNonOp = MakeTypedTile(part6jNonOp, ironId, initialResources: 1, isConsumer: true, supplies: false, consumerOperational: false, consumerAllowNonOp: false, serialId: "NonOpGrid");
            registerSink.Invoke(rmD, new[] { tile6jNonOp });
            object room6jNonOp = partRoomCtor.Invoke(new[] { part6jNonOp, shipD });
            Assert.False((bool)canAccept.Invoke(room6jNonOp, new object[] { ironIdx })!);

            // 6k. Cross-part ResourceStorageProxy attached via AddAnticipatedResourceSource:
            // PartRoom on the backing part must treat the backing ResourceStorage as wrapped and NOT bypass the proxy's reservation.
            object part6kBacking = MakePart(shipD);
            object backing6k = MakeStorage(part6kBacking, ironId, initialResources: 2, maxResources: MaxStack, isConsumer: false, supplies: true, serialId: "BackingStorage");
            object part6kProxy = MakePart(shipD);
            object pRules6k = RuntimeHelpers.GetUninitializedObject(proxyRulesType);
            SetField(pRules6k, "<SerialID>k__BackingField", "CrossPartProxy");
            SetField(pRules6k, "ResourceType", ironId);
            SetField(pRules6k, "SuppliesResources", true);
            SetField(pRules6k, "ToggleOnResources", 1);
            SetField(pRules6k, "QuantityScale", 1f);
            SetField(pRules6k, "LimitMaxResources", int.MaxValue);
            object proxy6k = RuntimeHelpers.GetUninitializedObject(proxyType);
            SetField(proxy6k, "<Part>k__BackingField", part6kProxy);
            SetField(proxy6k, "<Rules>k__BackingField", pRules6k);
            SetField(proxy6k, "<IsAutomaticSupplyEnabled>k__BackingField", Activator.CreateInstance(mpBoolType, new object[] { true }));
            SetField(proxy6k, "_resources", 2);
            SetField(proxy6k, "_maxResources", MaxStack);
            AddComponent(part6kProxy, proxy6k);
            addAnticipatedSource.Invoke(backing6k, new[] { proxy6k });
            registerSource.Invoke(rmD, new[] { proxy6k });
            object pickJob6k = MakeManualJob(shipB, proxy6k, remoteSink, ironId, requested: 2, anticipatedDelivery: 2, anticipatedPickUp: 2);
            SetSourceManualReservation(proxy6k, shipB, 2, pickJob6k);
            object room6kBacking = partRoomCtor.Invoke(new[] { part6kBacking, shipD });
            Assert.Equal(-1, (int)findSupply.Invoke(room6kBacking, new object?[] { -1, null })!);
            Assert.Equal(2, TileResources(backing6k));
            object room6kProxy = partRoomCtor.Invoke(new[] { part6kProxy, shipD });
            Assert.Equal(-1, (int)findSupply.Invoke(room6kProxy, new object?[] { -1, null })!);

            // 6l. Bug #1: factory_nuke (InlineResourceConverter splitters on IronStorage/UraniumStorage + MissileStorage output)
            // + missile_launcher Nuke mode (12 missile_part_nuke) with crew intake/supply OFF and empty rm registries.
            object shipE = MakeShip(0);
            object rmE = shipType.GetProperty("Resources", Any)!.GetValue(shipE)!;
            Assert.Empty((IList)rmType.GetField("_sinks", Any)!.GetValue(rmE)!);
            Assert.Empty((IList)rmType.GetField("_sources", Any)!.GetValue(rmE)!);

            object factoryNuke = MakePart(shipE);
            object ironInTile = MakeTypedTile(factoryNuke, ironId, initialResources: 0, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "IronStorage");
            object ironInGrid = trgTileType.GetProperty("Grid", Any)!.GetValue(ironInTile)!;
            MakeConverter(factoryNuke, ironId, ironInGrid, fromQty: 1, toQty: 20, serialId: "IronSplitter");
            object uraniumInTile = MakeTypedTile(factoryNuke, uraniumId, initialResources: 0, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "UraniumStorage");
            object uraniumInGrid = trgTileType.GetProperty("Grid", Any)!.GetValue(uraniumInTile)!;
            MakeConverter(factoryNuke, uraniumId, uraniumInGrid, fromQty: 1, toQty: 50, serialId: "UraniumSplitter");
            object nukeOutTile = MakeTypedTile(factoryNuke, nukeId, initialResources: 2, isConsumer: false, supplies: true, autoSupplyEnabled: false, serialId: "MissileStorage");
            object factoryNukeRoom = partRoomCtor.Invoke(new[] { factoryNuke, shipE });
            Assert.True((bool)canAccept.Invoke(factoryNukeRoom, new object[] { ironIdx })!);
            Assert.True((bool)put.Invoke(factoryNukeRoom, new object[] { ironIdx })!);
            Assert.Equal(1, TileResources(ironInTile));
            Assert.True((bool)canAccept.Invoke(factoryNukeRoom, new object[] { uraniumIdx })!);
            Assert.True((bool)put.Invoke(factoryNukeRoom, new object[] { uraniumIdx })!);
            Assert.Equal(1, TileResources(uraniumInTile));
            Assert.Equal(nukeIdx, (int)findSupply.Invoke(factoryNukeRoom, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(factoryNukeRoom, new object[] { nukeIdx })!);
            Assert.Equal(1, TileResources(nukeOutTile));

            object nukeLauncher = MakePart(shipE);
            object nukeStorage = MakeStorage(nukeLauncher, nukeId, initialResources: 0, maxResources: 12, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "MissileStorage");
            object nukeLauncherRoom = partRoomCtor.Invoke(new[] { nukeLauncher, shipE });
            for (int n = 1; n <= 12; n++)
            {
                Assert.True((bool)canAccept.Invoke(nukeLauncherRoom, new object[] { nukeIdx })!);
                Assert.True((bool)put.Invoke(nukeLauncherRoom, new object[] { nukeIdx })!);
                Assert.Equal(n, TileResources(nukeStorage));
            }
            Assert.False((bool)canAccept.Invoke(nukeLauncherRoom, new object[] { nukeIdx })!);

            // Modded InlineResourceConverter that owns a Consumer still suppresses its inner storage as a sink (role-aware).
            object moddedConvPart = MakePart(shipE);
            object moddedInnerTile = MakeTypedTile(moddedConvPart, ironId, initialResources: 1, isConsumer: true, supplies: true, consumerEnabled: false, autoSupplyEnabled: false, serialId: "ModdedInner");
            object moddedInnerGrid = trgTileType.GetProperty("Grid", Any)!.GetValue(moddedInnerTile)!;
            MakeConverter(moddedConvPart, ironId, moddedInnerGrid, fromQty: 1, toQty: 2, isConsumer: true, supplies: false, serialId: "ModdedConsumerConv");
            object moddedConvRoom = partRoomCtor.Invoke(new[] { moddedConvPart, shipE });
            Assert.False((bool)canAccept.Invoke(moddedConvRoom, new object[] { ironIdx })!);
            Assert.Equal(ironIdx, (int)findSupply.Invoke(moddedConvRoom, new object?[] { -1, null })!);

            // 6m. Bug #2: missile_launcher HE (3x4=12) & Thermal (2x5=10) MultiResourceStorage CombinedMissileStorage:
            // delivery works with IsConsumptionEnabled = false and empty rm._sinks, updates actual child storages,
            // and last-slot manual reservation blocks when assigned but allows when unassigned.
            void VerifyMultiLauncher(object resId, int resIdx, int childCount, int childMax)
            {
                object part = MakePart(shipE);
                object[] children = new object[childCount];
                for (int c = 0; c < childCount; c++)
                {
                    children[c] = MakeStorage(part, resId, initialResources: 0, maxResources: childMax, isConsumer: false, supplies: false, serialId: $"MissileStorage{(char)('A' + c)}");
                }
                object combined = MakeMultiStorage(part, resId, children, isConsumer: true, supplies: false, serialId: "CombinedMissileStorage", consumerEnabled: false, wireEvents: true);
                object room = partRoomCtor.Invoke(new[] { part, shipE });
                int totalCap = childCount * childMax;
                for (int delivered = 1; delivered <= totalCap - 1; delivered++)
                {
                    Assert.True((bool)canAccept.Invoke(room, new object[] { resIdx })!);
                    Assert.True((bool)put.Invoke(room, new object[] { resIdx })!);
                    Assert.Equal(delivered, TileResources(combined));
                    Assert.Equal(delivered, children.Sum(TileResources));
                }

                // Last slot reserved by assigned manual delivery -> blocked.
                object assignedJob = MakeManualJob(shipE, remoteSrc, combined, resId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
                SetSinkManualReservation(combined, resId, 1, assignedJob);
                Assert.False((bool)canAccept.Invoke(room, new object[] { resIdx })!);

                // Last slot reserved by unassigned manual delivery (0 crew) -> allowed, fills actual child storage.
                object unassignedJob = MakeManualJob(shipE, remoteSrc, combined, resId, requested: 1, anticipatedDelivery: 0, anticipatedPickUp: 0);
                SetSinkManualReservation(combined, resId, 1, unassignedJob);
                Assert.True((bool)canAccept.Invoke(room, new object[] { resIdx })!);
                Assert.True((bool)put.Invoke(room, new object[] { resIdx })!);
                Assert.Equal(totalCap, TileResources(combined));
                Assert.Equal(totalCap, children.Sum(TileResources));
                Assert.False((bool)canAccept.Invoke(room, new object[] { resIdx })!);
            }
            VerifyMultiLauncher(heId, heIdx, childCount: 3, childMax: 4);
            VerifyMultiLauncher(thermalId, thermalIdx, childCount: 2, childMax: 5);

            // MultiResourceStorage source with IsAutomaticSupplyEnabled = false and empty rm._sources -> FindSupply & Take decrement child storage.
            object multiSrcPart = MakePart(shipE);
            object multiSrcChild = MakeStorage(multiSrcPart, heId, initialResources: 3, maxResources: 4, isConsumer: false, supplies: false, serialId: "InnerHe");
            object multiSrc = MakeMultiStorage(multiSrcPart, heId, new[] { multiSrcChild }, isConsumer: false, supplies: true, serialId: "CombinedHeOut", autoSupplyEnabled: false, wireEvents: true);
            object multiSrcRoom = partRoomCtor.Invoke(new[] { multiSrcPart, shipE });
            Assert.Equal(heIdx, (int)findSupply.Invoke(multiSrcRoom, new object?[] { -1, null })!);
            Assert.True((bool)take.Invoke(multiSrcRoom, new object[] { heIdx })!);
            Assert.Equal(2, TileResources(multiSrcChild));
            Assert.Equal(2, TileResources(multiSrc));

            // 6n. Bug #2: consumer-less MultiResourceStorage wrappers (cannon_large AmmoPrereq, chaingun CombinedAmmoStorage + BulletSplitterLeft)
            // with IsConsumptionEnabled = false and empty rm._sinks still deliver to the real backing storage.
            object cannonLarge = MakePart(shipE);
            object loadedAmmo = MakeStorage(cannonLarge, bulletId, initialResources: 0, maxResources: 4, isConsumer: false, supplies: false, serialId: "LoadedAmmo");
            object ammoTile = MakeTypedTile(cannonLarge, bulletId, initialResources: 0, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "AmmoStorage");
            object ammoGrid = trgTileType.GetProperty("Grid", Any)!.GetValue(ammoTile)!;
            MakeMultiStorage(cannonLarge, bulletId, new[] { loadedAmmo, ammoGrid }, isConsumer: false, supplies: false, serialId: "AmmoPrereq", wireEvents: true);
            object cannonLargeRoom = partRoomCtor.Invoke(new[] { cannonLarge, shipE });
            Assert.True((bool)canAccept.Invoke(cannonLargeRoom, new object[] { bulletIdx })!);
            Assert.True((bool)put.Invoke(cannonLargeRoom, new object[] { bulletIdx })!);
            Assert.Equal(1, TileResources(ammoTile));

            object chaingun = MakePart(shipE);
            object ammoLeft = MakeStorage(chaingun, bulletId, initialResources: 0, maxResources: 6, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "AmmoStorageLeft");
            object ammoRight = MakeStorage(chaingun, bulletId, initialResources: 0, maxResources: 6, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "AmmoStorageRight");
            MakeMultiStorage(chaingun, bulletId, new[] { ammoLeft, ammoRight }, isConsumer: false, supplies: false, serialId: "CombinedAmmoStorage", wireEvents: true);
            MakeConverter(chaingun, bulletId, ammoLeft, fromQty: 1, toQty: 4, serialId: "BulletSplitterLeft");
            MakeConverter(chaingun, bulletId, ammoRight, fromQty: 1, toQty: 4, serialId: "BulletSplitterRight");
            object chaingunRoom = partRoomCtor.Invoke(new[] { chaingun, shipE });
            Assert.True((bool)canAccept.Invoke(chaingunRoom, new object[] { bulletIdx })!);
            Assert.True((bool)put.Invoke(chaingunRoom, new object[] { bulletIdx })!);
            Assert.Equal(1, TileResources(ammoLeft));
            Assert.Equal(0, TileResources(ammoRight));

            // 6o. MultiResourceStorage overlap guard: when aggregate AND child both act as endpoints in the same role,
            // the direct path does NOT go through MultiResourceStorage and bypass the child's active reservation.
            object shipF = MakeShip(0);
            object rmF = shipType.GetProperty("Resources", Any)!.GetValue(shipF)!;

            // Sink overlap: child has its own consumer holding an active reservation on the sole remaining slot;
            // aggregate also has Consumer != null (IsConsumptionEnabled = false, not in rmF._sinks).
            object sinkOverlapPart = MakePart(shipF);
            object sinkChild = MakeStorage(sinkOverlapPart, ironId, initialResources: MaxStack - 1, maxResources: MaxStack, isConsumer: true, supplies: false, serialId: "OverlapSinkChild");
            MakeMultiStorage(sinkOverlapPart, ironId, new[] { sinkChild }, isConsumer: true, supplies: false, serialId: "OverlapSinkMulti", consumerEnabled: false, wireEvents: true);
            registerSink.Invoke(rmF, new[] { sinkChild });
            object sinkOverlapJob = MakeManualJob(shipF, remoteSrc, sinkChild, ironId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
            SetSinkManualReservation(sinkChild, ironId, 1, sinkOverlapJob);
            object sinkOverlapRoom = partRoomCtor.Invoke(new[] { sinkOverlapPart, shipF });
            Assert.False((bool)canAccept.Invoke(sinkOverlapRoom, new object[] { ironIdx })!);
            Assert.False((bool)put.Invoke(sinkOverlapRoom, new object[] { ironIdx })!);
            Assert.Equal(MaxStack - 1, TileResources(sinkChild));

            // Source overlap: child supplies resources with an active pickup reservation on its sole unit;
            // aggregate also has SuppliesResources = true (IsAutomaticSupplyEnabled = false, not in rmF._sources).
            object srcOverlapPart = MakePart(shipF);
            object srcChild = MakeStorage(srcOverlapPart, ironId, initialResources: 1, maxResources: MaxStack, isConsumer: false, supplies: true, serialId: "OverlapSrcChild");
            MakeMultiStorage(srcOverlapPart, ironId, new[] { srcChild }, isConsumer: false, supplies: true, serialId: "OverlapSrcMulti", autoSupplyEnabled: false, wireEvents: true);
            registerSource.Invoke(rmF, new[] { srcChild });
            object srcOverlapJob = MakeManualJob(shipB, srcChild, remoteSink, ironId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
            SetSourceManualReservation(srcChild, shipB, 1, srcOverlapJob);
            object srcOverlapRoom = partRoomCtor.Invoke(new[] { srcOverlapPart, shipF });
            Assert.Equal(-1, (int)findSupply.Invoke(srcOverlapRoom, new object?[] { -1, null })!);
            Assert.False((bool)take.Invoke(srcOverlapRoom, new object[] { ironIdx })!);
            Assert.Equal(1, TileResources(srcChild));

            // MultiResourceStorage over a passive InlineResourceConverter hiding a reserved child ResourceStorage:
            // aggregate is rejected from direct path because its child is not a plain leaf storage.
            object convWrapPart = MakePart(shipF);
            object convLeaf = MakeStorage(convWrapPart, ironId, initialResources: MaxStack - 1, maxResources: MaxStack, isConsumer: true, supplies: false, serialId: "ConvLeaf");
            object passiveConv = MakeConverter(convWrapPart, ironId, convLeaf, fromQty: 1, toQty: 1, isConsumer: false, supplies: false, serialId: "PassiveConv");
            MakeMultiStorage(convWrapPart, ironId, new[] { passiveConv }, isConsumer: true, supplies: false, serialId: "MultiOverConv", consumerEnabled: false, wireEvents: true);
            registerSink.Invoke(rmF, new[] { convLeaf });
            object convWrapJob = MakeManualJob(shipF, remoteSrc, convLeaf, ironId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
            SetSinkManualReservation(convLeaf, ironId, 1, convWrapJob);
            object convWrapRoom = partRoomCtor.Invoke(new[] { convWrapPart, shipF });
            Assert.False((bool)canAccept.Invoke(convWrapRoom, new object[] { ironIdx })!);
            Assert.False((bool)put.Invoke(convWrapRoom, new object[] { ironIdx })!);
            Assert.Equal(MaxStack - 1, TileResources(convLeaf));

            // Two MultiResourceStorage aggregates sharing the same child ResourceStorage:
            // first holds an active reservation in rmF._sinks, second has IsConsumptionEnabled = false -> Put does not steal the slot.
            object sharedMultiPart = MakePart(shipF);
            object sharedLeaf = MakeStorage(sharedMultiPart, ironId, initialResources: MaxStack - 1, maxResources: MaxStack, isConsumer: false, supplies: false, serialId: "SharedLeaf");
            object sharedMultiA = MakeMultiStorage(sharedMultiPart, ironId, new[] { sharedLeaf }, isConsumer: true, supplies: false, serialId: "SharedMultiA", consumerEnabled: true, wireEvents: true);
            MakeMultiStorage(sharedMultiPart, ironId, new[] { sharedLeaf }, isConsumer: true, supplies: false, serialId: "SharedMultiB", consumerEnabled: false, wireEvents: true);
            registerSink.Invoke(rmF, new[] { sharedMultiA });
            object sharedMultiJob = MakeManualJob(shipF, remoteSrc, sharedMultiA, ironId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
            SetSinkManualReservation(sharedMultiA, ironId, 1, sharedMultiJob);
            object sharedMultiRoom = partRoomCtor.Invoke(new[] { sharedMultiPart, shipF });
            Assert.False((bool)canAccept.Invoke(sharedMultiRoom, new object[] { ironIdx })!);
            Assert.False((bool)put.Invoke(sharedMultiRoom, new object[] { ironIdx })!);
            Assert.Equal(MaxStack - 1, TileResources(sharedLeaf));

            // Transitive wrapper chain: ResourceStorage (Consumer != null, IsConsumptionEnabled = false) -> passive MultiResourceStorage
            // -> active MultiResourceStorage holding an active reservation on the sole free slot in rmF._sinks -> leaf must NOT steal the slot.
            object chainPart = MakePart(shipF);
            object chainLeaf = MakeStorage(chainPart, ironId, initialResources: MaxStack - 1, maxResources: MaxStack, isConsumer: true, supplies: false, consumerEnabled: false, serialId: "ChainLeaf");
            object chainMid = MakeMultiStorage(chainPart, ironId, new[] { chainLeaf }, isConsumer: false, supplies: false, serialId: "ChainMid", wireEvents: true);
            object chainOuter = MakeMultiStorage(chainPart, ironId, new[] { chainMid }, isConsumer: true, supplies: false, serialId: "ChainOuter", consumerEnabled: true, wireEvents: true);
            registerSink.Invoke(rmF, new[] { chainOuter });
            object chainJob = MakeManualJob(shipF, remoteSrc, chainOuter, ironId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
            SetSinkManualReservation(chainOuter, ironId, 1, chainJob);
            object chainRoom = partRoomCtor.Invoke(new[] { chainPart, shipF });
            Assert.False((bool)canAccept.Invoke(chainRoom, new object[] { ironIdx })!);
            Assert.False((bool)put.Invoke(chainRoom, new object[] { ironIdx })!);
            Assert.Equal(MaxStack - 1, TileResources(chainLeaf));

            // Second MultiResourceStorage (IsConsumptionEnabled = false) sharing the leaf of a transitive chain
            // (leaf -> passive MultiResourceStorage -> active MultiResourceStorage holding a reservation in rmF._sinks) -> must NOT steal the slot.
            object siblingChainPart = MakePart(shipF);
            object siblingLeaf = MakeStorage(siblingChainPart, ironId, initialResources: MaxStack - 1, maxResources: MaxStack, isConsumer: false, supplies: false, serialId: "SiblingChainLeaf");
            object siblingMid = MakeMultiStorage(siblingChainPart, ironId, new[] { siblingLeaf }, isConsumer: false, supplies: false, serialId: "SiblingChainMid", wireEvents: true);
            object siblingOuter = MakeMultiStorage(siblingChainPart, ironId, new[] { siblingMid }, isConsumer: true, supplies: false, serialId: "SiblingChainOuter", consumerEnabled: true, wireEvents: true);
            MakeMultiStorage(siblingChainPart, ironId, new[] { siblingLeaf }, isConsumer: true, supplies: false, serialId: "SiblingDirectMulti", consumerEnabled: false, wireEvents: true);
            registerSink.Invoke(rmF, new[] { siblingOuter });
            object siblingChainJob = MakeManualJob(shipF, remoteSrc, siblingOuter, ironId, requested: 1, anticipatedDelivery: 1, anticipatedPickUp: 1);
            SetSinkManualReservation(siblingOuter, ironId, 1, siblingChainJob);
            object siblingChainRoom = partRoomCtor.Invoke(new[] { siblingChainPart, shipF });
            Assert.False((bool)canAccept.Invoke(siblingChainRoom, new object[] { ironIdx })!);
            Assert.False((bool)put.Invoke(siblingChainRoom, new object[] { ironIdx })!);
            Assert.Equal(MaxStack - 1, TileResources(siblingLeaf));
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
    public void FilterUiLivePrefixReflectsPausedNeighbourModeSwitch()
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        Assembly mod = Env.Mod();
        Type filterUiType = mod.GetType("CrewlessLogistics.Belts.FilterUi", true)!;
        Type beltManagerType = mod.GetType("CrewlessLogistics.Belts.BeltManager", true)!;
        Type beltStateType = mod.GetType("CrewlessLogistics.Belts.BeltState", true)!;
        Type beltTypesType = mod.GetType("CrewlessLogistics.Belts.BeltTypes", true)!;
        Type partRoomType = mod.GetType("CrewlessLogistics.Belts.PartRoom", true)!;
        Type partFlowProbeType = mod.GetType("CrewlessLogistics.Belts.PartFlowProbe", true)!;
        Type loaderType = partFlowProbeType.GetNestedType("Loader", Any)!;

        Assembly game = partRoomType.GetConstructors(Any)[0].GetParameters()[0].ParameterType.Assembly;
        Type simRootType = game.GetType("Cosmoteer.Simulation.SimRoot", true)!;
        Type gameRootType = game.GetType("Cosmoteer.Game.GameRoot", true)!;
        Type playerInputType = game.GetType("Cosmoteer.Simulation.PlayerInputHandler", true)!;
        Type shipType = game.GetType("Cosmoteer.Ships.Ship", true)!;
        Type partsManagerType = game.GetType("Cosmoteer.Ships.Parts.PartsManager", true)!;
        Type partType = game.GetType("Cosmoteer.Ships.Parts.Part", true)!;
        Type partRulesType = game.GetType("Cosmoteer.Ships.Parts.PartRules", true)!;
        Type uiToggleType = game.GetType("Cosmoteer.Ships.Parts.UI.PartUIToggle", true)!;
        Type uiToggleRulesType = game.GetType("Cosmoteer.Ships.Parts.UI.PartUIToggleRules", true)!;
        Type toggleGuiRulesType = game.GetType("Cosmoteer.Game.PartToggleGuiRules", true)!;
        Type popoutButtonType = game.GetType("Cosmoteer.Game.Gui.PartPopoutToggleButton", true)!;
        Type idOfPartRulesType = game.GetType("Cosmoteer.Data.ID`1", true)!.MakeGenericType(partRulesType);
        Type idOfToggleGuiType = game.GetType("Cosmoteer.Data.ID`1", true)!.MakeGenericType(toggleGuiRulesType);
        Type idOfResourceType = game.GetType("Cosmoteer.Data.ID`1", true)!.MakeGenericType(game.GetType("Cosmoteer.Resources.ResourceRules", true)!);
        Type intVec2Type = partRulesType.GetField("Size", Any)!.FieldType;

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

        MethodInfo indexOf = partRoomType.GetMethod("IndexOf", Any)!;
        MethodInfo modeOf = beltTypesType.GetMethod("ModeOf", Any)!;
        int heIdx = (int)indexOf.Invoke(null, new[] { Activator.CreateInstance(idOfResourceType, "missile_part_he")! })!;
        int nukeIdx = (int)indexOf.Invoke(null, new[] { Activator.CreateInstance(idOfResourceType, "missile_part_nuke")! })!;
        int heMode = (int)modeOf.Invoke(null, new object[] { heIdx })!;
        int nukeMode = (int)modeOf.Invoke(null, new object[] { nukeIdx })!;
        BigInteger heMask = BigInteger.One << heIdx;
        BigInteger nukeMask = BigInteger.One << nukeIdx;

        // Real vanilla missile_launcher rules (missile_type 0=HE, 2=Nuke) loaded via PartFlowProbe.Loader.
        object loader = Activator.CreateInstance(loaderType, Env.GameRoot)!;
        object missileRules = loaderType.GetMethod("Part", Any)!.Invoke(loader, new object[] { "missile_launcher" })!;
        SetField(missileRules, "ID", Activator.CreateInstance(idOfPartRulesType, "cosmoteer.missile_launcher"));
        SetField(missileRules, "Size", Activator.CreateInstance(intVec2Type, 2, 4));

        object connRules = RuntimeHelpers.GetUninitializedObject(partRulesType);
        SetField(connRules, "ID", Activator.CreateInstance(idOfPartRulesType, (string)beltStateType.GetField("ConnectorId", Any)!.GetValue(null)!));
        SetField(connRules, "Size", Activator.CreateInstance(intVec2Type, 1, 1));

        object sim = RuntimeHelpers.GetUninitializedObject(simRootType);
        SetField(sim, "<Tick>k__BackingField", 1);
        Type shipsMgrType = simRootType.GetProperty("Ships", Any)!.PropertyType;
        object shipsMgr = RuntimeHelpers.GetUninitializedObject(shipsMgrType);
        FieldInfo shipsListField = shipsMgrType.GetField("_ships", Any)!;
        shipsListField.SetValue(shipsMgr, Activator.CreateInstance(shipsListField.FieldType));
        SetField(sim, "<Ships>k__BackingField", shipsMgr);
        object gameRoot = RuntimeHelpers.GetUninitializedObject(gameRootType);
        SetField(gameRoot, "<Sim>k__BackingField", sim);
        object playerInput = RuntimeHelpers.GetUninitializedObject(playerInputType);
        FieldInfo selectedPartsField = playerInputType.GetField("_selectedParts", Any)!;
        FieldInfo selectedShipsField = playerInputType.GetField("_selectedShips", Any)!;
        IDictionary selectedParts = (IDictionary)Activator.CreateInstance(selectedPartsField.FieldType)!;
        IDictionary selectedShips = (IDictionary)Activator.CreateInstance(selectedShipsField.FieldType)!;
        selectedPartsField.SetValue(playerInput, selectedParts);
        selectedShipsField.SetValue(playerInput, selectedShips);
        SetField(sim, "<PlayerInput>k__BackingField", playerInput);

        object ship = RuntimeHelpers.GetUninitializedObject(shipType);
        SetField(ship, "_root", sim);
        object partsMgr = RuntimeHelpers.GetUninitializedObject(partsManagerType);
        FieldInfo orderedPartsField = partsManagerType.BaseType!.GetField("_orderedParts", Any)!;
        FieldInfo partsByCellField = partsManagerType.BaseType!.GetField("_partsByCell", Any)!;
        IList orderedParts = (IList)Activator.CreateInstance(orderedPartsField.FieldType)!;
        IDictionary partsByCell = (IDictionary)Activator.CreateInstance(partsByCellField.FieldType)!;
        orderedPartsField.SetValue(partsMgr, orderedParts);
        partsByCellField.SetValue(partsMgr, partsByCell);
        SetField(ship, "<Parts>k__BackingField", partsMgr);

        object MakeLivePart(object rules, int x, int y, int w, int h)
        {
            object part = RuntimeHelpers.GetUninitializedObject(partType);
            SetField(part, "p_ship", ship);
            SetField(part, "<Rules>k__BackingField", rules);
            SetField(part, "<Location>k__BackingField", Activator.CreateInstance(intVec2Type, x, y));
            orderedParts.Add(part);
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    partsByCell[Activator.CreateInstance(intVec2Type, x + dx, y + dy)!] = part;
                }
            }
            return part;
        }

        // Connector at (0, 4) facing Up (0, -1) points directly into missile_launcher at (0, 0)..(1, 3).
        object missilePart = MakeLivePart(missileRules, 0, 0, 2, 4);
        object connPart = MakeLivePart(connRules, 0, 4, 1, 1);

        object uiTogglesTable = uiToggleType.GetField("s_partUIToggles", Any)!.GetValue(null)!;
        MethodInfo togglesAddOrUpdate = uiTogglesTable.GetType().GetMethod("AddOrUpdate", Any)!;
        MethodInfo togglesRemove = uiTogglesTable.GetType().GetMethod("Remove", new[] { partType })!;
        Type toggleMapType = uiTogglesTable.GetType().GetGenericArguments()[1];

        object AttachToggle(object part, string toggleId, int initialMode)
        {
            object tid = Activator.CreateInstance(idOfToggleGuiType, toggleId)!;
            object tr = RuntimeHelpers.GetUninitializedObject(uiToggleRulesType);
            SetField(tr, "ToggleID", tid);
            object t = RuntimeHelpers.GetUninitializedObject(uiToggleType);
            SetField(t, "<Part>k__BackingField", part);
            SetField(t, "<Rules>k__BackingField", tr);
            SetField(t, "<Mode>k__BackingField", initialMode);
            IDictionary map = (IDictionary)Activator.CreateInstance(toggleMapType)!;
            map[tid] = t;
            togglesAddOrUpdate.Invoke(uiTogglesTable, new[] { part, map });
            return t;
        }

        try
        {
            object missileToggle = AttachToggle(missilePart, "missile_type", initialMode: 0);
            AttachToggle(connPart, (string)beltStateType.GetField("FilterToggleId", Any)!.GetValue(null)!, initialMode: 0);

            object manager = Activator.CreateInstance(beltManagerType)!;
            SetField(manager, "<Ship>k__BackingField", ship);
            for (Type? bt = beltManagerType.BaseType; bt != null; bt = bt.BaseType)
            {
                FieldInfo? nodeField = bt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(f => f.FieldType != typeof(object) && f.FieldType.IsAssignableFrom(shipType));
                if (nodeField != null)
                {
                    nodeField.SetValue(manager, ship);
                }
            }
            Assert.Same(sim, beltManagerType.GetProperty("Sim", Any)!.GetValue(manager));
            MethodInfo fixedUpdate = beltManagerType.GetMethod("FixedUpdate", Any)!;
            FieldInfo flowDirtyField = beltManagerType.GetField("_flowDirty", Any)!;

            // Tick 1: BeltManager rebuilds, watches missile_type toggle, computes st.Allowed = missile_part_he.
            fixedUpdate.Invoke(manager, new object?[] { null, null });
            Assert.False((bool)flowDirtyField.GetValue(manager)!);

            MethodInfo tryGetState = beltStateType.GetMethod("TryGet", Any)!;
            object?[] getArgs = { connPart, null };
            Assert.True((bool)tryGetState.Invoke(null, getArgs)!);
            object nodeState = getArgs[1]!;
            FieldInfo allowedField = nodeState.GetType().GetField("Allowed", Any)!;
            Assert.Equal(heMask, (BigInteger)allowedField.GetValue(nodeState)!);

            // Paused mode switch: HE (0) -> Nuke (2) without calling FixedUpdate.
            uiToggleType.GetProperty("Mode", Any)!.SetValue(missileToggle, 2);
            Assert.True((bool)flowDirtyField.GetValue(manager)!);
            Assert.Equal(heMask, (BigInteger)allowedField.GetValue(nodeState)!);

            // LivePrefix computes live allowed mask read-only: exposes missile_part_nuke, drops HE, mutates nothing.
            object buttonRules = RuntimeHelpers.GetUninitializedObject(toggleGuiRulesType);
            SetField(buttonRules, "ToggleID", Activator.CreateInstance(idOfToggleGuiType, (string)beltStateType.GetField("FilterToggleId", Any)!.GetValue(null)!)!);
            object button = RuntimeHelpers.GetUninitializedObject(popoutButtonType);
            SetField(button, "<Game>k__BackingField", gameRoot);
            SetField(button, "<Rules>k__BackingField", buttonRules);
            selectedParts[connPart] = Activator.CreateInstance(selectedPartsField.FieldType.GetGenericArguments()[1])!;

            var availableModes = new HashSet<int>(Enumerable.Range(0, 24));
            filterUiType.GetMethod("LivePrefix", Any)!.Invoke(null, new[] { button, availableModes });
            Assert.Equal(new HashSet<int> { 0, nukeMode, 23 }, availableModes);
            Assert.DoesNotContain(heMode, availableModes);
            Assert.Equal(heMask, (BigInteger)allowedField.GetValue(nodeState)!);
            Assert.True((bool)flowDirtyField.GetValue(manager)!);

            // First FixedUpdate tick after unpause refreshes st.Allowed cleanly.
            SetField(sim, "<Tick>k__BackingField", 2);
            fixedUpdate.Invoke(manager, new object?[] { null, null });
            Assert.False((bool)flowDirtyField.GetValue(manager)!);
            Assert.Equal(nukeMask, (BigInteger)allowedField.GetValue(nodeState)!);
        }
        finally
        {
            togglesRemove.Invoke(uiTogglesTable, new[] { missilePart });
            togglesRemove.Invoke(uiTogglesTable, new[] { connPart });
        }
    }

    [Fact]
    public void ReceivingBiasWholeCellDeliveryOnRealEngineTypes()
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Assembly mod = Env.Mod();
        Assembly game = mod.GetType("CrewlessLogistics.Belts.PartRoom", true)!.GetConstructors(Any)[0].GetParameters()[0].ParameterType.Assembly;

        Type shipType = game.GetType("Cosmoteer.Ships.Ship", true)!;
        Type partType = game.GetType("Cosmoteer.Ships.Parts.Part", true)!;
        Type storageType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorage", true)!;
        Type storageRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorageRules", true)!;
        Type multiType = game.GetType("Cosmoteer.Ships.Parts.Resources.MultiResourceStorage", true)!;
        Type multiRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.MultiResourceStorageRules", true)!;
        Type multiModeType = game.GetType("Cosmoteer.Ships.Parts.Resources.MultiResourceStorageMode", true)!;
        Type convType = game.GetType("Cosmoteer.Ships.Parts.Resources.InlineResourceConverter", true)!;
        Type convRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.InlineResourceConverterRules", true)!;
        Type proxyType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorageProxy", true)!;
        Type proxyRulesType = game.GetType("Cosmoteer.Ships.Parts.Resources.ResourceStorageProxyRules", true)!;
        Type innerProxyRulesType = game.GetType("Cosmoteer.Ships.Parts.Logic.ProxyRules", true)!;
        Type fastRandType = shipType.GetProperty("Rand", Any)!.PropertyType;

        static void Set(object target, string field, object? value)
        {
            for (Type? t = target.GetType(); t != null; t = t.BaseType)
            {
                if (t.GetField(field, Any) is { } f)
                {
                    f.SetValue(target, value);
                    return;
                }
            }
            throw new InvalidOperationException($"Field {field} not found on {target.GetType().FullName}");
        }
        static int IntProp(object obj, string prop) => (int)obj.GetType().GetProperty(prop, Any)!.GetValue(obj)!;
        static void SetIntProp(object obj, string prop, int val) => obj.GetType().GetProperty(prop, Any)!.SetValue(obj, val);
        static void AddRes(object obj, int amount) => obj.GetType().GetMethod("AddResources", Any)!.Invoke(obj, new object[] { amount });

        object ship = RuntimeHelpers.GetUninitializedObject(shipType);
        Set(ship, "<Rand>k__BackingField", Activator.CreateInstance(fastRandType, new object[] { 1UL }));
        object part = RuntimeHelpers.GetUninitializedObject(partType);
        Set(part, "p_ship", ship);

        object MakeStore(int max, int start)
        {
            object rules = RuntimeHelpers.GetUninitializedObject(storageRulesType);
            Set(rules, "MaxResources", max);
            Set(rules, "StartingResources", start);
            return Activator.CreateInstance(storageType, Any, null, new[] { rules }, null)!;
        }
        object MakeProxy()
        {
            object rules = RuntimeHelpers.GetUninitializedObject(proxyRulesType);
            Set(rules, "ProxyRules", RuntimeHelpers.GetUninitializedObject(innerProxyRulesType));
            Set(rules, "LimitMaxResources", int.MaxValue);
            Set(rules, "QuantityScale", 1f);
            object p = Activator.CreateInstance(proxyType, Any, null, new[] { rules }, null)!;
            Set(p, "<Part>k__BackingField", part);
            object handler = proxyType.GetField("_proxy", Any)!.GetValue(p)!;
            Set(handler, "_proxiedPart", part);
            return p;
        }
        void SetProxied(object proxy, object? target)
        {
            object handler = proxyType.GetField("_proxy", Any)!.GetValue(proxy)!;
            handler.GetType().GetProperty("ProxiedComponent", Any)!.SetValue(handler, target);
        }
        object MakeMulti(params object[] children)
        {
            object rules = RuntimeHelpers.GetUninitializedObject(multiRulesType);
            Set(rules, "LimitMaxResources", int.MaxValue);
            Set(rules, "AddMode", Enum.Parse(multiModeType, "InOrder"));
            Set(rules, "RemoveMode", Enum.Parse(multiModeType, "InReverseOrder"));
            object agg = Activator.CreateInstance(multiType, Any, null, new[] { rules }, null)!;
            Set(agg, "<Part>k__BackingField", part);
            var list = (IList)multiType.GetField("_storages", Any)!.GetValue(agg)!;
            MethodInfo onRes = multiType.GetMethod("OnStorageResourcesChanged", Any)!;
            MethodInfo onMax = multiType.GetMethod("OnStorageMaxResourcesChanged", Any)!;
            foreach (object c in children)
            {
                EventInfo evRes = c.GetType().GetEvent("ResourcesChanged", Any)!;
                EventInfo evMax = c.GetType().GetEvent("MaxResourcesChanged", Any)!;
                evRes.AddEventHandler(c, Delegate.CreateDelegate(evRes.EventHandlerType!, agg, onRes));
                evMax.AddEventHandler(c, Delegate.CreateDelegate(evMax.EventHandlerType!, agg, onMax));
                list.Add(c);
            }
            return agg;
        }
        object WireConverter(object receiver, int biasMax)
        {
            object agg = MakeMulti(receiver, MakeStore(biasMax, biasMax));
            object rules = RuntimeHelpers.GetUninitializedObject(convRulesType);
            Set(rules, "FromQuantity", 1000);
            Set(rules, "ToQuantity", 1);
            object conv = Activator.CreateInstance(convType, Any, null, new[] { rules }, null)!;
            Set(conv, "_fromStorage", agg);
            EventInfo evRes = agg.GetType().GetEvent("ResourcesChanged", Any)!;
            EventInfo evMax = agg.GetType().GetEvent("MaxResourcesChanged", Any)!;
            evRes.AddEventHandler(agg, Delegate.CreateDelegate(evRes.EventHandlerType!, conv, convType.GetMethod("OnFromStorageResourcesChanged", Any)!));
            evMax.AddEventHandler(agg, Delegate.CreateDelegate(evMax.EventHandlerType!, conv, convType.GetMethod("OnFromStorageMaxResourcesChanged", Any)!));
            return conv;
        }

        // M = 4800, B = 199: R = 3801 -> 0 free cells; R = 3800 -> 1 free cell, +1 cell delivers 1000 -> 4800.
        object s4800 = MakeStore(4800, 3801);
        object c4800 = WireConverter(s4800, 199);
        Assert.Equal((4, 4), (IntProp(c4800, "Resources"), IntProp(c4800, "MaxResources")));
        SetIntProp(s4800, "Resources", 3800);
        Assert.Equal((3, 4), (IntProp(c4800, "Resources"), IntProp(c4800, "MaxResources")));
        AddRes(c4800, 1);
        Assert.Equal(4800, IntProp(s4800, "Resources"));
        Assert.Equal((4, 4), (IntProp(c4800, "Resources"), IntProp(c4800, "MaxResources")));

        // M = 1999, B = 0: R = 1000 -> 0 free cells; R = 999 -> 1 free cell, +1 cell delivers 1000 -> 1999.
        object s1999 = MakeStore(1999, 1000);
        object c1999 = WireConverter(s1999, 0);
        Assert.Equal((1, 1), (IntProp(c1999, "Resources"), IntProp(c1999, "MaxResources")));
        SetIntProp(s1999, "Resources", 999);
        Assert.Equal((0, 1), (IntProp(c1999, "Resources"), IntProp(c1999, "MaxResources")));
        AddRes(c1999, 1);
        Assert.Equal(1999, IntProp(s1999, "Resources"));

        // Toggled single-store proxy with M = 4800, B = 199: OFF -> 0/0; ON -> 3/4, delivers 1000 -> 4800; OFF -> 0/0.
        object backing = MakeStore(4800, 3800);
        object recvProxy = MakeProxy();
        object cProxy = WireConverter(recvProxy, 199);
        Assert.Equal((0, 0), (IntProp(cProxy, "Resources"), IntProp(cProxy, "MaxResources")));
        SetProxied(recvProxy, backing);
        Assert.Equal((3, 4), (IntProp(cProxy, "Resources"), IntProp(cProxy, "MaxResources")));
        AddRes(cProxy, 1);
        Assert.Equal(4800, IntProp(backing, "Resources"));
        SetProxied(recvProxy, null);
        Assert.Equal((0, 0), (IntProp(cProxy, "Resources"), IntProp(cProxy, "MaxResources")));

        // Hub delivery via recipient's CrewlessLogisticsRoomInlet: closed or full inlet receives 0; open inlet at 3800 receives 1000.
        SetIntProp(s4800, "Resources", 3801);
        object roomInlet = MakeProxy();
        object hubRecipients = MakeMulti(roomInlet);
        Assert.Equal(0, IntProp(hubRecipients, "RemainingCapacity")); // inlet closed
        SetProxied(roomInlet, c4800);
        Assert.Equal(0, IntProp(hubRecipients, "RemainingCapacity")); // inlet open, recipient full (3801/4800)
        SetIntProp(s4800, "Resources", 3800);
        Assert.Equal(1, IntProp(hubRecipients, "RemainingCapacity"));
        AddRes(hubRecipients, 1);
        Assert.Equal(4800, IntProp(s4800, "Resources"));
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

    [Fact]
    public void R3BeltMirrorRotations() =>
        Probe.Run(check => RulesProbes.MirrorRotations(check, Env.ProjectRoot));

    /// <summary>R4: real-engine PartInfo.Mirror* and PartRules.GetShipRelativeCell on merged vanilla+mod rules for all belt parts.</summary>
    [Fact]
    public void R4BeltMirrorPartInfo()
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Assembly mod = Env.Mod();
        Type ncType = mod.GetType("CrewlessLogistics.Belts.NetworkCoverage", true)!;
        Assembly game = mod.GetType("CrewlessLogistics.Belts.PartRoom", true)!.GetConstructors(Any)[0].GetParameters()[0].ParameterType.Assembly;

        Type partRulesType = game.GetType("Cosmoteer.Ships.Parts.PartRules", true)!;
        Type partInfoType = game.GetType("Cosmoteer.Ships.Parts.PartInfo", true)!;
        Type intVec2Type = partRulesType.GetField("Size", Any)!.FieldType;
        FieldInfo xField = intVec2Type.GetField("X", Any)!;
        FieldInfo yField = intVec2Type.GetField("Y", Any)!;
        MethodInfo getCell = partRulesType.GetMethod("GetShipRelativeCell", Any)!;
        MethodInfo mirrorX = partInfoType.GetMethod("MirrorX", Any)!;
        MethodInfo mirrorY = partInfoType.GetMethod("MirrorY", Any)!;
        MethodInfo mirrorNESW = partInfoType.GetMethod("MirrorNESW", Any)!;
        MethodInfo mirrorNWSE = partInfoType.GetMethod("MirrorNWSE", Any)!;
        FieldInfo locField = partInfoType.GetField("Location", Any)!;
        FieldInfo rotField = partInfoType.GetField("Rotation", Any)!;
        FieldInfo flipXField = partInfoType.GetField("FlipX", Any)!;
        object bounds = Activator.CreateInstance(mirrorX.GetParameters()[0].ParameterType, 0, 0)!;
        object origin = Activator.CreateInstance(intVec2Type, 0, 0)!;

        MethodInfo tryDef = ncType.GetMethod("Try", Any)!;
        object ReadField(object node, object? ctx, string path, Type fieldType)
        {
            object?[] args = { node, ctx, path, null };
            Assert.True((bool)tryDef.MakeGenericMethod(fieldType).Invoke(null, args)!, $"Missing merged rules field {path}");
            return args[3]!;
        }

        (int X, int Y) Dir(object rules, object info, object localFront)
        {
            object loc = locField.GetValue(info)!;
            int rot = (int)rotField.GetValue(info)!;
            bool flip = (bool)flipXField.GetValue(info)!;
            object f = getCell.Invoke(rules, new[] { localFront, loc, rot, flip })!;
            object c = getCell.Invoke(rules, new[] { origin, loc, rot, flip })!;
            return ((int)xField.GetValue(f)! - (int)xField.GetValue(c)!, (int)yField.GetValue(f)! - (int)yField.GetValue(c)!);
        }

        var targets = new Dictionary<string, (int Fx, int Fy)>(StringComparer.Ordinal)
        {
            ["morgott.crewless_logistics.belt"] = (0, -1),
            ["morgott.crewless_logistics.belt_connector"] = (0, -1),
            ["morgott.crewless_logistics.belt_splitter"] = (0, -1),
            ["morgott.crewless_logistics.belt_crossing"] = (1, 0),
        };
        var found = new HashSet<string>(StringComparer.Ordinal);

        string cwd = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = Env.GameRoot;
            object root = ncType.GetMethod("BuildRoot", Any)!.Invoke(null, new object[] { Env.GameRoot, new[] { Path.Combine(Env.ProjectRoot, "mod") } })!;
            object?[] readArgs = { root, null, null };
            var entries = (IEnumerable)ncType.GetMethod("Read", Any)!.Invoke(null, readArgs)!;
            foreach (object entry in entries)
            {
                Type et = entry.GetType();
                string id = (string)et.GetField("Id", Any)!.GetValue(entry)!;
                if (!targets.TryGetValue(id, out var front))
                {
                    continue;
                }
                found.Add(id);
                object node = et.GetField("Part", Any)!.GetValue(entry)!;
                object? ctx = et.GetField("Ctx", Any)!.GetValue(entry);

                object rules = RuntimeHelpers.GetUninitializedObject(partRulesType);
                foreach (string field in new[] { "Size", "IsRotateable", "IsFlippable", "FlipHRotate", "FlipVRotate" })
                {
                    FieldInfo fi = partRulesType.GetField(field, Any)!;
                    fi.SetValue(rules, ReadField(node, ctx, field, fi.FieldType));
                }
                Assert.True((bool)partRulesType.GetField("IsRotateable", Any)!.GetValue(rules)!);
                Assert.False((bool)partRulesType.GetField("IsFlippable", Any)!.GetValue(rules)!);

                object localFront = Activator.CreateInstance(intVec2Type, front.Fx, front.Fy)!;
                for (int r = 0; r < 4; r++)
                {
                    object orig = Activator.CreateInstance(partInfoType, rules, origin, r, false)!;
                    var (dx, dy) = Dir(rules, orig, localFront);
                    foreach (var (mirror, expect) in new (MethodInfo, (int, int))[]
                    {
                        (mirrorX, (-dx, dy)),
                        (mirrorY, (dx, -dy)),
                        (mirrorNESW, (-dy, -dx)),
                        (mirrorNWSE, (dy, dx)),
                    })
                    {
                        object mirrored = mirror.Invoke(orig, new[] { bounds })!;
                        Assert.False((bool)flipXField.GetValue(mirrored)!);
                        Assert.Equal(expect, Dir(rules, mirrored, localFront));
                    }
                }
            }
        }
        finally
        {
            Environment.CurrentDirectory = cwd;
        }
        Assert.Equal(targets.Count, found.Count);
    }
}
