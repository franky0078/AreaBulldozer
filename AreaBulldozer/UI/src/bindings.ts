import { bindValue } from "cs2/api";
import mod from "mod.json";

export const heightFilter$ = bindValue<number>(mod.id, "heightFilter", 0);
export const undergroundView$ = bindValue<boolean>(mod.id, "undergroundView", false);

export const undergroundColor$ = bindValue<number>(mod.id, "undergroundColor", 0xb3b3b3);

export const BindingKeys = {
    setUndergroundColor: "setUndergroundColor",
    setHeightFilter: "setHeightFilter",
    setUndergroundView: "setUndergroundView",
    toggleTool: "toggleTool",
    deactivateTool: "deactivateTool",
    setPointerOverUI: "setPointerOverUI",
    setBrushRadius: "setBrushRadius",
    setUseSquareBrush: "setUseSquareBrush",
    setSelectionShape: "setSelectionShape",
    setLineWidth: "setLineWidth",
    setUseCurvedPolyline: "setUseCurvedPolyline",
    setPolylineRounding: "setPolylineRounding",
    setSquareRotationDegrees: "setSquareRotationDegrees",
    setLauncherPositionX: "setLauncherPositionX",
    setLauncherPositionY: "setLauncherPositionY",

    setDeleteMissingAssets: "setDeleteMissingAssets",
    setDeleteSubElements: "setDeleteSubElements",
    setDeleteTrees: "setDeleteTrees",
    setUndoLimit: "setUndoLimit",
    undoDeletion: "undoDeletion",
    deleteAllMissingAssets: "deleteAllMissingAssets",
    setTreeAgeFilter: "setTreeAgeFilter",
    setVegetationThinning: "setVegetationThinning",
    setIncludeOverriddenVegetation: "setIncludeOverriddenVegetation",
    setOnlyOverriddenVegetation: "setOnlyOverriddenVegetation",
    setProtectAssetVegetation: "setProtectAssetVegetation",
    setDeleteBuildings: "setDeleteBuildings",
    setDeleteCars: "setDeleteCars",
    setDeleteRoads: "setDeleteRoads",
    setDeletePaths: "setDeletePaths",
    setDeleteRailways: "setDeleteRailways",
    setDeleteUtilities: "setDeleteUtilities",
    setBuildingConditionFilter: "setBuildingConditionFilter",
    setDeleteSurfaces: "setDeleteSurfaces",
    setDeleteStaticObjects: "setDeleteStaticObjects",

    setDeleteGeneralProps: "setDeleteGeneralProps",
    setLooseGeneralPropsOnly: "setLooseGeneralPropsOnly",
    setDeleteStreetLights: "setDeleteStreetLights",
    setDeleteQuantityObjects: "setDeleteQuantityObjects",
    setDeleteBrandingObjects: "setDeleteBrandingObjects",
    setDeleteActivityLocations: "setDeleteActivityLocations",
    setDeleteSpawnLocations: "setDeleteSpawnLocations",
    setDeleteMarkerNetworks: "setDeleteMarkerNetworks",
    setDimMarkerBackground: "setDimMarkerBackground",
    setMarkerBackgroundDarkness: "setMarkerBackgroundDarkness",
    setSelectionLineThickness: "setSelectionLineThickness",

    setDeleteBuildingSubObjects: "setDeleteBuildingSubObjects",
    setDeleteNetworkSubObjects: "setDeleteNetworkSubObjects",
    setProtectOwnedObjects: "setProtectOwnedObjects",

    setUIScale: "setUIScale",
    setUseCompactToolPanel: "setUseCompactToolPanel",
    setUseFilterProfiles: "setUseFilterProfiles",
    resetFilters: "resetFilters",
    setShowStatusSelected: "setShowStatusSelected",
    setShowStatusUndo: "setShowStatusUndo",
    setShowStatusHidden: "setShowStatusHidden",
    setConfirmLargeSelection: "setConfirmLargeSelection",
    setLargeSelectionThreshold: "setLargeSelectionThreshold",

    setSelectionColor: "setSelectionColor",
    setConfirmationColor: "setConfirmationColor",
    setInvalidPolygonColor: "setInvalidPolygonColor",
    setDeleteColor: "setDeleteColor",
    setSurfaceColor: "setSurfaceColor",
    setColorEditorPositionX: "setColorEditorPositionX",
    setColorEditorPositionY: "setColorEditorPositionY",
    resetColors: "resetColors",
} as const;

export const useFilterProfiles$ = bindValue<boolean>(mod.id, "useFilterProfiles", true);

export const isToolActive$ = bindValue<boolean>(
    mod.id,
    "isToolActive",
    false
);

// True in the editor: colour editor and options window are hidden there.
export const isEditorMode$ = bindValue<boolean>(mod.id, "isEditorMode", false);

export const deletionUndoCount$ = bindValue<number>(
    mod.id,
    "deletionUndoCount",
    0
);

export const undoPreviewTotal$ = bindValue<number>(mod.id, "undoPreviewTotal", 0);

export const undoPreviewWithoutUndo$ = bindValue<number>(mod.id, "undoPreviewWithoutUndo", 0);
export const undoPreviewWithoutUndoKinds$ = bindValue<number>(mod.id, "undoPreviewWithoutUndoKinds", 0);

export const lastDeletionWithoutUndo$ = bindValue<number>(mod.id, "lastDeletionWithoutUndo", 0);

export const lastUndoRestored$ = bindValue<number>(mod.id, "lastUndoRestored", 0);

export const lastUndoSkipped$ = bindValue<number>(mod.id, "lastUndoSkipped", 0);

export const undoLimit$ = bindValue<number>(mod.id, "undoLimit", 5);
export const deletionUndoSteps$ = bindValue<number>(mod.id, "deletionUndoSteps", 0);
export const undoPreviewHidden$ = bindValue<number>(mod.id, "undoPreviewHidden", 0);

// Missing assets indexed in the whole city (missing-asset filter on).
export const canResetFilters$ = bindValue<boolean>(mod.id, "canResetFilters", false);
export const missingAssetCount$ = bindValue<number>(mod.id, "missingAssetCount", 0);

// Status line parts that can be switched off in the options window.
export const showStatusSelected$ = bindValue<boolean>(mod.id, "showStatusSelected", true);
export const showStatusUndo$ = bindValue<boolean>(mod.id, "showStatusUndo", true);
export const showStatusHidden$ = bindValue<boolean>(mod.id, "showStatusHidden", true);

export const brushRadius$ = bindValue<number>(mod.id, "brushRadius", 30);

// Legacy binding
export const useSquareBrush$ = bindValue<boolean>(
    mod.id,
    "useSquareBrush",
    false
);

// 0 = circle, 1 = square, 2 = equilateral triangle, 3 = legacy line (mapped to 4), 4 = multi-point line
export const selectionShape$ = bindValue<number>(
    mod.id,
    "selectionShape",
    0
);

export const lineWidth$ = bindValue<number>(
    mod.id,
    "lineWidth",
    10
);

export const useCurvedPolyline$ = bindValue<boolean>(
    mod.id,
    "useCurvedPolyline",
    false
);

export const polylineRounding$ = bindValue<number>(
    mod.id,
    "polylineRounding",
    50
);

export const squareRotationDegrees$ = bindValue<number>(
    mod.id,
    "squareRotationDegrees",
    0
);

export const UI_SCALE_MIN = 75;
export const UI_SCALE_MAX = 150;
export const UI_SCALE_STEP = 5;

export function getToolPanelScale(percent: number): number {
    return Math.min(UI_SCALE_MAX, Math.max(UI_SCALE_MIN, percent)) / 100;
}

export const uiScale$ = bindValue<number>(
    mod.id,
    "uiScale",
    100
);

export const useCompactToolPanel$ = bindValue<boolean>(mod.id, "useCompactToolPanel", false);

export const launcherMode$ = bindValue<number>(
    mod.id,
    "launcherMode",
    0
);

// Legacy binding
export const useUniversalModMenu$ = bindValue<boolean>(
    mod.id,
    "useUniversalModMenu",
    false
);

export const launcherButtonMovable$ = bindValue<boolean>(
    mod.id,
    "launcherButtonMovable",
    false
);

export const launcherPositionX$ = bindValue<number>(
    mod.id,
    "launcherPositionX",
    54
);

export const launcherPositionY$ = bindValue<number>(
    mod.id,
    "launcherPositionY",
    8
);

export const deleteSubElements$ = bindValue<boolean>(
    mod.id,
    "deleteSubElements",
    false
);

export const deleteMissingAssets$ = bindValue<boolean>(mod.id, "deleteMissingAssets", false);

export const deleteTrees$ = bindValue<boolean>(
    mod.id,
    "deleteTrees",
    true
);

export const treeAgeFilter$ = bindValue<number>(mod.id, "treeAgeFilter", 0);
export const vegetationThinning$ = bindValue<number>(mod.id, "vegetationThinning", 100);

export const protectAssetVegetation$ = bindValue<boolean>(
    mod.id,
    "protectAssetVegetation",
    true
);

export const includeOverriddenVegetation$ = bindValue<boolean>(
    mod.id,
    "includeOverriddenVegetation",
    false
);

export const onlyOverriddenVegetation$ = bindValue<boolean>(
    mod.id,
    "onlyOverriddenVegetation",
    false
);

export const deleteCars$ = bindValue<boolean>(
    mod.id,
    "deleteCars",
    false
);

export const deleteBuildings$ = bindValue<boolean>(
    mod.id,
    "deleteBuildings",
    false
);

export const deleteRoads$ = bindValue<boolean>(
    mod.id,
    "deleteRoads",
    false
);

export const deletePaths$ = bindValue<boolean>(
    mod.id,
    "deletePaths",
    false
);

export const deleteRailways$ = bindValue<boolean>(
    mod.id,
    "deleteRailways",
    false
);

export const deleteUtilities$ = bindValue<boolean>(mod.id, "deleteUtilities", false);

export const buildingConditionFilter$ = bindValue<number>(mod.id, "buildingConditionFilter", 0);

export const deleteSurfaces$ = bindValue<boolean>(
    mod.id,
    "deleteSurfaces",
    false
);

export const deleteStaticObjects$ = bindValue<boolean>(
    mod.id,
    "deleteStaticObjects",
    false
);

export const looseGeneralPropsOnly$ = bindValue<boolean>(mod.id, "looseGeneralPropsOnly", false);

export const deleteGeneralProps$ = bindValue<boolean>(
    mod.id,
    "deleteGeneralProps",
    true
);

export const deleteStreetLights$ = bindValue<boolean>(
    mod.id,
    "deleteStreetLights",
    true
);

export const deleteQuantityObjects$ = bindValue<boolean>(
    mod.id,
    "deleteQuantityObjects",
    true
);

export const deleteBrandingObjects$ = bindValue<boolean>(
    mod.id,
    "deleteBrandingObjects",
    true
);

export const deleteActivityLocations$ = bindValue<boolean>(
    mod.id,
    "deleteActivityLocations",
    false
);

export const deleteSpawnLocations$ = bindValue<boolean>(
    mod.id,
    "deleteSpawnLocations",
    false
);

export const deleteMarkerNetworks$ = bindValue<boolean>(
    mod.id,
    "deleteMarkerNetworks",
    false
);

export const dimMarkerBackground$ = bindValue<boolean>(
    mod.id,
    "dimMarkerBackground",
    false
);

export const markerBackgroundDarkness$ = bindValue<number>(
    mod.id,
    "markerBackgroundDarkness",
    40
);

export const selectionLineThickness$ = bindValue<number>(
    mod.id,
    "selectionLineThickness",
    65
);

export const deleteBuildingSubObjects$ = bindValue<boolean>(
    mod.id,
    "deleteBuildingSubObjects",
    false
);

export const deleteNetworkSubObjects$ = bindValue<boolean>(
    mod.id,
    "deleteNetworkSubObjects",
    false
);

export const protectOwnedObjects$ = bindValue<boolean>(
    mod.id,
    "protectOwnedObjects",
    true
);

export const confirmLargeSelection$ = bindValue<boolean>(
    mod.id,
    "confirmLargeSelection",
    true
);

export const largeSelectionThreshold$ = bindValue<number>(
    mod.id,
    "largeSelectionThreshold",
    250
);

export const selectionColor$ = bindValue<number>(
    mod.id,
    "selectionColor",
    0xff401a
);

export const confirmationColor$ = bindValue<number>(
    mod.id,
    "confirmationColor",
    0xffd91a
);

export const invalidPolygonColor$ = bindValue<number>(
    mod.id,
    "invalidPolygonColor",
    0xff4c91
);

export const deleteColor$ = bindValue<number>(
    mod.id,
    "deleteColor",
    0x1ff238
);

export const surfaceColor$ = bindValue<number>(
    mod.id,
    "surfaceColor",
    0x14dbff
);

export const colorEditorPositionX$ = bindValue<number>(
    mod.id,
    "colorEditorPositionX",
    -1
);

export const colorEditorPositionY$ = bindValue<number>(
    mod.id,
    "colorEditorPositionY",
    -1
);
