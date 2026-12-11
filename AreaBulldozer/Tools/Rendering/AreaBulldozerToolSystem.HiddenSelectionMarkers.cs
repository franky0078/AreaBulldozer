using Colossal.Mathematics;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    // The game does not render overridden objects (e.g. missing assets under a
    // building), so their highlight outline stays invisible. Selected ones get
    // a rotated rectangle overlay instead.
    public partial class AreaBulldozerToolSystem
    {
        private const int kMaximumHiddenSelectionMarkers = 2048;
        private const float kDefaultHiddenMarkerHalfSize = 2f;
        private const float kMinimumHiddenMarkerHalfSize = 0.75f;
        private const float kMaximumHiddenMarkerHalfSize = 32f;

        // Four corners per marker, rebuilt together with the highlighted areas.
        private readonly List<float3> m_HiddenSelectionMarkers = new();

        private void CollectHiddenSelectionMarker(Entity entity)
        {
            if (m_HiddenSelectionMarkers.Count >= kMaximumHiddenSelectionMarkers * 4 ||
                !EntityManager.HasComponent<Overridden>(entity) ||
                !EntityManager.HasComponent<Transform>(entity) ||
                EntityManager.HasComponent<Deleted>(entity) ||
                IsPedestrianAccessLocation(entity))
            {
                return;
            }

            float2 min = new(-kDefaultHiddenMarkerHalfSize);
            float2 max = new(kDefaultHiddenMarkerHalfSize);
            if (TryGetExistingPrefab(entity, out Entity prefab) &&
                EntityManager.HasComponent<ObjectGeometryData>(prefab))
            {
                Bounds3 bounds = EntityManager.GetComponentData<ObjectGeometryData>(prefab).m_Bounds;
                float2 boundsMin = bounds.min.xz;
                float2 boundsMax = bounds.max.xz;
                if (math.all(math.isfinite(boundsMin)) &&
                    math.all(math.isfinite(boundsMax)) &&
                    math.all(boundsMax - boundsMin > 0.1f))
                {
                    float2 center = (boundsMin + boundsMax) * 0.5f;
                    float2 half = math.clamp(
                        (boundsMax - boundsMin) * 0.5f,
                        kMinimumHiddenMarkerHalfSize,
                        kMaximumHiddenMarkerHalfSize);
                    min = center - half;
                    max = center + half;
                }
            }

            Transform transform = EntityManager.GetComponentData<Transform>(entity);
            if (!math.all(math.isfinite(transform.m_Position)) ||
                !math.all(math.isfinite(transform.m_Rotation.value)))
            {
                return;
            }

            m_HiddenSelectionMarkers.Add(GetMarkerCorner(transform, min.x, min.y));
            m_HiddenSelectionMarkers.Add(GetMarkerCorner(transform, max.x, min.y));
            m_HiddenSelectionMarkers.Add(GetMarkerCorner(transform, max.x, max.y));
            m_HiddenSelectionMarkers.Add(GetMarkerCorner(transform, min.x, max.y));
        }

        private static float3 GetMarkerCorner(Transform transform, float x, float z) =>
            transform.m_Position + math.mul(transform.m_Rotation, new float3(x, 0f, z));

        private NativeArray<float3> BuildHiddenSelectionMarkers()
        {
            // Refreshes m_HiddenSelectionMarkers when the highlight set changed.
            GetHighlightedAreaEntities();

            NativeArray<float3> corners = new(
                m_HiddenSelectionMarkers.Count,
                Allocator.TempJob,
                NativeArrayOptions.UninitializedMemory);

            for (int index = 0; index < m_HiddenSelectionMarkers.Count; index++)
            {
                corners[index] = m_HiddenSelectionMarkers[index];
            }

            return corners;
        }
    }
}
