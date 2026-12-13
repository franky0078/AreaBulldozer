using Game.Common;
using Game.Prefabs;
using System.Collections.Generic;
using Unity.Entities;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private bool m_DeleteAllMissingAssetsRequested;

        // All missing assets of the city, as far as the index has synced them.
        internal int MissingAssetCount =>
            m_MissingAssetLayer != null && m_MissingAssetLayer.Active && m_MissingAssetLayer.Built
                ? m_MissingAssetLayer.Count
                : 0;

        internal void RequestDeleteAllMissingAssets()
        {
            if (IsToolActive && MissingAssetCount > 0)
            {
                m_DeleteAllMissingAssetsRequested = true;
            }
        }

        // Deletes every indexed missing asset, hidden ones included. Missing assets have no undo.
        private void ProcessDeleteAllMissingAssets()
        {
            if (!m_DeleteAllMissingAssetsRequested)
            {
                return;
            }

            m_DeleteAllMissingAssetsRequested = false;
            if (MissingAssetCount == 0)
            {
                return;
            }

            var targets = new List<Entity>(m_MissingAssetLayer.Entries.Keys);
            ClearQueuedBrushDeletion();
            CancelLargeSelectionConfirmation();
            ClearSelectionPreview();
            BeginDeletionUndoStep();

            EntityCommandBuffer commandBuffer = m_ToolOutputBarrier.CreateCommandBuffer();
            var queued = new HashSet<Entity>();
            foreach (Entity entity in targets)
            {
                if ((m_PendingDeletion != null && m_PendingDeletion.Contains(entity)) ||
                    !IsMissingAssetObject(entity) ||
                    !QueueDeletedComponent(entity, queued, commandBuffer))
                {
                    continue;
                }

                m_PendingDeletion?.Add(entity);
            }

            m_LastDeletionWithoutUndo = queued.Count;
            if (queued.Count > 0)
            {
                RequestSpatialIndexSync();
            }

            SafeLogInfo($"Delete all missing assets: {queued.Count} of {targets.Count} indexed objects deleted.");
        }

        private bool IsMissingAssetObject(Entity entity)
        {
            if (entity == Entity.Null || !EntityManager.Exists(entity) ||
                !EntityManager.HasComponent<PrefabRef>(entity) ||
                EntityManager.HasComponent<PrefabData>(entity) ||
                EntityManager.HasComponent<Game.Buildings.Building>(entity) ||
                EntityManager.HasComponent<Game.Net.Edge>(entity) ||
                EntityManager.HasComponent<Game.Net.Node>(entity) ||
                EntityManager.HasComponent<Game.Effects.EffectInstance>(entity) ||
                EntityManager.HasComponent<Game.Routes.LivePath>(entity))
            {
                return false;
            }

            return IsMissingPrefab(
                EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab);
        }

        private bool IsMissingPrefab(Entity prefab)
        {
            return prefab == Entity.Null ||
                   !EntityManager.Exists(prefab) ||
                   HasPrefabTrait(prefab, PrefabTraits.Missing);
        }
    }
}
