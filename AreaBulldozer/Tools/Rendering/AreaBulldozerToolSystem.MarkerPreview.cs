using System;
using Game.Rendering;
using Game.Tools;

namespace AreaBulldozer.Tools
{
    public partial class AreaBulldozerToolSystem
    {
        private RenderingSystem m_RenderingSystem;
        private bool m_ControlsNativeMarkerPreview;
        private bool m_PreviousNativeMarkerVisibility;

        private void InitializeNativeMarkerPreview()
        {
            m_RenderingSystem = World.GetOrCreateSystemManaged<RenderingSystem>();

            // Prepend so other mods (e.g. Better Bulldozer) read the restored marker state on tool change.
            m_ToolSystem.EventToolChanged = (Action<ToolBaseSystem>)Delegate.Combine(
                new Action<ToolBaseSystem>(OnNativeMarkerToolChanged),
                m_ToolSystem.EventToolChanged);
        }

        private void DisposeNativeMarkerPreview()
        {
            if (m_ToolSystem != null)
            {
                m_ToolSystem.EventToolChanged = (Action<ToolBaseSystem>)Delegate.Remove(
                    m_ToolSystem.EventToolChanged,
                    new Action<ToolBaseSystem>(OnNativeMarkerToolChanged));
            }

            RestoreNativeMarkerPreview();
            m_RenderingSystem = null;
        }

        private void OnNativeMarkerToolChanged(ToolBaseSystem tool)
        {
            if (tool != this)
            {
                RestoreNativeMarkerPreview();
            }
        }

        private void UpdateNativeMarkerPreview(bool showMarkers)
        {
            if (m_RenderingSystem == null)
            {
                return;
            }

            if (!showMarkers || m_ToolSystem.activeTool != this)
            {
                RestoreNativeMarkerPreview();
                return;
            }

            if (!m_ControlsNativeMarkerPreview)
            {
                m_PreviousNativeMarkerVisibility = m_RenderingSystem.markersVisible;
                m_ControlsNativeMarkerPreview = true;
            }

            // The game renders its existing marker meshes and materials together.
            // The individual tool filters are applied to the selection separately.
            m_RenderingSystem.markersVisible = true;
        }

        private void RestoreNativeMarkerPreview()
        {
            if (!m_ControlsNativeMarkerPreview)
            {
                return;
            }

            if (m_RenderingSystem != null)
            {
                m_RenderingSystem.markersVisible = m_PreviousNativeMarkerVisibility;
            }

            m_ControlsNativeMarkerPreview = false;
        }
    }
}
