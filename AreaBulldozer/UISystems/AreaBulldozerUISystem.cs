using AreaBulldozer.Tools;
using Colossal.IO.AssetDatabase;
using Colossal.UI.Binding;
using Game;
using Game.UI;
using System;
using Unity.Mathematics;
using UnityEngine;

namespace AreaBulldozer.UISystems
{
    public partial class AreaBulldozerUISystem : UISystemBase
    {
        private const float kSaveDelaySeconds = 0.5f;

        private AreaBulldozerToolSystem m_Tool;
        private bool m_SettingsDirty;
        private float m_SaveSettingsAt;

        public override GameMode gameMode =>
            GameMode.GameOrEditor;

        protected override void OnCreate()
        {
            base.OnCreate();

            m_Tool =
                World.GetOrCreateSystemManaged<
                    AreaBulldozerToolSystem>();

            RegisterValueBindings();
            RegisterTriggerBindings();
            RegisterFilterProfileBindings();
            RegisterAssetFilterBindings();
            m_Tool.AssetFilterChanged += OnAssetFilterChanged;

            Mod.LogDiagnosticInfo(
                "Area Bulldozer UI bindings initialized.");
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();

            if (!m_SettingsDirty ||
                UnityEngine.Time.unscaledTime < m_SaveSettingsAt)
            {
                return;
            }

            m_SettingsDirty = false;

            try
            {
                _ = AssetDatabase.global.SaveSettings();
            }
            catch (Exception exception)
            {
                Mod.Log.Warn(
                    $"Area Bulldozer settings could not be saved: " +
                    $"{exception.Message}");
            }
        }

        protected override void OnDestroy()
        {
            if (m_SettingsDirty)
            {
                try
                {
                    _ = AssetDatabase.global.SaveSettings();
                }
                catch (Exception exception)
                {
                    Mod.Log.Warn(
                        $"Area Bulldozer settings could not be saved " +
                        $"during shutdown: {exception.Message}");
                }
            }

            if (m_Tool != null) m_Tool.AssetFilterChanged -= OnAssetFilterChanged;
            m_Tool?.SetPointerOverUI(false);
            m_Tool = null;

            base.OnDestroy();
        }

        private void RegisterValueBindings()
        {
            string group =
                AreaBulldozerUIBindingConstants.ModId;

            AddUpdateBinding(
                new GetterValueBinding<bool>(
                    group,
                    AreaBulldozerUIBindingConstants.IsToolActive,
                    () => m_Tool != null && m_Tool.IsToolActive));

            AddUpdateBinding(new GetterValueBinding<int>(group,
                "undoLimit", () => AreaBulldozerToolSystem.UndoLimit));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                "areaOperation", () => m_Tool?.AreaOperation ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                "areaTargetCount", () => m_Tool?.AreaTargetCount ?? 0));
            AddUpdateBinding(new GetterValueBinding<bool>(group,
                "areaConfirmation", () => m_Tool?.AreaConfirmation ?? false));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.DeletionUndoCount,
                () => m_Tool?.DeletionUndoCount ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.DeletionUndoSteps,
                () => m_Tool?.DeletionUndoSteps ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.UndoPreviewHidden,
                () => m_Tool?.UndoPreviewHidden ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.MissingAssetCount,
                () => m_Tool?.MissingAssetCount ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.UndoPreviewTotal,
                () => m_Tool?.UndoPreviewTotal ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.UndoPreviewWithoutUndo,
                () => m_Tool?.UndoPreviewWithoutUndo ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.UndoPreviewWithoutUndoKinds,
                () => m_Tool?.UndoPreviewWithoutUndoKinds ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.LastDeletionWithoutUndo,
                () => m_Tool?.LastDeletionWithoutUndo ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.LastUndoRestored,
                () => m_Tool?.LastUndoRestored ?? 0));
            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.LastUndoSkipped,
                () => m_Tool?.LastUndoSkipped ?? 0));

            AddUpdateBinding(new GetterValueBinding<int>(group,
                AreaBulldozerUIBindingConstants.HeightFilter,
                () => (int)(Mod.Settings?.HeightFilter ?? AreaBulldozerHeightFilter.All)));
            AddUpdateBinding(new GetterValueBinding<bool>(group,
                AreaBulldozerUIBindingConstants.UndergroundView,
                () => m_Tool?.UndergroundView ?? false));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.BrushRadius,
                    () => Mod.Settings?.BrushRadius ?? 30));

            AddUpdateBinding(
                new GetterValueBinding<bool>(
                    group,
                    AreaBulldozerUIBindingConstants.UseSquareBrush,
                    () => m_Tool?.UseSquareBrush ??
                          (Mod.Settings?.UseSquareBrush ?? false)));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SelectionShape,
                    () => (int)(
                        m_Tool?.CurrentSelectionShape ??
                        AreaBulldozerSelectionShape.Circle)));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.LineWidth,
                    () => math.clamp(
                        Mod.Settings?.LineWidth ?? 10,
                        2,
                        100)));

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.UseCurvedPolyline,
                () => Mod.Settings?.UseCurvedPolyline ?? false);

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.PolylineRounding,
                    () => math.clamp(
                        Mod.Settings?.PolylineRounding ?? 50,
                        10,
                        100)));

            AddUpdateBinding(
                new GetterValueBinding<float>(
                    group,
                    AreaBulldozerUIBindingConstants.SquareRotationDegrees,
                    () => m_Tool?.SquareRotationDegrees ?? 0f));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.UIScale,
                    () => math.clamp(Mod.Settings?.UIScale ?? 100, Setting.UIScaleMin, Setting.UIScaleMax)));
            // Colour editor and options window do not work in the editor.
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.IsEditorMode,
                () => Game.SceneFlow.GameManager.instance?.gameMode == GameMode.Editor);

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.UseCompactToolPanel,
                () => Mod.Settings?.UseCompactToolPanel ?? false);

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.LauncherMode,
                    () => (int)(
                        Mod.Settings?.LauncherMode ??
                        AreaBulldozerLauncherMode.Standalone)));

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.UseUniversalModMenu,
                () =>
                    (Mod.Settings?.LauncherMode ??
                     AreaBulldozerLauncherMode.Standalone) ==
                    AreaBulldozerLauncherMode.UniversalModMenu);

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.LauncherButtonMovable,
                () => Mod.Settings?.LauncherButtonMovable ?? false);

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.LauncherPositionX,
                    () => math.clamp(
                        Mod.Settings?.LauncherPositionX ?? 54,
                        0,
                        8192)));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.LauncherPositionY,
                    () => math.clamp(
                        Mod.Settings?.LauncherPositionY ?? 8,
                        0,
                        8192)));

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteMissingAssets,
                () => Mod.Settings?.DeleteMissingAssets ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteSubElements,
                () => Mod.Settings?.DeleteSubElements ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteTrees,
                () => Mod.Settings?.DeleteTrees ?? true);
            AddUpdateBinding(new GetterValueBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.TreeAgeFilter,
                () => (int)(Mod.Settings?.TreeAgeFilter ?? AreaBulldozerTreeAgeFilter.All)));
            AddUpdateBinding(new GetterValueBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.VegetationThinning,
                () => AreaBulldozerToolSystem.ClampVegetationThinning(Mod.Settings?.VegetationThinning ?? 100)));
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.ProtectAssetVegetation,
                () => Mod.Settings?.ProtectAssetVegetation ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.IncludeOverriddenVegetation,
                () => Mod.Settings?.IncludeOverriddenVegetation ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.OnlyOverriddenVegetation,
                () => Mod.Settings?.OnlyOverriddenVegetation ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.ShowStatusSelected,
                () => Mod.Settings?.ShowStatusSelected ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.ShowStatusUndo,
                () => Mod.Settings?.ShowStatusUndo ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.ShowStatusHidden,
                () => Mod.Settings?.ShowStatusHidden ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteBuildings,
                () => Mod.Settings?.DeleteBuildings ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteCars,
                () => Mod.Settings?.DeleteCars ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteRoads,
                () => Mod.Settings?.DeleteRoads ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeletePaths,
                () => Mod.Settings?.DeletePaths ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteRailways,
                () => Mod.Settings?.DeleteRailways ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteUtilities,
                () => Mod.Settings?.DeleteUtilities ?? false);
            AddUpdateBinding(new GetterValueBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.BuildingConditionFilter,
                () => (int)(Mod.Settings?.BuildingConditionFilter ?? AreaBulldozerBuildingConditionFilter.All)));
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteSurfaces,
                () => Mod.Settings?.DeleteSurfaces ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteStaticObjects,
                () => Mod.Settings?.DeleteStaticObjects ?? false);

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteGeneralProps,
                () => Mod.Settings?.DeleteGeneralProps ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.LooseGeneralPropsOnly,
                () => Mod.Settings?.LooseGeneralPropsOnly ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteStreetLights,
                () => Mod.Settings?.DeleteStreetLights ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteQuantityObjects,
                () => Mod.Settings?.DeleteQuantityObjects ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteBrandingObjects,
                () => Mod.Settings?.DeleteBrandingObjects ?? true);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteActivityLocations,
                () => Mod.Settings?.DeleteActivityLocations ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteSpawnLocations,
                () => Mod.Settings?.DeleteSpawnLocations ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteMarkerNetworks,
                () => Mod.Settings?.DeleteMarkerNetworks ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DimMarkerBackground,
                () => m_Tool?.IsMarkerBackgroundDimmed ?? false);

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.MarkerBackgroundDarkness,
                    () => Mod.Settings?.MarkerBackgroundDarkness ?? 40));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SelectionLineThickness,
                    () => Mod.Settings?.SelectionLineThickness ?? 65));

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteBuildingSubObjects,
                () => Mod.Settings?.DeleteBuildingSubObjects ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.DeleteNetworkSubObjects,
                () => Mod.Settings?.DeleteNetworkSubObjects ?? false);
            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.ProtectOwnedObjects,
                () => Mod.Settings?.ProtectOwnedObjects ?? true);

            AddBooleanValueBinding(
                AreaBulldozerUIBindingConstants.ConfirmLargeSelection,
                () => Mod.Settings?.ConfirmLargeSelection ?? true);

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.LargeSelectionThreshold,
                    () => Mod.Settings?.LargeSelectionThreshold ?? 250));

            AddColorValueBinding(
                AreaBulldozerUIBindingConstants.SelectionColor,
                setting => PackColor(
                    setting.SelectionColorRed,
                    setting.SelectionColorGreen,
                    setting.SelectionColorBlue),
                0xFF401A);

            AddColorValueBinding(
                AreaBulldozerUIBindingConstants.ConfirmationColor,
                setting => PackColor(
                    setting.ConfirmationColorRed,
                    setting.ConfirmationColorGreen,
                    setting.ConfirmationColorBlue),
                0xFFD91A);

            AddColorValueBinding(
                AreaBulldozerUIBindingConstants.InvalidPolygonColor,
                setting => PackColor(
                    setting.InvalidPolygonColorRed,
                    setting.InvalidPolygonColorGreen,
                    setting.InvalidPolygonColorBlue),
                0xFF4C91);

            AddColorValueBinding(
                AreaBulldozerUIBindingConstants.DeleteColor,
                setting => PackColor(
                    setting.DeleteColorRed,
                    setting.DeleteColorGreen,
                    setting.DeleteColorBlue),
                0x1FF238);

            AddColorValueBinding(
                AreaBulldozerUIBindingConstants.UndergroundColor,
                setting => PackColor(setting.UndergroundColorRed,
                    setting.UndergroundColorGreen, setting.UndergroundColorBlue),
                0xB3B3B3);

            AddColorValueBinding(
                AreaBulldozerUIBindingConstants.SurfaceColor,
                setting => PackColor(
                    setting.SurfaceColorRed,
                    setting.SurfaceColorGreen,
                    setting.SurfaceColorBlue),
                0x14DBFF);

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.ColorEditorPositionX,
                    () => Mod.Settings?.ColorEditorPositionX ?? -1));

            AddUpdateBinding(
                new GetterValueBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.ColorEditorPositionY,
                    () => Mod.Settings?.ColorEditorPositionY ?? -1));
        }

        private void RegisterTriggerBindings()
        {
            string group =
                AreaBulldozerUIBindingConstants.ModId;

            AddBinding(new TriggerBinding<int>(group, "setUndoLimit",
                value => ChangeSetting(setting => setting.UndoLimit = math.clamp(value, 1, 50))));
            AddBinding(new TriggerBinding<int>(group, "setAreaOperation", value => m_Tool?.SetAreaOperation(value)));
            AddBinding(new TriggerBinding(group,
                AreaBulldozerUIBindingConstants.UndoDeletion,
                () => m_Tool?.RequestDeletionUndo()));
            AddBinding(new TriggerBinding(group,
                AreaBulldozerUIBindingConstants.DeleteAllMissingAssets,
                () => m_Tool?.RequestDeleteAllMissingAssets()));

            AddBinding(new TriggerBinding<int>(group,
                AreaBulldozerUIBindingConstants.SetHeightFilter, value =>
                {
                    ChangeSetting(setting => setting.HeightFilter =
                        (AreaBulldozerHeightFilter)math.clamp(value, 0, 2));
                    m_Tool?.InvalidateSelectionGeometry();
                    m_Tool?.UpdateHeightView(resetView: true);
                }));
            AddBinding(new TriggerBinding<bool>(group,
                AreaBulldozerUIBindingConstants.SetUndergroundView,
                value => m_Tool?.SetUnderground(value)));

            AddBinding(
                new TriggerBinding(
                    group,
                    AreaBulldozerUIBindingConstants.ToggleTool,
                    () => m_Tool?.ToggleTool()));

            AddBinding(
                new TriggerBinding(
                    group,
                    AreaBulldozerUIBindingConstants.DeactivateTool,
                    () => m_Tool?.DeactivateTool()));

            AddBinding(
                new TriggerBinding<bool>(
                    group,
                    AreaBulldozerUIBindingConstants.SetPointerOverUI,
                    isPointerOverUI =>
                        m_Tool?.SetPointerOverUI(isPointerOverUI)));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetBrushRadius,
                    value =>
                    {
                        ChangeSetting(
                            setting => setting.BrushRadius =
                                math.clamp(value, 5, 200));

                        m_Tool?.InvalidateSelectionGeometry();
                    }));

            // Compatibility trigger used by older UI builds.
            AddBinding(
                new TriggerBinding<bool>(
                    group,
                    AreaBulldozerUIBindingConstants.SetUseSquareBrush,
                    value => SetSelectionShape(
                        value
                            ? AreaBulldozerSelectionShape.Square
                            : AreaBulldozerSelectionShape.Circle)));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetSelectionShape,
                    value => SetSelectionShape(
                        (AreaBulldozerSelectionShape)
                        math.clamp(value, 0, 4))));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetLineWidth,
                    value =>
                    {
                        ChangeSetting(
                            setting => setting.LineWidth =
                                math.clamp(value, 2, 100));

                        m_Tool?.InvalidateSelectionGeometry();
                    }));

            AddBinding(
                new TriggerBinding<bool>(
                    group,
                    AreaBulldozerUIBindingConstants.SetUseCurvedPolyline,
                    value =>
                    {
                        ChangeSetting(
                            setting => setting.UseCurvedPolyline = value);

                        m_Tool?.InvalidateSelectionGeometry();
                    }));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetPolylineRounding,
                    value =>
                    {
                        ChangeSetting(
                            setting => setting.PolylineRounding =
                                math.clamp(value, 10, 100));

                        m_Tool?.InvalidateSelectionGeometry();
                    }));

            AddBinding(
                new TriggerBinding<float>(
                    group,
                    AreaBulldozerUIBindingConstants.SetSquareRotationDegrees,
                    value => m_Tool?.SetSquareRotationDegrees(value)));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetLauncherPositionX,
                    value => ChangeSetting(
                        setting => setting.LauncherPositionX =
                            math.clamp(value, 0, 8192))));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetLauncherPositionY,
                    value => ChangeSetting(
                        setting => setting.LauncherPositionY =
                            math.clamp(value, 0, 8192))));

            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteMissingAssets,
                (setting, value) => setting.DeleteMissingAssets = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteSubElements,
                (setting, value) => setting.DeleteSubElements = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteTrees,
                (setting, value) => setting.DeleteTrees = value);
            AddBinding(new TriggerBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.SetTreeAgeFilter,
                value => ChangeSetting(setting => setting.TreeAgeFilter =
                    (AreaBulldozerTreeAgeFilter)math.clamp(
                        value, (int)AreaBulldozerTreeAgeFilter.All, (int)AreaBulldozerTreeAgeFilter.Dead))));
            AddBinding(new TriggerBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.SetVegetationThinning,
                value => ChangeSetting(setting => setting.VegetationThinning =
                    AreaBulldozerToolSystem.ClampVegetationThinning(value))));
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetProtectAssetVegetation,
                (setting, value) => setting.ProtectAssetVegetation = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetIncludeOverriddenVegetation,
                (setting, value) =>
                    setting.IncludeOverriddenVegetation = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetOnlyOverriddenVegetation,
                (setting, value) => setting.OnlyOverriddenVegetation = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetShowStatusSelected,
                (setting, value) => setting.ShowStatusSelected = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetShowStatusUndo,
                (setting, value) => setting.ShowStatusUndo = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetShowStatusHidden,
                (setting, value) => setting.ShowStatusHidden = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteBuildings,
                (setting, value) => setting.DeleteBuildings = value);
            AddBinding(
                new TriggerBinding<bool>(
                    group,
                    AreaBulldozerUIBindingConstants.SetDeleteCars,
                    value =>
                    {
                        ChangeSetting(setting => setting.DeleteCars = value);
                        m_Tool?.OnCarFilterChanged();
                    }));
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteRoads,
                (setting, value) => setting.DeleteRoads = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeletePaths,
                (setting, value) => setting.DeletePaths = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteRailways,
                (setting, value) => setting.DeleteRailways = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteUtilities,
                (setting, value) => setting.DeleteUtilities = value);
            AddBinding(new TriggerBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.SetBuildingConditionFilter,
                value => ChangeSetting(setting => setting.BuildingConditionFilter =
                    (AreaBulldozerBuildingConditionFilter)math.clamp(
                        value,
                        (int)AreaBulldozerBuildingConditionFilter.All,
                        (int)AreaBulldozerBuildingConditionFilter.Condemned))));
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteSurfaces,
                (setting, value) => setting.DeleteSurfaces = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteStaticObjects,
                (setting, value) => setting.DeleteStaticObjects = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteGeneralProps,
                (setting, value) => setting.DeleteGeneralProps = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetLooseGeneralPropsOnly,
                (setting, value) => setting.LooseGeneralPropsOnly = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteStreetLights,
                (setting, value) => setting.DeleteStreetLights = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteQuantityObjects,
                (setting, value) => setting.DeleteQuantityObjects = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteBrandingObjects,
                (setting, value) => setting.DeleteBrandingObjects = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteActivityLocations,
                (setting, value) => setting.DeleteActivityLocations = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteSpawnLocations,
                (setting, value) => setting.DeleteSpawnLocations = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteMarkerNetworks,
                (setting, value) => setting.DeleteMarkerNetworks = value);
            AddBinding(new TriggerBinding<bool>(
                group,
                AreaBulldozerUIBindingConstants.SetDimMarkerBackground,
                value =>
                {
                    ChangeSetting(setting => setting.DimMarkerBackground = value);
                    m_Tool?.SetManualPropsDimming(value);
                }));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetMarkerBackgroundDarkness,
                    value => ChangeSetting(
                        setting => setting.MarkerBackgroundDarkness =
                            math.clamp(value, 10, 70))));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetSelectionLineThickness,
                    value => ChangeSetting(
                        setting => setting.SelectionLineThickness =
                            math.clamp(value, 10, 150))));

            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteBuildingSubObjects,
                (setting, value) => setting.DeleteBuildingSubObjects = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteNetworkSubObjects,
                (setting, value) => setting.DeleteNetworkSubObjects = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetProtectOwnedObjects,
                (setting, value) => setting.ProtectOwnedObjects = value);

            AddBinding(new TriggerBinding<int>(
                group,
                AreaBulldozerUIBindingConstants.SetUIScale,
                value => ChangeSetting(setting =>
                    setting.UIScale = math.clamp(value, Setting.UIScaleMin, Setting.UIScaleMax))));

            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetUseCompactToolPanel,
                (setting, value) => setting.UseCompactToolPanel = value);
            AddBooleanSettingTrigger(
                AreaBulldozerUIBindingConstants.SetConfirmLargeSelection,
                (setting, value) => setting.ConfirmLargeSelection = value);

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetLargeSelectionThreshold,
                    value => ChangeSetting(
                        setting => setting.LargeSelectionThreshold =
                            math.clamp(value, 50, 2000))));

            AddColorSettingTrigger(
                AreaBulldozerUIBindingConstants.SetSelectionColor,
                (setting, red, green, blue) =>
                {
                    setting.SelectionColorRed = red;
                    setting.SelectionColorGreen = green;
                    setting.SelectionColorBlue = blue;
                });

            AddColorSettingTrigger(
                AreaBulldozerUIBindingConstants.SetConfirmationColor,
                (setting, red, green, blue) =>
                {
                    setting.ConfirmationColorRed = red;
                    setting.ConfirmationColorGreen = green;
                    setting.ConfirmationColorBlue = blue;
                });

            AddColorSettingTrigger(
                AreaBulldozerUIBindingConstants.SetInvalidPolygonColor,
                (setting, red, green, blue) =>
                {
                    setting.InvalidPolygonColorRed = red;
                    setting.InvalidPolygonColorGreen = green;
                    setting.InvalidPolygonColorBlue = blue;
                });

            AddColorSettingTrigger(
                AreaBulldozerUIBindingConstants.SetDeleteColor,
                (setting, red, green, blue) =>
                {
                    setting.DeleteColorRed = red;
                    setting.DeleteColorGreen = green;
                    setting.DeleteColorBlue = blue;
                });

            AddColorSettingTrigger(
                AreaBulldozerUIBindingConstants.SetUndergroundColor,
                (setting, red, green, blue) =>
                {
                    setting.UndergroundColorRed = red;
                    setting.UndergroundColorGreen = green;
                    setting.UndergroundColorBlue = blue;
                });

            AddColorSettingTrigger(
                AreaBulldozerUIBindingConstants.SetSurfaceColor,
                (setting, red, green, blue) =>
                {
                    setting.SurfaceColorRed = red;
                    setting.SurfaceColorGreen = green;
                    setting.SurfaceColorBlue = blue;
                });

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetColorEditorPositionX,
                    value => ChangeSetting(
                        setting => setting.ColorEditorPositionX = value)));

            AddBinding(
                new TriggerBinding<int>(
                    group,
                    AreaBulldozerUIBindingConstants.SetColorEditorPositionY,
                    value => ChangeSetting(
                        setting => setting.ColorEditorPositionY = value)));

            AddBinding(
                new TriggerBinding(
                    group,
                    AreaBulldozerUIBindingConstants.ResetColors,
                    () => ChangeSetting(
                        setting => setting.ResetColorsToDefaults())));
        }

        private void SetSelectionShape(
            AreaBulldozerSelectionShape shape)
        {
            if (shape == AreaBulldozerSelectionShape.LegacyLine)
            {
                shape = AreaBulldozerSelectionShape.Polyline;
            }

            if (shape != AreaBulldozerSelectionShape.Circle &&
                shape != AreaBulldozerSelectionShape.Square &&
                shape != AreaBulldozerSelectionShape.Triangle &&
                shape != AreaBulldozerSelectionShape.Polyline)
            {
                shape = AreaBulldozerSelectionShape.Circle;
            }

            AreaBulldozerSelectionShape normalizedShape = shape;

            ChangeSetting(
                setting =>
                {
                    setting.SelectionShape = normalizedShape;
                    setting.UseSquareBrush =
                        normalizedShape == AreaBulldozerSelectionShape.Square;
                });

            m_Tool?.NotifySelectionShapeChanged();
        }

        private void AddBooleanValueBinding(
            string key,
            Func<bool> getter)
        {
            AddUpdateBinding(
                new GetterValueBinding<bool>(
                    AreaBulldozerUIBindingConstants.ModId,
                    key,
                    getter));
        }

        private void AddColorValueBinding(
            string key,
            Func<Setting, int> getter,
            int fallback)
        {
            AddUpdateBinding(
                new GetterValueBinding<int>(
                    AreaBulldozerUIBindingConstants.ModId,
                    key,
                    () => Mod.Settings is Setting setting
                        ? getter(setting)
                        : fallback));
        }

        private static int PackColor(
            int red,
            int green,
            int blue)
        {
            return
                (math.clamp(red, 0, 255) << 16) |
                (math.clamp(green, 0, 255) << 8) |
                math.clamp(blue, 0, 255);
        }

        private void AddBooleanSettingTrigger(
            string key,
            Action<Setting, bool> change)
        {
            AddBinding(
                new TriggerBinding<bool>(
                    AreaBulldozerUIBindingConstants.ModId,
                    key,
                    value => ChangeSetting(
                        setting => change(setting, value))));
        }

        private void AddColorSettingTrigger(
            string key,
            Action<Setting, int, int, int> change)
        {
            AddBinding(
                new TriggerBinding<int>(
                    AreaBulldozerUIBindingConstants.ModId,
                    key,
                    value => ChangeSetting(
                        setting => change(
                            setting,
                            math.clamp((value >> 16) & 0xFF, 0, 255),
                            math.clamp((value >> 8) & 0xFF, 0, 255),
                            math.clamp(value & 0xFF, 0, 255)))));
        }

        private void ChangeSetting(
            Action<Setting> change)
        {
            Setting setting = Mod.Settings;

            if (setting == null)
            {
                return;
            }

            change(setting);

            m_SettingsDirty = true;
            m_SaveSettingsAt =
                UnityEngine.Time.unscaledTime + kSaveDelaySeconds;
        }
    }
}
