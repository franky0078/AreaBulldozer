using AreaBulldozer.Diagnostics;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private void UpdateSelectionPreviewIfNeeded(bool rotating)
        {
            if (!HasValidPosition ||
                Mod.Settings == null)
            {
                ClearSelectionPreview();
                return;
            }

            FilterSnapshot filters =
                FilterSnapshot.FromSettings(
                    Mod.Settings);

            AreaBulldozerSelectionShape selectionShape =
                CurrentSelectionShape;

            bool polylineHasNoStart =
                selectionShape ==
                    AreaBulldozerSelectionShape.Polyline &&
                !HasPolylineStart;

            if (polylineHasNoStart)
            {
                ClearSelectionPreview(
                    resetPreviewState: false);

                m_LastPreviewSelectionShape =
                    selectionShape;

                m_LastPreviewLineWidth =
                    CurrentLineWidth;

                m_LastPreviewUseCurvedPolyline =
                    UseCurvedPolyline;

                m_LastPreviewPolylineRounding =
                    CurrentPolylineRounding;

                m_LastPreviewPosition =
                    CurrentPosition;

                return;
            }

            if (!filters.HasAnyPrimaryFilter)
            {
                ClearSelectionPreview();
                return;
            }

            float radius =
                CurrentRadius;

            float currentTime =
                UnityEngine.Time.unscaledTime;

            bool rotationChanged =
                math.abs(
                    math.atan2(
                        math.sin(
                            SquareRotationRadians -
                            m_LastPreviewSquareRotationRadians),
                        math.cos(
                            SquareRotationRadians -
                            m_LastPreviewSquareRotationRadians))) >
                math.radians(0.05f);

            bool radiusChanged =
                math.abs(
                    radius -
                    m_LastPreviewRadius) > 0.01f;

            bool lineWidthChanged =
                CurrentLineWidth !=
                m_LastPreviewLineWidth;

            bool polylineCurveModeChanged =
                UseCurvedPolyline !=
                m_LastPreviewUseCurvedPolyline;

            bool polylineRoundingChanged =
                CurrentPolylineRounding !=
                m_LastPreviewPolylineRounding;

            bool shapeChanged =
                selectionShape !=
                m_LastPreviewSelectionShape;

            bool filtersChanged =
                filters !=
                m_LastFilterSnapshot;

            float2 currentPosition =
                new float2(
                    CurrentPosition.x,
                    CurrentPosition.z);

            float2 previousPosition =
                new float2(
                    m_LastPreviewPosition.x,
                    m_LastPreviewPosition.z);

            float movementThresholdSquared =
                kPreviewMoveThreshold *
                kPreviewMoveThreshold;

            bool movedEnough =
                math.distancesq(
                    currentPosition,
                    previousPosition) >=
                movementThresholdSquared;

            bool selectionChanged = movedEnough || radiusChanged || rotationChanged ||
                lineWidthChanged || polylineCurveModeChanged || polylineRoundingChanged ||
                shapeChanged || filtersChanged;

            // Cars can move, trees age and buildings change state even with a still cursor.
            if (!selectionChanged && !filters.DeleteCars &&
                filters.TreeAgeFilter == AreaBulldozerTreeAgeFilter.All &&
                filters.BuildingConditionFilter == AreaBulldozerBuildingConditionFilter.All)
            {
                return;
            }

            if (!radiusChanged &&
                (!rotationChanged || (rotating && filters.DeleteCars)) &&
                !lineWidthChanged &&
                !polylineCurveModeChanged &&
                !polylineRoundingChanged &&
                !shapeChanged &&
                !filtersChanged &&
                currentTime <
                    m_NextPreviewUpdateTime)
            {
                return;
            }

            if (m_LargeSelectionConfirmationPending &&
                !UsePolylineBrush && selectionChanged)
            {
                CancelLargeSelectionConfirmation();
            }

            UpdateSelectionPreview(
                in filters);

            m_LastPreviewPosition =
                CurrentPosition;

            m_LastPreviewRadius =
                radius;

            m_LastPreviewSelectionShape =
                selectionShape;

            m_LastPreviewSquareRotationRadians =
                SquareRotationRadians;

            m_LastPreviewLineWidth =
                CurrentLineWidth;

            m_LastPreviewUseCurvedPolyline =
                UseCurvedPolyline;

            m_LastPreviewPolylineRounding =
                CurrentPolylineRounding;

            m_LastFilterSnapshot =
                filters;

            m_NextPreviewUpdateTime =
                currentTime +
                kPreviewUpdateInterval;
        }

        private readonly HashSet<Entity> m_PreviewSelectedBuildings = new();

        // Further segments of an already decided entity are skipped.
        private readonly HashSet<Entity> m_PreviewSegmentEntities = new();

        private readonly HashSet<Entity> m_PreviewUtilityEdges = new();

        private void UpdateSelectionPreview(
            in FilterSnapshot filters)
        {
            if (m_HighlightedEntities == null ||
                m_NextHighlightedEntities == null)
            {
                return;
            }

            long previewStart = PerfTrace.Begin();

            m_NextHighlightedEntities.Clear();
            m_PreviewUndoTargets.Clear();

            float radius =
                CurrentRadius;

            float2 selectionCenter =
                CurrentSelectionCenter;

            List<SpatialCandidate> candidates =
                ShowingCombinedTargets ? ReviewedCandidates() : GetSpatialCandidates(
                    selectionCenter,
                    CurrentSpatialQueryRadius);

            HashSet<Entity> selectedBuildings =
                m_PreviewSelectedBuildings;

            selectedBuildings.Clear();
            m_PreviewSegmentEntities.Clear();

            bool hasSelectedEdges = false;
            if (filters.DeleteBuildings)
            {
                foreach (
                    SpatialCandidate candidate
                    in candidates)
                {
                    if (!candidate.IsBuilding ||
                        !IsCandidateInsideSelection(
                            in candidate,
                            selectionCenter,
                            radius) ||
                        !IsEntityUsable(candidate.Entity) ||
                        !MatchesBuildingConditionFilter(candidate.Entity, filters.BuildingConditionFilter) ||
                        (m_PendingDeletion != null &&
                         m_PendingDeletion.Contains(
                             candidate.Entity)))
                    {
                        continue;
                    }

                    selectedBuildings.Add(
                        candidate.Entity);
                }
            }

            foreach (
                SpatialCandidate candidate
                in candidates)
            {
                Entity entity =
                    candidate.Entity;

                if (candidate.IsMissingAsset)
                {
                    // Recheck at use time; an asset may have become available again.
                    if (!filters.DeleteMissingAssets || !IsMissingAssetObject(candidate.Entity))
                    {
                        continue;
                    }
                }
                else if (candidate.IsBuilding)
                {
                    if (!filters.DeleteBuildings ||
                        !MatchesBuildingConditionFilter(entity, filters.BuildingConditionFilter))
                    {
                        continue;
                    }
                }
                else if (candidate.IsCar)
                {
                    if (!filters.DeleteCars)
                    {
                        continue;
                    }
                }
                else if (candidate.IsRoad)
                {
                    if (!filters.DeleteRoads)
                    {
                        continue;
                    }
                }
                else if (candidate.IsPedestrianPath)
                {
                    if (!filters.DeletePaths)
                    {
                        continue;
                    }
                }
                else if (candidate.IsRailway)
                {
                    if (!filters.DeleteRailways)
                    {
                        continue;
                    }
                }
                else if (candidate.IsUtility)
                {
                    if (!filters.DeleteUtilities)
                    {
                        continue;
                    }
                }
                else if (candidate.IsSurfaceArea)
                {
                    if (!filters.DeleteSurfaces)
                    {
                        continue;
                    }
                }
                else if (candidate.IsStaticObject)
                {
                    if (!IsStaticCategoryEnabled(
                            candidate.StaticCategory,
                            in filters))
                    {
                        continue;
                    }
                }
                else if (candidate.IsSpawnLocation)
                {
                    if (!filters.DeleteStaticObjects ||
                        !filters.DeleteSpawnLocations)
                    {
                        continue;
                    }
                }
                else if (candidate.IsAssetLane)
                {
                    if (!filters.DeleteStaticObjects ||
                        !filters.DeleteMarkerNetworks)
                    {
                        continue;
                    }
                }
                else if (candidate.IsSubElement)
                {
                    if (!filters.DeleteSubElements)
                    {
                        continue;
                    }
                }
                else if (!filters.DeleteTrees)
                {
                    continue;
                }

                if (candidate.IsSegment &&
                    m_PreviewSegmentEntities.Contains(entity))
                {
                    continue;
                }

                if (!IsCandidateInsideSelection(
                        in candidate,
                        selectionCenter,
                        radius))
                {
                    continue;
                }

                if (candidate.IsSegment)
                {
                    m_PreviewSegmentEntities.Add(entity);
                }

                if (!IsSelectionCandidateUsable(in candidate, in filters))
                {
                    continue;
                }

                if (m_PendingDeletion != null &&
                    m_PendingDeletion.Contains(entity))
                {
                    continue;
                }

                if (IsMarkerCandidate(in candidate) && !MatchesCurrentMarkerType(in candidate))
                {
                    continue;
                }

                if (candidate.IsVegetation &&
                    !MatchesTreeAgeFilter(entity, filters.TreeAgeFilter))
                {
                    continue;
                }

                if (selectedBuildings.Count != 0 &&
                    !candidate.IsBuilding &&
                    !candidate.IsRoad &&
                    !candidate.IsPedestrianPath &&
                    !candidate.IsRailway &&
                    !candidate.IsUtility &&
                    TryGetOwningRootBuilding(
                        entity,
                        out Entity owningBuilding) &&
                    selectedBuildings.Contains(
                        owningBuilding))
                {
                    continue;
                }

                if (candidate.IsSubElement && !CanSelectSubElement(entity, selectedBuildings))
                {
                    continue;
                }

                if (!candidate.IsBuilding &&
                    !candidate.IsRoad &&
                    !candidate.IsPedestrianPath &&
                    !candidate.IsRailway &&
                    !candidate.IsUtility &&
                    IsCandidateOwnedObjectProtected(
                        in candidate,
                        in filters))
                {
                    continue;
                }

                if (candidate.IsCar)
                {
                    entity = GetSelectedCarRoot(entity);
                    if (m_PendingDeletion != null && m_PendingDeletion.Contains(entity))
                    {
                        continue;
                    }

                    if (!m_CapturingArea && EntityManager.HasBuffer<Game.Vehicles.LayoutElement>(entity))
                    {
                        var layout = EntityManager.GetBuffer<Game.Vehicles.LayoutElement>(entity, true);
                        for (int i = 0; i < layout.Length; i++)
                        {
                            Entity member = layout[i].m_Vehicle;
                            if (IsEntityUsable(member) &&
                                (m_PendingDeletion == null || !m_PendingDeletion.Contains(member)))
                            {
                                AddEntityToNextPreview(member);
                            }
                        }
                    }
                }

                if (IsDeletionEdge(in candidate))
                {
                    if (!IsValidDeletionEdge(entity)) continue;
                    hasSelectedEdges = true;
                }

                if (!m_PreviewUndoTargets.ContainsKey(entity))
                {
                    m_PreviewUndoTargets.Add(entity, candidate);
                }

                if (m_CapturingArea) continue;
                if (candidate.IsBuilding)
                {
                    AddBuildingPreviewHierarchy(entity);
                    continue;
                }

                if (candidate.IsUtility)
                {
                    m_PreviewUtilityEdges.Add(entity);
                    AddNetworkPreviewParts(entity);
                    continue;
                }

                if (candidate.IsAssetLane &&
                    (IsStandaloneAssetLane(entity) || IsAssetMarkerNetwork(entity)) &&
                    EntityManager.HasBuffer<Game.Net.SubLane>(entity))
                {
                    var subLanes = EntityManager.GetBuffer<Game.Net.SubLane>(entity, true);
                    for (int i = 0; i < subLanes.Length; i++)
                    {
                        Entity lane = subLanes[i].m_SubLane;
                        if (IsEntityUsable(lane, allowOverridden: true) && IsAssetLaneMarker(lane))
                        {
                            AddEntityToNextPreview(lane);
                        }
                    }
                }

                AddEntityToNextPreview(entity);
            }

            AddUtilityNodePreviews();
            m_PreviewUtilityEdges.Clear();

            if (m_CapturingArea)
            {
                CombinePreviewTargets();
                m_PreviewUndoTargets.Clear();
                selectedBuildings.Clear();
                m_PreviewSegmentEntities.Clear();
                PerfTrace.End(PerfTrace.PreviewUpdate, previewStart, m_CombinedTargets.Count);
                return;
            }
            UpdateUndoPreviewCounts(selectedBuildings.Count != 0 || hasSelectedEdges);
            int previewCount = m_NextHighlightedEntities.Count;
            ApplyPreviewHighlightDiff();
            selectedBuildings.Clear();
            m_PreviewSegmentEntities.Clear();

            PerfTrace.End(PerfTrace.PreviewUpdate, previewStart, previewCount);
        }
            // Wires are sub-lanes, poles are sub-objects or nodes; the edge itself has hardly any mesh.
        private void AddNetworkPreviewParts(Entity entity)
        {
            AddEntityToNextPreview(entity);

            if (EntityManager.HasBuffer<Game.Net.SubLane>(entity))
            {
                DynamicBuffer<Game.Net.SubLane> lanes = EntityManager.GetBuffer<Game.Net.SubLane>(entity, true);
                for (int index = 0; index < lanes.Length; index++)
                {
                    Entity lane = lanes[index].m_SubLane;
                    if (IsEntityUsable(lane, allowOverridden: true))
                    {
                        AddEntityToNextPreview(lane);
                    }
                }
            }

            if (EntityManager.HasBuffer<Game.Objects.SubObject>(entity))
            {
                DynamicBuffer<Game.Objects.SubObject> children =
                    EntityManager.GetBuffer<Game.Objects.SubObject>(entity, true);
                for (int index = 0; index < children.Length; index++)
                {
                    Entity child = children[index].m_SubObject;
                    if (IsEntityUsable(child, allowOverridden: true))
                    {
                        AddEntityToNextPreview(child);
                    }
                }
            }
        }

        private void AddUtilityNodePreviews()
        {
            foreach (Entity edge in m_PreviewUtilityEdges)
            {
                if (!EntityManager.HasComponent<Game.Net.Edge>(edge))
                {
                    continue;
                }

                Game.Net.Edge data = EntityManager.GetComponentData<Game.Net.Edge>(edge);
                AddUtilityNodePreview(data.m_Start);
                AddUtilityNodePreview(data.m_End);
            }
        }

        // Only nodes the deletion removes: no other edge left, not owned by a building.
        private void AddUtilityNodePreview(Entity node)
        {
            if (!IsEntityUsable(node, allowOverridden: true) ||
                m_NextHighlightedEntities.Contains(node) ||
                IsNodeOwnedByOtherObject(node))
            {
                return;
            }

            if (EntityManager.HasBuffer<Game.Net.ConnectedEdge>(node))
            {
                DynamicBuffer<Game.Net.ConnectedEdge> connected =
                    EntityManager.GetBuffer<Game.Net.ConnectedEdge>(node, true);
                for (int index = 0; index < connected.Length; index++)
                {
                    Entity other = connected[index].m_Edge;
                    if (other == Entity.Null ||
                        !EntityManager.Exists(other) ||
                        EntityManager.HasComponent<Game.Common.Deleted>(other))
                    {
                        continue;
                    }

                    if (!m_PreviewUtilityEdges.Contains(other))
                    {
                        return;
                    }
                }
            }

            AddNetworkPreviewParts(node);
        }
    }
}
