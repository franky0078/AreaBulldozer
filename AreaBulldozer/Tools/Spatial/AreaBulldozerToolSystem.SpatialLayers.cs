using AreaBulldozer.Diagnostics;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    // Incremental point layers: only new, moved or vanished entities touch the index.
    public partial class AreaBulldozerToolSystem
    {
        private struct SpatialLayerEntry
        {
            public long Key;
            public float2 Position;
            public uint Traits;
        }

        private struct PendingLayerEntity
        {
            public Entity Entity;
            public float3 Position;
            public int MissingState;
            public uint Traits;
            public SpatialChunkRecord Record;
            public bool Recorded;
        }

        private sealed class SpatialChunkRecord
        {
            public readonly List<Entity> Entities = new();
            public bool Seen;

            // XZ positions of all chunk entities at the last sync, in chunk order.
            public float2[] Positions;
            public int PositionCount;
        }

        private sealed class SpatialChunkLayer
        {
            public SpatialChunkLayer(
                SpatialCandidateKind kind,
                EntityQuery query,
                float cellSize)
            {
                Kind = kind;
                Query = query;
                Index = new SpatialCandidateIndex(cellSize);
            }

            public SpatialCandidateKind Kind { get; }

            public EntityQuery Query { get; }

            public SpatialCandidateIndex Index { get; }

            public readonly Dictionary<ulong, SpatialChunkRecord> Chunks = new();

            public readonly Dictionary<Entity, SpatialLayerEntry> Entries = new();

            public bool Active;

            // Index data valid but possibly behind; a sync catches up.
            public bool Built;

            public uint SyncedVersion;

            public int Count => Entries.Count;

            public void Clear()
            {
                Index.Clear();
                Chunks.Clear();
                Entries.Clear();
                SyncedVersion = 0;
                Built = false;
            }
        }

        // Components that decide whether and how an object is indexed.
        private const uint kLayerTraitOverridden = 1u << 0;
        private const uint kLayerTraitOwner = 1u << 1;
        private const uint kLayerTraitMarker = 1u << 2;
        private const uint kLayerTraitActivityLocation = 1u << 3;
        private const uint kLayerTraitStreetLight = 1u << 4;
        private const uint kLayerTraitQuantity = 1u << 5;
        private const uint kLayerTraitSpawnLocation = 1u << 6;
        private const uint kLayerTraitBuilding = 1u << 7;
        private const uint kLayerTraitPlant = 1u << 8;

        private const int kLayerListTrimCapacity = 16384;

        private SpatialChunkLayer m_VegetationLayer;
        private SpatialChunkLayer m_BuildingLayer;
        private SpatialChunkLayer m_StaticObjectLayer;
        private SpatialChunkLayer m_SpawnLocationLayer;
        private SpatialChunkLayer m_MissingAssetLayer;
        private SpatialChunkLayer m_SubElementLayer;
        private SpatialChunkLayer[] m_SpatialLayers;

        private readonly List<SpatialChunkRecord> m_ChangedChunkRecords = new();
        private readonly List<ArchetypeChunk> m_ChangedChunks = new();
        private readonly List<bool> m_ChangedChunkFastPath = new();
        private readonly List<ulong> m_VanishedChunkIds = new();
        private readonly HashSet<Entity> m_LayerStaleEntities = new();
        private readonly List<PendingLayerEntity> m_LayerEntitiesToIndex = new();
        private readonly Dictionary<long, HashSet<Entity>> m_RemovalGroups = new();
        private readonly List<HashSet<Entity>> m_RemovalSetPool = new();

        private int m_LayerIndexChanges;

        private bool m_SpatialCountingCategories;

        private void InitializeSpatialLayers()
        {
            m_VegetationLayer = new(SpatialCandidateKind.Vegetation, m_PlantQuery, kSpatialCellSize);
            m_BuildingLayer = new(SpatialCandidateKind.Building, m_BuildingQuery, kSpatialCellSize);
            m_StaticObjectLayer = new(SpatialCandidateKind.StaticObject, m_StaticObjectQuery, kSpatialCellSize);
            m_SpawnLocationLayer = new(SpatialCandidateKind.SpawnLocation, m_SpawnLocationQuery, kSpatialCellSize);
            m_MissingAssetLayer = new(SpatialCandidateKind.MissingAsset, m_MissingAssetObjectQuery, kSpatialCellSize);
            m_SubElementLayer = new(SpatialCandidateKind.SubElement, m_OwnedSubElementPointQuery, kSpatialCellSize);

            m_SpatialLayers = new[]
            {
                m_VegetationLayer,
                m_BuildingLayer,
                m_StaticObjectLayer,
                m_SpawnLocationLayer,
                m_MissingAssetLayer,
                m_SubElementLayer
            };
        }

        private void ClearSpatialLayers()
        {
            if (m_SpatialLayers == null)
            {
                return;
            }

            foreach (SpatialChunkLayer layer in m_SpatialLayers)
            {
                layer.Clear();
                layer.Active = false;
            }
        }

        private int SpatialLayerObjectCount
        {
            get
            {
                int count = 0;
                if (m_SpatialLayers != null)
                {
                    foreach (SpatialChunkLayer layer in m_SpatialLayers)
                    {
                        if (layer.Active)
                        {
                            count += layer.Count;
                        }
                    }
                }

                return count;
            }
        }

        private int SpatialLayerCellCount
        {
            get
            {
                int count = 0;
                if (m_SpatialLayers != null)
                {
                    foreach (SpatialChunkLayer layer in m_SpatialLayers)
                    {
                        if (layer.Active)
                        {
                            count += layer.Index.CellCount;
                        }
                    }
                }

                return count;
            }
        }

        private void AppendSpatialLayerCandidates(
            float2 center,
            float radius,
            List<SpatialCandidate> target)
        {
            if (m_SpatialLayers == null)
            {
                return;
            }

            foreach (SpatialChunkLayer layer in m_SpatialLayers)
            {
                if (layer.Active)
                {
                    layer.Index.AppendQuery(center, radius, target);
                }
            }
        }

        // Full build of every active layer (part of RebuildSpatialIndex).
        private void BuildSpatialLayers()
        {
            m_VegetationLayer.Active = m_SpatialAssetVegetationIndexed;
            m_BuildingLayer.Active = true;
            m_StaticObjectLayer.Active = true;
            m_SpawnLocationLayer.Active = true;
            m_MissingAssetLayer.Active = m_SpatialMissingAssetsEnabled;
            m_SubElementLayer.Active = m_SpatialSubElementsEnabled;

            m_SpatialCountingCategories = true;
            try
            {
                foreach (SpatialChunkLayer layer in m_SpatialLayers)
                {
                    layer.Clear();
                    if (layer.Active)
                    {
                        SyncSpatialLayer(layer, fullBuild: true);
                        layer.Built = true;
                    }
                }
            }
            finally
            {
                m_SpatialCountingCategories = false;
            }
        }

        // Built layers are only caught up when switched on again.
        private void SetSpatialLayerActive(SpatialChunkLayer layer, bool active)
        {
            if (!active || layer.Active)
            {
                layer.Active = active;
                return;
            }

            layer.Active = true;
            if (layer.Built)
            {
                SyncSpatialLayer(layer, fullBuild: false);
            }
            else
            {
                layer.Clear();
                SyncSpatialLayer(layer, fullBuild: true);
                layer.Built = true;
            }
        }

        private int SyncSpatialLayers()
        {
            m_LayerIndexChanges = 0;
            int changed = 0;
            foreach (SpatialChunkLayer layer in m_SpatialLayers)
            {
                if (layer.Active)
                {
                    changed += SyncSpatialLayer(layer, fullBuild: false);
                }
            }

            return changed;
        }

        private int SyncSpatialLayer(
            SpatialChunkLayer layer,
            bool fullBuild)
        {
            EntityTypeHandle entityHandle = GetEntityTypeHandle();
            ComponentTypeHandle<Transform> transformHandle =
                GetComponentTypeHandle<Transform>(true);
            ComponentTypeHandle<Game.Prefabs.PrefabRef> prefabRefHandle =
                GetComponentTypeHandle<Game.Prefabs.PrefabRef>(true);

            bool fastMissingCheck =
                m_SpatialMissingAssetsEnabled &&
                (layer.Kind == SpatialCandidateKind.MissingAsset ||
                 layer.Kind == SpatialCandidateKind.Vegetation);

            uint lastVersion = layer.SyncedVersion;

            using NativeArray<ArchetypeChunk> chunks =
                layer.Query.ToArchetypeChunkArray(Allocator.Temp);

            if (!fullBuild)
            {
                if (CollectChangedSpatialChunks(layer, chunks, false, lastVersion, ref transformHandle) == 0)
                {
                    return 0;
                }
            }

            layer.Query.CompleteDependency();
            CollectChangedSpatialChunks(layer, chunks, fullBuild, lastVersion, ref transformHandle);

            m_LayerStaleEntities.Clear();
            m_LayerEntitiesToIndex.Clear();

            foreach (ulong chunkId in m_VanishedChunkIds)
            {
                SpatialChunkRecord record = layer.Chunks[chunkId];
                foreach (Entity entity in record.Entities)
                {
                    m_LayerStaleEntities.Add(entity);
                }

                layer.Chunks.Remove(chunkId);
            }

            for (int index = 0; index < m_ChangedChunkRecords.Count; index++)
            {
                if (m_ChangedChunkFastPath[index])
                {
                    continue;
                }

                SpatialChunkRecord record = m_ChangedChunkRecords[index];
                foreach (Entity entity in record.Entities)
                {
                    m_LayerStaleEntities.Add(entity);
                }

                record.Entities.Clear();
            }

            for (int index = 0; index < m_ChangedChunks.Count; index++)
            {
                ArchetypeChunk chunk = m_ChangedChunks[index];
                SpatialChunkRecord record = m_ChangedChunkRecords[index];

                NativeArray<Entity> entities = chunk.GetNativeArray(entityHandle);
                if (entities.Length == 0)
                {
                    record.PositionCount = 0;
                    continue;
                }

                NativeArray<Transform> transforms = chunk.GetNativeArray(ref transformHandle);

                bool chunkHasPrefabRef = fastMissingCheck && chunk.Has(ref prefabRefHandle);
                NativeArray<Game.Prefabs.PrefabRef> prefabRefs = chunkHasPrefabRef
                    ? chunk.GetNativeArray(ref prefabRefHandle)
                    : default;

                if (m_ChangedChunkFastPath[index])
                {
                    SyncSpatialChunkPositions(layer, record, entities, transforms, fastMissingCheck,
                        chunkHasPrefabRef, prefabRefs);
                    continue;
                }

                uint traits = GetSpatialLayerTraits(entities[0]);
                float2[] snapshot = PrepareChunkPositionSnapshot(record, chunk, entities.Length);

                for (int entityIndex = 0; entityIndex < entities.Length; entityIndex++)
                {
                    Entity entity = entities[entityIndex];
                    float3 position = transforms[entityIndex].m_Position;
                    snapshot[entityIndex] = position.xz;

                    if (layer.Entries.TryGetValue(entity, out SpatialLayerEntry entry))
                    {
                        m_LayerStaleEntities.Remove(entity);

                        if (entry.Traits == traits &&
                            entry.Position.x == position.x &&
                            entry.Position.y == position.z)
                        {
                            record.Entities.Add(entity);
                            continue;
                        }

                        AddLayerRemoval(entry.Key, entity);
                        layer.Entries.Remove(entity);
                    }

                    // 0 = unknown (full check), 1 = not missing, 2 = missing.
                    int missingState = 0;
                    if (fastMissingCheck)
                    {
                        missingState = chunkHasPrefabRef && IsMissingPrefab(prefabRefs[entityIndex].m_Prefab)
                            ? 2
                            : 1;
                    }

                    if (fullBuild)
                    {
                        TryIndexLayerEntity(layer, record, entity, position, missingState, traits, false);
                    }
                    else
                    {
                        m_LayerEntitiesToIndex.Add(new PendingLayerEntity
                        {
                            Entity = entity,
                            Position = position,
                            MissingState = missingState,
                            Traits = traits,
                            Record = record
                        });
                    }
                }
            }

            foreach (Entity entity in m_LayerStaleEntities)
            {
                if (layer.Entries.TryGetValue(entity, out SpatialLayerEntry entry))
                {
                    AddLayerRemoval(entry.Key, entity);
                    layer.Entries.Remove(entity);
                }
            }

            ApplyLayerRemovals(layer);

            foreach (PendingLayerEntity pending in m_LayerEntitiesToIndex)
            {
                TryIndexLayerEntity(
                    layer,
                    pending.Record,
                    pending.Entity,
                    pending.Position,
                    pending.MissingState,
                    pending.Traits,
                    pending.Recorded);
            }

            layer.SyncedVersion = EntityManager.GlobalSystemVersion;

            int changed = m_ChangedChunks.Count + m_VanishedChunkIds.Count;

            m_ChangedChunkRecords.Clear();
            m_ChangedChunks.Clear();
            m_ChangedChunkFastPath.Clear();
            m_VanishedChunkIds.Clear();
            m_LayerStaleEntities.Clear();
            m_LayerEntitiesToIndex.Clear();
            if (m_LayerEntitiesToIndex.Capacity > kLayerListTrimCapacity)
            {
                m_LayerEntitiesToIndex.Capacity = 1024;
            }

            return changed;
        }

        private int CollectChangedSpatialChunks(
            SpatialChunkLayer layer,
            NativeArray<ArchetypeChunk> chunks,
            bool fullBuild,
            uint lastVersion,
            ref ComponentTypeHandle<Transform> transformHandle)
        {
            m_ChangedChunkRecords.Clear();
            m_ChangedChunks.Clear();
            m_ChangedChunkFastPath.Clear();
            m_VanishedChunkIds.Clear();

            foreach (SpatialChunkRecord record in layer.Chunks.Values)
            {
                record.Seen = false;
            }

            for (int index = 0; index < chunks.Length; index++)
            {
                ArchetypeChunk chunk = chunks[index];
                ulong chunkId = chunk.SequenceNumber;
                bool fastPath = false;

                if (layer.Chunks.TryGetValue(chunkId, out SpatialChunkRecord record))
                {
                    record.Seen = true;

                    bool orderChanged = chunk.DidOrderChange(lastVersion);
                    if (!fullBuild &&
                        !orderChanged &&
                        !chunk.DidChange(ref transformHandle, lastVersion))
                    {
                        continue;
                    }

                    // Same entities in the same order: compare positions only.
                    fastPath = !fullBuild && !orderChanged &&
                        record.Positions != null && record.PositionCount == chunk.Count;
                }
                else
                {
                    record = new SpatialChunkRecord { Seen = true };
                    layer.Chunks.Add(chunkId, record);
                }

                m_ChangedChunkRecords.Add(record);
                m_ChangedChunks.Add(chunk);
                m_ChangedChunkFastPath.Add(fastPath);
            }

            foreach (KeyValuePair<ulong, SpatialChunkRecord> pair in layer.Chunks)
            {
                if (!pair.Value.Seen)
                {
                    m_VanishedChunkIds.Add(pair.Key);
                }
            }

            return m_ChangedChunks.Count + m_VanishedChunkIds.Count;
        }

        private void TryIndexLayerEntity(
            SpatialChunkLayer layer,
            SpatialChunkRecord record,
            Entity entity,
            float3 position,
            int missingState,
            uint traits,
            bool recorded)
        {
            if (!math.all(math.isfinite(position)) ||
                !TryCreateLayerCandidate(layer.Kind, entity, position.xz, missingState, out SpatialCandidate candidate))
            {
                return;
            }

            long key = layer.Index.AddPoint(candidate);
            layer.Entries[entity] = new SpatialLayerEntry
            {
                Key = key,
                Position = candidate.Position,
                Traits = traits
            };
            if (!recorded)
            {
                record.Entities.Add(entity);
            }

            m_LayerIndexChanges++;

            if (m_SpatialCountingCategories)
            {
                CountSpatialCandidate(candidate);
            }
        }

        private static float2[] PrepareChunkPositionSnapshot(
            SpatialChunkRecord record,
            ArchetypeChunk chunk,
            int count)
        {
            if (record.Positions == null || record.Positions.Length < count)
            {
                record.Positions = new float2[math.max(count, chunk.Capacity)];
            }

            record.PositionCount = count;
            return record.Positions;
        }

        // Chunk without structural change: only entities whose position changed are re-indexed.
        private void SyncSpatialChunkPositions(
            SpatialChunkLayer layer,
            SpatialChunkRecord record,
            NativeArray<Entity> entities,
            NativeArray<Transform> transforms,
            bool fastMissingCheck,
            bool chunkHasPrefabRef,
            NativeArray<Game.Prefabs.PrefabRef> prefabRefs)
        {
            float2[] snapshot = record.Positions;
            uint traits = 0;
            bool traitsKnown = false;

            for (int entityIndex = 0; entityIndex < entities.Length; entityIndex++)
            {
                float3 position = transforms[entityIndex].m_Position;
                float2 previous = snapshot[entityIndex];
                if ((previous.x == position.x && previous.y == position.z) ||
                    (!math.all(math.isfinite(previous)) && !math.all(math.isfinite(position.xz))))
                {
                    continue;
                }

                snapshot[entityIndex] = position.xz;
                Entity entity = entities[entityIndex];

                if (!traitsKnown)
                {
                    traits = GetSpatialLayerTraits(entity);
                    traitsKnown = true;
                }

                // Indexed entities are already part of record.Entities.
                bool recorded = false;
                if (layer.Entries.TryGetValue(entity, out SpatialLayerEntry entry))
                {
                    AddLayerRemoval(entry.Key, entity);
                    layer.Entries.Remove(entity);
                    recorded = true;
                }

                int missingState = 0;
                if (fastMissingCheck)
                {
                    missingState = chunkHasPrefabRef && IsMissingPrefab(prefabRefs[entityIndex].m_Prefab)
                        ? 2
                        : 1;
                }

                m_LayerEntitiesToIndex.Add(new PendingLayerEntity
                {
                    Entity = entity,
                    Position = position,
                    MissingState = missingState,
                    Traits = traits,
                    Record = record,
                    Recorded = recorded
                });
            }
        }

        private uint GetSpatialLayerTraits(Entity entity)
        {
            uint traits = 0;
            if (EntityManager.HasComponent<Overridden>(entity)) traits |= kLayerTraitOverridden;
            if (EntityManager.HasComponent<Owner>(entity)) traits |= kLayerTraitOwner;
            if (EntityManager.HasComponent<Game.Objects.Marker>(entity)) traits |= kLayerTraitMarker;
            if (EntityManager.HasComponent<Game.Objects.ActivityLocation>(entity)) traits |= kLayerTraitActivityLocation;
            if (EntityManager.HasComponent<StreetLight>(entity)) traits |= kLayerTraitStreetLight;
            if (EntityManager.HasComponent<Quantity>(entity)) traits |= kLayerTraitQuantity;
            if (EntityManager.HasComponent<Game.Objects.SpawnLocation>(entity)) traits |= kLayerTraitSpawnLocation;
            if (EntityManager.HasComponent<Game.Buildings.Building>(entity)) traits |= kLayerTraitBuilding;
            if (EntityManager.HasComponent<Game.Objects.Plant>(entity)) traits |= kLayerTraitPlant;
            return traits;
        }

        private void AddLayerRemoval(long key, Entity entity)
        {
            AddIndexRemoval(key, entity);
            m_LayerIndexChanges++;
        }

        private void AddIndexRemoval(long key, Entity entity)
        {
            if (!m_RemovalGroups.TryGetValue(key, out HashSet<Entity> group))
            {
                int last = m_RemovalSetPool.Count - 1;
                if (last >= 0)
                {
                    group = m_RemovalSetPool[last];
                    m_RemovalSetPool.RemoveAt(last);
                }
                else
                {
                    group = new HashSet<Entity>();
                }

                m_RemovalGroups.Add(key, group);
            }

            group.Add(entity);
        }

        private void ApplyLayerRemovals(SpatialChunkLayer layer) =>
            ApplyIndexRemovals(layer.Index);

        private void ApplyIndexRemovals(SpatialCandidateIndex index)
        {
            if (m_RemovalGroups.Count == 0)
            {
                return;
            }

            foreach (KeyValuePair<long, HashSet<Entity>> pair in m_RemovalGroups)
            {
                index.RemoveFromCell(pair.Key, pair.Value);
                pair.Value.Clear();
                m_RemovalSetPool.Add(pair.Value);
            }

            m_RemovalGroups.Clear();
        }

        private bool TryCreateLayerCandidate(
            SpatialCandidateKind kind,
            Entity entity,
            float2 position,
            int missingState,
            out SpatialCandidate candidate)
        {
            candidate = default;

            if (kind == SpatialCandidateKind.SubElement)
            {
                if ((m_PendingDeletion != null && m_PendingDeletion.Contains(entity)) ||
                    !TryGetSubElementParent(entity, out _))
                {
                    return false;
                }

                candidate = new SpatialCandidate(
                    entity,
                    position,
                    SpatialCandidateKind.SubElement,
                    StaticObjectCategory.None);

                return true;
            }

            if (kind == SpatialCandidateKind.MissingAsset && missingState == 1)
            {
                return false;
            }

            if (kind == SpatialCandidateKind.Vegetation)
            {
                bool isMissing = missingState == 0
                    ? m_SpatialMissingAssetsEnabled && IsMissingAssetObject(entity)
                    : missingState == 2;

                if ((m_PendingDeletion != null && m_PendingDeletion.Contains(entity)) ||
                    isMissing)
                {
                    return false;
                }

                candidate = new SpatialCandidate(
                    entity,
                    position,
                    SpatialCandidateKind.Vegetation,
                    StaticObjectCategory.None);

                return true;
            }

            bool pedestrianAccess = (kind == SpatialCandidateKind.StaticObject ||
                kind == SpatialCandidateKind.SpawnLocation) && IsPedestrianAccessLocation(entity);

            if (kind == SpatialCandidateKind.SpawnLocation && pedestrianAccess)
            {
                return false;
            }

            if (!IsEntityUsable(entity, allowOverridden: kind == SpatialCandidateKind.MissingAsset || pedestrianAccess))
            {
                return false;
            }

            if (m_PendingDeletion != null &&
                m_PendingDeletion.Contains(entity))
            {
                return false;
            }

            bool missingAsset = missingState == 0
                ? m_SpatialMissingAssetsEnabled && IsMissingAssetObject(entity)
                : missingState == 2;
            if (kind == SpatialCandidateKind.MissingAsset ? !missingAsset : missingAsset)
            {
                return false;
            }

            if (kind == SpatialCandidateKind.Building &&
                !IsRootBuildingEntity(entity))
            {
                return false;
            }

            if (pedestrianAccess)
            {
                candidate = new SpatialCandidate(entity, position, SpatialCandidateKind.SpawnLocation, StaticObjectCategory.None);
                return true;
            }

            if (kind == SpatialCandidateKind.StaticObject &&
                !IsActivityLocationTarget(entity) &&
                (TryGetPointMarkerPrefab(entity, out _) || !IsStaticObjectEntity(entity)))
            {
                return false;
            }

            if (kind == SpatialCandidateKind.SpawnLocation &&
                !IsSpawnPointMarker(entity))
            {
                return false;
            }

            StaticObjectCategory staticCategory =
                kind == SpatialCandidateKind.StaticObject
                    ? GetStaticObjectCategory(entity)
                    : StaticObjectCategory.None;

            candidate = new SpatialCandidate(
                entity,
                position,
                kind,
                staticCategory);

            return true;
        }

        private struct SpatialRefreshPlan
        {
            public uint Version;
            public ulong Network;
            public ulong SubObjects;
            public bool RebuildNetworks;
            public bool RebuildSubObjects;
        }

        private bool UpdateMainSpatialIndexIfChanged()
        {
            return ApplySpatialRefresh(CheckSpatialRefresh());
        }

        private SpatialRefreshPlan CheckSpatialRefresh()
        {
            var plan = new SpatialRefreshPlan
            {
                Version = EntityManager.GlobalSystemVersion,
                Network = m_SpatialNetworkFingerprint,
                SubObjects = m_SpatialSubObjectFingerprint
            };
            uint version = m_SpatialMainIndexVersion;

            bool networkSourcesChanged =
                QueryHasOrderChange(m_NetEdgeQuery, version) ||
                QueryHasOrderChange(m_SurfaceAreaQuery, version) ||
                (m_SpatialSubElementsEnabled &&
                    QueryHasOrderChange(m_OwnedSubElementCurveQuery, version)) ||
                (m_SpatialAssetLanesEnabled &&
                    QueryHasOrderChange(m_SubLaneOwnerQuery, version));

            bool subObjectSourcesChanged =
                SpatialSubObjectsIndexed &&
                QueryHasOrderChange(m_SubObjectOwnerQuery, version);

            long checkStart = PerfTrace.Begin();
            if (networkSourcesChanged) plan.Network = ComputeSpatialNetworkFingerprint();
            if (subObjectSourcesChanged) plan.SubObjects = ComputeSpatialSubObjectFingerprint();
            plan.RebuildSubObjects = plan.SubObjects != m_SpatialSubObjectFingerprint;
            plan.RebuildNetworks = plan.Network != m_SpatialNetworkFingerprint ||
                (plan.RebuildSubObjects && m_SpatialSubElementsEnabled);
            PerfTrace.End(PerfTrace.SpatialMainCheck, checkStart);
            return plan;
        }

        private bool ApplySpatialRefresh(SpatialRefreshPlan plan)
        {
            bool rebuildNetworks = plan.RebuildNetworks;
            bool rebuildSubObjects = plan.RebuildSubObjects;
            if (!rebuildNetworks && !rebuildSubObjects)
            {
                m_SpatialMainIndexVersion = plan.Version;
                return false;
            }

            long mainStart = PerfTrace.Begin();

            if (rebuildSubObjects)
            {
                RebuildSpatialSubObjectPart();
            }

            if (rebuildNetworks)
            {
                RebuildSpatialNetworkPart();
            }

            m_SpatialMainIndexVersion = plan.Version;
            m_SpatialNetworkFingerprint = plan.Network;
            m_SpatialSubObjectFingerprint = plan.SubObjects;
            PerfTrace.End(PerfTrace.SpatialMainRebuild, mainStart, m_SpatialIndexedObjectCount);

            if (Mod.DiagnosticLoggingEnabled)
            {
                SafeLogInfo(
                    "Spatial preview index: " +
                    (rebuildNetworks
                        ? $"roads/paths/areas updated ({m_SpatialCurveReclassified} curves reclassified)"
                        : string.Empty) +
                    (rebuildNetworks && rebuildSubObjects ? ", " : string.Empty) +
                    (rebuildSubObjects ? "sub-object links rebuilt" : string.Empty) +
                    ".");
            }

            return true;
        }

        private static bool QueryHasOrderChange(
            EntityQuery query,
            uint version)
        {
            using NativeArray<ArchetypeChunk> chunks =
                query.ToArchetypeChunkArray(Allocator.Temp);

            for (int index = 0; index < chunks.Length; index++)
            {
                if (chunks[index].DidOrderChange(version))
                {
                    return true;
                }
            }

            return false;
        }

        private bool SyncSpatialIndex(bool allowMainRebuild)
        {
            if (!m_SpatialIndexReady)
            {
                return false;
            }

            m_IdleLayer = -1;
            long syncStart = PerfTrace.Begin();

            int changedChunks = SyncSpatialLayers();

            PerfTrace.End(PerfTrace.SpatialSync, syncStart, changedChunks);

            bool mainRebuilt = allowMainRebuild && UpdateMainSpatialIndexIfChanged();

            m_SpatialSyncRequested = false;

            bool layersChanged = m_LayerIndexChanges > 0;

            if (Mod.DiagnosticLoggingEnabled && layersChanged)
            {
                SafeLogInfo(
                    $"Spatial preview index synchronized: {changedChunks} chunks checked, " +
                    $"{m_LayerIndexChanges} entries changed, " +
                    $"{m_SpatialIndexedObjectCount + SpatialLayerObjectCount} objects.");
            }

            return layersChanged || mainRebuilt;
        }

        // For changes the tool made itself (e.g. undo): synchronize on the next
        // query instead of rebuilding everything.
        private void RequestSpatialIndexSync()
        {
            m_SpatialSyncRequested = true;
        }
    }
}
