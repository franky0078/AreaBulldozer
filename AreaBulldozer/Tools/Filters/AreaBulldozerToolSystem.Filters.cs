using Game;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.InputSystem;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {

        // Entity-Prüfungen
        private bool IsEntityUsable(
            Entity entity,
            bool allowOverridden = false)
        {
            if (entity == Entity.Null ||
                !EntityManager.Exists(entity))
            {
                return false;
            }

            if (EntityManager.HasComponent<Deleted>(
                    entity) ||
                EntityManager.HasComponent<Temp>(
                    entity) ||
                (!allowOverridden &&
                 EntityManager.HasComponent<Overridden>(
                     entity)))
            {
                return false;
            }

            return true;
        }

        private bool IsInsideCircle(
            Entity entity,
            float2 circleCenter,
            float radiusSquared)
        {
            if (!EntityManager.HasComponent<Transform>(
                    entity))
            {
                return false;
            }

            Transform transform =
                EntityManager.GetComponentData<Transform>(
                    entity);

            float2 entityPosition =
                new float2(
                    transform.m_Position.x,
                    transform.m_Position.z);

            return math.distancesq(
                entityPosition,
                circleCenter) <= radiusSquared;
        }

        private bool MatchesTreeAgeFilter(Entity entity, AreaBulldozerTreeAgeFilter filter)
        {
            if (filter == AreaBulldozerTreeAgeFilter.All)
            {
                return true;
            }

            if (!EntityManager.HasComponent<Tree>(entity))
            {
                return false;
            }

            TreeState state = EntityManager.GetComponentData<Tree>(entity).m_State;
            return filter switch
            {
                // The game stores the first growth stage as state 0.
                AreaBulldozerTreeAgeFilter.Sapling => state == (TreeState)0,
                AreaBulldozerTreeAgeFilter.Young => state == TreeState.Teen,
                AreaBulldozerTreeAgeFilter.Mature => state == TreeState.Adult,
                AreaBulldozerTreeAgeFilter.Elderly => state == TreeState.Elderly,
                AreaBulldozerTreeAgeFilter.Dead => state == TreeState.Dead,
                _ => false
            };
        }

        private bool IsOwnedObjectProtected(
            in SpatialCandidate candidate,
            in FilterSnapshot filters)
        {
            OwnerScope scope =
                ResolveOwnerScope(candidate.Entity);

            if (candidate.IsVegetation &&
                (scope != OwnerScope.None || m_SpatialAssetVegetation.ContainsKey(candidate.Entity)))
            {
                if (filters.ProtectAssetVegetation)
                {
                    return true;
                }

                // Plants of buildings and other assets follow only the asset vegetation switch; network plants keep their own switch.
                if (scope != OwnerScope.Network)
                {
                    return false;
                }
            }

            return scope switch
            {
                OwnerScope.None => false,
                OwnerScope.Building =>
                    !filters.DeleteBuildingSubObjects,
                OwnerScope.Network =>
                    !filters.DeleteNetworkSubObjects,
                OwnerScope.Other =>
                    filters.ProtectOwnedObjects,
                _ => true
            };
        }

        private bool IsCandidateOwnedObjectProtected(
            in SpatialCandidate candidate,
            in FilterSnapshot filters)
        {
            if (candidate.IsMissingAsset && filters.DeleteMissingAssets &&
                IsMissingAssetObject(candidate.Entity))
            {
                return false;
            }

            // These explicit filters target entities that normally have an owner.
            if (candidate.IsSubElement || candidate.IsCar || IsMarkerCandidate(in candidate))
            {
                return false;
            }

            if (candidate.IsStaticObject)
            {
                return filters.LooseGeneralPropsOnly &&
                       candidate.StaticCategory == StaticObjectCategory.GeneralProp &&
                       (EntityManager.HasComponent<Owner>(candidate.Entity) ||
                        EntityManager.HasComponent<Attached>(candidate.Entity) ||
                        m_SpatialLinkedProps.ContainsKey(candidate.Entity));
            }

            return IsOwnedObjectProtected(
                in candidate,
                in filters);
        }


        private OwnerScope ResolveOwnerScope(
            Entity entity)
        {
            Entity current = entity;
            bool hadOwner = false;


            for (int depth = 0; depth < 8; depth++)
            {
                if (current == Entity.Null ||
                    !EntityManager.Exists(current) ||
                    !EntityManager.HasComponent<Owner>(current))
                {
                    return hadOwner
                        ? OwnerScope.Other
                        : OwnerScope.None;
                }

                Owner owner =
                    EntityManager.GetComponentData<Owner>(current);

                if (owner.m_Owner == Entity.Null ||
                    !EntityManager.Exists(owner.m_Owner))
                {
                    return OwnerScope.Other;
                }

                hadOwner = true;
                current = owner.m_Owner;

                if (IsBuildingEntity(current))
                {
                    return OwnerScope.Building;
                }

                if (IsNetworkEntity(current))
                {
                    return OwnerScope.Network;
                }
            }

            return OwnerScope.Other;
        }

        private bool IsBuildingEntity(
            Entity entity)
        {
            if (entity == Entity.Null ||
                !EntityManager.Exists(entity))
            {
                return false;
            }

            if (EntityManager.HasComponent<
                    Game.Buildings.Building>(entity))
            {
                return true;
            }

            // Cached per prefab.
            return TryGetExistingPrefab(entity, out Entity prefab) &&
                   HasPrefabTrait(prefab, PrefabTraits.BuildingPrefab);
        }

        private bool IsRootBuildingEntity(
            Entity entity)
        {
            if (!IsBuildingEntity(entity))
            {
                return false;
            }

            if (!EntityManager.HasComponent<Owner>(entity))
            {
                return true;
            }

            Owner owner =
                EntityManager.GetComponentData<Owner>(entity);

            if (owner.m_Owner == Entity.Null ||
                !EntityManager.Exists(owner.m_Owner))
            {
                return true;
            }

            return !IsBuildingEntity(owner.m_Owner);
        }

        private bool TryGetOwningRootBuilding(
            Entity entity,
            out Entity buildingEntity)
        {
            buildingEntity = Entity.Null;
            Entity current = entity;

            for (int depth = 0; depth < 8; depth++)
            {
                if (current == Entity.Null ||
                    !EntityManager.Exists(current) ||
                    !EntityManager.HasComponent<Owner>(current))
                {
                    return false;
                }

                Owner owner =
                    EntityManager.GetComponentData<Owner>(current);

                current = owner.m_Owner;

                if (current == Entity.Null ||
                    !EntityManager.Exists(current))
                {
                    return false;
                }

                if (IsRootBuildingEntity(current))
                {
                    buildingEntity = current;
                    return true;
                }
            }

            return false;
        }

        private bool IsNetworkEntity(
            Entity entity)
        {
            if (entity == Entity.Null ||
                !EntityManager.Exists(entity))
            {
                return false;
            }

            if (EntityManager.HasComponent<
                    Game.Net.Edge>(entity) ||
                EntityManager.HasComponent<
                    Game.Net.Node>(entity))
            {
                return true;
            }

            return TryGetExistingPrefab(entity, out Entity prefab) &&
                   HasPrefabTrait(prefab, PrefabTraits.NetPrefab);
        }

        private bool TryGetPrefabBase(
            Entity entity,
            out PrefabBase prefabBase)
        {
            prefabBase = null;

            if (entity == Entity.Null ||
                !EntityManager.Exists(entity) ||
                !EntityManager.HasComponent<PrefabRef>(entity))
            {
                return false;
            }

            PrefabRef prefabRef =
                EntityManager.GetComponentData<PrefabRef>(entity);

            return prefabRef.m_Prefab != Entity.Null &&
                   m_PrefabSystem.TryGetPrefab(
                       prefabRef.m_Prefab,
                       out prefabBase) &&
                   prefabBase != null;
        }


        private bool TryGetNetworkPrefab(Entity entity, out Entity prefab)
        {
            prefab = Entity.Null;
            if (entity == Entity.Null || !EntityManager.Exists(entity) ||
                !EntityManager.HasComponent<Edge>(entity) ||
                !EntityManager.HasComponent<PrefabRef>(entity))
            {
                return false;
            }

            prefab = EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab;
            return IsEntityUsable(prefab) && EntityManager.HasComponent<NetData>(prefab);
        }

        private bool IsMainNetworkEdge(Entity entity)
        {
            if (!EntityManager.HasComponent<Owner>(entity))
            {
                return true;
            }

            Entity owner = EntityManager.GetComponentData<Owner>(entity).m_Owner;
            return owner == Entity.Null || IsAggregateOwner(entity);
        }

        private bool IsMainRoadEdgeEntity(Entity entity)
        {
            if (!TryGetNetworkPrefab(entity, out Entity prefab) || !IsMainNetworkEdge(entity))
            {
                return false;
            }

            if (EntityManager.HasComponent<RoadData>(prefab))
            {
                return true;
            }

            Game.Net.Layer layers = EntityManager.GetComponentData<NetData>(prefab).m_RequiredLayers;
            if ((layers & (Game.Net.Layer.Road | Game.Net.Layer.PublicTransportRoad)) != 0)
            {
                return true;
            }

            // Name/type based path and railway detection is cached per prefab.
            return EntityManager.HasComponent<Road>(entity) &&
                HasPrefabTrait(prefab, PrefabTraits.HasPrefabBase) &&
                !HasPrefabTrait(prefab, PrefabTraits.PedestrianPath) &&
                !HasPrefabTrait(prefab, PrefabTraits.RailwayTrack);
        }

        private bool IsMainPedestrianPathEdgeEntity(Entity entity)
        {
            if (!TryGetNetworkPrefab(entity, out Entity prefab) || !IsMainNetworkEdge(entity) ||
                EntityManager.HasComponent<RoadData>(prefab))
            {
                return false;
            }

            Game.Net.Layer layers = EntityManager.GetComponentData<NetData>(prefab).m_RequiredLayers;
            return EntityManager.HasComponent<PathwayData>(prefab) || (layers & Game.Net.Layer.Pathway) != 0 ||
                HasPrefabTrait(prefab, PrefabTraits.PedestrianPath);
        }

        private bool IsMainRailwayEdgeEntity(Entity entity)
        {
            if (!TryGetNetworkPrefab(entity, out Entity prefab) || !IsMainNetworkEdge(entity) ||
                EntityManager.HasComponent<RoadData>(prefab) || EntityManager.HasComponent<PathwayData>(prefab))
            {
                return false;
            }

            Game.Net.Layer layers = EntityManager.GetComponentData<NetData>(prefab).m_RequiredLayers;
            return (layers & (Game.Net.Layer.TrainTrack | Game.Net.Layer.SubwayTrack | Game.Net.Layer.TramTrack)) != 0 ||
                HasPrefabTrait(prefab, PrefabTraits.RailwayTrack);
        }

        private const Game.Net.Layer kUtilityLayers =
            Game.Net.Layer.PowerlineLow | Game.Net.Layer.PowerlineHigh |
            Game.Net.Layer.WaterPipe | Game.Net.Layer.SewagePipe | Game.Net.Layer.StormwaterPipe;

        private const Game.Net.Layer kNonUtilityLayers =
            Game.Net.Layer.Road | Game.Net.Layer.PublicTransportRoad | Game.Net.Layer.Pathway |
            Game.Net.Layer.TrainTrack | Game.Net.Layer.TramTrack | Game.Net.Layer.SubwayTrack |
            Game.Net.Layer.Fence;

        // Standalone power lines and pipes only (no owner, no road, rail or path layer).
        private bool IsMainUtilityEdgeEntity(Entity entity)
        {
            if (!TryGetNetworkPrefab(entity, out Entity prefab) || !IsMainNetworkEdge(entity) ||
                EntityManager.HasComponent<Road>(entity) ||
                EntityManager.HasComponent<RoadData>(prefab) || EntityManager.HasComponent<PathwayData>(prefab))
            {
                return false;
            }

            Game.Net.Layer layers = EntityManager.GetComponentData<NetData>(prefab).m_RequiredLayers;
            return (layers & kUtilityLayers) != 0 && (layers & kNonUtilityLayers) == 0;
        }

        private bool MatchesBuildingConditionFilter(Entity entity, AreaBulldozerBuildingConditionFilter filter)
        {
            return filter switch
            {
                AreaBulldozerBuildingConditionFilter.Abandoned =>
                    EntityManager.HasComponent<Game.Buildings.Abandoned>(entity),
                AreaBulldozerBuildingConditionFilter.Destroyed =>
                    EntityManager.HasComponent<Game.Common.Destroyed>(entity),
                AreaBulldozerBuildingConditionFilter.Condemned =>
                    EntityManager.HasComponent<Game.Buildings.Condemned>(entity),
                _ => true
            };
        }

        // Undo would rebuild these as intact buildings.
        private bool IsDamagedOrAbandonedBuilding(Entity entity) =>
            EntityManager.HasComponent<Game.Buildings.Abandoned>(entity) ||
            EntityManager.HasComponent<Game.Common.Destroyed>(entity) ||
            EntityManager.HasComponent<Game.Buildings.Condemned>(entity);

        private bool IsAggregateOwner(
            Entity entity)
        {
            if (!EntityManager.HasComponent<Owner>(entity))
            {
                return false;
            }

            Owner owner =
                EntityManager.GetComponentData<Owner>(entity);

            return owner.m_Owner != Entity.Null &&
                   EntityManager.Exists(owner.m_Owner) &&
                   EntityManager.HasComponent<Aggregate>(
                       owner.m_Owner) &&
                   EntityManager.HasBuffer<AggregateElement>(
                       owner.m_Owner);
        }


        private static bool IsPrefabDerivedFrom(
            PrefabBase prefabBase,
            string typeName)
        {
            for (System.Type type = prefabBase?.GetType();
                 type != null;
                 type = type.BaseType)
            {
                if (type.Name == typeName)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPedestrianPathPrefab(
            PrefabBase prefabBase)
        {
            if (prefabBase == null)
            {
                return false;
            }

            if (IsPrefabDerivedFrom(
                    prefabBase,
                    "PathwayPrefab"))
            {
                return true;
            }


            if (!(prefabBase is NetPrefab) &&
                !(prefabBase is RoadPrefab))
            {
                return false;
            }

            string prefabName =
                (prefabBase.name ?? string.Empty)
                    .Trim()
                    .ToLowerInvariant();

            string typeName =
                prefabBase
                    .GetType()
                    .Name
                    .ToLowerInvariant();

            bool pathLike =
                typeName.Contains("pedestrian") ||
                typeName.Contains("footpath") ||
                typeName.Contains("pathway") ||
                prefabName.Contains("pedestrian") ||
                prefabName.Contains("footpath") ||
                prefabName.Contains("foot path") ||
                prefabName.Contains("walkway") ||
                prefabName.Contains("walking path") ||
                prefabName.Contains("pathway") ||
                prefabName.Contains("gravel path") ||
                prefabName.Contains("paved path") ||
                prefabName.Contains("invisible path") ||
                prefabName.EndsWith(" path") ||
                prefabName.StartsWith("path ");

            if (!pathLike)
            {
                return false;
            }

            return
                !prefabName.Contains("track") &&
                !prefabName.Contains("rail") &&
                !prefabName.Contains("train") &&
                !prefabName.Contains("subway") &&
                !prefabName.Contains("metro") &&
                !prefabName.Contains("tram") &&
                !prefabName.Contains("water pipe") &&
                !prefabName.Contains("sewage") &&
                !prefabName.Contains("power line") &&
                !prefabName.Contains("electricity") &&
                !prefabName.Contains("marker");
        }

        private static bool IsRailwayTrackPrefab(
            PrefabBase prefabBase)
        {
            if (prefabBase == null)
            {
                return false;
            }

            if (IsPedestrianPathPrefab(prefabBase))
            {
                return false;
            }

            if (IsPrefabDerivedFrom(
                    prefabBase,
                    "TrackPrefab"))
            {
                return true;
            }

            if (!(prefabBase is NetPrefab) &&
                !(prefabBase is RoadPrefab))
            {
                return false;
            }

            string prefabName =
                (prefabBase.name ?? string.Empty)
                    .Trim()
                    .ToLowerInvariant();

            string typeName =
                prefabBase
                    .GetType()
                    .Name
                    .ToLowerInvariant();

            bool railwayLike =
                typeName.Contains("track") ||
                typeName.Contains("rail") ||
                prefabName.Contains("train track") ||
                prefabName.Contains("rail track") ||
                prefabName.Contains("railway") ||
                prefabName.Contains("rail road") ||
                prefabName.Contains("railroad") ||
                prefabName.Contains("subway track") ||
                prefabName.Contains("metro track") ||
                prefabName.Contains("tram track") ||
                prefabName.Contains("streetcar track") ||
                prefabName.Contains("train rail") ||
                prefabName.EndsWith(" track") ||
                prefabName.StartsWith("track ");

            if (!railwayLike)
            {
                return false;
            }

            return
                !prefabName.Contains("water pipe") &&
                !prefabName.Contains("sewage") &&
                !prefabName.Contains("power line") &&
                !prefabName.Contains("electricity") &&
                !prefabName.Contains("marker") &&
                !prefabName.Contains("parking") &&
                !prefabName.Contains("fence") &&
                !prefabName.Contains("hedge");
        }


        private bool IsStaticObjectEntity(
            Entity entity)
        {
            if (entity == Entity.Null ||
                !EntityManager.Exists(entity))
            {
                return false;
            }

            // First protection layer:
            if (EntityManager.HasComponent<
                    Game.Buildings.Building>(entity))
            {
                return false;
            }

            // Second protection layer (cached per prefab): a StaticObjectPrefab that is not a BuildingPrefab.
            return TryGetExistingPrefab(entity, out Entity prefab) &&
                   HasPrefabTrait(prefab, PrefabTraits.StaticObject);
        }
    }
}
