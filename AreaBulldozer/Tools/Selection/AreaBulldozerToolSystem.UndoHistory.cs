using System.Collections.Generic;
using Unity.Entities;

namespace AreaBulldozer.Tools
{
    // Up to five deletion steps can be undone. The current step lives in the
    // regular undo lists; older steps are parked here. A filter change clears all.
    public partial class AreaBulldozerToolSystem
    {
        internal const int kMaximumDeletionUndoSteps = 5;

        private sealed class DeletionUndoStep
        {
            public List<VegetationSnapshot> Vegetation;
            public List<BuildingSnapshot> Buildings;
            public List<CarSnapshot> Cars;
            public List<DecorationSnapshot> Decorations;
            public List<SurfaceSnapshot> Surfaces;
            public List<NetworkSnapshot> Networks;
            public Dictionary<Entity, NetworkNodeSnapshot> NetworkNodes;
            public List<(Entity Original, Entity Owner, bool OwnerPending)> SubElementLanes;
            public Dictionary<Entity, NetworkStopSnapshot> Stops;
            public HashSet<Entity> Routes;
            public Dictionary<Entity, Entity> WaypointStops;

            public int Count => Vegetation.Count + Buildings.Count + Cars.Count + Decorations.Count +
                Surfaces.Count + Networks.Count + SubElementLanes.Count;
        }

        // Oldest first; the newest parked step is the last entry.
        private readonly List<DeletionUndoStep> m_DeletionUndoHistory = new();
        private FilterSnapshot m_DeletionUndoFilters;
        private bool m_HasDeletionUndoFilters;

        private int CurrentDeletionUndoCount => m_VegetationUndo.Count + m_BuildingUndo.Count + m_CarUndo.Count +
            m_DecorationUndo.Count + m_SurfaceUndo.Count + m_NetworkUndo.Count + m_SubElementLaneUndo.Count;

        // Objects the next undo click restores.
        internal int DeletionUndoCount
        {
            get
            {
                int current = CurrentDeletionUndoCount;
                if (current > 0 || m_DeletionUndoHistory.Count == 0)
                {
                    return current;
                }

                return m_DeletionUndoHistory[m_DeletionUndoHistory.Count - 1].Count;
            }
        }

        internal int DeletionUndoSteps =>
            (CurrentDeletionUndoCount > 0 ? 1 : 0) + m_DeletionUndoHistory.Count;

        // Called when a new deletion starts: parks the current step and opens a new one.
        private void BeginDeletionUndoStep()
        {
            FilterSnapshot filters = FilterSnapshot.FromSettings(Mod.Settings);
            if (m_HasDeletionUndoFilters && filters != m_DeletionUndoFilters)
            {
                ClearDeletionUndo();
            }
            else if (CurrentDeletionUndoCount > 0)
            {
                m_DeletionUndoHistory.Add(TakeCurrentDeletionUndoStep());
                while (m_DeletionUndoHistory.Count > kMaximumDeletionUndoSteps - 1)
                {
                    m_DeletionUndoHistory.RemoveAt(0);
                }
            }

            ClearCurrentDeletionUndo();
            m_DeletionUndoFilters = filters;
            m_HasDeletionUndoFilters = true;
        }

        // Undo history belongs to one filter setup.
        private void ClearDeletionUndoOnFilterChange()
        {
            if (!m_HasDeletionUndoFilters ||
                (CurrentDeletionUndoCount == 0 && m_DeletionUndoHistory.Count == 0))
            {
                return;
            }

            if (FilterSnapshot.FromSettings(Mod.Settings) != m_DeletionUndoFilters)
            {
                SafeLogInfo($"Deletion undo: filters changed, {DeletionUndoSteps} undo step(s) cleared.");
                ClearDeletionUndo();
            }
        }

        // Moves the newest parked step back into the regular lists.
        private bool RestoreParkedDeletionUndoStep()
        {
            if (CurrentDeletionUndoCount > 0 || m_DeletionUndoHistory.Count == 0)
            {
                return false;
            }

            int last = m_DeletionUndoHistory.Count - 1;
            DeletionUndoStep step = m_DeletionUndoHistory[last];
            m_DeletionUndoHistory.RemoveAt(last);

            ClearCurrentDeletionUndo();
            m_VegetationUndo.AddRange(step.Vegetation);
            m_BuildingUndo.AddRange(step.Buildings);
            m_CarUndo.AddRange(step.Cars);
            m_DecorationUndo.AddRange(step.Decorations);
            m_SurfaceUndo.AddRange(step.Surfaces);
            m_NetworkUndo.AddRange(step.Networks);
            foreach (KeyValuePair<Entity, NetworkNodeSnapshot> node in step.NetworkNodes)
            {
                m_NetworkUndoNodes[node.Key] = node.Value;
            }
            m_SubElementLaneUndo.AddRange(step.SubElementLanes);
            foreach (KeyValuePair<Entity, NetworkStopSnapshot> stop in step.Stops)
            {
                m_NetworkUndoStops[stop.Key] = stop.Value;
            }
            m_NetworkUndoRoutes.UnionWith(step.Routes);
            foreach (KeyValuePair<Entity, Entity> waypoint in step.WaypointStops)
            {
                m_NetworkUndoWaypointStops[waypoint.Key] = waypoint.Value;
            }

            return true;
        }

        private DeletionUndoStep TakeCurrentDeletionUndoStep()
        {
            var step = new DeletionUndoStep
            {
                Vegetation = new List<VegetationSnapshot>(m_VegetationUndo),
                Buildings = new List<BuildingSnapshot>(m_BuildingUndo),
                Cars = new List<CarSnapshot>(m_CarUndo),
                Decorations = new List<DecorationSnapshot>(m_DecorationUndo),
                Surfaces = new List<SurfaceSnapshot>(m_SurfaceUndo),
                Networks = new List<NetworkSnapshot>(m_NetworkUndo),
                NetworkNodes = new Dictionary<Entity, NetworkNodeSnapshot>(m_NetworkUndoNodes),
                SubElementLanes = new List<(Entity Original, Entity Owner, bool OwnerPending)>(m_SubElementLaneUndo),
                Stops = new Dictionary<Entity, NetworkStopSnapshot>(m_NetworkUndoStops),
                Routes = new HashSet<Entity>(m_NetworkUndoRoutes),
                WaypointStops = new Dictionary<Entity, Entity>(m_NetworkUndoWaypointStops),
            };
            ClearCurrentDeletionUndo();
            return step;
        }

        private void ClearCurrentDeletionUndo()
        {
            m_VegetationUndo.Clear();
            m_BuildingUndo.Clear();
            m_CarUndo.Clear();
            m_DecorationUndo.Clear();
            m_SurfaceUndo.Clear();
            m_NetworkUndo.Clear();
            m_NetworkUndoNodes.Clear();
            m_SubElementLaneUndo.Clear();
            ClearNetworkTransitUndo();
            m_LastDeletionWithoutUndo = 0;
            m_LastUndoRestored = 0;
            m_LastUndoSkipped = 0;
        }
    }
}
