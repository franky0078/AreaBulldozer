using Game.Common;
using Unity.Burst;
using Unity.Jobs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    // Order-independent hashes of the main index sources, to ignore chunk moves caused by tag components.
    public partial class AreaBulldozerToolSystem
    {
        private ulong ComputeSpatialNetworkFingerprint()
        {
            ulong fingerprint = FingerprintNetworkEdges();
            fingerprint = CombineFingerprint(fingerprint, FingerprintSurfaceAreas());

            if (m_SpatialAssetLanesEnabled)
            {
                fingerprint = CombineFingerprint(fingerprint, FingerprintSubLaneOwners());
            }

            if (m_SpatialSubElementsEnabled)
            {
                fingerprint = CombineFingerprint(fingerprint, FingerprintOwnedSubElements());
            }

            return fingerprint;
        }

        // Lanes hash only entity, owner and prefab (can be millions).
        private ulong FingerprintOwnedSubElements()
        {
            m_OwnedSubElementCurveQuery.CompleteDependency();
            EntityManager.CompleteDependencyBeforeRO<Game.Net.Edge>();
            EntityManager.CompleteDependencyBeforeRO<Game.Net.Lane>();
            EntityManager.CompleteDependencyBeforeRO<Game.Objects.Transform>();
            EntityManager.CompleteDependencyBeforeRO<Game.Net.Curve>();

            using var chunks = m_OwnedSubElementCurveQuery.ToArchetypeChunkArray(Allocator.TempJob);
            if (chunks.Length == 0) return MixFingerprint(0);
            using var totals = new NativeArray<ulong>(chunks.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var job = new FingerprintOwnedSubElementsJob
            {
                chunks = chunks,
                totals = totals,
                entityHandle = GetEntityTypeHandle(),
                ownerHandle = GetComponentTypeHandle<Owner>(true),
                prefabRefHandle = GetComponentTypeHandle<Game.Prefabs.PrefabRef>(true),
                transformHandle = GetComponentTypeHandle<Game.Objects.Transform>(true),
                curveHandle = GetComponentTypeHandle<Game.Net.Curve>(true),
                laneHandle = GetComponentTypeHandle<Game.Net.Lane>(true),
                edgeHandle = GetComponentTypeHandle<Game.Net.Edge>(true),
            };
            if (chunks.Length < 16) job.Run(chunks.Length);
            else job.Schedule(chunks.Length, 8).Complete();
            return ReduceFingerprint(totals);
        }

        [BurstCompile]
        private struct FingerprintOwnedSubElementsJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ArchetypeChunk> chunks;
            [WriteOnly] public NativeArray<ulong> totals;
            [ReadOnly] public EntityTypeHandle entityHandle;
            [ReadOnly] public ComponentTypeHandle<Owner> ownerHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Prefabs.PrefabRef> prefabRefHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Objects.Transform> transformHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Curve> curveHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Lane> laneHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Edge> edgeHandle;

            public void Execute(int chunkIndex)
            {
                ulong sum = 0;
                ArchetypeChunk chunk = chunks[chunkIndex];
                NativeArray<Entity> entities = chunk.GetNativeArray(entityHandle);
                if (entities.Length == 0)
                {
                    totals[chunkIndex] = 0;
                    return;
                }

                NativeArray<Owner> owners = chunk.GetNativeArray(ref ownerHandle);
                NativeArray<Game.Prefabs.PrefabRef> prefabRefs = chunk.GetNativeArray(ref prefabRefHandle);

                bool laneOnly = chunk.Has(ref laneHandle) && !chunk.Has(ref edgeHandle);
                bool hasTransform = !laneOnly && chunk.Has(ref transformHandle);
                bool hasCurve = !laneOnly && chunk.Has(ref curveHandle);
                NativeArray<Game.Objects.Transform> transforms = hasTransform
                    ? chunk.GetNativeArray(ref transformHandle)
                    : default;
                NativeArray<Game.Net.Curve> curves = hasCurve
                    ? chunk.GetNativeArray(ref curveHandle)
                    : default;

                ulong traits = (laneOnly ? 1UL : 0UL) | (hasTransform ? 2UL : 0UL) | (hasCurve ? 4UL : 0UL);

                for (int index = 0; index < entities.Length; index++)
                {
                    ulong hash = MixFingerprint(HashEntity(entities[index]) + traits);
                    hash = MixFingerprint(hash + HashEntity(owners[index].m_Owner));
                    hash = MixFingerprint(hash + HashEntity(prefabRefs[index].m_Prefab));

                    if (hasTransform)
                    {
                        hash = MixFingerprint(hash + math.hash(transforms[index].m_Position));
                    }

                    if (hasCurve)
                    {
                        Game.Net.Curve curve = curves[index];
                        hash = MixFingerprint(hash + math.hash(curve.m_Bezier.a));
                        hash = MixFingerprint(hash + math.hash(curve.m_Bezier.d));
                    }

                    sum += hash;
                }
                totals[chunkIndex] = sum + (ulong)entities.Length;
            }
        }

        private ulong ComputeSpatialSubObjectFingerprint()
        {
            m_SubObjectOwnerQuery.CompleteDependency();

            using var chunks = m_SubObjectOwnerQuery.ToArchetypeChunkArray(Allocator.TempJob);
            if (chunks.Length == 0) return MixFingerprint(0);
            using var totals = new NativeArray<ulong>(chunks.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var job = new ComputeSpatialSubObjectFingerprintJob
            {
                chunks = chunks,
                totals = totals,
                entityHandle = GetEntityTypeHandle(),
                subObjectHandle = GetBufferTypeHandle<Game.Objects.SubObject>(true),
            };
            if (chunks.Length < 16) job.Run(chunks.Length);
            else job.Schedule(chunks.Length, 8).Complete();
            return ReduceFingerprint(totals);
        }

        [BurstCompile]
        private struct ComputeSpatialSubObjectFingerprintJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ArchetypeChunk> chunks;
            [WriteOnly] public NativeArray<ulong> totals;
            [ReadOnly] public EntityTypeHandle entityHandle;
            [ReadOnly] public BufferTypeHandle<Game.Objects.SubObject> subObjectHandle;

            public void Execute(int chunkIndex)
            {
                ulong sum = 0;
                ArchetypeChunk chunk = chunks[chunkIndex];
                NativeArray<Entity> entities = chunk.GetNativeArray(entityHandle);
                BufferAccessor<Game.Objects.SubObject> buffers =
                    chunk.GetBufferAccessor(ref subObjectHandle);

                for (int index = 0; index < entities.Length; index++)
                {
                    DynamicBuffer<Game.Objects.SubObject> children = buffers[index];
                    ulong hash = MixFingerprint(HashEntity(entities[index]) + (ulong)children.Length);

                    for (int child = 0; child < children.Length; child++)
                    {
                        hash = MixFingerprint(hash + HashEntity(children[child].m_SubObject));
                    }

                    sum += hash;
                }
                totals[chunkIndex] = sum + (ulong)entities.Length;
            }
        }

        private ulong FingerprintNetworkEdges()
        {
            // Curve and Owner are not part of the query.
            m_NetEdgeQuery.CompleteDependency();
            EntityManager.CompleteDependencyBeforeRO<Game.Net.Curve>();
            EntityManager.CompleteDependencyBeforeRO<Owner>();

            EntityManager.CompleteDependencyBeforeRO<Overridden>();
            EntityManager.CompleteDependencyBeforeRO<Game.Net.Road>();
            EntityManager.CompleteDependencyBeforeRO<Game.Net.Marker>();
            EntityManager.CompleteDependencyBeforeRO<Game.Tools.EditorContainer>();
            using var chunks = m_NetEdgeQuery.ToArchetypeChunkArray(Allocator.TempJob);
            if (chunks.Length == 0) return MixFingerprint(0);
            using var totals = new NativeArray<ulong>(chunks.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var job = new FingerprintNetworkEdgesJob
            {
                chunks = chunks,
                totals = totals,
                entityHandle = GetEntityTypeHandle(),
                prefabRefHandle = GetComponentTypeHandle<Game.Prefabs.PrefabRef>(true),
                edgeHandle = GetComponentTypeHandle<Game.Net.Edge>(true),
                curveHandle = GetComponentTypeHandle<Game.Net.Curve>(true),
                ownerHandle = GetComponentTypeHandle<Owner>(true),
                overriddenHandle = GetComponentTypeHandle<Overridden>(true),
                roadHandle = GetComponentTypeHandle<Game.Net.Road>(true),
                markerHandle = GetComponentTypeHandle<Game.Net.Marker>(true),
                editorHandle = GetComponentTypeHandle<Game.Tools.EditorContainer>(true),
            };
            if (chunks.Length < 16) job.Run(chunks.Length);
            else job.Schedule(chunks.Length, 8).Complete();
            return ReduceFingerprint(totals);
        }

        [BurstCompile]
        private struct FingerprintNetworkEdgesJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ArchetypeChunk> chunks;
            [WriteOnly] public NativeArray<ulong> totals;
            [ReadOnly] public EntityTypeHandle entityHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Prefabs.PrefabRef> prefabRefHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Edge> edgeHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Curve> curveHandle;
            [ReadOnly] public ComponentTypeHandle<Owner> ownerHandle;
            [ReadOnly] public ComponentTypeHandle<Overridden> overriddenHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Road> roadHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Net.Marker> markerHandle;
            [ReadOnly] public ComponentTypeHandle<Game.Tools.EditorContainer> editorHandle;

            public void Execute(int chunkIndex)
            {
                ulong sum = 0;
                ArchetypeChunk chunk = chunks[chunkIndex];
                NativeArray<Entity> entities = chunk.GetNativeArray(entityHandle);
                if (entities.Length == 0)
                {
                    totals[chunkIndex] = 0;
                    return;
                }

                NativeArray<Game.Prefabs.PrefabRef> prefabRefs = chunk.GetNativeArray(ref prefabRefHandle);
                NativeArray<Game.Net.Edge> edges = chunk.GetNativeArray(ref edgeHandle);

                bool hasCurve = chunk.Has(ref curveHandle);
                NativeArray<Game.Net.Curve> curves = hasCurve
                    ? chunk.GetNativeArray(ref curveHandle)
                    : default;

                bool hasOwner = chunk.Has(ref ownerHandle);
                NativeArray<Owner> owners = hasOwner
                    ? chunk.GetNativeArray(ref ownerHandle)
                    : default;

                ulong traits = (hasCurve ? 1UL : 0UL) | (hasOwner ? 2UL : 0UL);
                if (chunk.Has(ref overriddenHandle)) traits |= 4UL;
                if (chunk.Has(ref roadHandle)) traits |= 8UL;
                if (chunk.Has(ref markerHandle)) traits |= 16UL;
                if (chunk.Has(ref editorHandle)) traits |= 32UL;

                for (int index = 0; index < entities.Length; index++)
                {
                    ulong hash = MixFingerprint(HashEntity(entities[index]) + traits);
                    hash = MixFingerprint(hash + HashEntity(prefabRefs[index].m_Prefab));
                    hash = MixFingerprint(hash + HashEntity(edges[index].m_Start));
                    hash = MixFingerprint(hash + HashEntity(edges[index].m_End));

                    if (hasCurve)
                    {
                        Game.Net.Curve curve = curves[index];
                        hash = MixFingerprint(hash + math.hash(curve.m_Bezier.a));
                        hash = MixFingerprint(hash + math.hash(curve.m_Bezier.b));
                        hash = MixFingerprint(hash + math.hash(curve.m_Bezier.c));
                        hash = MixFingerprint(hash + math.hash(curve.m_Bezier.d));
                    }

                    if (hasOwner)
                    {
                        hash = MixFingerprint(hash + HashEntity(owners[index].m_Owner));
                    }

                    sum += hash;
                }
                totals[chunkIndex] = sum + (ulong)entities.Length;
            }
        }

        private static ulong ReduceFingerprint(NativeArray<ulong> totals)
        {
            ulong sum = 0;
            for (int i = 0; i < totals.Length; i++) sum += totals[i];
            return MixFingerprint(sum);
        }

        private ulong FingerprintSurfaceAreas()
        {
            m_SurfaceAreaQuery.CompleteDependency();

            using var chunks = m_SurfaceAreaQuery.ToArchetypeChunkArray(Allocator.TempJob);
            if (chunks.Length == 0) return MixFingerprint(0);
            using var totals = new NativeArray<ulong>(chunks.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var job = new FingerprintSurfaceAreasJob
            {
                chunks = chunks,
                totals = totals,
                entityHandle = GetEntityTypeHandle(),
                nodeHandle = GetBufferTypeHandle<Game.Areas.Node>(true),
            };
            if (chunks.Length < 16) job.Run(chunks.Length);
            else job.Schedule(chunks.Length, 8).Complete();
            return ReduceFingerprint(totals);
        }

        [BurstCompile]
        private struct FingerprintSurfaceAreasJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ArchetypeChunk> chunks;
            [WriteOnly] public NativeArray<ulong> totals;
            [ReadOnly] public EntityTypeHandle entityHandle;
            [ReadOnly] public BufferTypeHandle<Game.Areas.Node> nodeHandle;

            public void Execute(int chunkIndex)
            {
                ulong sum = 0;
                ArchetypeChunk chunk = chunks[chunkIndex];
                NativeArray<Entity> entities = chunk.GetNativeArray(entityHandle);
                BufferAccessor<Game.Areas.Node> buffers = chunk.GetBufferAccessor(ref nodeHandle);

                for (int index = 0; index < entities.Length; index++)
                {
                    DynamicBuffer<Game.Areas.Node> nodes = buffers[index];
                    ulong hash = MixFingerprint(HashEntity(entities[index]) + (ulong)nodes.Length);

                    for (int node = 0; node < nodes.Length; node++)
                    {
                        hash = MixFingerprint(hash + math.hash(nodes[node].m_Position));
                    }

                    sum += hash;
                }
                totals[chunkIndex] = sum + (ulong)entities.Length;
            }
        }

        private ulong FingerprintSubLaneOwners()
        {
            m_SubLaneOwnerQuery.CompleteDependency();

            using var chunks = m_SubLaneOwnerQuery.ToArchetypeChunkArray(Allocator.TempJob);
            if (chunks.Length == 0) return MixFingerprint(0);
            using var totals = new NativeArray<ulong>(chunks.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var job = new FingerprintSubLaneOwnersJob
            {
                chunks = chunks,
                totals = totals,
                entityHandle = GetEntityTypeHandle(),
                subLaneHandle = GetBufferTypeHandle<Game.Net.SubLane>(true),
            };
            if (chunks.Length < 16) job.Run(chunks.Length);
            else job.Schedule(chunks.Length, 8).Complete();
            return ReduceFingerprint(totals);
        }

        [BurstCompile]
        private struct FingerprintSubLaneOwnersJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<ArchetypeChunk> chunks;
            [WriteOnly] public NativeArray<ulong> totals;
            [ReadOnly] public EntityTypeHandle entityHandle;
            [ReadOnly] public BufferTypeHandle<Game.Net.SubLane> subLaneHandle;

            public void Execute(int chunkIndex)
            {
                ulong sum = 0;
                ArchetypeChunk chunk = chunks[chunkIndex];
                NativeArray<Entity> entities = chunk.GetNativeArray(entityHandle);
                BufferAccessor<Game.Net.SubLane> buffers = chunk.GetBufferAccessor(ref subLaneHandle);

                for (int index = 0; index < entities.Length; index++)
                {
                    DynamicBuffer<Game.Net.SubLane> lanes = buffers[index];
                    ulong hash = MixFingerprint(HashEntity(entities[index]) + (ulong)lanes.Length);

                    for (int lane = 0; lane < lanes.Length; lane++)
                    {
                        hash = MixFingerprint(hash + HashEntity(lanes[lane].m_SubLane));
                    }

                    sum += hash;
                }
                totals[chunkIndex] = sum + (ulong)entities.Length;
            }
        }

        private static ulong HashEntity(Entity entity) =>
            ((ulong)(uint)entity.Index << 32) | (uint)entity.Version;

        private static ulong CombineFingerprint(ulong first, ulong second) =>
            MixFingerprint(first ^ (second + 0x9E3779B97F4A7C15UL + (first << 6) + (first >> 2)));

        private static ulong MixFingerprint(ulong value)
        {
            value ^= value >> 30;
            value *= 0xBF58476D1CE4E5B9UL;
            value ^= value >> 27;
            value *= 0x94D049BB133111EBUL;
            value ^= value >> 31;
            return value;
        }
    }
}
