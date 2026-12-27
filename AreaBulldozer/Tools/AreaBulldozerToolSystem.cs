using Game;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace AreaBulldozer.Tools
{
    // Identifies only the deletion definitions emitted by this mod.
    internal struct AreaBulldozerRoadDeletion : IComponentData { }

    public partial class AreaBulldozerToolSystem : ToolBaseSystem
    {
        private const float kPreviewMoveThreshold = 1.5f;
        private const float kPreviewUpdateInterval = 0.075f;

        private const int kDefaultLargeSelectionThreshold = 250;
        private const float kLargeSelectionConfirmationTimeout = 5f;
        private const float kLargeSelectionMoveTolerance = 2f;

        private OverlayRenderSystem m_OverlayRenderSystem;
        private ToolOutputBarrier m_ToolOutputBarrier;

        private readonly HashSet<Entity> m_PendingRoadDefinitionOriginals = new();
        private EntityQuery m_RoadDeletionDefinitionQuery;
        private EntityQuery m_TemporaryNetworkQuery;
        private float m_RoadCleanupStartTime;
        private float m_NextRoadApplyAllowedTime;

        private EntityQuery m_MissingAssetObjectQuery;
        private EntityQuery m_PlantQuery;
        private EntityQuery m_SubObjectOwnerQuery;
        private EntityQuery m_BuildingQuery;
        private EntityQuery m_CarQuery;
        private EntityQuery m_RoadEdgeQuery;
        private EntityQuery m_NetEdgeQuery;
        private EntityQuery m_SurfaceAreaQuery;
        private EntityQuery m_StaticObjectQuery;
        private EntityQuery m_SpawnLocationQuery;
        private EntityQuery m_SubLaneOwnerQuery;

        private bool m_IsPointerOverUI;

        private HashSet<Entity> m_HighlightedEntities;
        private HashSet<Entity> m_NextHighlightedEntities;
        private HashSet<Entity> m_PendingDeletion;

        private float3 m_LastPreviewPosition;
        private float m_LastPreviewRadius;
        private float m_NextPreviewUpdateTime;
        private AreaBulldozerSelectionShape m_LastPreviewSelectionShape;
        private float m_LastPreviewSquareRotationRadians;
        private int m_LastPreviewLineWidth;
        private bool m_LastPreviewUseCurvedPolyline;
        private int m_LastPreviewPolylineRounding;

        private FilterSnapshot m_LastFilterSnapshot;

        private bool m_LargeSelectionConfirmationPending;
        private float3 m_LargeSelectionConfirmationPosition;
        private float m_LargeSelectionConfirmationRadius;
        private AreaBulldozerSelectionShape m_LargeSelectionConfirmationShape;
        private float m_LargeSelectionConfirmationSquareRotationRadians;
        private float m_LargeSelectionConfirmationExpiresAt;

        private FilterSnapshot m_ConfirmationFilterSnapshot;

        private int m_ConfirmationObjectCount;
        private int m_ConfirmationVegetationCount;
        private int m_ConfirmationBuildingCount;
        private int m_ConfirmationCarCount;
        private int m_ConfirmationRoadCount;
        private int m_ConfirmationPathCount;
        private int m_ConfirmationRailwayCount;
        private int m_ConfirmationSurfaceCount;
        private int m_ConfirmationStaticObjectCount;
        private int m_ConfirmationSpawnLocationCount;
        private int m_ConfirmationMarkerNetworkCount;
        private int m_ConfirmationThreshold;

        private HashSet<Entity> m_ConfirmationEntities;

        private enum OwnerScope
        {
            None,
            Building,
            Network,
            Other
        }

        public static AreaBulldozerToolSystem Instance
        {
            get;
            private set;
        }

        public override string toolID =>
            "AreaBulldozerTool";

        public float3 CurrentPosition
        {
            get;
            private set;
        }

        public bool HasValidPosition
        {
            get;
            private set;
        }

        public bool IsToolActive =>
            m_ToolSystem.activeTool == this;

        public float CurrentRadius
        {
            get
            {
                if (Mod.Settings == null)
                {
                    return 30f;
                }

                return math.max(
                    5f,
                    Mod.Settings.BrushRadius);
            }
        }

        public int CurrentLineWidth =>
            math.clamp(
                Mod.Settings?.LineWidth ?? 10,
                2,
                100);

        public float CurrentLineHalfWidth =>
            CurrentLineWidth * 0.5f;

        public AreaBulldozerSelectionShape CurrentSelectionShape
        {
            get
            {
                if (Mod.Settings == null)
                {
                    return AreaBulldozerSelectionShape.Circle;
                }

                AreaBulldozerSelectionShape shape =
                    Mod.Settings.SelectionShape;

                // Migration for settings saved before SelectionShape existed.
                if (shape == AreaBulldozerSelectionShape.Circle &&
                    Mod.Settings.UseSquareBrush)
                {
                    return AreaBulldozerSelectionShape.Square;
                }

                return shape switch
                {
                    AreaBulldozerSelectionShape.Circle => shape,
                    AreaBulldozerSelectionShape.Square => shape,
                    AreaBulldozerSelectionShape.Triangle => shape,
                    AreaBulldozerSelectionShape.LegacyLine =>
                        AreaBulldozerSelectionShape.Polyline,
                    AreaBulldozerSelectionShape.Polyline => shape,
                    _ => AreaBulldozerSelectionShape.Circle
                };
            }
        }

        public bool UseSquareBrush =>
            CurrentSelectionShape ==
            AreaBulldozerSelectionShape.Square;

        public bool UseTriangleBrush =>
            CurrentSelectionShape ==
            AreaBulldozerSelectionShape.Triangle;

        // Legacy compatibility only.
        public bool UseLineBrush => false;

        public bool UsePolylineBrush =>
            CurrentSelectionShape ==
            AreaBulldozerSelectionShape.Polyline;

        public bool UseCurvedPolyline =>
            UsePolylineBrush &&
            (Mod.Settings?.UseCurvedPolyline ?? false);

        public int CurrentPolylineRounding =>
            math.clamp(
                Mod.Settings?.PolylineRounding ?? 50,
                10,
                100);

        private bool IsRotatableSelection =>
            UseSquareBrush ||
            UseTriangleBrush;

        public float SquareRotationRadians
        {
            get;
            private set;
        }

        public float SquareRotationDegrees =>
            math.degrees(SquareRotationRadians);

        private float2 CurrentSelectionCenter
        {
            get
            {
                if (UsePolylineBrush &&
                    TryGetPolylineQueryCircle(
                        out float2 polylineCenter,
                        out float _))
                {
                    return polylineCenter;
                }

                return new float2(
                    CurrentPosition.x,
                    CurrentPosition.z);
            }
        }

        private float CurrentSpatialQueryRadius
        {
            get
            {
                if (UsePolylineBrush &&
                    TryGetPolylineQueryCircle(
                        out float2 _,
                        out float polylineRadius))
                {
                    return polylineRadius;
                }

                if (UseSquareBrush)
                {
                    return CurrentRadius * 1.41421356237f;
                }

                return CurrentRadius;
            }
        }

        public int CurrentLargeSelectionThreshold
        {
            get
            {
                if (Mod.Settings == null)
                {
                    return kDefaultLargeSelectionThreshold;
                }

                return math.clamp(
                    Mod.Settings.LargeSelectionThreshold,
                    50,
                    2000);
            }
        }

        protected override void OnCreate()
        {
            base.OnCreate();

            Instance = this;

            m_OverlayRenderSystem =
                World.GetOrCreateSystemManaged<
                    OverlayRenderSystem>();

            m_ToolOutputBarrier =
                World.GetOrCreateSystemManaged<
                    ToolOutputBarrier>();

            m_HighlightedEntities =
                new();

            m_NextHighlightedEntities =
                new();

            m_PendingDeletion =
                new();

            m_ConfirmationEntities =
                new();

            InitializeSpatialIndex();
            InitializeMarkerVisibility();
            InitializeToolStateCleanup();
            InitializeEditorTool();

            m_RoadDeletionDefinitionQuery = GetEntityQuery(
                ComponentType.ReadOnly<AreaBulldozerRoadDeletion>(),
                ComponentType.ReadOnly<CreationDefinition>());
            m_TemporaryNetworkQuery = GetEntityQuery(ComponentType.ReadOnly<Temp>());

            m_MissingAssetObjectQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[]
                {
                    ComponentType.ReadOnly<Transform>(),
                    ComponentType.ReadOnly<PrefabRef>()
                },
                None = new ComponentType[]
                {
                    ComponentType.ReadOnly<Deleted>(),
                    ComponentType.ReadOnly<Temp>(),
                    ComponentType.ReadOnly<PrefabData>(),
                    ComponentType.ReadOnly<Game.Buildings.Building>(),
                    ComponentType.ReadOnly<Game.Net.Edge>(),
                    ComponentType.ReadOnly<Game.Net.Node>(),
                    ComponentType.ReadOnly<Game.Effects.EffectInstance>(),
                    ComponentType.ReadOnly<Game.Routes.LivePath>()
                }
            });

            m_PlantQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Transform>(),
                        ComponentType.ReadOnly<Plant>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>()
                    }
                });

            InitializeSubElementQuery();

            m_SubObjectOwnerQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Objects.SubObject>()
                    },
                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Game.Vehicles.Vehicle>(),
                        ComponentType.ReadOnly<Game.Creatures.Creature>()
                    }
                });

            m_CarQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Transform>()
                    },
                    Any = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Vehicles.Car>(),
                        ComponentType.ReadOnly<Game.Vehicles.ParkedCar>(),
                        ComponentType.ReadOnly<Game.Vehicles.CarTrailer>()
                    },
                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Overridden>()
                    }
                });

            m_BuildingQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Transform>(),
                        ComponentType.ReadOnly<
                            Game.Buildings.Building>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Overridden>()
                    }
                });

            m_RoadEdgeQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Net.Edge>(),
                        ComponentType.ReadOnly<Game.Net.Road>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Overridden>()
                    }
                });

            m_NetEdgeQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Net.Edge>(),
                        ComponentType.ReadOnly<PrefabRef>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>()
                    }
                });

            m_SurfaceAreaQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Areas.Area>(),
                        ComponentType.ReadOnly<Game.Areas.Node>()
                    },

                    Any = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Areas.Surface>(),
                        ComponentType.ReadOnly<Game.Areas.Space>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Overridden>()
                    }
                });

            m_StaticObjectQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Transform>(),
                        ComponentType.ReadOnly<PrefabRef>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Plant>(),
                        ComponentType.ReadOnly<Tree>(),
                        ComponentType.ReadOnly<
                            Game.Buildings.Building>(),
                        ComponentType.ReadOnly<Game.Vehicles.Vehicle>(),
                        ComponentType.ReadOnly<Game.Creatures.Creature>()
                    }
                });

            m_SpawnLocationQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Transform>()
                    },

                    Any = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Objects.SpawnLocation>(),
                        ComponentType.ReadOnly<Game.Objects.Marker>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>(),
                        ComponentType.ReadOnly<Overridden>()
                    }
                });

            m_SubLaneOwnerQuery = GetEntityQuery(
                new EntityQueryDesc
                {
                    All = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Game.Net.SubLane>()
                    },

                    None = new ComponentType[]
                    {
                        ComponentType.ReadOnly<Deleted>(),
                        ComponentType.ReadOnly<Temp>()
                    }
                });

            SquareRotationRadians = 0f;

            ResetPreviewState();
            ResetPolylineSelection();

            CurrentPosition = float3.zero;
            HasValidPosition = false;
            Enabled = false;

            TryLogInfo(
                $"{nameof(AreaBulldozerToolSystem)} created.");

            TryLogInfo(
                "Building filter support initialized.");

            TryLogInfo(
                "Anarchy-compatible vegetation deletion initialized.");

            TryLogInfo(
                "Road network filter support initialized.");

            TryLogInfo(
                "Pedestrian-path network filter support initialized.");

            TryLogInfo(
                "Railway-track network filter support initialized.");

            TryLogInfo(
                "Surface/space area filter support initialized.");

            TryLogInfo(
                "Static object filter support initialized.");

            TryLogInfo(
                "Static object category filters initialized.");

            TryLogInfo(
                "Spawn-location marker filter initialized.");

            TryLogInfo(
                "Asset-lane/SubLane filter initialized.");

            TryLogInfo(
                "Building protection for static-object selection initialized.");

            TryLogInfo(
                "Owned sub-object scope filters initialized.");

            TryLogInfo(
                "Triangle and multi-point line selection support initialized.");

            TryLogInfo(
                $"Large selection confirmation initialized at " +
                $"{CurrentLargeSelectionThreshold} objects.");

            TryLogInfo(
                $"Spatial preview index configured with " +
                $"{kSpatialCellSize:0} m cells.");
        }

        private static void TryLogInfo(string message)
        {
            Mod.LogDiagnosticInfo(message);
        }

        protected override void OnDestroy()
        {
            FinishDeletionBatches("world destroyed");
            m_IsPointerOverUI = false;

            RestoreMarkerVisibility();
            DisposeMarkerVisibility();
            DisposeToolStateCleanup();
            DisposeEditorTool();

            ResetPolylineSelection();
            ClearSelectionPreview();

            m_HighlightedEntities?.Clear();
            m_HighlightedEntities = null;

            m_NextHighlightedEntities?.Clear();
            m_NextHighlightedEntities = null;

            m_PendingDeletion?.Clear();
            m_PendingDeletion = null;

            m_ConfirmationEntities?.Clear();
            m_ConfirmationEntities = null;

            DisposeSpatialIndex();
            ReleaseCarFilterPause();

            if (Instance == this)
            {
                Instance = null;
            }

            Mod.LogDiagnosticInfo(
                $"{nameof(AreaBulldozerToolSystem)} destroyed.");

            base.OnDestroy();
        }

        protected override void OnGameLoadingComplete(
            Colossal.Serialization.Entities.Purpose purpose,
            GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            FinishDeletionBatches("city changed");
            DropCombinedTargets();
            ClearQueuedBrushDeletion();
            m_PendingRoadDefinitionOriginals.Clear();
            m_PendingDeletion?.Clear();
            m_NextRoadApplyAllowedTime = 0f;
            applyMode = ApplyMode.None;
            // Drop the previous city's index and free its memory.
            ReleaseSpatialIndexMemory();
            ClearPrefabTraitsCache();
            ClearUndoPreview();
            ClearDeletionUndo();
            ClearAssetSelectionUndo();
            ResetAssetFilterRuntime();
            m_DeletionUndoRequested = false;
            m_DeleteAllMissingAssetsRequested = false;

            if (mode == GameMode.Game || mode == GameMode.Editor)
            {
                PrebuildSpatialIndexAfterLoad();
            }
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            UpdateHeightView(resetView: true);

            CurrentPosition = float3.zero;
            HasValidPosition = false;

            m_PendingDeletion ??=
                new();

            ResetPolylineSelection();
            ClearPreviousToolSelection();
            ResetPreviewState();

            UpdateCarFilterPause();
            PrepareSpatialIndexForActivation();
            UpdateMarkerVisibility();

            EnableToolActions();

            if (Mod.DiagnosticLoggingEnabled)
            {
                Mod.LogDiagnosticInfo(
                    "Area Bulldozer tool activated.");

                string shapeDescription =
                    CurrentSelectionShape switch
                    {
                        AreaBulldozerSelectionShape.Square =>
                            $"square, half-side: {CurrentRadius:0} m, rotation: {SquareRotationDegrees:0} degrees",
                        AreaBulldozerSelectionShape.Triangle =>
                            $"equilateral triangle, corner radius: {CurrentRadius:0} m, rotation: {SquareRotationDegrees:0} degrees",
                        AreaBulldozerSelectionShape.Polyline =>
                            UseCurvedPolyline
                                ? $"multi-point line, curved, width: {CurrentLineWidth} m, rounding: {CurrentPolylineRounding}%, max points: {MaximumPolylinePoints}"
                                : $"multi-point line, straight, width: {CurrentLineWidth} m, max points: {MaximumPolylinePoints}",
                        _ =>
                            $"circle, radius: {CurrentRadius:0} m"
                    };

                Mod.LogDiagnosticInfo(
                    $"Active selection - {shapeDescription}. " +
                    $"Active filters - vegetation: {Mod.Settings?.DeleteTrees}, " +
                    $"Anarchy vegetation: {Mod.Settings?.IncludeOverriddenVegetation}, " +
                    $"hidden vegetation only: {Mod.Settings?.OnlyOverriddenVegetation}, " +
                    $"buildings: {Mod.Settings?.DeleteBuildings}, " +
                    $"cars: {Mod.Settings?.DeleteCars}, " +
                    $"roads: {Mod.Settings?.DeleteRoads}, " +
                    $"pedestrian paths: {Mod.Settings?.DeletePaths}, " +
                    $"railway tracks: {Mod.Settings?.DeleteRailways}, " +
                    $"surfaces and spaces: {Mod.Settings?.DeleteSurfaces}, " +
                    $"static objects: {Mod.Settings?.DeleteStaticObjects}, " +
                    $"general props: {Mod.Settings?.DeleteGeneralProps}, " +
                    $"street lights: {Mod.Settings?.DeleteStreetLights}, " +
                    $"quantity objects: {Mod.Settings?.DeleteQuantityObjects}, " +
                    $"branding: {Mod.Settings?.DeleteBrandingObjects}, " +
                    $"activity locations: {Mod.Settings?.DeleteActivityLocations}, " +
                    $"spawn locations: {Mod.Settings?.DeleteSpawnLocations}, " +
                    $"asset lanes: {Mod.Settings?.DeleteMarkerNetworks}, " +
                    $"dim marker background: {Mod.Settings?.DimMarkerBackground}, " +
                    $"background darkness: {Mod.Settings?.MarkerBackgroundDarkness}%, " +
                    $"building sub-objects: {Mod.Settings?.DeleteBuildingSubObjects}, " +
                    $"network sub-objects: {Mod.Settings?.DeleteNetworkSubObjects}, " +
                    $"protect other owned: {Mod.Settings?.ProtectOwnedObjects}, " +
                    $"confirmation threshold: {CurrentLargeSelectionThreshold}.");
            }
        }

        protected override void OnStopRunning()
        {
            FinishDeletionBatches("tool stopped");
            DropCombinedTargets();
            ResetAssetFilterRuntime();
            m_DeletionUndoRequested = false;
            requireUnderground = false;
            requirePipelines = false;
            requireNet = default;
            m_HeightClassifications.Clear();
            m_SecondaryActionEnabled = false;

            RestoreMarkerVisibility();

            CancelLargeSelectionConfirmation();
            ResetPolylineSelection();

            FlushContinuousDeleteLog();
            m_ContinuousDeleteActive = false;
            ClearQueuedBrushDeletion();

            ClearSelectionPreview();

            applyMode = ApplyMode.None;

            CurrentPosition = float3.zero;
            HasValidPosition = false;
            m_IsPointerOverUI = false;

            ReleaseCarFilterPause();

            SafeLogInfo(
                "Area Bulldozer tool deactivated.");

            base.OnStopRunning();
        }

        public void ToggleTool()
        {
            if (m_ToolSystem.activeTool == this)
            {
                DeactivateTool();
            }
            else
            {
                ActivateTool();
            }
        }

        public void ActivateTool()
        {
            if (m_ToolSystem.activeTool == this)
            {
                return;
            }

            SelectEditorTool();

            Enabled = true;

            m_ToolSystem.selected = Entity.Null;
            m_ToolSystem.activeTool = this;
        }

        public void DeactivateTool()
        {
            RestorePreviousEditorTool();

            if (m_ToolSystem.activeTool != this)
            {
                Enabled = false;
                return;
            }

            CancelLargeSelectionConfirmation();
            ResetPolylineSelection();

            ClearSelectionPreview();

            m_ToolSystem.selected = Entity.Null;
            m_ToolSystem.activeTool =
                m_DefaultToolSystem;

            Enabled = false;
        }

        public void SetPointerOverUI(bool isPointerOverUI)
        {
            m_IsPointerOverUI = isPointerOverUI;

            if (isPointerOverUI &&
                m_LargeSelectionConfirmationPending)
            {
                CancelLargeSelectionConfirmation();
            }
        }

        public void NotifySelectionShapeChanged()
        {
            ClearQueuedBrushDeletion();
            ResetContinuousDeleteState();
            ResetPolylineSelection();
            CancelLargeSelectionConfirmation();
            if (m_Operation == SelectionOperation.Direct) ClearSelectionPreview();
            m_NextPreviewUpdateTime = 0f;
        }

        public void InvalidateSelectionGeometry()
        {
            ClearQueuedBrushDeletion();
            CancelLargeSelectionConfirmation();
            m_LastPreviewRadius = -1f;
            m_LastPreviewLineWidth = -1;
            m_LastPreviewUseCurvedPolyline = !UseCurvedPolyline;
            m_LastPreviewPolylineRounding = -1;
            m_NextPreviewUpdateTime = 0f;
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();

            if (AssetPickerActive)
            {
                m_ToolRaycastSystem.typeMask = TypeMask.StaticObjects | TypeMask.MovingObjects | TypeMask.Net | TypeMask.Areas;
                m_ToolRaycastSystem.netLayerMask = Game.Net.Layer.All;
                m_ToolRaycastSystem.areaTypeMask = Game.Areas.AreaTypeMask.Surfaces | Game.Areas.AreaTypeMask.Spaces;
                m_ToolRaycastSystem.raycastFlags |= RaycastFlags.SubElements | RaycastFlags.Decals | RaycastFlags.Markers;
                if (Mod.Settings?.DeleteSubElements == true)
                {
                    m_ToolRaycastSystem.typeMask = TypeMask.StaticObjects | TypeMask.Net | TypeMask.Lanes;
                    m_ToolRaycastSystem.utilityTypeMask |= UtilityTypes.Fence;
                    m_ToolRaycastSystem.raycastFlags |= RaycastFlags.NoMainElements;
                }
                m_ToolRaycastSystem.collisionMask = UndergroundView ? CollisionMask.Underground :
                    CollisionMask.OnGround | CollisionMask.Overground;
                return;
            }

            m_ToolRaycastSystem.typeMask =
                TypeMask.Terrain;

            m_ToolRaycastSystem.collisionMask =
                CollisionMask.OnGround |
                CollisionMask.Overground;
        }

        public override PrefabBase GetPrefab()
        {
            return null;
        }

        public override bool TrySetPrefab(
            PrefabBase prefab)
        {
            return false;
        }

        private bool UpdateSquareRotationInput()
        {
            if (m_IsPointerOverUI ||
                !IsRotatableSelection ||
                !SecondaryHeld)
            {
                return false;
            }

            float deltaX = PointerDeltaX;

            if (!math.isfinite(deltaX) || math.abs(deltaX) < 0.01f)
            {
                return true;
            }

            const float degreesPerPixel = 0.35f;

            float nextDegrees =
                math.fmod(
                    SquareRotationDegrees +
                    deltaX * degreesPerPixel +
                    360f,
                    360f);

            SquareRotationRadians =
                math.radians(nextDegrees);

            if (!(Mod.Settings?.DeleteCars ?? false))
            {
                m_NextPreviewUpdateTime = 0f;
            }

            if (m_LargeSelectionConfirmationPending)
            {
                CancelLargeSelectionConfirmation(
                    logReason:
                    "Large selection confirmation cancelled because the selection rotated.");
            }

            return true;
        }

        public void SetSquareRotationDegrees(float degrees)
        {
            float normalizedDegrees =
                math.fmod(
                    degrees + 360f,
                    360f);

            SquareRotationRadians =
                math.radians(normalizedDegrees);

            m_NextPreviewUpdateTime = 0f;
            CancelLargeSelectionConfirmation();
        }

        private bool CanApplyNetworkDeletion =>
            m_PendingRoadDefinitionOriginals.Count == 0 &&
            UnityEngine.Time.unscaledTime >= m_NextRoadApplyAllowedTime;

        private void CheckRoadDefinitionCleanup()
        {
            if (m_PendingRoadDefinitionOriginals.Count == 0)
            {
                return;
            }

            bool originalsAlive = false;
            foreach (Entity original in m_PendingRoadDefinitionOriginals)
            {
                if (EntityManager.Exists(original))
                {
                    originalsAlive = true;
                    break;
                }
            }

            bool timedOut = UnityEngine.Time.unscaledTime - m_RoadCleanupStartTime >= 5f;
            if (originalsAlive && !timedOut)
            {
                return;
            }

            bool temporaryEdgesRemain = false;
            using (NativeArray<Temp> temps = m_TemporaryNetworkQuery.ToComponentDataArray<Temp>(Allocator.Temp))
            {
                foreach (Temp temp in temps)
                {
                    if (m_PendingRoadDefinitionOriginals.Contains(temp.m_Original))
                    {
                        temporaryEdgesRemain = true;
                        break;
                    }
                }
            }

            if (temporaryEdgesRemain && !timedOut)
            {
                return;
            }

            using (NativeArray<Entity> definitions = m_RoadDeletionDefinitionQuery.ToEntityArray(Allocator.Temp))
            {
                if (definitions.Length != 0)
                {
                    EntityCommandBuffer cleanupBuffer = m_ToolOutputBarrier.CreateCommandBuffer();
                    foreach (Entity definition in definitions)
                    {
                        cleanupBuffer.DestroyEntity(definition);
                    }
                }
            }

            if (originalsAlive || temporaryEdgesRemain)
            {
                SafeLogWarn("Area Bulldozer: network deletion did not finish in time; cancelling remaining definitions.");
                FinishDeletionBatches("network cleanup timed out");
                foreach (Entity original in m_PendingRoadDefinitionOriginals)
                {
                    m_PendingDeletion?.Remove(original);
                }
            }

            m_PendingRoadDefinitionOriginals.Clear();
            applyMode = ApplyMode.None;
            // Separate user actions and undo still use the full cooldown.
            m_NextRoadApplyAllowedTime = UnityEngine.Time.unscaledTime + 0.75f;
        }

        protected override JobHandle OnUpdate(
            JobHandle inputDeps)
        {
            try
            {
                return OnToolUpdate(inputDeps);
            }
            catch (System.Exception exception)
            {
                FinishDeletionBatches("tool update failed");
                SafeLogError(
                    $"Area Bulldozer: recovered from an error in " +
                    $"OnUpdate: {exception}");

                return inputDeps;
            }
        }

        private JobHandle OnToolUpdate(
            JobHandle inputDeps)
        {
            if (m_WaitForAreaRelease && !ApplyHeld) m_WaitForAreaRelease = false;
            if (AssetPickerActive && m_DeletionUndoRequested) SetAssetPicker(false);
            UpdateSecondaryActionState();
            bool wasDeleting = m_DeletionBatches != null;
            CheckRoadDefinitionCleanup();
            if (wasDeleting)
            {
                if (m_DeletionBatches != null) ProcessDeletionBatches();
                return inputDeps;
            }

            AdvanceVegetationThinningSeedIfDue();
            if (AssetPickerActive)
            {
                if (ReviewingArea || m_CombinedTargets.Count > 0) SetAreaOperation(5);
                ClearQueuedBrushDeletion();
                UpdateHeightView();
                CleanupPendingDeletions();
                UpdateMarkerVisibility();
                return UpdateAssetPicker(inputDeps);
            }
            if (m_AssetDeleteWaitForRelease)
            {
                ClearQueuedBrushDeletion();
                if (!ApplyHeld) m_AssetDeleteWaitForRelease = false;
                return inputDeps;
            }

            bool rotating = !ReviewingArea && UpdateSquareRotationInput();
            UpdateHeightView();
            ObserveCarFilterPauseOverride();
            CleanupPendingDeletions();
            ClearDeletionUndoOnFilterChange();
            if (CanApplyNetworkDeletion) ProcessDeleteAllMissingAssets();
            bool undoClicked = CanApplyNetworkDeletion && ProcessDeletionUndo();
            if (undoClicked) ClearQueuedBrushDeletion();
            RefreshSpatialIndexIfNeeded();
            UpdateLargeSelectionConfirmationState();
            UpdateMarkerVisibility();

            bool hasRaycast = GetRaycastResult(out Entity _, out RaycastHit hit);
            if (hasRaycast)
            {
                CurrentPosition = hit.m_HitPosition;
                HasValidPosition = true;
            }
            else
            {
                CancelLargeSelectionConfirmation();

                if (!rotating || !HasValidPosition)
                {
                    HasValidPosition = false;
                    CurrentPosition = float3.zero;
                    ClearQueuedBrushDeletion();
                    if (m_Operation == SelectionOperation.Direct) ClearSelectionPreview();
                    else
                    {
                        HandleAreaInput(undoClicked);
                        if (m_CombinedTargets.Count > 0) return DrawToolShape(inputDeps);
                    }
                    return inputDeps;
                }
            }

            if (HandleAreaInput(undoClicked))
                return m_CombinedTargets.Count > 0 ? DrawToolShape(inputDeps) : inputDeps;
            if (m_Operation == SelectionOperation.Direct) UpdateSelectionPreviewIfNeeded(rotating);

            if (hasRaycast && !undoClicked && !UpdateQueuedBrushDeletion())
            {
                UpdateContinuousDeleteInput();
            }

            return DrawToolShape(inputDeps);
        }
    }
}
