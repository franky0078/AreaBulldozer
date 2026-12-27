using System.Collections.Generic;
using Unity.Entities;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private enum SelectionOperation { Direct, Replace, Add, Subtract, Review }

        private Dictionary<Entity, SpatialCandidate> m_CombinedTargets = new();
        private SelectionOperation m_Operation;
        private FilterSnapshot m_CombinedFilters;
        private bool m_CapturingArea;
        private bool m_ReviewDirty;
        private bool m_WaitForAreaRelease;

        internal int AreaOperation => (int)m_Operation;
        internal int AreaTargetCount => m_CombinedTargets.Count == 0 ? 0 : UndoPreviewTotal;
        internal bool AreaConfirmation => ReviewingArea && m_LargeSelectionConfirmationPending;
        private bool ShowingCombinedTargets => m_Operation != SelectionOperation.Direct && !m_CapturingArea;
        private bool ReviewingArea => m_Operation == SelectionOperation.Review;

        private void DropCombinedTargets()
        {
            if (m_CombinedTargets.Count >= 4096) m_CombinedTargets = new();
            else m_CombinedTargets.Clear();
            m_Operation = SelectionOperation.Direct;
            m_CombinedFilters = default;
            m_ReviewDirty = false;
            m_WaitForAreaRelease = false;
        }

        internal void SetAreaOperation(int value)
        {
            if (!IsToolActive || value < 0 || value > 5) return;
            if (value == 4 && m_CombinedTargets.Count == 0) return;
            CancelLargeSelectionConfirmation();
            ResetContinuousDeleteState();
            ClearQueuedBrushDeletion();
            ResetFreeAreaPolygonRuntimeState();
            if (value == 0 || value == 5 || m_Operation == SelectionOperation.Direct)
            {
                DropCombinedTargets();
                ClearSelectionPreview();
            }
            m_Operation = value == 5 ? SelectionOperation.Replace : (SelectionOperation)value;
            m_WaitForAreaRelease = true;
            m_ReviewDirty = true;
            InvalidateSelectionGeometry();
        }

        private void CaptureArea()
        {
            if (Mod.Settings == null || m_IsPointerOverUI) return;
            AdvanceIdleRefresh(true);
            var filters = FilterSnapshot.FromSettings(Mod.Settings);
            m_CapturingArea = true;
            try
            {
                UpdateSelectionPreview(in filters);
            }
            finally
            {
                m_CapturingArea = false;
            }
            m_CombinedFilters = filters;
            if (m_Operation == SelectionOperation.Replace && m_CombinedTargets.Count > 0)
                m_Operation = SelectionOperation.Add;
            UpdateSelectionPreview(in filters);
            m_LastPreviewRadius = CurrentRadius;
            m_ReviewDirty = false;
            m_NextPreviewUpdateTime = UnityEngine.Time.unscaledTime + 0.25f;
        }

        private void CombinePreviewTargets()
        {
            if (m_Operation == SelectionOperation.Replace) m_CombinedTargets.Clear();
            foreach (var target in m_PreviewUndoTargets)
            {
                if (m_Operation == SelectionOperation.Subtract) m_CombinedTargets.Remove(target.Key);
                else m_CombinedTargets[target.Key] = target.Value;
            }
        }

        private List<SpatialCandidate> ReviewedCandidates()
        {
            EnsureSpatialIndexReady();
            PrepareHeightFilter();
            m_SpatialQueryResult.Clear();
            foreach (var target in m_CombinedTargets)
            {
                SpatialCandidate candidate = target.Value;
                if (!EntityManager.Exists(target.Key) || !EntityManager.Exists(candidate.Entity)) continue;
                if (candidate.IsCar && GetSelectedCarRoot(candidate.Entity) != target.Key) continue;
                m_SpatialQueryResult.Add(candidate);
            }
            return m_SpatialQueryResult;
        }

        private bool HandleAreaInput(bool undo)
        {
            if (m_Operation == SelectionOperation.Direct) return m_WaitForAreaRelease;
            if (Mod.Settings == null) return true;
            if (CancelKeyPressedThisFrame || undo || (m_CombinedTargets.Count > 0 &&
                FilterSnapshot.FromSettings(Mod.Settings) != m_CombinedFilters))
            {
                SetAreaOperation(5);
                return true;
            }
            if (m_WaitForAreaRelease) return true;
            if (m_CombinedTargets.Count == 0) return ReviewingArea;
            bool firstPreview = m_ReviewDirty;
            var filters = FilterSnapshot.FromSettings(Mod.Settings);
            bool dynamicTargets = filters.DeleteCars || filters.TreeAgeFilter != AreaBulldozerTreeAgeFilter.All ||
                filters.BuildingConditionFilter != AreaBulldozerBuildingConditionFilter.All;
            if (firstPreview || m_LastPreviewRadius < 0f ||
                (dynamicTargets && UnityEngine.Time.unscaledTime >= m_NextPreviewUpdateTime))
            {
                UpdateSelectionPreview(in filters);
                m_LastPreviewRadius = CurrentRadius;
                m_ReviewDirty = false;
                m_NextPreviewUpdateTime = UnityEngine.Time.unscaledTime + 0.25f;
            }
            if (!ReviewingArea) return false;
            if (!firstPreview && HasValidPosition && ApplyPressedThisFrame && !m_IsPointerOverUI && CanApplyNetworkDeletion)
            {
                DeleteSelectedObjects();
                if (!m_LargeSelectionConfirmationPending) SetAreaOperation(5);
            }
            return true;
        }
    }
}
