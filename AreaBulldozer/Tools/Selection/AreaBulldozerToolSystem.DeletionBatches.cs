using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Vehicles;
using System.Collections.Generic;
using Unity.Entities;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private const int kDirectDeletionLimit = 500;
        private const int kVegetationAndPropDirectLimit = 800;
        private const int kVehicleBatchSize = 384;
        private const int kBuildingBatchSize = 96;
        private const int kNetworkBatchSize = 64;
        private const float kSlowDeletionBatchSeconds = 0.10f;
        private const float kSlowNetworkBatchSeconds = 0.16f;

        private enum DeletePhase { Vehicles, Vegetation, Objects, Lanes, Buildings, OwnedEdges, Networks, Done }

        private sealed class DeletionBatches
        {
            public FilterSnapshot Filters;
            public HashSet<Entity> Remaining;
            public Dictionary<Entity, SpatialCandidate> Targets;
            public HashSet<Entity> OwnedEdges;
            public HashSet<Entity> DefinitionNodes;
            public HashSet<Entity> TransitEdges;
            public readonly List<Entity>[] Groups = new List<Entity>[(int)DeletePhase.Done];
            public readonly HashSet<Entity> Batch = new();
            public readonly HashSet<Entity> Empty = new();
            public DeletePhase Phase;
            public int Cursor;
            public int SizeReduction;
            public int Submitted;
            public int Number;
            public readonly float StartedAt = UnityEngine.Time.unscaledTime;
            public float StartTime;
        }

        private DeletionBatches m_DeletionBatches;

        private void StartDeletionBatches(
            HashSet<Entity> entities,
            Dictionary<Entity, SpatialCandidate> targets,
            HashSet<Entity> edges,
            HashSet<Entity> owned,
            HashSet<Entity> definitionNodes,
            HashSet<Entity> transitEdges,
            in FilterSnapshot filters)
        {
            var plan = new DeletionBatches
            {
                Filters = filters,
                Remaining = entities,
                Targets = targets,
                OwnedEdges = owned,
                DefinitionNodes = definitionNodes,
                TransitEdges = transitEdges
            };
            m_DeletionBatches = plan;
            foreach (Entity entity in entities)
            {
                // Layout members are submitted with their vehicle.
                if (!targets.TryGetValue(entity, out SpatialCandidate target)) continue;

                DeletePhase phase;
                if (edges.Contains(entity)) phase = owned.Contains(entity) ? DeletePhase.OwnedEdges : DeletePhase.Networks;
                else if (target.IsCar) phase = DeletePhase.Vehicles;
                else if (target.IsBuilding) phase = DeletePhase.Buildings;
                else if (target.IsVegetation || (target.IsSubElement && EntityManager.HasComponent<Plant>(entity)))
                    phase = DeletePhase.Vegetation;
                else if (target.IsAssetLane || (target.IsSubElement && EntityManager.HasComponent<Lane>(entity)))
                    phase = DeletePhase.Lanes;
                else phase = DeletePhase.Objects;
                (plan.Groups[(int)phase] ??= new()).Add(entity);
            }

            // Give the tool barrier one update to clear the preview before the first deletion.
            if (Mod.DiagnosticLoggingEnabled)
                SafeLogInfo($"[Delete] Staged removal ready, {entities.Count} targets. Clearing highlights.");
        }

        private static int DeletionBatchLimit(DeletePhase phase) => phase switch
        {
            DeletePhase.Vehicles => kVehicleBatchSize,
            DeletePhase.Vegetation => kVegetationAndPropDirectLimit,
            DeletePhase.Buildings => kBuildingBatchSize,
            DeletePhase.Networks or DeletePhase.OwnedEdges or DeletePhase.Lanes => kNetworkBatchSize,
            _ => kDirectDeletionLimit
        };

        private static int DeletionBatchSize(int remaining, int limit)
        {
            // Balance the remaining work instead of leaving a nearly empty last batch.
            int batches = 1 + (remaining - 1) / limit;
            return 1 + (remaining - 1) / batches;
        }

        private bool CanSubmitTarget(Entity entity, in SpatialCandidate target, in FilterSnapshot filters,
            bool network, bool lane)
        {
            if (!IsSelectionCandidateUsable(in target, in filters)) return false;

            if (target.IsCar) return IsEntityUsable(entity) && GetSelectedCarRoot(target.Entity) == entity;
            if (target.IsBuilding) return IsRootBuildingEntity(entity) &&
                MatchesBuildingConditionFilter(entity, filters.BuildingConditionFilter);
            if (target.IsMissingAsset) return IsMissingAssetObject(entity);
            if (IsMarkerCandidate(in target) && !MatchesCurrentMarkerType(in target)) return false;
            if (target.IsSubElement && EntityManager.HasComponent<Owner>(entity) &&
                !IsEntityUsable(EntityManager.GetComponentData<Owner>(entity).m_Owner, allowOverridden: true))
                return false;

            if (network)
            {
                return IsValidDeletionEdge(entity) &&
                    (!IsMainNetworkTarget(in target) || (IsMainNetworkEdge(entity) && TryGetNetworkPrefab(entity, out _)));
            }

            if (lane && !EntityManager.HasComponent<Lane>(entity)) return false;
            return !IsDeletionEdge(in target);
        }

        private bool AddVehicleLayout(Entity vehicle, HashSet<Entity> allowed,
            Dictionary<Entity, SpatialCandidate> targets, HashSet<Entity> destination, HashSet<Entity> pending = null)
        {
            if (!EntityManager.HasBuffer<LayoutElement>(vehicle)) return true;
            DynamicBuffer<LayoutElement> layout = EntityManager.GetBuffer<LayoutElement>(vehicle, true);
            for (int i = 0; i < layout.Length; i++)
            {
                Entity member = layout[i].m_Vehicle;
                if (member == vehicle || !IsEntityUsable(member)) continue;
                if (!allowed.Contains(member) || targets.ContainsKey(member) || pending?.Contains(member) == true)
                    return false;
            }

            for (int i = 0; i < layout.Length; i++)
            {
                Entity member = layout[i].m_Vehicle;
                if (member != vehicle && IsEntityUsable(member)) destination.Add(member);
            }

            return true;
        }

        private void ProcessDeletionBatches()
        {
            DeletionBatches plan = m_DeletionBatches;
            if (CancelKeyPressedThisFrame || Mod.Settings == null || AssetPickerActive ||
                FilterSnapshot.FromSettings(Mod.Settings) != plan.Filters)
            {
                FinishDeletionBatches("cancelled or filters changed");
                return;
            }

            bool acknowledged = plan.Batch.Count != 0;
            bool slow = false;
            DeletePhase previousPhase = plan.Phase;
            if (acknowledged)
            {
                if (m_PendingRoadDefinitionOriginals.Count != 0) return;
                foreach (Entity entity in plan.Batch)
                {
                    if (!EntityManager.Exists(entity) || EntityManager.HasComponent<Deleted>(entity)) continue;
                    if (UnityEngine.Time.unscaledTime - plan.StartTime >= 5f)
                    {
                        SafeLogWarn($"Area Bulldozer: {plan.Phase} batch {plan.Number} did not finish, stopping deletion.");
                        FinishDeletionBatches("timeout");
                    }
                    return;
                }

                float elapsed = UnityEngine.Time.unscaledTime - plan.StartTime;
                float threshold = plan.Phase == DeletePhase.Networks ? kSlowNetworkBatchSeconds : kSlowDeletionBatchSeconds;
                slow = elapsed >= threshold;
                if (slow && plan.SizeReduction < 2) plan.SizeReduction++;
                else if (elapsed < threshold * 0.5f && plan.SizeReduction > 0) plan.SizeReduction--;

                if (Mod.DiagnosticLoggingEnabled)
                    SafeLogInfo($"[Delete] {plan.Phase} #{plan.Number} acknowledged, {plan.Remaining.Count} remaining, " +
                        $"responseMs={elapsed * 1000f:0}.");
                m_PendingDeletion.ExceptWith(plan.Batch);
                plan.Batch.Clear();
            }

            while (plan.Phase < DeletePhase.Done)
            {
                List<Entity> group = plan.Groups[(int)plan.Phase];
                if (group != null && plan.Cursor < group.Count) break;
                plan.Phase++;
                plan.Cursor = 0;
                plan.SizeReduction = 0;
            }
            if (plan.Phase == DeletePhase.Done || plan.Remaining.Count == 0)
            {
                FinishDeletionBatches(null);
                return;
            }

            if (acknowledged && (slow || plan.Phase != previousPhase ||
                plan.Phase is DeletePhase.Lanes or DeletePhase.OwnedEdges or DeletePhase.Networks))
                return;

            if (plan.Phase == DeletePhase.Networks && plan.Cursor > 0)
            {
                // The previous cleanup buffer must have played back before another road apply.
                if (m_PendingRoadDefinitionOriginals.Count != 0) return;
                if (!m_RoadDeletionDefinitionQuery.IsEmptyIgnoreFilter)
                {
                    if (UnityEngine.Time.unscaledTime - plan.StartTime >= 5f)
                    {
                        SafeLogWarn("Area Bulldozer: previous road definitions were not removed, stopping deletion.");
                        FinishDeletionBatches("network definition timeout");
                    }
                    return;
                }
            }
            else if (!CanApplyNetworkDeletion) return;

            EntityManager.CompleteAllTrackedJobs();
            List<Entity> targets = plan.Groups[(int)plan.Phase];
            bool network = plan.Phase == DeletePhase.Networks || plan.Phase == DeletePhase.OwnedEdges;
            // Start large building selections conservatively until the first response.
            if (plan.Phase == DeletePhase.Buildings && plan.Cursor == 0 && targets.Count > kBuildingBatchSize)
                plan.SizeReduction = 1;
            int limit = DeletionBatchLimit(plan.Phase) >> plan.SizeReduction;
            int end = plan.Cursor + DeletionBatchSize(targets.Count - plan.Cursor, limit);
            for (; plan.Cursor < end && plan.Batch.Count < limit; plan.Cursor++)
            {
                Entity entity = targets[plan.Cursor];
                if (!CanSubmitTarget(entity, plan.Targets[entity], in plan.Filters, network, plan.Phase == DeletePhase.Lanes))
                    continue;
                if (plan.Phase == DeletePhase.Vehicles &&
                    !AddVehicleLayout(entity, plan.Remaining, plan.Targets, plan.Batch)) continue;
                plan.Batch.Add(entity);
            }
            if (plan.Batch.Count == 0) return;

            if (Mod.DiagnosticLoggingEnabled)
                SafeLogInfo($"[Delete] {plan.Phase} #{plan.Number + 1} submitting {plan.Batch.Count}, " +
                    $"position {plan.Cursor}/{targets.Count}, limit={limit}.");
            if (plan.Number == 0) BeginDeletionUndoStep();
            if (plan.Phase == DeletePhase.Networks && plan.TransitEdges.Count > 0)
            {
                plan.TransitEdges.RemoveWhere(e => !IsEntityUsable(e) || !IsValidDeletionEdge(e));
                RecordNetworkTransitForUndo(plan.TransitEdges);
                plan.TransitEdges.Clear();
            }

            // Only edges in this batch may be treated as removed when checking shared nodes.
            plan.Number++;
            var result = QueueDeletionCommands(plan.Batch, plan.Targets, network ? plan.Batch : plan.Empty,
                plan.OwnedEdges, plan.DefinitionNodes, m_ToolOutputBarrier.CreateCommandBuffer());
            plan.StartTime = UnityEngine.Time.unscaledTime;
            plan.Submitted += result.Total;
            plan.Remaining.ExceptWith(plan.Batch);
        }

        private void FinishDeletionBatches(string reason)
        {
            DeletionBatches plan = m_DeletionBatches;
            if (plan == null) return;
            m_DeletionBatches = null;
            m_PendingDeletion?.ExceptWith(plan.Remaining);
            if (reason != null) m_PendingDeletion?.ExceptWith(plan.Batch);
            m_LastPreviewRadius = -1f;
            m_NextPreviewUpdateTime = 0f;
            RequestSpatialIndexSync();
            if (plan.Number > 0)
            {
                LogMissingUndoSummary();
                LogUndoStorage();
            }

            if (Mod.DiagnosticLoggingEnabled)
            {
                int alreadyRemoved = 0;
                if (reason == null)
                {
                    foreach (Entity entity in plan.Remaining)
                        if (!EntityManager.Exists(entity) || EntityManager.HasComponent<Deleted>(entity)) alreadyRemoved++;
                }
                SafeLogInfo($"[Delete] {reason ?? "complete"}, batches={plan.Number}, submitted={plan.Submitted}, " +
                    $"not submitted={plan.Remaining.Count}, elapsedMs={(UnityEngine.Time.unscaledTime - plan.StartedAt) * 1000f:0}" +
                    (reason == null ? $", already removed={alreadyRemoved}." : "."));
            }
        }
    }
}
