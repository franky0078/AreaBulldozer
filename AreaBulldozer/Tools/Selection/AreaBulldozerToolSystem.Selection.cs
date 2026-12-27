using AreaBulldozer.Diagnostics;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {

        private readonly HashSet<Entity> m_DeleteSegmentEntities = new();

        private readonly HashSet<Entity> m_QueuedBrushDeletion = new();
        private readonly Dictionary<Entity, SpatialCandidate> m_QueuedBrushUndoTargets = new();
        private readonly HashSet<Entity> m_QueuedBrushNetworkEdges = new();
        private readonly HashSet<Entity> m_QueuedBrushOwnedEdges = new();

        private static bool IsMainNetworkTarget(in SpatialCandidate candidate) =>
            candidate.IsRoad || candidate.IsPedestrianPath || candidate.IsRailway || candidate.IsUtility;

        private bool IsDeletionEdge(in SpatialCandidate candidate) =>
            IsMainNetworkTarget(in candidate) ||
            ((candidate.IsAssetLane || candidate.IsSubElement) && EntityManager.HasComponent<Edge>(candidate.Entity));

        private bool IsValidDeletionEdge(Entity entity)
        {
            if (!EntityManager.HasComponent<Edge>(entity) || !EntityManager.HasComponent<Curve>(entity))
            {
                return false;
            }

            Edge edge = EntityManager.GetComponentData<Edge>(entity);
            if (!CanCaptureNetworkUndoNode(edge.m_Start) || !CanCaptureNetworkUndoNode(edge.m_End) ||
                m_PendingDeletion?.Contains(edge.m_Start) == true || m_PendingDeletion?.Contains(edge.m_End) == true)
            {
                return false;
            }

            Bezier4x3 curve = EntityManager.GetComponentData<Curve>(entity).m_Bezier;
            return math.all(math.isfinite(curve.a)) && math.all(math.isfinite(curve.b)) &&
                   math.all(math.isfinite(curve.c)) && math.all(math.isfinite(curve.d));
        }

        // A stroke can pick a child and its owner in different samples.
        private bool IsRemovedWithSelectedOwner(
            Entity entity,
            in SpatialCandidate candidate,
            Dictionary<Entity, SpatialCandidate> targets)
        {
            if (targets.Count < 2 || candidate.IsBuilding || candidate.IsCar || IsMainNetworkTarget(in candidate))
            {
                return false;
            }

            Entity current = entity;
            for (int depth = 0; depth < 8; depth++)
            {
                Entity parent;
                bool hasOwner = EntityManager.HasComponent<Owner>(current);
                if (hasOwner)
                {
                    parent = EntityManager.GetComponentData<Owner>(current).m_Owner;
                }
                else if (!m_SpatialLinkedProps.TryGetValue(current, out parent) &&
                         !m_SpatialAssetVegetation.TryGetValue(current, out parent))
                {
                    return false;
                }

                // Confirm cached links against the live SubObject buffer.
                if (parent == Entity.Null || parent == entity || parent == current || !EntityManager.Exists(parent) ||
                    (!hasOwner && FindDecorationChild(parent, current) < 0))
                {
                    return false;
                }

                if (targets.TryGetValue(parent, out SpatialCandidate owner) &&
                    (owner.IsBuilding || IsDeletionEdge(in owner)))
                {
                    return true;
                }

                current = parent;
            }

            return false;
        }

        private void QueueRoadDeletionDefinition(
            EntityCommandBuffer commandBuffer,
            Entity edgeEntity)
        {
            // ApplyNetSystem (and the other apply systems) are driven by the
            // active tool's apply mode. Without this the definition/temp is
            // generated but never applied, so the original road stays alive.
            applyMode = ApplyMode.Apply;
            Edge edge =
                EntityManager.GetComponentData<Edge>(edgeEntity);

            CreationDefinition definition =
                default;

            definition.m_Original = edgeEntity;

            definition.m_Flags |= CreationFlags.Delete;

            Entity definitionEntity =
                commandBuffer.CreateEntity();

            commandBuffer.AddComponent(definitionEntity, definition);
            commandBuffer.AddComponent<Updated>(definitionEntity);

            m_PendingRoadDefinitionOriginals.Add(edgeEntity);
            m_RoadCleanupStartTime = UnityEngine.Time.unscaledTime;
            m_NextRoadApplyAllowedTime = float.MaxValue;

            Curve curve =
                EntityManager.GetComponentData<Curve>(edgeEntity);

            NetCourse course =
                default;

            course.m_Curve = curve.m_Bezier;
            course.m_Length = MathUtils.Length(course.m_Curve);
            course.m_FixedIndex =
                EntityManager.HasComponent<Fixed>(edgeEntity)
                    ? EntityManager.GetComponentData<Fixed>(edgeEntity).m_Index
                    : -1;

            course.m_StartPosition.m_Entity = edge.m_Start;
            course.m_StartPosition.m_Position = course.m_Curve.a;
            course.m_StartPosition.m_Rotation =
                NetUtils.GetNodeRotation(
                    MathUtils.StartTangent(course.m_Curve));
            course.m_StartPosition.m_CourseDelta = 0f;

            course.m_EndPosition.m_Entity = edge.m_End;
            course.m_EndPosition.m_Position = course.m_Curve.d;
            course.m_EndPosition.m_Rotation =
                NetUtils.GetNodeRotation(
                    MathUtils.EndTangent(course.m_Curve));
            course.m_EndPosition.m_CourseDelta = 1f;

            commandBuffer.AddComponent(definitionEntity, course);
            commandBuffer.AddComponent<AreaBulldozerRoadDeletion>(definitionEntity);
        }

        private void QueueBrushSelection(
            HashSet<Entity> entitiesToDelete,
            HashSet<Entity> networkEdgesToDelete,
            HashSet<Entity> edgesKeepingOwnedNodes,
            Dictionary<Entity, SpatialCandidate> undoTargets)
        {
            foreach (Entity entity in entitiesToDelete)
            {
                if (entity == Entity.Null ||
                    !EntityManager.Exists(entity) ||
                    m_QueuedBrushDeletion.Contains(entity))
                {
                    continue;
                }

                m_QueuedBrushDeletion.Add(entity);

                if (networkEdgesToDelete.Contains(entity))
                {
                    m_QueuedBrushNetworkEdges.Add(entity);
                    if (edgesKeepingOwnedNodes.Contains(entity)) m_QueuedBrushOwnedEdges.Add(entity);
                }

                if (undoTargets.TryGetValue(
                        entity,
                        out SpatialCandidate candidate))
                {
                    m_QueuedBrushUndoTargets[entity] = candidate;
                }
            }
        }

        private void DeleteSelectedObjects(bool continueUndoStroke = false, bool queueOnly = false, bool applyQueuedBrush = false)
        {
            long deleteStart = PerfTrace.Begin();
            DeleteSelectedObjectsCore(continueUndoStroke, queueOnly, applyQueuedBrush);
            PerfTrace.End(PerfTrace.DeleteSelection, deleteStart);
        }

        private void DeleteSelectedObjectsCore(bool continueUndoStroke, bool queueOnly, bool applyQueuedBrush)
        {
            if (!HasValidPosition)
            {
                return;
            }

            if (Mod.Settings == null)
            {
                SafeLogWarn(
                    "Area Bulldozer settings are not available.");

                return;
            }

            FilterSnapshot filters = FilterSnapshot.FromSettings(Mod.Settings);

            if (!filters.HasAnyPrimaryFilter)
            {
                SafeLogInfo(
                    "Area Bulldozer: all object filters are disabled.");

                return;
            }

            m_PendingDeletion ??=
                new();

            if (m_ToolOutputBarrier == null)
            {
                SafeLogError(
                    "ToolOutputBarrier is not available. " +
                    "Deletion was cancelled.");

                return;
            }

            // The deletion code below reads components, buffers and chunks
            // directly. Finish every tracked game job first so those reads
            // cannot race with a job that is still writing the network.
            EntityManager.CompleteAllTrackedJobs();
            AdvanceIdleRefresh(true);

            HashSet<Entity> entitiesToDelete =
                new();

            HashSet<Entity> networkEdgesToDelete =
                new();

            HashSet<Entity> edgesKeepingOwnedNodes = new();
            Dictionary<Entity, SpatialCandidate> undoTargets = new();
            HashSet<Entity> selectedNetworks = new();
            int invalidEdges = 0;
            int coveredChildren = 0;
            int vegetationCount = 0;
            int missingAssetCount = 0;
            int buildingCount = 0;
            int carCount = 0;
            int roadCount = 0;
            int pathCount = 0;
            int railwayCount = 0;
            int utilityCount = 0;
            int surfaceCount = 0;
            int staticObjectCount = 0;
            int spawnLocationCount = 0;
            int markerNetworkCount = 0;

            int generalPropCount = 0;
            int streetLightCount = 0;
            int quantityObjectCount = 0;
            int brandingObjectCount = 0;
            int activityLocationCount = 0;

            int protectedVegetationCount = 0;
            int protectedSurfaceCount = 0;
            int protectedStaticObjectCount = 0;
            int protectedSpawnLocationCount = 0;
            int protectedMarkerNetworkCount = 0;

            float radius =
                CurrentRadius;

            // Only used for diagnostic logging; skip the string work otherwise.
            string selectionDescription =
                !Mod.DiagnosticLoggingEnabled
                    ? string.Empty
                    : UseSquareBrush
                        ? $"square with {radius:0} m half-side at " +
                          $"{SquareRotationDegrees:0} degrees"
                        : $"circle with {radius:0} m radius";

            float2 selectionCenter =
                new float2(
                    CurrentPosition.x,
                    CurrentPosition.z);

            List<SpatialCandidate> candidates =
                applyQueuedBrush ? null : ReviewingArea ? ReviewedCandidates() : GetSpatialCandidates(
                    selectionCenter,
                    CurrentSpatialQueryRadius);

            if (!applyQueuedBrush)
            {
                HashSet<Entity> selectedBuildings =
                    new();
                HashSet<Entity> selectedCars =
                    new();

                m_DeleteSegmentEntities.Clear();

                if (filters.DeleteBuildings)
                {
                    foreach (
                        SpatialCandidate candidate
                        in candidates)
                    {
                        if (!candidate.IsBuilding ||
                            !IsCandidateInsideSelection(
                                candidate,
                                selectionCenter,
                                radius) ||
                            !IsEntityUsable(candidate.Entity) ||
                            !MatchesBuildingConditionFilter(candidate.Entity, filters.BuildingConditionFilter) ||
                            m_PendingDeletion.Contains(
                                candidate.Entity))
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
                    if (candidate.IsMissingAsset)
                    {
                        if (!filters.DeleteMissingAssets || !IsMissingAssetObject(candidate.Entity))
                        {
                            continue;
                        }
                    }
                    else if (candidate.IsBuilding)
                    {
                        if (!filters.DeleteBuildings ||
                            !MatchesBuildingConditionFilter(candidate.Entity, filters.BuildingConditionFilter))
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
                        m_DeleteSegmentEntities.Contains(candidate.Entity))
                    {
                        continue;
                    }

                    if (!IsCandidateInsideSelection(
                            candidate,
                            selectionCenter,
                            radius))
                    {
                        continue;
                    }

                    if (candidate.IsSegment)
                    {
                        m_DeleteSegmentEntities.Add(candidate.Entity);
                    }

                    Entity entity =
                        candidate.Entity;

                    if (!IsSelectionCandidateUsable(in candidate, in filters))
                    {
                        continue;
                    }

                    if (m_PendingDeletion.Contains(
                            entity))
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
                        if (candidate.IsSurfaceArea)
                        {
                            protectedSurfaceCount++;
                        }
                        else if (candidate.IsStaticObject)
                        {
                            protectedStaticObjectCount++;
                        }
                        else if (candidate.IsSpawnLocation)
                        {
                            protectedSpawnLocationCount++;
                        }
                        else if (candidate.IsAssetLane)
                        {
                            protectedMarkerNetworkCount++;
                        }
                        else
                        {
                            protectedVegetationCount++;
                        }

                        continue;
                    }

                    if (candidate.IsCar)
                    {
                        entity = GetSelectedCarRoot(entity);
                        if (m_PendingDeletion.Contains(entity))
                        {
                            continue;
                        }
                    }

                    bool isEdge = IsDeletionEdge(in candidate);
                    if (isEdge && !IsValidDeletionEdge(entity))
                    {
                        invalidEdges++;
                        continue;
                    }

                    if (!entitiesToDelete.Add(entity))
                    {
                        continue;
                    }

                    undoTargets.Add(entity, candidate);
                    if (isEdge)
                    {
                        networkEdgesToDelete.Add(entity);
                        if (candidate.IsSubElement) edgesKeepingOwnedNodes.Add(entity);
                    }
                    else if (candidate.IsCar)
                    {
                        selectedCars.Add(entity);
                    }
                }

                foreach (Entity car in selectedCars)
                {
                    if (!EntityManager.HasBuffer<Game.Vehicles.LayoutElement>(car))
                    {
                        continue;
                    }

                    DynamicBuffer<Game.Vehicles.LayoutElement> layout =
                        EntityManager.GetBuffer<Game.Vehicles.LayoutElement>(car, true);
                    for (int i = 0; i < layout.Length; i++)
                    {
                        Entity member = layout[i].m_Vehicle;
                        if (IsEntityUsable(member) && !m_PendingDeletion.Contains(member))
                        {
                            entitiesToDelete.Add(member);
                        }
                    }
                }
            }

            int protectedTotal =
                protectedVegetationCount +
                protectedSurfaceCount +
                protectedStaticObjectCount +
                protectedSpawnLocationCount +
                protectedMarkerNetworkCount;

            if (queueOnly)
            {
                if (invalidEdges > 0) SafeLogWarn("Area Bulldozer: skipped invalid network edges while selecting.");
                QueueBrushSelection(entitiesToDelete, networkEdgesToDelete, edgesKeepingOwnedNodes, undoTargets);
                return;
            }

            if (applyQueuedBrush)
            {
                foreach (Entity entity in m_QueuedBrushDeletion)
                {
                    // Recheck the frozen selection before either deletion path. Trailers follow their current vehicle.
                    if (m_PendingDeletion.Contains(entity) ||
                        !m_QueuedBrushUndoTargets.TryGetValue(entity, out SpatialCandidate queued))
                        continue;

                    bool network = m_QueuedBrushNetworkEdges.Contains(entity);
                    bool lane = queued.IsAssetLane || (queued.IsSubElement && queued.IsSegment);
                    if (!CanSubmitTarget(entity, in queued, in filters, network, lane))
                    {
                        if (network) invalidEdges++;
                        continue;
                    }

                    if (queued.IsCar && !AddVehicleLayout(entity, m_QueuedBrushDeletion,
                        m_QueuedBrushUndoTargets, entitiesToDelete, m_PendingDeletion))
                        continue;

                    if (network)
                    {
                        networkEdgesToDelete.Add(entity);
                        if (m_QueuedBrushOwnedEdges.Contains(entity)) edgesKeepingOwnedNodes.Add(entity);
                    }

                    entitiesToDelete.Add(entity);
                    undoTargets.Add(entity, queued);
                }
            }

            if (invalidEdges > 0)
            {
                SafeLogWarn($"Area Bulldozer: skipped {invalidEdges} invalid network edge(s).");
            }

            // Resolve ownership on the complete selection before confirmation and undo.
            var selectedTargets = applyQueuedBrush ? m_QueuedBrushUndoTargets : undoTargets;
            bool checkOwners = filters.DeleteBuildings || networkEdgesToDelete.Count != 0 ||
                (applyQueuedBrush && m_QueuedBrushNetworkEdges.Count != 0);
            foreach (var target in undoTargets)
            {
                Entity entity = target.Key;
                SpatialCandidate candidate = target.Value;
                if (checkOwners && IsRemovedWithSelectedOwner(entity, in candidate, selectedTargets))
                {
                    entitiesToDelete.Remove(entity);
                    networkEdgesToDelete.Remove(entity);
                    edgesKeepingOwnedNodes.Remove(entity);
                    coveredChildren++;
                    continue;
                }

                if (candidate.IsMissingAsset) missingAssetCount++;
                else if (candidate.IsBuilding) buildingCount++;
                else if (candidate.IsCar) carCount++;
                else if (candidate.IsRoad) { roadCount++; selectedNetworks.Add(entity); }
                else if (candidate.IsPedestrianPath) { pathCount++; selectedNetworks.Add(entity); }
                else if (candidate.IsRailway) { railwayCount++; selectedNetworks.Add(entity); }
                else if (candidate.IsUtility) utilityCount++;
                else if (candidate.IsSurfaceArea) surfaceCount++;
                else if (candidate.IsStaticObject)
                {
                    staticObjectCount++;
                    IncrementStaticCategoryCount(candidate.StaticCategory, ref generalPropCount,
                        ref streetLightCount, ref quantityObjectCount, ref brandingObjectCount,
                        ref activityLocationCount);
                }
                else if (candidate.IsSpawnLocation) spawnLocationCount++;
                else if (candidate.IsAssetLane) markerNetworkCount++;
                else if (candidate.IsSubElement && !EntityManager.HasComponent<Plant>(entity))
                {
                    if (networkEdgesToDelete.Contains(entity) || EntityManager.HasComponent<Lane>(entity))
                        markerNetworkCount++;
                    else
                        staticObjectCount++;
                }
                else vegetationCount++;
            }

            if (networkEdgesToDelete.Count != 0 && !CanApplyNetworkDeletion)
            {
                return;
            }

            if (entitiesToDelete.Count == 0)
            {
                if (!continueUndoStroke && !applyQueuedBrush)
                {
                    LogPedestrianAccessSelection(candidates, in filters, selectionCenter, radius);
                }

                CancelLargeSelectionConfirmation();
                // A click that hits no plant of the current pick still draws a new one.
                MarkVegetationThinningUsed();

                if (!m_ContinuousDeleteActive)
                {
                    SafeLogInfo(
                        $"Area Bulldozer: no removable objects " +
                        $"inside {selectionDescription}. " +
                        $"{protectedTotal} protected " +
                        $"sub-objects ignored.");
                }

                return;
            }

            bool confirmationEnabled =
                Mod.Settings.ConfirmLargeSelection;

            bool confirmationAlreadyPending =
                m_LargeSelectionConfirmationPending;

            bool reachesConfiguredThreshold =
                entitiesToDelete.Count >=
                    CurrentLargeSelectionThreshold;

            bool requiresConfirmation =
                confirmationEnabled &&
                (confirmationAlreadyPending ||
                 reachesConfiguredThreshold);

            if (requiresConfirmation)
            {
                bool confirmed =
                    confirmationAlreadyPending &&
                    IsMatchingLargeSelectionConfirmation(
                        entitiesToDelete,
                        vegetationCount,
                        buildingCount,
                        carCount,
                        roadCount,
                        pathCount,
                        railwayCount,
                        surfaceCount,
                        staticObjectCount,
                        spawnLocationCount,
                        markerNetworkCount);

                if (!confirmed)
                {
                    BeginLargeSelectionConfirmation(
                        entitiesToDelete,
                        vegetationCount,
                        buildingCount,
                        carCount,
                        roadCount,
                        pathCount,
                        railwayCount,
                        surfaceCount,
                        staticObjectCount,
                        spawnLocationCount,
                        markerNetworkCount,
                        protectedTotal);

                    return;
                }

                SafeLogInfo(
                    $"Area Bulldozer: large selection " +
                    $"confirmed. " +
                    $"{entitiesToDelete.Count} objects " +
                    $"will be deleted.");

                CancelLargeSelectionConfirmation();
            }
            else
            {
                CancelLargeSelectionConfirmation();
            }

            int directLimit = entitiesToDelete.Count == vegetationCount + generalPropCount
                ? kVegetationAndPropDirectLimit : kDirectDeletionLimit;
            // Never remove buildings and networks in the same frame; a crash followed such a selection.
            bool useBatches = entitiesToDelete.Count > directLimit ||
                buildingCount > kBuildingBatchSize || networkEdgesToDelete.Count > kNetworkBatchSize ||
                (buildingCount > 0 && (networkEdgesToDelete.Count > 0 || markerNetworkCount > 0));

            if (Mod.DiagnosticLoggingEnabled)
            {
                SafeLogInfo($"[Delete] {CurrentSelectionShape}, radius={radius:0.#} m, targets={entitiesToDelete.Count}, " +
                    $"mode={(useBatches ? "staged" : "direct")}, directLimit={directLimit}, " +
                    $"buildings={buildingCount}, networks={networkEdgesToDelete.Count}, vegetation={vegetationCount}, " +
                    $"props={staticObjectCount}, cars={carCount}, asset lanes={markerNetworkCount}, " +
                    $"covered children={coveredChildren}, invalid edges={invalidEdges}, " +
                    $"filters: roads={filters.DeleteRoads}, cars={filters.DeleteCars}, sub-elements={filters.DeleteSubElements}, " +
                    $"confirmation={Mod.Settings.ConfirmLargeSelection}, threshold={CurrentLargeSelectionThreshold}.");
            }

            foreach (Entity entity in entitiesToDelete)
            {
                m_PendingDeletion.Add(entity);
            }

            EntityCommandBuffer commandBuffer =
                m_ToolOutputBarrier.CreateCommandBuffer();

            RemoveHighlightsBeforeDeletion(entitiesToDelete, commandBuffer);
            ClearSelectionPreview(resetPreviewState: false, commandBuffer: commandBuffer);

            m_LastPreviewPosition =
                CurrentPosition;

            m_LastPreviewRadius =
                radius;

            m_NextPreviewUpdateTime =
                UnityEngine.Time.unscaledTime +
                kPreviewUpdateInterval;

            // The game still needs both endpoints when it processes a network definition.
            HashSet<Entity> definitionNodes = null;
            if (edgesKeepingOwnedNodes.Count != 0 && edgesKeepingOwnedNodes.Count < networkEdgesToDelete.Count)
            {
                definitionNodes = new();
                foreach (Entity entity in networkEdgesToDelete)
                {
                    if (edgesKeepingOwnedNodes.Contains(entity)) continue;
                    Edge edge = EntityManager.GetComponentData<Edge>(entity);
                    definitionNodes.Add(edge.m_Start);
                    definitionNodes.Add(edge.m_End);
                }
            }

            if (useBatches)
            {
                StartDeletionBatches(entitiesToDelete, undoTargets, networkEdgesToDelete,
                    edgesKeepingOwnedNodes, definitionNodes, selectedNetworks, in filters);
                MarkVegetationThinningUsed();
                return;
            }

            if (!continueUndoStroke || !m_ContinuousStrokeRecordedDeletion)
            {
                BeginDeletionUndoStep();
            }

            RecordNetworkTransitForUndo(selectedNetworks);

            var result = QueueDeletionCommands(entitiesToDelete, undoTargets, networkEdgesToDelete,
                edgesKeepingOwnedNodes, definitionNodes, commandBuffer);

            MarkVegetationThinningUsed();
            LogMissingUndoSummary();
            LogUndoStorage();

            if (m_ContinuousDeleteActive)
            {
                AccumulateContinuousDeleteStats(
                    result.Total,
                    vegetationCount,
                    buildingCount,
                    carCount,
                    roadCount,
                    pathCount,
                    railwayCount,
                    surfaceCount,
                    staticObjectCount,
                    spawnLocationCount,
                    markerNetworkCount,
                    result.DeletedNodes,
                    result.UpdatedNodes,
                    result.UpdatedEdges,
                    protectedTotal);

                return;
            }

            SafeLogInfo(
                $"missing asset objects: {missingAssetCount}, " +
                $"buildings: {buildingCount}, " +
                $"cars: {carCount}, " +
                $"roads: {roadCount}, " +
                $"pedestrian paths: {pathCount}, " +
                $"railway tracks: {railwayCount}, " +
                $"power lines and pipes: {utilityCount}, " +
                $"surfaces and spaces: {surfaceCount}, " +
                $"static objects: {staticObjectCount} " +
                $"(general props: {generalPropCount}, " +
                $"street lights: {streetLightCount}, " +
                $"quantity objects: {quantityObjectCount}, " +
                $"branding: {brandingObjectCount}, " +
                $"activity locations: {activityLocationCount}), " +
                $"spawn locations: {spawnLocationCount}, " +
                $"asset lanes: {markerNetworkCount}, " +
                $"network edges passed to the game: {result.Networks}, " +
                $"protected sub-objects ignored: " +
                $"{protectedTotal}.");

        }

        private (int Total, int Networks, int DeletedNodes, int UpdatedNodes, int UpdatedEdges) QueueDeletionCommands(
            HashSet<Entity> entitiesToDelete,
            Dictionary<Entity, SpatialCandidate> undoTargets,
            HashSet<Entity> networkEdgesToDelete,
            HashSet<Entity> edgesKeepingOwnedNodes,
            HashSet<Entity> definitionNodes,
            EntityCommandBuffer commandBuffer)
        {
            HashSet<Entity> queuedDeletedEntities = new();
            int queuedCount = 0;

            int queuedNetworkEdges = 0;
            HashSet<Entity> queuedUpdatedEntities = new();
            HashSet<Entity> deletedRoadNodes = new();
            HashSet<Entity> updatedRoadNodes = new();
            HashSet<Entity> updatedConnectedRoadEdges = new();

            foreach (
                Entity entity
                in entitiesToDelete)
            {
                if (entity == Entity.Null ||
                    !EntityManager.Exists(entity))
                {
                    m_PendingDeletion.Remove(entity);
                    continue;
                }

                if (EntityManager.HasComponent<Deleted>(
                        entity))
                {
                    m_PendingDeletion.Remove(entity);
                    continue;
                }

                bool isNetwork = networkEdgesToDelete.Contains(entity);
                // Owned edges keep the building's connection nodes.
                if (isNetwork && edgesKeepingOwnedNodes.Contains(entity))
                {
                    QueueRoadDependencyUpdates(entity, networkEdgesToDelete,
                        queuedDeletedEntities, queuedUpdatedEntities,
                        deletedRoadNodes, updatedRoadNodes, updatedConnectedRoadEdges,
                        commandBuffer, definitionNodes);
                    isNetwork = false;
                }
                if (isNetwork)
                {
                    QueueRoadDeletionDefinition(commandBuffer, entity);
                    queuedNetworkEdges++;
                }

                if (isNetwork || QueueDeletedComponent(entity, queuedDeletedEntities, commandBuffer))
                {
                    if (undoTargets.TryGetValue(entity, out SpatialCandidate target) &&
                        !TryRecordDeletionUndo(entity, in target, record: true))
                    {
                        m_LastDeletionWithoutUndo++;
                        if (Mod.DiagnosticLoggingEnabled)
                        {
                            CountMissingUndo(entity, in target);
                        }
                    }

                    m_ContinuousStrokeRecordedDeletion = true;
                    queuedCount++;
                }
            }

            return (queuedCount, queuedNetworkEdges, deletedRoadNodes.Count, updatedRoadNodes.Count,
                updatedConnectedRoadEdges.Count);
        }

        private void QueueRoadDependencyUpdates(
            Entity roadEntity,
            HashSet<Entity> selectedRoadEdges,
            HashSet<Entity> queuedDeletedEntities,
            HashSet<Entity> queuedUpdatedEntities,
            HashSet<Entity> deletedRoadNodes,
            HashSet<Entity> updatedRoadNodes,
            HashSet<Entity> updatedConnectedRoadEdges,
            EntityCommandBuffer commandBuffer,
            HashSet<Entity> definitionNodes)
        {
            if (roadEntity == Entity.Null ||
                !EntityManager.Exists(roadEntity) ||
                !EntityManager.HasComponent<Edge>(roadEntity))
            {
                return;
            }

            Edge edge =
                EntityManager.GetComponentData<Edge>(
                    roadEntity);

            QueueRoadAggregateUpdate(
                roadEntity,
                queuedDeletedEntities,
                queuedUpdatedEntities,
                commandBuffer);

            QueueRoadEndpointDependencies(
                roadEntity,
                edge.m_Start,
                selectedRoadEdges,
                queuedDeletedEntities,
                queuedUpdatedEntities,
                deletedRoadNodes,
                updatedRoadNodes,
                updatedConnectedRoadEdges,
                commandBuffer,
                definitionNodes);

            QueueRoadEndpointDependencies(
                roadEntity,
                edge.m_End,
                selectedRoadEdges,
                queuedDeletedEntities,
                queuedUpdatedEntities,
                deletedRoadNodes,
                updatedRoadNodes,
                updatedConnectedRoadEdges,
                commandBuffer,
                definitionNodes);
        }
        private void QueueRoadAggregateUpdate(
            Entity roadEntity,
            HashSet<Entity> queuedDeletedEntities,
            HashSet<Entity> queuedUpdatedEntities,
            EntityCommandBuffer commandBuffer)
        {
            if (!EntityManager.HasComponent<Owner>(roadEntity))
            {
                return;
            }

            Owner owner =
                EntityManager.GetComponentData<Owner>(roadEntity);

            if (owner.m_Owner == Entity.Null ||
                !EntityManager.Exists(owner.m_Owner) ||
                !EntityManager.HasComponent<Aggregate>(
                    owner.m_Owner))
            {
                return;
            }

            QueueUpdatedComponent(
                owner.m_Owner,
                queuedUpdatedEntities,
                queuedDeletedEntities,
                commandBuffer);
        }

        private void QueueRoadEndpointDependencies(
            Entity roadEntity,
            Entity nodeEntity,
            HashSet<Entity> selectedRoadEdges,
            HashSet<Entity> queuedDeletedEntities,
            HashSet<Entity> queuedUpdatedEntities,
            HashSet<Entity> deletedRoadNodes,
            HashSet<Entity> updatedRoadNodes,
            HashSet<Entity> updatedConnectedRoadEdges,
            EntityCommandBuffer commandBuffer,
            HashSet<Entity> definitionNodes)
        {
            if (nodeEntity == Entity.Null || definitionNodes?.Contains(nodeEntity) == true ||
                !EntityManager.Exists(nodeEntity))
            {
                return;
            }

            int remainingConnectedEdges = 0;

            if (EntityManager.HasBuffer<ConnectedEdge>(
                    nodeEntity))
            {
                DynamicBuffer<ConnectedEdge> connectedEdges =
                    EntityManager.GetBuffer<ConnectedEdge>(
                        nodeEntity,
                        true);

                foreach (ConnectedEdge connectedEdge
                         in connectedEdges)
                {
                    Entity connectedEntity =
                        connectedEdge.m_Edge;

                    if (connectedEntity == Entity.Null ||
                        connectedEntity == roadEntity ||
                        selectedRoadEdges.Contains(
                            connectedEntity) ||
                        !EntityManager.Exists(
                            connectedEntity) ||
                        EntityManager.HasComponent<Deleted>(
                            connectedEntity))
                    {
                        continue;
                    }

                    remainingConnectedEdges++;

                    int updatedCountBefore =
                        queuedUpdatedEntities.Count;

                    QueueUpdatedComponent(
                        connectedEntity,
                        queuedUpdatedEntities,
                        queuedDeletedEntities,
                        commandBuffer);

                    if (queuedUpdatedEntities.Count >
                        updatedCountBefore)
                    {
                        updatedConnectedRoadEdges.Add(
                            connectedEntity);
                    }

                    if (!EntityManager.HasComponent<Edge>(
                            connectedEntity))
                    {
                        continue;
                    }

                    Edge neighboringEdge =
                        EntityManager.GetComponentData<Edge>(
                            connectedEntity);

                    QueueRoadNodeUpdate(
                        neighboringEdge.m_Start,
                        queuedUpdatedEntities,
                        queuedDeletedEntities,
                        updatedRoadNodes,
                        commandBuffer);

                    QueueRoadNodeUpdate(
                        neighboringEdge.m_End,
                        queuedUpdatedEntities,
                        queuedDeletedEntities,
                        updatedRoadNodes,
                        commandBuffer);
                }
            }

            // Building connection nodes belong to the building.
            if (remainingConnectedEdges == 0 &&
                !IsNodeOwnedByOtherObject(nodeEntity))
            {
                int deletedCountBefore =
                    queuedDeletedEntities.Count;

                QueueDeletedComponent(
                    nodeEntity,
                    queuedDeletedEntities,
                    commandBuffer);

                if (queuedDeletedEntities.Count >
                    deletedCountBefore)
                {
                    deletedRoadNodes.Add(
                        nodeEntity);
                }

                return;
            }

            QueueRoadNodeUpdate(
                nodeEntity,
                queuedUpdatedEntities,
                queuedDeletedEntities,
                updatedRoadNodes,
                commandBuffer);
        }

        private bool IsNodeOwnedByOtherObject(Entity nodeEntity)
        {
            if (!EntityManager.HasComponent<Owner>(nodeEntity))
            {
                return false;
            }

            // An owner that is deleted in the same action removes its nodes itself.
            Entity owner = EntityManager.GetComponentData<Owner>(nodeEntity).m_Owner;
            return owner != Entity.Null &&
                EntityManager.Exists(owner) &&
                !EntityManager.HasComponent<Deleted>(owner) &&
                !EntityManager.HasComponent<Aggregate>(owner) &&
                (m_PendingDeletion == null || !m_PendingDeletion.Contains(owner));
        }

        private void QueueRoadNodeUpdate(
            Entity nodeEntity,
            HashSet<Entity> queuedUpdatedEntities,
            HashSet<Entity> queuedDeletedEntities,
            HashSet<Entity> updatedRoadNodes,
            EntityCommandBuffer commandBuffer)
        {
            int updatedCountBefore =
                queuedUpdatedEntities.Count;

            QueueUpdatedComponent(
                nodeEntity,
                queuedUpdatedEntities,
                queuedDeletedEntities,
                commandBuffer);

            if (queuedUpdatedEntities.Count >
                updatedCountBefore)
            {
                updatedRoadNodes.Add(
                    nodeEntity);
            }
        }

        private bool QueueDeletedComponent(
            Entity entity,
            HashSet<Entity> queuedDeletedEntities,
            EntityCommandBuffer commandBuffer)
        {
            if (entity == Entity.Null ||
                !EntityManager.Exists(entity) ||
                EntityManager.HasComponent<Deleted>(entity) ||
                !queuedDeletedEntities.Add(entity))
            {
                return false;
            }

            commandBuffer.AddComponent<Deleted>(entity);
            return true;
        }

        private void QueueUpdatedComponent(
            Entity entity,
            HashSet<Entity> queuedUpdatedEntities,
            HashSet<Entity> queuedDeletedEntities,
            EntityCommandBuffer commandBuffer)
        {
            if (entity == Entity.Null ||
                !EntityManager.Exists(entity) ||
                EntityManager.HasComponent<Deleted>(entity) ||
                queuedDeletedEntities.Contains(entity) ||
                EntityManager.HasComponent<Updated>(entity) ||
                !queuedUpdatedEntities.Add(entity))
            {
                return;
            }

            commandBuffer.AddComponent<Updated>(
                entity);
        }
    }
}
