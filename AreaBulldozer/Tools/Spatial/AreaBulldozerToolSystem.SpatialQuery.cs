using AreaBulldozer.Diagnostics;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    // Spatial index queries: candidate positions, lookups and the shape inside tests.
    public partial class AreaBulldozerToolSystem
    {
        private bool TryGetVehicleSelectionPosition(Entity entity, out float3 position)
        {
            position = default;
            if (entity == Entity.Null || !EntityManager.Exists(entity))
            {
                return false;
            }

            if (EntityManager.HasComponent<Game.Rendering.InterpolatedTransform>(entity))
            {
                position = EntityManager.GetComponentData<Game.Rendering.InterpolatedTransform>(entity).m_Position;
                if (math.all(math.isfinite(position)))
                {
                    return true;
                }
            }

            if (!EntityManager.HasComponent<Transform>(entity))
            {
                return false;
            }

            position = EntityManager.GetComponentData<Transform>(entity).m_Position;
            return math.all(math.isfinite(position));
        }

        private bool TryGetTransformPosition(
            Entity entity,
            out float2 position)
        {
            position = float2.zero;

            if (entity == Entity.Null ||
                !EntityManager.Exists(entity) ||
                !EntityManager.HasComponent<Transform>(entity))
            {
                return false;
            }

            Transform transform =
                EntityManager.GetComponentData<Transform>(entity);

            position =
                new float2(
                    transform.m_Position.x,
                    transform.m_Position.z);

            return true;
        }

        private void AddSpatialCandidate(
            in SpatialCandidate candidate)
        {
            AddMainIndexCandidate(
                candidate);

            m_SpatialIndexedObjectCount++;
            CountSpatialCandidate(candidate);
        }

        // Diagnostic per-category counters (not the object total).
        private void CountSpatialCandidate(
            in SpatialCandidate candidate)
        {
            if (candidate.IsMissingAsset)
            {
                m_SpatialMissingAssetCount++;
            }

            if (candidate.IsBuilding)
            {
                m_SpatialBuildingCount++;
            }
            else if (candidate.IsRoad)
            {
                m_SpatialRoadCount++;
            }
            else if (candidate.IsPedestrianPath)
            {
                m_SpatialPathCount++;
            }
            else if (candidate.IsRailway)
            {
                m_SpatialRailwayCount++;
            }
            else if (candidate.IsSurfaceArea)
            {
                m_SpatialSurfaceAreaCount++;
            }
            else if (candidate.IsStaticObject)
            {
                IncrementStaticCategoryCount(
                    candidate.StaticCategory,
                    ref m_SpatialGeneralPropCount,
                    ref m_SpatialStreetLightCount,
                    ref m_SpatialQuantityObjectCount,
                    ref m_SpatialBrandingObjectCount,
                    ref m_SpatialActivityLocationCount);
            }
            else if (candidate.IsSpawnLocation)
            {
                m_SpatialSpawnLocationCount++;
            }
        }

        private List<SpatialCandidate>
            GetSpatialCandidates(
                float2 center,
                float radius)
        {
            EnsureSpatialIndexReady();
            long queryStart = PerfTrace.Begin();
            PrepareHeightFilter();

            List<SpatialCandidate> candidates = m_SpatialQueryResult;
            candidates.Clear();
            m_SpatialIndex.AppendQuery(center, radius, candidates);
            AppendSpatialCurveCandidates(center, radius, candidates);
            AppendSpatialLayerCandidates(center, radius, candidates);
            if (Mod.Settings?.DeleteCars ?? false)
            {
                AddNearbyCarCandidates(candidates, center, radius);
            }

            PerfTrace.End(PerfTrace.SpatialQuery, queryStart, candidates.Count);
            return candidates;
        }

        private const float kCarPrefilterMargin = 16f;

        private void AddNearbyCarCandidates(
            List<SpatialCandidate> candidates,
            float2 center,
            float radius)
        {
            long scanStart = PerfTrace.Begin();
            int nearbyCars = 0;

            using NativeArray<Entity> cars = m_CarQuery.ToEntityArray(Allocator.Temp);
            using NativeArray<Transform> carTransforms =
                m_CarQuery.ToComponentDataArray<Transform>(Allocator.Temp);

            float radiusSquared = radius * radius;
            float coarseRadius = radius + kCarPrefilterMargin;
            float coarseRadiusSquared = coarseRadius * coarseRadius;

            for (int index = 0; index < cars.Length; index++)
            {
                float3 simulationPosition = carTransforms[index].m_Position;

                if (!(math.distancesq(simulationPosition.xz, center) <= coarseRadiusSquared))
                {
                    continue;
                }

                nearbyCars++;
                Entity car = cars[index];

                if (!IsEntityUsable(car) ||
                    (m_PendingDeletion != null && m_PendingDeletion.Contains(car)) ||
                    (m_SpatialMissingAssetsEnabled && IsMissingAssetObject(car)) ||
                    !TryGetVehicleSelectionPosition(car, out float3 visiblePosition) ||
                    math.distancesq(new float2(visiblePosition.x, visiblePosition.z), center) > radiusSquared)
                {
                    continue;
                }

                candidates.Add(new SpatialCandidate(car,
                    new float2(visiblePosition.x, visiblePosition.z), SpatialCandidateKind.Car, StaticObjectCategory.None));
            }

            PerfTrace.End(PerfTrace.CarScan, scanStart, nearbyCars);
        }

        private bool IsCandidateInsideSelection(
            in SpatialCandidate indexedCandidate,
            float2 selectionCenter,
            float selectionSize)
        {
            if (!PassesVegetationThinning(in indexedCandidate) ||
                !MatchesAssetFilter(indexedCandidate.Entity) ||
                !MatchesHeightFilter(indexedCandidate.Entity))
            {
                return false;
            }

            if (ShowingCombinedTargets) return true;
            SpatialCandidate candidate = indexedCandidate;

            if (candidate.IsCar)
            {
                if (!TryGetVehicleSelectionPosition(candidate.Entity, out float3 visiblePosition))
                {
                    return false;
                }
                candidate = new SpatialCandidate(candidate.Entity,
                    new float2(visiblePosition.x, visiblePosition.z),
                    candidate.Kind, candidate.StaticCategory);
            }
            else if (candidate.IsMissingAsset)
            {
                if (!TryGetTransformPosition(candidate.Entity, out float2 currentPosition) ||
                    !math.all(math.isfinite(currentPosition)))
                {
                    return false;
                }
                candidate = new SpatialCandidate(candidate.Entity, currentPosition,
                    candidate.Kind, candidate.StaticCategory);
            }

            float safeSize =
                math.max(
                    5f,
                    selectionSize);

            switch (CurrentSelectionShape)
            {
                case AreaBulldozerSelectionShape.Square:
                    return IsCandidateInsideSquare(
                        candidate,
                        selectionCenter,
                        safeSize,
                        SquareRotationRadians);

                case AreaBulldozerSelectionShape.Triangle:
                    return IsCandidateInsideTriangle(
                        candidate,
                        selectionCenter,
                        safeSize,
                        SquareRotationRadians);

                case AreaBulldozerSelectionShape.Polyline:
                    return IsCandidateInsidePolyline(
                        candidate,
                        CurrentLineHalfWidth);

                default:
                    return IsCandidateInsideCircle(
                        candidate,
                        selectionCenter,
                        safeSize * safeSize);
            }
        }

        private bool IsCandidateInsideCircle(
            in SpatialCandidate candidate,
            float2 circleCenter,
            float radiusSquared)
        {
            if (candidate.IsSurfaceArea)
            {
                return IsSurfaceAreaInsideCircle(
                    candidate.Entity,
                    circleCenter,
                    radiusSquared);
            }

            if (!candidate.IsSegment)
            {
                return math.distancesq(
                    candidate.Position,
                    circleCenter) <= radiusSquared;
            }

            return SelectionGeometry.IsSegmentInsideCircle(
                candidate.Position,
                candidate.EndPosition,
                circleCenter,
                radiusSquared);
        }

        private bool IsCandidateInsideSquare(
            in SpatialCandidate candidate,
            float2 squareCenter,
            float halfSize,
            float rotationRadians)
        {
            if (candidate.IsSurfaceArea)
            {
                return IsSurfaceAreaInsideSquare(
                    candidate.Entity,
                    squareCenter,
                    halfSize,
                    rotationRadians);
            }

            if (!candidate.IsSegment)
            {
                return SelectionGeometry.IsPointInsideSquare(
                    candidate.Position,
                    squareCenter,
                    halfSize,
                    rotationRadians);
            }

            return SelectionGeometry.IsSegmentInsideSquare(
                candidate.Position,
                candidate.EndPosition,
                squareCenter,
                halfSize,
                rotationRadians);
        }

        private bool IsCandidateInsideTriangle(
            in SpatialCandidate candidate,
            float2 triangleCenter,
            float cornerRadius,
            float rotationRadians)
        {
            SelectionGeometry.GetEquilateralTriangleCorners(
                triangleCenter,
                cornerRadius,
                rotationRadians,
                out float2 a,
                out float2 b,
                out float2 c);

            if (candidate.IsSurfaceArea)
            {
                return IsSurfaceAreaInsideTriangle(
                    candidate.Entity,
                    a,
                    b,
                    c);
            }

            if (!candidate.IsSegment)
            {
                return SelectionGeometry.IsPointInsideTriangle(
                    candidate.Position,
                    a,
                    b,
                    c);
            }

            return SelectionGeometry.IsSegmentInsideTriangle(
                candidate.Position,
                candidate.EndPosition,
                a,
                b,
                c);
        }

        private bool IsSurfaceAreaInsideCircle(
            Entity areaEntity,
            float2 circleCenter,
            float radiusSquared)
        {
            if (!TryGetAreaNodes(
                    areaEntity,
                    out DynamicBuffer<Game.Areas.Node> nodes))
            {
                return false;
            }

            for (int index = 0;
                 index < nodes.Length;
                 index++)
            {
                int nextIndex =
                    index + 1 < nodes.Length
                        ? index + 1
                        : 0;

                float2 start =
                    SelectionGeometry.GetAreaNodePosition(
                        nodes[index]);

                float2 end =
                    SelectionGeometry.GetAreaNodePosition(
                        nodes[nextIndex]);

                if (!math.all(math.isfinite(start)) ||
                    !math.all(math.isfinite(end)))
                {
                    return false;
                }

                if (SelectionGeometry.IsSegmentInsideCircle(
                        start,
                        end,
                        circleCenter,
                        radiusSquared))
                {
                    return true;
                }
            }

            return SelectionGeometry.IsPointInsidePolygon(
                nodes,
                circleCenter);
        }

        private bool IsSurfaceAreaInsideSquare(
            Entity areaEntity,
            float2 squareCenter,
            float halfSize,
            float rotationRadians)
        {
            if (!TryGetAreaNodes(
                    areaEntity,
                    out DynamicBuffer<Game.Areas.Node> nodes))
            {
                return false;
            }

            for (int index = 0;
                 index < nodes.Length;
                 index++)
            {
                int nextIndex =
                    index + 1 < nodes.Length
                        ? index + 1
                        : 0;

                float2 start =
                    SelectionGeometry.GetAreaNodePosition(
                        nodes[index]);

                float2 end =
                    SelectionGeometry.GetAreaNodePosition(
                        nodes[nextIndex]);

                if (!math.all(math.isfinite(start)) ||
                    !math.all(math.isfinite(end)))
                {
                    return false;
                }

                if (SelectionGeometry.IsPointInsideSquare(
                        start,
                        squareCenter,
                        halfSize,
                        rotationRadians))
                {
                    return true;
                }

                if (SelectionGeometry.IsSegmentInsideSquare(
                        start,
                        end,
                        squareCenter,
                        halfSize,
                        rotationRadians))
                {
                    return true;
                }
            }

            if (SelectionGeometry.IsPointInsidePolygon(
                    nodes,
                    squareCenter))
            {
                return true;
            }

            float2 corner0 =
                squareCenter +
                SelectionGeometry.RotateLocalToWorld(
                    new float2(-halfSize, -halfSize),
                    rotationRadians);

            float2 corner1 =
                squareCenter +
                SelectionGeometry.RotateLocalToWorld(
                    new float2(halfSize, -halfSize),
                    rotationRadians);

            float2 corner2 =
                squareCenter +
                SelectionGeometry.RotateLocalToWorld(
                    new float2(halfSize, halfSize),
                    rotationRadians);

            float2 corner3 =
                squareCenter +
                SelectionGeometry.RotateLocalToWorld(
                    new float2(-halfSize, halfSize),
                    rotationRadians);

            return
                SelectionGeometry.IsPointInsidePolygon(nodes, corner0) ||
                SelectionGeometry.IsPointInsidePolygon(nodes, corner1) ||
                SelectionGeometry.IsPointInsidePolygon(nodes, corner2) ||
                SelectionGeometry.IsPointInsidePolygon(nodes, corner3);
        }

        private bool IsSurfaceAreaInsideTriangle(
            Entity areaEntity,
            float2 a,
            float2 b,
            float2 c)
        {
            if (!TryGetAreaNodes(
                    areaEntity,
                    out DynamicBuffer<Game.Areas.Node> nodes))
            {
                return false;
            }

            for (int index = 0;
                 index < nodes.Length;
                 index++)
            {
                int nextIndex =
                    index + 1 < nodes.Length
                        ? index + 1
                        : 0;

                float2 start =
                    SelectionGeometry.GetAreaNodePosition(
                        nodes[index]);

                float2 end =
                    SelectionGeometry.GetAreaNodePosition(
                        nodes[nextIndex]);

                if (!math.all(math.isfinite(start)) ||
                    !math.all(math.isfinite(end)))
                {
                    return false;
                }

                if (SelectionGeometry.IsPointInsideTriangle(
                        start,
                        a,
                        b,
                        c) ||
                    SelectionGeometry.IsSegmentInsideTriangle(
                        start,
                        end,
                        a,
                        b,
                        c))
                {
                    return true;
                }
            }

            return
                SelectionGeometry.IsPointInsidePolygon(nodes, a) ||
                SelectionGeometry.IsPointInsidePolygon(nodes, b) ||
                SelectionGeometry.IsPointInsidePolygon(nodes, c);
        }

        private bool TryGetAreaNodes(
            Entity areaEntity,
            out DynamicBuffer<Game.Areas.Node> nodes)
        {
            nodes = default;

            if (areaEntity == Entity.Null ||
                !EntityManager.Exists(areaEntity) ||
                !EntityManager.HasBuffer<Game.Areas.Node>(
                    areaEntity))
            {
                return false;
            }

            nodes =
                EntityManager.GetBuffer<Game.Areas.Node>(
                    areaEntity,
                    true);

            return nodes.Length >= 3;
        }
    }
}
