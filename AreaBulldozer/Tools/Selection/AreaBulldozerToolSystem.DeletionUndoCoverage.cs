using Game.Common;
using Game.Net;
using Game.Objects;
using System.Collections.Generic;
using Unity.Entities;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private readonly Dictionary<Entity, SpatialCandidate> m_PreviewUndoTargets = new();
        private int m_LastDeletionWithoutUndo;
        private int m_LastUndoRestored;
        private int m_LastUndoSkipped;

        internal int UndoPreviewTotal { get; private set; }
        internal int UndoPreviewWithoutUndo { get; private set; }
        internal int UndoPreviewWithoutUndoKinds { get; private set; }
        internal int UndoPreviewHidden { get; private set; }
        internal int LastDeletionWithoutUndo => m_LastDeletionWithoutUndo;
        internal int LastUndoRestored => m_LastUndoRestored;
        internal int LastUndoSkipped => m_LastUndoSkipped;

        private bool TryRecordDeletionUndo(Entity entity, in SpatialCandidate candidate, bool record)
        {
            switch (candidate.Kind)
            {
                case SpatialCandidateKind.Road:
                case SpatialCandidateKind.PedestrianPath:
                case SpatialCandidateKind.Railway:
                case SpatialCandidateKind.Utility:
                    return TryRecordNetworkForUndo(entity, record);
                case SpatialCandidateKind.Building:
                    return TryRecordBuildingForUndo(entity, record);
                case SpatialCandidateKind.Car:
                    return TryRecordCarForUndo(entity, record);
                case SpatialCandidateKind.SurfaceArea:
                    return TryRecordSurfaceForUndo(entity, record);
                case SpatialCandidateKind.StaticObject:
                    bool activityMarker = candidate.StaticCategory == StaticObjectCategory.ActivityLocation &&
                        TryGetPointMarkerPrefab(entity, out _);
                    return TryRecordDecorationForUndo(entity, record, pointMarker: activityMarker);
                case SpatialCandidateKind.SpawnLocation:
                    return TryRecordDecorationForUndo(entity, record, pointMarker: true);
                case SpatialCandidateKind.Vegetation:
                    return TryRecordVegetationForUndo(entity, record);
                case SpatialCandidateKind.SubElement:
                    if (EntityManager.HasComponent<Plant>(entity))
                    {
                        return TryRecordVegetationForUndo(entity, record);
                    }

                    if (candidate.IsSegment)
                    {
                        return EntityManager.HasComponent<Edge>(entity)
                            ? TryRecordOwnedNetworkForUndo(entity, record)
                            : TryRecordSubElementLaneForUndo(entity, record);
                    }

                    bool pointMarker = IsSpawnPointMarker(entity) ||
                        (IsActivityLocationTarget(entity) && TryGetPointMarkerPrefab(entity, out _));
                    return !candidate.IsSegment && !IsBuildingEntity(entity) &&
                        (pointMarker || IsStaticObjectEntity(entity)) &&
                        TryRecordDecorationForUndo(entity, record, pointMarker);
                default:
                    return false;
            }
        }

        private bool IsPendingUndoDeletion(Entity entity, bool preview) =>
            (m_PendingDeletion?.Contains(entity) ?? false) ||
            (preview && m_PreviewUndoTargets.ContainsKey(entity));

        private bool TryGetOwnedAssetLaneEdge(Entity lane, out Entity edge)
        {
            edge = Entity.Null;
            if (EntityManager.HasComponent<Edge>(lane) || !EntityManager.HasComponent<Owner>(lane))
            {
                return false;
            }

            edge = EntityManager.GetComponentData<Owner>(lane).m_Owner;
            return edge != Entity.Null;
        }

        private void UpdateUndoPreviewCounts()
        {
            int total = 0;
            int withoutUndo = 0;
            int unsupportedKinds = 0;
            int hidden = 0;
            foreach (KeyValuePair<Entity, SpatialCandidate> target in m_PreviewUndoTargets)
            {
                // A selected edge already removes its owned lanes.
                if ((target.Value.IsAssetLane || (target.Value.IsSubElement && target.Value.IsSegment)) &&
                    TryGetOwnedAssetLaneEdge(target.Key, out Entity edge) &&
                    m_PreviewUndoTargets.TryGetValue(edge, out SpatialCandidate owner) &&
                    (owner.IsRoad || owner.IsPedestrianPath || owner.IsRailway || owner.IsUtility ||
                     ((owner.IsAssetLane || owner.IsSubElement) && EntityManager.HasComponent<Edge>(edge))))
                {
                    continue;
                }

                total++;
                if (EntityManager.HasComponent<Overridden>(target.Key))
                {
                    hidden++;
                }

                if (!TryRecordDeletionUndo(target.Key, target.Value, record: false))
                {
                    withoutUndo++;
                    // Bit positions match the SpatialCandidateKind order in the UI.
                    unsupportedKinds |= 1 << (int)target.Value.Kind;
                }
            }

            UndoPreviewTotal = total;
            UndoPreviewWithoutUndo = withoutUndo;
            UndoPreviewWithoutUndoKinds = unsupportedKinds;
            UndoPreviewHidden = hidden;
            m_PreviewUndoTargets.Clear();
        }

        private void ClearUndoPreview()
        {
            UndoPreviewTotal = 0;
            UndoPreviewWithoutUndo = 0;
            UndoPreviewWithoutUndoKinds = 0;
            UndoPreviewHidden = 0;
            m_PreviewUndoTargets.Clear();
        }
    }
}
