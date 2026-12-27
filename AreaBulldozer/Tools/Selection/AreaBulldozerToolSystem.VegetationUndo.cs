using Game.Common;
using Game.Objects;
using Game.Prefabs;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using SubObject = Game.Objects.SubObject;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private struct VegetationSnapshot
        {
            public Entity Original;
            public Entity Prefab;
            public Transform Transform;
            public Plant Plant;
            public Tree? Tree;
            public Elevation? Elevation;
            public PseudoRandomSeed? Seed;
            public Entity Parent;
            public bool HadOwner;
            public SubObject? ParentEntry;
            public Relative? Relative;
            public Attached? Attachment;
            public Transform? ParentTransform;
            public PrefabRef? ParentPrefab;
        }

        private readonly List<VegetationSnapshot> m_VegetationUndo = new();
        private bool m_DeletionUndoRequested;

        // Clears the current step and all parked steps.
        private void ClearDeletionUndo()
        {
            ClearCurrentDeletionUndo();
            m_DeletionUndoHistory.Clear();
            if (m_VegetationUndo.Capacity >= 4096) m_VegetationUndo.Capacity = 0;
            if (m_DecorationUndo.Capacity >= 4096) m_DecorationUndo.Capacity = 0;
            if (m_CarUndo.Capacity >= 4096) m_CarUndo.Capacity = 0;
            if (m_BuildingUndo.Capacity >= 4096) m_BuildingUndo.Capacity = 0;
            if (m_SurfaceUndo.Capacity >= 4096) m_SurfaceUndo.Capacity = 0;
            if (m_NetworkUndo.Capacity >= 4096) m_NetworkUndo.Capacity = 0;
            if (m_SubElementLaneUndo.Capacity >= 4096) m_SubElementLaneUndo.Capacity = 0;
            m_HasDeletionUndoFilters = false;
        }

        internal void RequestDeletionUndo()
        {
            if (IsToolActive && DeletionUndoCount > 0)
            {
                m_DeletionUndoRequested = true;
                m_DeletionUndoWaitFrames = 0;
            }
        }

        private bool TryRecordVegetationForUndo(Entity entity, bool record)
        {
            if (!EntityManager.HasComponent<Plant>(entity) ||
                !EntityManager.HasComponent<PrefabRef>(entity) ||
                !EntityManager.HasComponent<Transform>(entity))
            {
                return false;
            }

            Entity prefab = EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab;
            if (!IsEntityUsable(prefab) || !EntityManager.HasComponent<ObjectData>(prefab))
            {
                return false;
            }

            bool hadOwner = EntityManager.HasComponent<Owner>(entity);
            Entity parent = hadOwner
                ? EntityManager.GetComponentData<Owner>(entity).m_Owner
                : Entity.Null;
            bool hasIndexedParent = m_SpatialAssetVegetation.TryGetValue(entity, out Entity indexedParent);
            if (!hadOwner && hasIndexedParent)
            {
                parent = indexedParent;
            }

            if ((hadOwner || hasIndexedParent) && !IsRestorableVegetationParent(parent, preview: !record))
            {
                return false;
            }

            Attached? attachment = ReadUndoComponent<Attached>(entity);
            if (attachment is Attached attached && (parent == Entity.Null || attached.m_Parent != parent))
            {
                return false;
            }

            SubObject? parentEntry = null;
            if (parent != Entity.Null && EntityManager.HasBuffer<SubObject>(parent))
            {
                DynamicBuffer<SubObject> children = EntityManager.GetBuffer<SubObject>(parent, true);
                for (int index = 0; index < children.Length; index++)
                {
                    if (children[index].m_SubObject == entity)
                    {
                        parentEntry = children[index];
                        break;
                    }
                }
            }

            if (hasIndexedParent && !parentEntry.HasValue)
            {
                return false;
            }

            if (!record)
            {
                return true;
            }

            m_VegetationUndo.Add(new VegetationSnapshot
            {
                Original = entity,
                Prefab = prefab,
                Transform = EntityManager.GetComponentData<Transform>(entity),
                Plant = EntityManager.GetComponentData<Plant>(entity),
                Tree = ReadUndoComponent<Tree>(entity),
                Elevation = ReadUndoComponent<Elevation>(entity),
                Seed = ReadUndoComponent<PseudoRandomSeed>(entity),
                Parent = parent,
                HadOwner = hadOwner,
                ParentEntry = parentEntry,
                Relative = ReadUndoComponent<Relative>(entity),
                Attachment = attachment,
                ParentTransform = parent == Entity.Null ? null : ReadUndoComponent<Transform>(parent),
                ParentPrefab = parent == Entity.Null ? null : ReadUndoComponent<PrefabRef>(parent)
            });
            return true;
        }

        private bool IsRestorableVegetationParent(Entity parent, bool preview = false)
        {
            bool foundBuilding = false;
            for (int depth = 0; depth < 8; depth++)
            {
                if (!IsEntityUsable(parent, allowOverridden: true) ||
                    IsPendingUndoDeletion(parent, preview) ||
                    IsNetworkEntity(parent))
                {
                    return false;
                }

                foundBuilding |= IsBuildingEntity(parent) ||
                    EntityManager.HasComponent<Game.Buildings.Park>(parent);
                if (!EntityManager.HasComponent<Owner>(parent))
                {
                    return foundBuilding;
                }

                parent = EntityManager.GetComponentData<Owner>(parent).m_Owner;
            }

            return false;
        }

        private T? ReadUndoComponent<T>(Entity entity)
            where T : unmanaged, IComponentData
        {
            return EntityManager.HasComponent<T>(entity)
                ? EntityManager.GetComponentData<T>(entity)
                : (T?)null;
        }

        private const int kDeletionUndoWaitFrameLimit = 60;
        private int m_DeletionUndoWaitFrames;

        private Entity FindPendingUndoOriginal()
        {
            if (m_PendingDeletion == null || m_PendingDeletion.Count == 0)
            {
                return Entity.Null;
            }

            foreach (NetworkSnapshot saved in m_NetworkUndo)
            {
                if (m_PendingDeletion.Contains(saved.Original)) return saved.Original;
                if (m_PendingDeletion.Contains(saved.Edge.m_Start)) return saved.Edge.m_Start;
                if (m_PendingDeletion.Contains(saved.Edge.m_End)) return saved.Edge.m_End;
            }

            foreach (BuildingSnapshot snapshot in m_BuildingUndo)
            {
                if (m_PendingDeletion.Contains(snapshot.Original)) return snapshot.Original;
            }

            foreach (VegetationSnapshot snapshot in m_VegetationUndo)
            {
                if (m_PendingDeletion.Contains(snapshot.Original)) return snapshot.Original;
            }

            foreach (CarSnapshot snapshot in m_CarUndo)
            {
                if (m_PendingDeletion.Contains(snapshot.Original)) return snapshot.Original;
                if (snapshot.Trailers == null) continue;
                foreach (TrailerSnapshot trailer in snapshot.Trailers)
                {
                    if (m_PendingDeletion.Contains(trailer.Original)) return trailer.Original;
                }
            }

            foreach (DecorationSnapshot snapshot in m_DecorationUndo)
            {
                if (m_PendingDeletion.Contains(snapshot.Original)) return snapshot.Original;
            }

            foreach (SurfaceSnapshot snapshot in m_SurfaceUndo)
            {
                if (m_PendingDeletion.Contains(snapshot.Original)) return snapshot.Original;
            }

            return FindPendingSubElementLane();
        }

        // One failing snapshot is skipped instead of blocking every later undo click.
        private bool TryRestoreForUndo(System.Func<bool> restore, Entity original, string kind)
        {
            try
            {
                return restore();
            }
            catch (System.Exception exception)
            {
                SafeLogError($"Deletion undo: could not restore {kind} {DescribeUndoEntity(original)}: {exception}");
                return false;
            }
        }

        private string DescribeUndoEntity(Entity entity)
        {
            if (entity == Entity.Null || !EntityManager.Exists(entity))
            {
                return $"entity {entity.Index}:{entity.Version} (removed)";
            }

            string prefabName = "unknown prefab";
            if (EntityManager.HasComponent<PrefabRef>(entity) &&
                m_PrefabSystem.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab, out PrefabBase prefab) &&
                prefab != null)
            {
                prefabName = prefab.name;
            }

            return $"entity {entity.Index}:{entity.Version} ({prefabName}, deleted {EntityManager.HasComponent<Deleted>(entity)}, " +
                $"owned {EntityManager.HasComponent<Owner>(entity)})";
        }

        private bool ProcessDeletionUndo()
        {
            if (!m_DeletionUndoRequested)
            {
                return false;
            }

            // Wait for the tool's deletion commands to be applied before adding replacements.
            Entity pending = FindPendingUndoOriginal();
            if (pending != Entity.Null)
            {
                if (++m_DeletionUndoWaitFrames < kDeletionUndoWaitFrameLimit)
                {
                    return true;
                }

                // A deletion that never completes must not lock undo and the brush.
                SafeLogWarn($"Deletion undo: {DescribeUndoEntity(pending)} was still waiting for deletion after " +
                    $"{kDeletionUndoWaitFrameLimit} frames. Unfinished deletions are skipped.");
                m_PendingDeletion.RemoveWhere(entity =>
                    EntityManager.Exists(entity) && !EntityManager.HasComponent<Deleted>(entity));
            }

            m_DeletionUndoWaitFrames = 0;
            m_DeletionUndoRequested = false;
            ResetContinuousDeleteState();
            CancelLargeSelectionConfirmation();
            RestoreParkedDeletionUndoStep();

            int restored = 0;
            int skipped = 0;
            HashSet<Entity> restoredChildren = new();
            try
            {
                Dictionary<Entity, Entity> restoredNetworks = RestoreNetworksForUndo(ref restored, ref skipped);
                if (m_BuildingUndo.Count > 0)
                {
                    HashSet<float3> occupied = GetOccupiedBuildingPositions();
                    while (m_BuildingUndo.Count > 0)
                    {
                        int last = m_BuildingUndo.Count - 1;
                        BuildingSnapshot snapshot = m_BuildingUndo[last];
                        if (restoredNetworks.TryGetValue(snapshot.OriginalRoad, out Entity restoredRoad))
                        {
                            snapshot.OriginalRoad = restoredRoad;
                        }
                        if (!occupied.Contains(snapshot.Transform.m_Position) &&
                            TryRestoreForUndo(() => RestoreBuilding(snapshot), snapshot.Original, "building"))
                        {
                            occupied.Add(snapshot.Transform.m_Position);
                            restored++;
                        }
                        else
                        {
                            skipped++;
                        }

                        m_BuildingUndo.RemoveAt(last);
                    }
                }

                while (m_SurfaceUndo.Count > 0)
                {
                    int last = m_SurfaceUndo.Count - 1;
                    SurfaceSnapshot surface = m_SurfaceUndo[last];
                    if (TryRestoreForUndo(() => RestoreSurface(surface), surface.Original, "surface"))
                    {
                        restored++;
                    }
                    else
                    {
                        skipped++;
                    }
                    m_SurfaceUndo.RemoveAt(last);
                }

                Dictionary<Entity, Entity> restoredObjects = RestoreDecorationsForUndo(restoredChildren, ref restored, ref skipped);
                RestoreSubElementLanes(restoredNetworks, restoredObjects, ref restored, ref skipped);

                while (m_VegetationUndo.Count > 0)
                {
                    int last = m_VegetationUndo.Count - 1;
                    VegetationSnapshot snapshot = m_VegetationUndo[last];

                    if (TryRestoreForUndo(() => RestoreVegetation(snapshot, restoredChildren), snapshot.Original, "plant"))
                    {
                        restored++;
                    }
                    else
                    {
                        skipped++;
                    }

                    m_VegetationUndo.RemoveAt(last);
                }

                while (m_CarUndo.Count > 0)
                {
                    int last = m_CarUndo.Count - 1;
                    CarSnapshot car = m_CarUndo[last];
                    if (TryRestoreForUndo(() => RestoreCar(car), car.Original, "car"))
                    {
                        restored++;
                    }
                    else
                    {
                        skipped++;
                    }

                    m_CarUndo.RemoveAt(last);
                }
            }
            finally
            {
                if (restored > 0)
                {
                    ClearSelectionPreview();
                    RequestSpatialIndexSync();
                }
            }

            m_LastUndoRestored = restored;
            m_LastUndoSkipped = skipped;
            SafeLogInfo($"Deletion undo: restored {restored}, skipped {skipped}, without undo {m_LastDeletionWithoutUndo}, " +
                $"steps left {DeletionUndoSteps}.");
            return true;
        }

        private void SetUndoComponent<T>(Entity entity, T component)
            where T : unmanaged, IComponentData
        {
            if (EntityManager.HasComponent<T>(entity))
            {
                EntityManager.SetComponentData(entity, component);
            }
            else
            {
                EntityManager.AddComponentData(entity, component);
            }
        }

        private bool RestoreVegetation(VegetationSnapshot snapshot, HashSet<Entity> restoredChildren)
        {
            if (IsEntityUsable(snapshot.Original, allowOverridden: true) ||
                !IsEntityUsable(snapshot.Prefab) ||
                !EntityManager.HasComponent<ObjectData>(snapshot.Prefab))
            {
                return false;
            }

            Transform placement = snapshot.Transform;
            int parentEntryIndex = -1;
            if (snapshot.Parent != Entity.Null)
            {
                if (!IsRestorableVegetationParent(snapshot.Parent) ||
                    (snapshot.ParentPrefab is PrefabRef parentPrefab &&
                     (!EntityManager.HasComponent<PrefabRef>(snapshot.Parent) ||
                      EntityManager.GetComponentData<PrefabRef>(snapshot.Parent).m_Prefab != parentPrefab.m_Prefab)))
                {
                    return false;
                }

                if (snapshot.ParentTransform is Transform previousParent &&
                    EntityManager.HasComponent<Transform>(snapshot.Parent))
                {
                    Transform currentParent = EntityManager.GetComponentData<Transform>(snapshot.Parent);
                    quaternion rotationDelta = math.mul(currentParent.m_Rotation, math.inverse(previousParent.m_Rotation));
                    placement.m_Position = currentParent.m_Position +
                        math.rotate(rotationDelta, placement.m_Position - previousParent.m_Position);
                    placement.m_Rotation = math.mul(rotationDelta, placement.m_Rotation);
                }

                if (snapshot.ParentEntry.HasValue &&
                    EntityManager.HasBuffer<SubObject>(snapshot.Parent))
                {
                    DynamicBuffer<SubObject> children = EntityManager.GetBuffer<SubObject>(snapshot.Parent, true);
                    for (int index = 0; index < children.Length; index++)
                    {
                        Entity child = children[index].m_SubObject;
                        if (child == snapshot.Original)
                        {
                            parentEntryIndex = index;
                        }
                        else if (!restoredChildren.Contains(child) &&
                                 IsEntityUsable(child, allowOverridden: true) &&
                                 EntityManager.HasComponent<Plant>(child) &&
                                 EntityManager.HasComponent<PrefabRef>(child) &&
                                 EntityManager.GetComponentData<PrefabRef>(child).m_Prefab == snapshot.Prefab &&
                                 EntityManager.HasComponent<Transform>(child))
                        {
                            Transform existing = EntityManager.GetComponentData<Transform>(child);
                            if (math.distancesq(existing.m_Position, placement.m_Position) < 0.0001f &&
                                math.abs(math.dot(existing.m_Rotation.value, placement.m_Rotation.value)) > 0.9999f)
                            {
                                // The game or another mod already regenerated this child.
                                return false;
                            }
                        }
                    }
                }
            }

            EntityArchetype archetype =
                EntityManager.GetComponentData<ObjectData>(snapshot.Prefab).m_Archetype;
            if (archetype.Equals(default(EntityArchetype)))
            {
                return false;
            }

            using NativeArray<Entity> plants = EntityManager.CreateEntity(archetype, 1, Allocator.Temp);
            Entity plant = plants[0];

            if (!EntityManager.HasComponent<Plant>(plant) ||
                (snapshot.Tree.HasValue && !EntityManager.HasComponent<Tree>(plant)))
            {
                EntityManager.DestroyEntity(plant);
                return false;
            }

            try
            {
                EntityManager.SetComponentData(plant, new PrefabRef(snapshot.Prefab));
                EntityManager.SetComponentData(plant, placement);
                EntityManager.SetComponentData(plant, snapshot.Plant);

                if (snapshot.Tree is Tree tree)
                {
                    EntityManager.SetComponentData(plant, tree);
                }

                if (snapshot.Elevation is Elevation elevation)
                {
                    SetUndoComponent(plant, elevation);
                }

                if (snapshot.Seed is PseudoRandomSeed seed &&
                    EntityManager.HasComponent<PseudoRandomSeed>(plant))
                {
                    EntityManager.SetComponentData(plant, seed);
                }

                if (snapshot.HadOwner)
                {
                    SetUndoComponent(plant, new Owner { m_Owner = snapshot.Parent });
                }

                if (snapshot.Relative is Relative relative)
                {
                    SetUndoComponent(plant, relative);
                }

                if (snapshot.Attachment is Attached attached)
                {
                    SetUndoComponent(plant, attached);
                }

                EntityManager.AddComponent<Updated>(plant);
                EntityManager.AddComponent<BatchesUpdated>(plant);

                if (snapshot.ParentEntry is SubObject entry)
                {
                    entry.m_SubObject = plant;
                    DynamicBuffer<SubObject> children = EntityManager.HasBuffer<SubObject>(snapshot.Parent)
                        ? EntityManager.GetBuffer<SubObject>(snapshot.Parent)
                        : EntityManager.AddBuffer<SubObject>(snapshot.Parent);

                    if (parentEntryIndex >= 0)
                    {
                        children[parentEntryIndex] = entry;
                    }
                    else
                    {
                        children.Add(entry);
                    }

                    restoredChildren.Add(plant);
                }

                return true;
            }
            catch
            {
                EntityManager.DestroyEntity(plant);
                throw;
            }
        }
    }
}
