using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        // How often to sample a held brush.
        private const float kContinuousDeleteUpdateInterval = 0.05f;

        // Green visual feedback duration
        private const float kDeleteVisualFeedbackDuration = 0.20f;

        // Required brush movement before the next continuous delete
        private const float kContinuousDeleteMoveFactor = 0.15f;
        private const float kContinuousDeleteMinMoveThreshold = 1.5f;
        private const float kContinuousDeleteMaxMoveThreshold = 8f;

        private bool m_ContinuousDeleteActive;
        private bool m_ContinuousStrokeRecordedDeletion;
        private float3 m_LastContinuousDeletePosition;
        private float m_NextContinuousDeleteTime;
        private float m_DeleteVisualFeedbackUntil;

        private float CurrentContinuousDeleteMoveThreshold =>
            math.clamp(
                CurrentRadius * kContinuousDeleteMoveFactor,
                kContinuousDeleteMinMoveThreshold,
                kContinuousDeleteMaxMoveThreshold);

        private bool IsDeleteVisualFeedbackActive
        {
            get
            {
                if (m_LargeSelectionConfirmationPending ||
                    m_IsPointerOverUI)
                {
                    return false;
                }

                if (m_ContinuousDeleteActive && ApplyHeld)
                {
                    return true;
                }

                return UnityEngine.Time.unscaledTime <
                    m_DeleteVisualFeedbackUntil;
            }
        }

        private bool m_QueuedBrushReleased;
        private bool m_QueuedBrushConfirmation;
        private FilterSnapshot m_QueuedBrushFilters;

        private void ClearQueuedBrushDeletion()
        {
            if (m_QueuedBrushDeletion.Count != 0) m_LastPreviewRadius = -1f;
            m_QueuedBrushDeletion.Clear();
            m_QueuedBrushUndoTargets.Clear();
            m_QueuedBrushNetworkEdges.Clear();
            m_QueuedBrushOwnedEdges.Clear();
            m_QueuedBrushReleased = false;
            m_QueuedBrushConfirmation = false;
            m_QueuedBrushFilters = default;
        }

        // Returns true while a released batch owns the brush input. A second
        // press confirms the frozen batch; it never includes new objects.
        private bool UpdateQueuedBrushDeletion()
        {
            if (m_QueuedBrushDeletion.Count == 0)
            {
                return false;
            }

            if (m_IsPointerOverUI || Mod.Settings == null ||
                FilterSnapshot.FromSettings(Mod.Settings) != m_QueuedBrushFilters ||
                (m_QueuedBrushConfirmation && !m_LargeSelectionConfirmationPending))
            {
                ClearQueuedBrushDeletion();
                return false;
            }

            if (!ApplyHeld || ApplyReleasedThisFrame)
            {
                m_QueuedBrushReleased = true;
            }

            if (!m_QueuedBrushReleased)
            {
                return false;
            }

            if ((m_QueuedBrushConfirmation && !ApplyPressedThisFrame) ||
                (m_QueuedBrushNetworkEdges.Count != 0 && !CanApplyNetworkDeletion))
            {
                return true;
            }

            m_ContinuousDeleteActive = false;
            DeleteSelectedObjects(applyQueuedBrush: true);
            if (m_LargeSelectionConfirmationPending)
            {
                m_QueuedBrushConfirmation = true;
            }
            else
            {
                ClearQueuedBrushDeletion();
                StartDeleteVisualFeedback();
            }

            return true;
        }

        private void UpdateContinuousDeleteInput()
        {
            if (UseFreeAreaPolygon)
            {
                ResetContinuousDeleteState();
                UpdateFreeAreaPolygonInput();
                return;
            }

            if (UsePolylineBrush)
            {
                ResetContinuousDeleteState();
                UpdatePolylineSelectionInput();
                return;
            }

            if (m_Operation != SelectionOperation.Direct)
            {
                if (ApplyPressedThisFrame && !m_IsPointerOverUI) CaptureArea();
                return;
            }

            bool pressed = ApplyPressedThisFrame;
            bool released = ApplyReleasedThisFrame;
            bool held = ApplyHeld;

            if (m_IsPointerOverUI)
            {
                ResetContinuousDeleteState();
                return;
            }

            if (released || !held)
            {
                ResetContinuousDeleteState();
                return;
            }

            if (pressed && Mod.Settings != null)
            {
                m_ContinuousStrokeRecordedDeletion = false;
                m_QueuedBrushFilters = FilterSnapshot.FromSettings(Mod.Settings);

                DeleteSelectedObjects(queueOnly: true);

                m_LastContinuousDeletePosition =
                    CurrentPosition;

                m_NextContinuousDeleteTime =
                    UnityEngine.Time.unscaledTime +
                    kContinuousDeleteUpdateInterval;

                if (!m_LargeSelectionConfirmationPending)
                {
                    StartDeleteVisualFeedback();
                }

                m_ContinuousDeleteActive =
                    !m_LargeSelectionConfirmationPending;

                return;
            }

            if (!m_ContinuousDeleteActive ||
                m_LargeSelectionConfirmationPending)
            {
                return;
            }

            float2 currentPosition =
                new float2(
                    CurrentPosition.x,
                    CurrentPosition.z);

            float2 lastDeletePosition =
                new float2(
                    m_LastContinuousDeletePosition.x,
                    m_LastContinuousDeletePosition.z);

            float movedDistance =
                math.distance(
                    currentPosition,
                    lastDeletePosition);

            if (movedDistance <
                CurrentContinuousDeleteMoveThreshold)
            {
                return;
            }

            if (UnityEngine.Time.unscaledTime <
                m_NextContinuousDeleteTime)
            {
                return;
            }

            DeleteSelectedObjects(
                continueUndoStroke: true,
                queueOnly: true);

            m_LastContinuousDeletePosition =
                CurrentPosition;

            m_NextContinuousDeleteTime =
                UnityEngine.Time.unscaledTime +
                kContinuousDeleteUpdateInterval;

            if (!m_LargeSelectionConfirmationPending)
            {
                StartDeleteVisualFeedback();
            }

            if (m_LargeSelectionConfirmationPending)
            {
                m_ContinuousDeleteActive = false;
            }
        }

        private void StartDeleteVisualFeedback()
        {
            m_DeleteVisualFeedbackUntil =
                UnityEngine.Time.unscaledTime +
                kDeleteVisualFeedbackDuration;
        }

        private void ResetContinuousDeleteState()
        {
            FlushContinuousDeleteLog();

            m_ContinuousDeleteActive = false;
            m_ContinuousStrokeRecordedDeletion = false;

            m_LastContinuousDeletePosition =
                CurrentPosition;

            m_NextContinuousDeleteTime = 0f;
        }
    }
}
