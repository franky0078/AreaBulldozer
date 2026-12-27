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
    public partial class AreaBulldozerToolSystem
    {
        private const float kSpatialCellSize = 64f;
        private const float kSpatialRefreshCheckInterval = 2f;
        private const float kSpatialRefreshIdleSeconds = 0.6f;
        private const float kSpatialRefreshMinRebuildInterval = 15f;

        private float3 m_SpatialRefreshProbePosition;
        private float m_SpatialRefreshProbeRotation;
        private float m_SpatialLastBrushActivityTime;
        private float m_SpatialLastRefreshRebuildTime;

        private uint m_SpatialMainIndexVersion;
        private ulong m_SpatialNetworkFingerprint;
        private ulong m_SpatialSubObjectFingerprint;
        private bool m_SpatialSyncRequested;
        private readonly List<SpatialCandidate> m_SpatialQueryResult = new();

        private SpatialCandidateIndex m_SpatialIndex;
        private readonly Dictionary<Entity, Entity> m_SpatialAssetVegetation = new();
        private bool m_SpatialAssetVegetationIndexed;
        private readonly Dictionary<Entity, Entity> m_SpatialLinkedProps = new();
        private bool m_SpatialLinkedPropsIndexed;

        private bool m_SpatialIndexReady;
        private int m_SpatialIndexedObjectCount;
        private int m_SpatialMissingAssetCount;
        private float m_NextSpatialRefreshCheckTime;

        private int m_SpatialBuildingCount;
        private bool m_SpatialAssetLanesEnabled;
        private int m_SpatialRoadCount;
        private int m_SpatialRoadQueryCount;
        private int m_SpatialRejectedRoadOwnerCount;
        private int m_SpatialRoadEndpointFailureCount;
        private int m_SpatialPathCount;
        private int m_SpatialPathQueryCount;
        private int m_SpatialRejectedPathCount;
        private int m_SpatialPathEndpointFailureCount;
        private HashSet<string> m_SpatialRejectedPathPrefabSamples;
        private int m_SpatialRailwayCount;
        private int m_SpatialRailwayQueryCount;
        private int m_SpatialRejectedRailwayCount;
        private int m_SpatialRailwayEndpointFailureCount;
        private HashSet<string> m_SpatialRejectedRailwayPrefabSamples;
        private int m_SpatialSurfaceAreaCount;
        private int m_SpatialSurfaceAreaQueryCount;
        private int m_SpatialInvalidSurfaceAreaCount;
        private int m_SpatialGeneralPropCount;
        private int m_SpatialStreetLightCount;
        private int m_SpatialQuantityObjectCount;
        private int m_SpatialBrandingObjectCount;
        private int m_SpatialActivityLocationCount;
        private int m_SpatialSpawnLocationCount;
        private int m_SpatialAssetLaneCount;
        private int m_SpatialAssetLaneOwnerCount;
        private int m_SpatialSubLaneOwnerScanCount;
        private int m_SpatialSubLaneEntryCount;
        private int m_SpatialRejectedNetworkLaneOwnerCount;

        private void InitializeSpatialIndex()
        {
            m_SpatialIndex =
                new SpatialCandidateIndex(
                    kSpatialCellSize);

            m_SpatialRejectedPathPrefabSamples =
                new();

            m_SpatialRejectedRailwayPrefabSamples =
                new();

            InitializeSpatialCurveSources();
            ResetSpatialIndexCounters();
            m_IdleLayer = -1;
            m_SpatialIndexReady = false;
        }

        private void DisposeSpatialIndex()
        {
            ClearSpatialIndex();

            m_SpatialIndex = null;
            m_NetworkEdgeSource = null;
            m_SubElementCurveSource = null;
            m_SpatialRejectedPathPrefabSamples = null;
            m_SpatialRejectedRailwayPrefabSamples = null;
        }

        // New containers: Clear() keeps capacity and pooled buckets allocated.
        private void ReleaseSpatialIndexMemory()
        {
            ClearSpatialIndex();
            m_SpatialIndex = null;
            m_NetworkEdgeSource = null;
            m_SubElementCurveSource = null;
            m_SpatialLayers = null;
            m_VegetationLayer = null;
            m_BuildingLayer = null;
            m_StaticObjectLayer = null;
            m_SpawnLocationLayer = null;
            m_MissingAssetLayer = null;
            m_SubElementLayer = null;

            InitializeSpatialIndex();
            InitializeSpatialLayers();
        }

        private void MarkSpatialIndexStale()
        {
            m_IdleLayer = -1;
            m_SpatialIndexReady = false;
        }

        private void RebuildSpatialIndex(
            bool logDetails = true)
        {
            if (m_SpatialIndex == null)
            {
                InitializeSpatialIndex();
            }

            if (m_SpatialLayers == null)
            {
                InitializeSpatialLayers();
            }

            long memoryBefore = BeginSpatialMemoryMeasurement();

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            long rebuildStart = PerfTrace.Begin();

            ClearSpatialIndex();
            ClearPrefabTraitsCache();
            m_SpatialMissingAssetsEnabled = Mod.Settings?.DeleteMissingAssets ?? false;
            m_SpatialSubElementsEnabled = Mod.Settings?.DeleteSubElements ?? false;
            m_SpatialAssetLanesEnabled = NeedsAssetLaneIndex;
            m_SpatialAssetVegetationIndexed = NeedsAssetVegetationIndex;
            m_SpatialLinkedPropsIndexed = NeedsLinkedPropIndex;

            BuildMainSpatialIndex();
            BuildSpatialLayers();

            if (Mod.Settings?.PrebuildIndexOnLoad ?? false)
            {
                PrebuildInactiveSpatialParts();
            }

            if (m_SpatialMissingAssetsEnabled)
            {
                Mod.LogDiagnosticInfo(
                    $"Missing-assets filter: {m_SpatialMissingAssetCount} confirmed missing object instances indexed.");
            }

            m_SpatialIndexReady = true;
            m_SpatialSyncRequested = false;

            m_NextSpatialRefreshCheckTime =
                UnityEngine.Time.unscaledTime +
                kSpatialRefreshCheckInterval;

            stopwatch.Stop();
            int totalObjectCount = m_SpatialIndexedObjectCount + SpatialLayerObjectCount;
            int totalCellCount = m_SpatialIndex.CellCount + SpatialCurveCellCount + SpatialLayerCellCount;
            PerfTrace.End(PerfTrace.SpatialRebuild, rebuildStart, totalObjectCount);
            EndSpatialMemoryMeasurement(memoryBefore, stopwatch.ElapsedMilliseconds);

            if (!Mod.DiagnosticLoggingEnabled)
            {
                return;
            }

            if (!logDetails)
            {
                SafeLogInfo(
                    $"Spatial preview index refreshed: " +
                    $"{totalObjectCount} objects in " +
                    $"{totalCellCount} cells, " +
                    $"{stopwatch.ElapsedMilliseconds} ms.");

                return;
            }

            SafeLogInfo(
                $"Spatial preview index built: " +
                $"{totalObjectCount} objects in " +
                $"{totalCellCount} cells, " +
                $"{stopwatch.ElapsedMilliseconds} ms. " +
                $"Buildings: {m_SpatialBuildingCount}, " +
                $"roads: {m_SpatialRoadCount}, " +
                $"pedestrian paths: {m_SpatialPathCount}, " +
                $"railway tracks: {m_SpatialRailwayCount}, " +
                $"surfaces and spaces: {m_SpatialSurfaceAreaCount}. " +
                $"Road diagnostics - Edge+PrefabRef queried: " +
                $"{m_SpatialRoadQueryCount}, " +
                $"non-aggregate owners rejected: " +
                $"{m_SpatialRejectedRoadOwnerCount}, " +
                $"missing/invalid network nodes: " +
                $"{m_SpatialRoadEndpointFailureCount}. " +
                $"Path diagnostics - Edge+PrefabRef queried: " +
                $"{m_SpatialPathQueryCount}, " +
                $"non-path or subordinate networks rejected: " +
                $"{m_SpatialRejectedPathCount}, " +
                $"missing/invalid network nodes: " +
                $"{m_SpatialPathEndpointFailureCount}. " +
                $"Railway diagnostics - Edge+PrefabRef queried: " +
                $"{m_SpatialRailwayQueryCount}, " +
                $"non-railway or subordinate networks rejected: " +
                $"{m_SpatialRejectedRailwayCount}, " +
                $"missing/invalid network nodes: " +
                $"{m_SpatialRailwayEndpointFailureCount}. " +
                $"Area diagnostics - Area+Node queried: " +
                $"{m_SpatialSurfaceAreaQueryCount}, " +
                $"invalid polygons: " +
                $"{m_SpatialInvalidSurfaceAreaCount}. " +
                $"Static categories - general props: " +
                $"{m_SpatialGeneralPropCount}, " +
                $"street lights: {m_SpatialStreetLightCount}, " +
                $"quantity objects: {m_SpatialQuantityObjectCount}, " +
                $"branding: {m_SpatialBrandingObjectCount}, " +
                $"activity locations: " +
                $"{m_SpatialActivityLocationCount}, " +
                $"spawn locations: " +
                $"{m_SpatialSpawnLocationCount}, " +
                $"asset lanes: " +
                $"{m_SpatialAssetLaneCount}, " +
                $"owners with asset lanes: " +
                $"{m_SpatialAssetLaneOwnerCount}. " +
                $"SubLane diagnostics - owners scanned: " +
                $"{m_SpatialSubLaneOwnerScanCount}, " +
                $"entries scanned: {m_SpatialSubLaneEntryCount}, " +
                $"network owners excluded: " +
                $"{m_SpatialRejectedNetworkLaneOwnerCount}.");

            if (m_SpatialPathCount == 0 &&
                m_SpatialRejectedPathPrefabSamples != null &&
                m_SpatialRejectedPathPrefabSamples.Count > 0)
            {
                SafeLogInfo(
                    "Pedestrian-path diagnostic prefab samples: " +
                    string.Join(
                        ", ",
                        m_SpatialRejectedPathPrefabSamples));
            }

            if (m_SpatialRailwayCount == 0 &&
                m_SpatialRejectedRailwayPrefabSamples != null &&
                m_SpatialRejectedRailwayPrefabSamples.Count > 0)
            {
                SafeLogInfo(
                    "Railway diagnostic prefab samples: " +
                    string.Join(
                        ", ",
                        m_SpatialRejectedRailwayPrefabSamples));
            }
        }

        // Setting "prepare index while loading": builds everything, including parts of disabled filters.
        private void PrebuildSpatialIndexAfterLoad()
        {
            if (!(Mod.Settings?.PrebuildIndexOnLoad ?? false))
            {
                return;
            }

            try
            {
                RebuildSpatialIndex();
                Mod.LogDiagnosticInfo("Spatial preview index prepared while loading.");
            }
            catch (System.Exception exception)
            {
                ClearSpatialIndex();
                SafeLogWarn(
                    "Area Bulldozer: preparing the index while loading failed; " +
                    "it is built on first use instead. " + exception.Message);
            }
        }

        // Later activation only catches up with changes.
        private void PrebuildInactiveSpatialParts()
        {
            PrebuildInactiveSpatialLayer(m_VegetationLayer);
            PrebuildInactiveSpatialLayer(m_SubElementLayer);

            if (!m_SpatialSubElementsEnabled)
            {
                UpdateSubElementCurveSource();
            }
        }

        private void PrebuildInactiveSpatialLayer(SpatialChunkLayer layer)
        {
            if (layer == null || layer.Active || layer.Built)
            {
                return;
            }

            layer.Clear();
            SyncSpatialLayer(layer, fullBuild: true);
            layer.Built = true;
        }

        private bool m_SpatialMissingAssetsEnabled;
        private bool m_SpatialSubElementsEnabled;
        private bool NeedsAssetVegetationIndex =>
            Mod.Settings?.DeleteTrees ?? false;

        private bool NeedsLinkedPropIndex =>
            Mod.Settings is Setting setting && (setting.DeleteStaticObjects || setting.DeleteSubElements);

        private bool NeedsAssetLaneIndex =>
            Mod.Settings is Setting setting && setting.DeleteStaticObjects && setting.DeleteMarkerNetworks;

        private bool EnsureSpatialIndexReady()
        {
            // Missing assets change every layer, so they still need a full rebuild.
            if (!m_SpatialIndexReady ||
                m_SpatialMissingAssetsEnabled != (Mod.Settings?.DeleteMissingAssets ?? false))
            {
                RebuildSpatialIndex();
                return true;
            }

            bool subElements = Mod.Settings?.DeleteSubElements ?? false;
            bool assetLanes = NeedsAssetLaneIndex;
            bool assetVegetation = NeedsAssetVegetationIndex;
            bool linkedProps = NeedsLinkedPropIndex;

            if (m_SpatialSubElementsEnabled != subElements ||
                m_SpatialAssetLanesEnabled != assetLanes ||
                m_SpatialAssetVegetationIndexed != assetVegetation ||
                m_SpatialLinkedPropsIndexed != linkedProps)
            {
                ApplySpatialFilterChange(subElements, assetLanes, assetVegetation, linkedProps);
                return true;
            }

            if (m_SpatialSyncRequested)
            {
                SyncSpatialIndex(allowMainRebuild: true);
            }

            return false;
        }

        private void PrepareSpatialIndexForActivation()
        {
            if (!EnsureSpatialIndexReady())
            {
                SyncSpatialIndex(allowMainRebuild: true);
                m_SpatialLastRefreshRebuildTime = UnityEngine.Time.unscaledTime;
            }
        }

        private bool SpatialSubObjectsIndexed =>
            m_SpatialAssetVegetationIndexed || m_SpatialLinkedPropsIndexed;

        private void BuildMainSpatialIndex()
        {
            if (SpatialSubObjectsIndexed)
            {
                IndexAssetSubObjects();
            }

            BuildSpatialNetworkPart();

            m_SpatialNetworkFingerprint = ComputeSpatialNetworkFingerprint();
            m_SpatialSubObjectFingerprint = SpatialSubObjectsIndexed
                ? ComputeSpatialSubObjectFingerprint()
                : 0;
            m_SpatialMainIndexVersion = EntityManager.GlobalSystemVersion;
        }

        private void BuildSpatialNetworkPart()
        {
            m_SpatialCurveReclassified = 0;

            // Edges and sub-element curves update incrementally (SpatialCurveSources.cs).
            UpdateNetworkEdgeSource();
            AddSurfaceAreasToSpatialIndex();

            if (m_SpatialAssetLanesEnabled)
            {
                AddAssetLanesToSpatialIndex();
            }

            // Needs m_SpatialLinkedProps: the sub-object part is built first.
            if (m_SpatialSubElementsEnabled)
            {
                UpdateSubElementCurveSource();
                AddLinkedPropSubElementsToSpatialIndex();
            }

            m_SpatialIndexedObjectCount += SpatialCurveObjectCount;
        }

        private void RebuildSpatialNetworkPart()
        {
            long partStart = PerfTrace.Begin();

            m_SpatialIndex.Clear();
            ResetMainSpatialCounters();
            BuildSpatialNetworkPart();

            PerfTrace.End(PerfTrace.SpatialNetworkPart, partStart, m_SpatialCurveReclassified);
        }

        private void RebuildSpatialSubObjectPart()
        {
            long partStart = PerfTrace.Begin();

            m_SpatialAssetVegetation.Clear();
            m_SpatialLinkedProps.Clear();

            if (SpatialSubObjectsIndexed)
            {
                IndexAssetSubObjects();
            }

            PerfTrace.End(PerfTrace.SpatialSubObjectPart, partStart, m_SpatialLinkedProps.Count + m_SpatialAssetVegetation.Count);
        }

        private void ApplySpatialFilterChange(
            bool subElements,
            bool assetLanes,
            bool assetVegetation,
            bool linkedProps)
        {
            AdvanceIdleRefresh(true);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            long changeStart = PerfTrace.Begin();

            bool subElementsChanged = m_SpatialSubElementsEnabled != subElements;

            bool rebuildSubObjects =
                subElementsChanged ||
                m_SpatialAssetVegetationIndexed != assetVegetation ||
                m_SpatialLinkedPropsIndexed != linkedProps;

            bool rebuildNetworks =
                subElementsChanged ||
                m_SpatialAssetLanesEnabled != assetLanes ||
                (rebuildSubObjects && subElements);

            m_SpatialSubElementsEnabled = subElements;
            m_SpatialAssetLanesEnabled = assetLanes;
            m_SpatialAssetVegetationIndexed = assetVegetation;
            m_SpatialLinkedPropsIndexed = linkedProps;

            SetSpatialLayerActive(m_VegetationLayer, assetVegetation);
            SetSpatialLayerActive(m_SubElementLayer, subElements);

            if (rebuildSubObjects)
            {
                RebuildSpatialSubObjectPart();
                m_SpatialSubObjectFingerprint = SpatialSubObjectsIndexed
                    ? ComputeSpatialSubObjectFingerprint()
                    : 0;
            }

            if (rebuildNetworks)
            {
                RebuildSpatialNetworkPart();
                m_SpatialNetworkFingerprint = ComputeSpatialNetworkFingerprint();
            }

            m_LastPreviewRadius = -1f;

            stopwatch.Stop();
            PerfTrace.End(PerfTrace.SpatialFilterChange, changeStart, m_SpatialIndexedObjectCount + SpatialLayerObjectCount);

            if (Mod.DiagnosticLoggingEnabled)
            {
                SafeLogInfo(
                    $"Spatial preview index updated for filter change: " +
                    $"{m_SpatialIndexedObjectCount + SpatialLayerObjectCount} objects, " +
                    $"{stopwatch.ElapsedMilliseconds} ms" +
                    (rebuildSubObjects ? ", sub-object links rebuilt" : string.Empty) +
                    (rebuildNetworks
                        ? $", roads/paths/areas updated ({m_SpatialCurveReclassified} curves reclassified)"
                        : string.Empty) +
                    ".");
            }
        }

        private int m_IdleLayer = -1;
        private bool m_IdleMainCheck;
        private SpatialRefreshPlan m_IdlePlan;

        private void AdvanceIdleRefresh(bool finish)
        {
            if (m_IdleLayer < 0 || !m_SpatialIndexReady) return;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            while (m_IdleLayer < m_SpatialLayers.Length)
            {
                SpatialChunkLayer layer = m_SpatialLayers[m_IdleLayer++];
                if (!layer.Active) continue;
                long trace = PerfTrace.Begin();
                m_LayerIndexChanges = 0;
                int changed = SyncSpatialLayer(layer, fullBuild: false);
                PerfTrace.End(PerfTrace.SpatialSync, trace, changed);
                if (m_LayerIndexChanges > 0) m_LastPreviewRadius = -1f;
                if (!finish && System.Diagnostics.Stopwatch.GetTimestamp() - started >=
                    System.Diagnostics.Stopwatch.Frequency / 500) return;
            }

            // Keep linked objects and dependent networks consistent in one rebuild.
            if (m_IdleMainCheck)
            {
                if (m_IdleLayer == m_SpatialLayers.Length)
                {
                    m_IdleLayer++;
                    if (!finish) return;
                }
                if (m_IdleLayer == m_SpatialLayers.Length + 1)
                {
                    m_IdlePlan = CheckSpatialRefresh();
                    m_IdleLayer++;
                    if (!finish && (m_IdlePlan.RebuildNetworks || m_IdlePlan.RebuildSubObjects)) return;
                }
                if (ApplySpatialRefresh(m_IdlePlan)) m_LastPreviewRadius = -1f;
            }
            m_IdleLayer = -1;
        }

        private void RefreshSpatialIndexIfNeeded()
        {
            if (!m_SpatialIndexReady)
            {
                return;
            }

            float currentTime =
                UnityEngine.Time.unscaledTime;

            bool brushMoved =
                math.distancesq(
                    CurrentPosition,
                    m_SpatialRefreshProbePosition) > 0.01f;

            bool brushRotated =
                math.abs(
                    SquareRotationRadians -
                    m_SpatialRefreshProbeRotation) >
                math.radians(0.05f);

            if (brushMoved ||
                brushRotated)
            {
                m_SpatialRefreshProbePosition =
                    CurrentPosition;

                m_SpatialRefreshProbeRotation =
                    SquareRotationRadians;

                m_SpatialLastBrushActivityTime =
                    currentTime;
            }

            if (m_IdleLayer >= 0)
            {
                AdvanceIdleRefresh(ApplyHeld || ApplyPressedThisFrame || m_ContinuousDeleteActive);
                return;
            }

            if (currentTime < m_NextSpatialRefreshCheckTime)
            {
                return;
            }

            m_NextSpatialRefreshCheckTime =
                currentTime +
                kSpatialRefreshCheckInterval;

            if (ApplyHeld ||
                m_ContinuousDeleteActive ||
                m_LargeSelectionConfirmationPending)
            {
                return;
            }

            if (currentTime -
                m_SpatialLastBrushActivityTime <
                kSpatialRefreshIdleSeconds)
            {
                return;
            }

            bool allowMainRebuild =
                currentTime -
                m_SpatialLastRefreshRebuildTime >=
                kSpatialRefreshMinRebuildInterval;

            if (allowMainRebuild)
            {
                m_SpatialLastRefreshRebuildTime =
                    currentTime;
            }

            m_IdleLayer = 0;
            m_IdleMainCheck = allowMainRebuild;
            AdvanceIdleRefresh(false);
        }

        private void ClearSpatialIndex()
        {
            m_SpatialIndex?.Clear();
            ClearSpatialCurveSources();
            ClearSpatialLayers();
            m_SpatialAssetVegetation.Clear();
            m_SpatialLinkedProps.Clear();
            m_SpatialMissingAssetCount = 0;

            ResetSpatialIndexCounters();
            m_IdleLayer = -1;
            m_SpatialIndexReady = false;
        }

        private void ResetSpatialIndexCounters()
        {
            m_SpatialBuildingCount = 0;
            m_SpatialGeneralPropCount = 0;
            m_SpatialStreetLightCount = 0;
            m_SpatialQuantityObjectCount = 0;
            m_SpatialBrandingObjectCount = 0;
            m_SpatialActivityLocationCount = 0;
            m_SpatialSpawnLocationCount = 0;
            m_SpatialMissingAssetCount = 0;

            ResetMainSpatialCounters();
        }

        private void ResetMainSpatialCounters()
        {
            m_SpatialIndexedObjectCount = 0;

            m_SpatialRoadCount = 0;
            m_SpatialRoadQueryCount = 0;
            m_SpatialRejectedRoadOwnerCount = 0;
            m_SpatialRoadEndpointFailureCount = 0;
            m_SpatialPathCount = 0;
            m_SpatialPathQueryCount = 0;
            m_SpatialRejectedPathCount = 0;
            m_SpatialPathEndpointFailureCount = 0;
            m_SpatialRejectedPathPrefabSamples?.Clear();
            m_SpatialRailwayCount = 0;
            m_SpatialRailwayQueryCount = 0;
            m_SpatialRejectedRailwayCount = 0;
            m_SpatialRailwayEndpointFailureCount = 0;
            m_SpatialRejectedRailwayPrefabSamples?.Clear();
            m_SpatialSurfaceAreaCount = 0;
            m_SpatialSurfaceAreaQueryCount = 0;
            m_SpatialInvalidSurfaceAreaCount = 0;
            m_SpatialAssetLaneCount = 0;
            m_SpatialAssetLaneOwnerCount = 0;
            m_SpatialSubLaneOwnerScanCount = 0;
            m_SpatialSubLaneEntryCount = 0;
            m_SpatialRejectedNetworkLaneOwnerCount = 0;
        }
    }
}
