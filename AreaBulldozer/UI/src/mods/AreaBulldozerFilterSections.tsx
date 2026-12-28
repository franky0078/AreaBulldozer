import React from "react";
import { trigger } from "cs2/api";
import mod from "mod.json";
import styles from "./AreaBulldozerCompact.module.scss";
import { useSafeValue } from "./useSafeValue";
import { AreaBulldozerAssetSelectionButton, useAssetSelectionRow } from "./AreaBulldozerAssetSelection";
import { AreaBulldozerFilterProfiles } from "./AreaBulldozerFilterProfiles";
import {
    clamp,
    CompactToolSection,
    iconButtonSize,
    IconToolButton,
    SectionText,
    Stepper,
    ToolPanelContext,
    ValueField,
} from "./AreaBulldozerToolPanelControls";
import {
    BindingKeys,
    buildingConditionFilter$,
    canResetFilters$,
    deleteActivityLocations$,
    deleteBrandingObjects$,
    deleteBuildings$,
    deleteCars$,
    deleteGeneralProps$,
    deleteMarkerNetworks$,
    deleteMissingAssets$,
    deletePaths$,
    deleteQuantityObjects$,
    deleteRailways$,
    deleteRoads$,
    deleteSpawnLocations$,
    deleteStaticObjects$,
    deleteStreetLights$,
    deleteSubElements$,
    deleteSurfaces$,
    deleteTrees$,
    deleteUtilities$,
    dimMarkerBackground$,
    heightFilter$,
    includeOverriddenVegetation$,
    missingAssetCount$,
    looseGeneralPropsOnly$,
    onlyOverriddenVegetation$,
    protectAssetVegetation$,
    treeAgeFilter$,
    undergroundView$,
    useFilterProfiles$,
    vegetationThinning$,
} from "../bindings";

const THINNING_MIN = 10;
const THINNING_MAX = 100;
const THINNING_STEP = 10;

// Height filter, profiles, asset selection and all object filters.
export function AreaBulldozerFilterSections({ text }: { text: SectionText }) {
    const { scale, compact } = React.useContext(ToolPanelContext);
    const assetSelectionRow = useAssetSelectionRow();
    const profilesEnabled = useSafeValue("useFilterProfiles$", useFilterProfiles$, true);
    const canResetFilters = useSafeValue("canResetFilters$", canResetFilters$, false) || assetSelectionRow.visible;
    const heightFilter = useSafeValue("heightFilter$", heightFilter$, 0);
    const undergroundView = useSafeValue("undergroundView$", undergroundView$, false);
    const treeAgeFilter = useSafeValue("treeAgeFilter$", treeAgeFilter$, 0);
    const vegetationThinning = useSafeValue("vegetationThinning$", vegetationThinning$, 100);
    const protectAssetVegetation = useSafeValue("protectAssetVegetation$", protectAssetVegetation$, true);
    const includeOverriddenVegetation = useSafeValue(
        "includeOverriddenVegetation$", includeOverriddenVegetation$, false);
    const onlyOverriddenVegetation = useSafeValue("onlyOverriddenVegetation$", onlyOverriddenVegetation$, false);
    const buildingConditionFilter = useSafeValue("buildingConditionFilter$", buildingConditionFilter$, 0);
    const deleteMissingAssets = useSafeValue("deleteMissingAssets$", deleteMissingAssets$, false);
    const missingAssetCount = useSafeValue("missingAssetCount$", missingAssetCount$, 0);
    const deleteSubElements = useSafeValue("deleteSubElements$", deleteSubElements$, false);
    const deleteTrees = useSafeValue("deleteTrees$", deleteTrees$, false);
    const deleteBuildings = useSafeValue("deleteBuildings$", deleteBuildings$, false);
    const deleteCars = useSafeValue("deleteCars$", deleteCars$, false);
    const deleteRoads = useSafeValue("deleteRoads$", deleteRoads$, false);
    const deletePaths = useSafeValue("deletePaths$", deletePaths$, false);
    const deleteRailways = useSafeValue("deleteRailways$", deleteRailways$, false);
    const deleteUtilities = useSafeValue("deleteUtilities$", deleteUtilities$, false);
    const deleteSurfaces = useSafeValue("deleteSurfaces$", deleteSurfaces$, false);
    const deleteStaticObjects = useSafeValue("deleteStaticObjects$", deleteStaticObjects$, false);
    const looseGeneralPropsOnly = useSafeValue("looseGeneralPropsOnly$", looseGeneralPropsOnly$, false);
    const deleteGeneralProps = useSafeValue("deleteGeneralProps$", deleteGeneralProps$, false);
    const deleteStreetLights = useSafeValue("deleteStreetLights$", deleteStreetLights$, false);
    const deleteQuantityObjects = useSafeValue("deleteQuantityObjects$", deleteQuantityObjects$, false);
    const deleteBrandingObjects = useSafeValue("deleteBrandingObjects$", deleteBrandingObjects$, false);
    const deleteActivityLocations = useSafeValue("deleteActivityLocations$", deleteActivityLocations$, false);
    const deleteSpawnLocations = useSafeValue("deleteSpawnLocations$", deleteSpawnLocations$, false);
    const deleteMarkerNetworks = useSafeValue("deleteMarkerNetworks$", deleteMarkerNetworks$, false);
    const dimMarkerBackground = useSafeValue("dimMarkerBackground$", dimMarkerBackground$, false);

    const treeAgeLabels = [
        text("TreeAgeAll", "All plants"),
        text("TreeAgeSapling", "Saplings"),
        text("TreeAgeYoung", "Young"),
        text("TreeAgeMature", "Mature"),
        text("TreeAgeElderly", "Old"),
        text("TreeAgeDead", "Dead"),
    ];

    const cycleTreeAge = (direction: number) =>
        trigger(
            mod.id,
            BindingKeys.setTreeAgeFilter,
            (treeAgeFilter + direction + treeAgeLabels.length) % treeAgeLabels.length
        );

    // Order follows AreaBulldozerBuildingConditionFilter in the tool.
    const buildingConditionLabels = [
        text("BuildingConditionAll", "All buildings"),
        text("BuildingConditionAbandoned", "Abandoned"),
        text("BuildingConditionDestroyed", "Destroyed"),
        text("BuildingConditionCondemned", "Condemned"),
    ];

    const cycleBuildingCondition = (direction: number) =>
        trigger(
            mod.id,
            BindingKeys.setBuildingConditionFilter,
            (buildingConditionFilter + direction + buildingConditionLabels.length) %
                buildingConditionLabels.length
        );

    const setVegetationThinning = (next: number) =>
        trigger(mod.id, BindingKeys.setVegetationThinning, clamp(next, THINNING_MIN, THINNING_MAX));

    const toggle = (key: string, current: boolean) =>
        trigger(mod.id, key, !current);

    const resetFilters = () => {
        if (assetSelectionRow.visible) {
            assetSelectionRow.toggle();
        }
        trigger(mod.id, BindingKeys.resetFilters);
    };

    return (
        <>
            <CompactToolSection title={text("HeightFilter", "Height filter")}>
                <IconToolButton icon="heightAll" selected={heightFilter === 0}
                    tooltipTitle={text("HeightAll", "All heights")}
                    tooltipText={text("HeightFilterTooltip", "Applies to preview and deletion. Objects use their origin; networks are sampled along their curve. Up to 0.5 m below terrain counts as surface. Mixed transition segments are selectable only with All heights. Buildings and their sub-objects remain one unit.")}
                    onSelect={() => trigger(mod.id, BindingKeys.setHeightFilter, 0)} />
                <IconToolButton icon="heightAbove" selected={heightFilter === 1}
                    tooltipTitle={text("HeightAbove", "Above / on terrain")}
                    tooltipText={text("HeightFilterTooltip", "Applies to preview and deletion. Objects use their origin; networks are sampled along their curve. Up to 0.5 m below terrain counts as surface. Mixed transition segments are selectable only with All heights. Buildings and their sub-objects remain one unit.")}
                    onSelect={() => trigger(mod.id, BindingKeys.setHeightFilter, 1)} />
                <IconToolButton icon="heightBelow" selected={heightFilter === 2}
                    tooltipTitle={text("HeightBelow", "Below terrain")}
                    tooltipText={text("HeightFilterTooltip", "Applies to preview and deletion. Objects use their origin; networks are sampled along their curve. Up to 0.5 m below terrain counts as surface. Mixed transition segments are selectable only with All heights. Buildings and their sub-objects remain one unit.")}
                    onSelect={() => trigger(mod.id, BindingKeys.setHeightFilter, 2)} />
                <IconToolButton icon="undergroundView" selected={undergroundView}
                    tooltipTitle={text("UndergroundView", "Underground view")}
                    tooltipText={text("UndergroundViewTooltip", "Shows underground objects using the game underground view. Changes the view only, not the height filter. Below terrain enables this view automatically.")}
                    onSelect={() => trigger(mod.id, BindingKeys.setUndergroundView, !undergroundView)} />
            </CompactToolSection>

            {profilesEnabled && (
                <CompactToolSection title={text("FilterProfile", "Filter profile")}>
                    <AreaBulldozerFilterProfiles text={text} />
                </CompactToolSection>
            )}

            {assetSelectionRow.visible && <CompactToolSection title={text("AssetSelection", "Asset selection")}>
                <AreaBulldozerAssetSelectionButton text={text} scale={scale} compact={compact} />
            </CompactToolSection>}

            <CompactToolSection title={text("MainFilters", "Object filters")}>
                <div className={styles.filterRows}>
                <div className={styles.filterButtons}>
                    <IconToolButton
                        icon="missingAsset"
                        selected={deleteMissingAssets}
                        tooltipTitle={text("MissingAssets", "Missing assets")}
                        tooltipText={text("MissingAssetsTooltip", "Delete white placeholders of confirmed missing vehicles, plants and objects, including sub-objects. Buildings and networks are excluded.")}
                        onSelect={() => toggle(BindingKeys.setDeleteMissingAssets, deleteMissingAssets)}
                    />
                    <IconToolButton
                        icon="subElements"
                        selected={deleteSubElements}
                        tooltipTitle={text("SubElements", "Sub-elements")}
                        tooltipText={text(
                            "SubElementsTooltip",
                            "Remove asset children such as props, plants, fences and paths. With this filter on, the eyedropper targets sub-elements."
                        )}
                        onSelect={() => toggle(BindingKeys.setDeleteSubElements, deleteSubElements)}
                    />
                    <IconToolButton
                        icon="vegetation"
                        selected={deleteTrees}
                        tooltipTitle={text("VegetationShort", "Vegetation")}
                        tooltipText={text(
                            "VegetationTooltip",
                            "Delete trees, bushes and plants."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeleteTrees,
                                deleteTrees
                            )
                        }
                    />

                    <IconToolButton
                        icon="building"
                        selected={deleteBuildings}
                        tooltipTitle={text("Buildings", "Buildings")}
                        tooltipText={text(
                            "BuildingsTooltip",
                            "Delete buildings in the area."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeleteBuildings,
                                deleteBuildings
                            )
                        }
                    />

                    <IconToolButton
                        icon="car"
                        selected={deleteCars}
                        tooltipTitle={text("Cars", "Cars")}
                        tooltipText={text("CarsTooltip", "Removes moving and parked road vehicles. The game pauses automatically and restores its previous speed only if the mod paused it.")}
                        onSelect={() => toggle(BindingKeys.setDeleteCars, deleteCars)}
                    />

                    <IconToolButton
                        icon="road"
                        selected={deleteRoads}
                        tooltipTitle={text("Roads", "Roads")}
                        tooltipText={text(
                            "RoadsTooltip",
                            "Delete roads in the area."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeleteRoads,
                                deleteRoads
                            )
                        }
                    />

                    <IconToolButton
                        icon="path"
                        selected={deletePaths}
                        tooltipTitle={text("Paths", "Pedestrian paths")}
                        tooltipText={text(
                            "PathsTooltip",
                            "Delete pedestrian and cycle paths."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeletePaths,
                                deletePaths
                            )
                        }
                    />

                </div>
                <div className={`${styles.filterButtons} ${styles.filterButtonsNext}`}>
                    <IconToolButton
                        icon="resetFilters"
                        disabled={!canResetFilters}
                        faded
                        tooltipTitle={text("ResetFilters", "Reset all filters")}
                        tooltipText={text("ResetFiltersTooltip", "Turns off all object filters and resets their details and the height filter. Anarchy, brush and saved profiles stay unchanged. Like any filter change, this clears the undo history.")}
                        onSelect={resetFilters}
                    />
                    <div className={styles.filterGap} style={{ width: `${iconButtonSize(compact, scale)}rem` }} />

                    <IconToolButton icon="assetList" selected={assetSelectionRow.visible}
                        tooltipTitle={text("AssetSelection", "Asset selection")}
                        tooltipText={text("AssetSelectionToggle", "Show or hide asset selection. Hiding it disables the eyedropper and asset filter; the list is kept for this session.")}
                        onSelect={assetSelectionRow.toggle} />

                    <IconToolButton
                        icon="rail"
                        selected={deleteRailways}
                        tooltipTitle={text("Railways", "Railway tracks")}
                        tooltipText={text(
                            "RailwaysTooltip",
                            "Delete railway tracks."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeleteRailways,
                                deleteRailways
                            )
                        }
                    />

                    <IconToolButton
                        icon="utility"
                        selected={deleteUtilities}
                        tooltipTitle={text("Utilities", "Utilities")}
                        tooltipText={text(
                            "UtilitiesTooltip",
                            "Delete standalone power lines and water, sewage and stormwater pipes. Lines inside roads and building-owned connections are kept. Use the \"Below terrain\" height filter for underground lines."
                        )}
                        onSelect={() => toggle(BindingKeys.setDeleteUtilities, deleteUtilities)}
                    />

                    <IconToolButton
                        icon="surface"
                        selected={deleteSurfaces}
                        tooltipTitle={text("SurfacesShort", "Surfaces")}
                        tooltipText={text(
                            "SurfacesTooltip",
                            "Delete surfaces and areas."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeleteSurfaces,
                                deleteSurfaces
                            )
                        }
                    />

                    <IconToolButton
                        icon="props"
                        selected={deleteStaticObjects}
                        tooltipTitle={text(
                            "StaticObjectsShort",
                            "Props / markers"
                        )}
                        tooltipText={text(
                            "StaticObjectsTooltip",
                            "Master switch for props and markers. Enables the detail filters below."
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDeleteStaticObjects,
                                deleteStaticObjects
                            )
                        }
                    />
                </div>
                </div>
            </CompactToolSection>

            {deleteMissingAssets && (
                <CompactToolSection title={text("MissingAssets", "Missing assets")}>
                    <ValueField
                        value={text("MissingAssetsFound", "{count} found").replace("{count}", String(missingAssetCount))}
                    />
                    <DeleteAllMissingAssetsButton text={text} count={missingAssetCount} />
                </CompactToolSection>
            )}

            {deleteTrees && (
                <CompactToolSection title={text("VegetationShort", "Vegetation")}>
                    <IconToolButton
                        icon="hiddenVegetation"
                        disabled={!includeOverriddenVegetation}
                        selected={includeOverriddenVegetation && onlyOverriddenVegetation}
                        tooltipTitle={text("HiddenVegetationOnly", "Only hidden vegetation")}
                        tooltipText={[
                            text(
                                "HiddenVegetationOnlyTooltip",
                                "Selects only trees and plants hidden by the game, e.g. under roads or buildings. Visible vegetation stays."
                            ),
                            includeOverriddenVegetation
                                ? ""
                                : text(
                                    "HiddenVegetationOnlyRequiresAnarchy",
                                    "Turn on Anarchy first (button at the top right of the navigation row)."
                                ),
                        ].filter(Boolean).join(" ")}
                        onSelect={() => toggle(BindingKeys.setOnlyOverriddenVegetation, onlyOverriddenVegetation)}
                    />
                    <IconToolButton
                        icon="protectVegetation"
                        selected={protectAssetVegetation}
                        tooltipTitle={text("ProtectAssetVegetation", "Protect asset vegetation")}
                        tooltipText={text(
                            "ProtectAssetVegetationTooltip",
                            "Keeps plants that belong to buildings or other assets when deleting with the vegetation filter."
                        )}
                        onSelect={() => toggle(BindingKeys.setProtectAssetVegetation, protectAssetVegetation)}
                    />
                </CompactToolSection>
            )}

            {deleteTrees && (
                <CompactToolSection title={text("TreeAgeFilter", "Tree age")}>
                    <Stepper
                        wide
                        value={treeAgeLabels[treeAgeFilter] ?? treeAgeLabels[0]}
                        decreaseTooltip={text("TreeAgePrevious", "Previous age stage")}
                        increaseTooltip={text("TreeAgeNext", "Next age stage")}
                        onDecrease={() => cycleTreeAge(-1)}
                        onIncrease={() => cycleTreeAge(1)}
                    />
                </CompactToolSection>
            )}

            {deleteTrees && (
                <CompactToolSection title={text("VegetationThinning", "Thinning")}>
                    <Stepper
                        narrow
                        value={`${vegetationThinning} %`}
                        decreaseTooltip={text("VegetationThinningDecrease", "Remove fewer plants")}
                        increaseTooltip={text("VegetationThinningIncrease", "Remove more plants")}
                        tooltipText={text("VegetationThinningTooltip", "Removes only this share of the selected vegetation, spread randomly. Each new click or brush stroke thins the remaining plants again. 100 % removes all of them.")}
                        onDecrease={() => setVegetationThinning(vegetationThinning - THINNING_STEP)}
                        onIncrease={() => setVegetationThinning(vegetationThinning + THINNING_STEP)}
                    />
                </CompactToolSection>
            )}

            {deleteBuildings && (
                <CompactToolSection title={text("BuildingCondition", "Building condition")}>
                    <Stepper
                        wide
                        value={buildingConditionLabels[buildingConditionFilter] ?? buildingConditionLabels[0]}
                        decreaseTooltip={text("BuildingConditionPrevious", "Previous condition")}
                        increaseTooltip={text("BuildingConditionNext", "Next condition")}
                        onDecrease={() => cycleBuildingCondition(-1)}
                        onIncrease={() => cycleBuildingCondition(1)}
                    />
                </CompactToolSection>
            )}

            {deleteStaticObjects && deleteGeneralProps && (
                <CompactToolSection title={text("LoosePropsOnly", "Loose props only")}>
                    <IconToolButton
                        icon="protectVegetation"
                        selected={looseGeneralPropsOnly}
                        tooltipTitle={text("LoosePropsOnly", "Loose props only")}
                        onSelect={() => toggle(BindingKeys.setLooseGeneralPropsOnly, looseGeneralPropsOnly)}
                    />
                </CompactToolSection>
            )}

            {deleteStaticObjects && (
                <CompactToolSection title={text("AdvancedFiltersShort", "Props / Markers")}>
                    <div className={styles.filterButtons}>
                        <IconToolButton
                            marker
                            icon="generalProps"
                            selected={deleteGeneralProps}
                            tooltipTitle={text("GeneralProps", "General props")}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteGeneralProps,
                                    deleteGeneralProps
                                )
                            }
                        />

                        <IconToolButton
                            marker
                            icon="streetLight"
                            selected={deleteStreetLights}
                            tooltipTitle={text("StreetLights", "Street lights")}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteStreetLights,
                                    deleteStreetLights
                                )
                            }
                        />

                        <IconToolButton
                            marker
                            icon="quantity"
                            selected={deleteQuantityObjects}
                            tooltipTitle={text(
                                "QuantityObjects",
                                "Bins and quantity objects"
                            )}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteQuantityObjects,
                                    deleteQuantityObjects
                                )
                            }
                        />

                        <IconToolButton
                            marker
                            icon="branding"
                            selected={deleteBrandingObjects}
                            tooltipTitle={text(
                                "Branding",
                                "Branding and advertisements"
                            )}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteBrandingObjects,
                                    deleteBrandingObjects
                                )
                            }
                        />

                        <IconToolButton
                            marker
                            icon="activity"
                            selected={deleteActivityLocations}
                            tooltipTitle={text(
                                "ActivityLocations",
                                "Activity locations"
                            )}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteActivityLocations,
                                    deleteActivityLocations
                                )
                            }
                        />

                        <IconToolButton
                            marker
                            icon="spawn"
                            selected={deleteSpawnLocations}
                            tooltipTitle={text(
                                "SpawnLocations",
                                "Spawn locations"
                            )}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteSpawnLocations,
                                    deleteSpawnLocations
                                )
                            }
                        />

                        <IconToolButton
                            marker
                            icon="lanes"
                            selected={deleteMarkerNetworks}
                            tooltipTitle={text(
                                "AssetLanes",
                                "Asset lanes / SubLanes"
                            )}
                            onSelect={() =>
                                toggle(
                                    BindingKeys.setDeleteMarkerNetworks,
                                    deleteMarkerNetworks
                                )
                            }
                        />

                    </div>
                </CompactToolSection>
            )}
            {(deleteStaticObjects || deleteMissingAssets) && (
                <CompactToolSection title={text("DimBackground", "Dim background")}>
                    <IconToolButton
                        marker
                        icon="dim"
                        selected={dimMarkerBackground}
                        tooltipTitle={text(
                            "DimBackground",
                            "Dim background"
                        )}
                        onSelect={() =>
                            toggle(
                                BindingKeys.setDimMarkerBackground,
                                dimMarkerBackground
                            )
                        }
                    />
                </CompactToolSection>
            )}
        </>
    );
}

const DELETE_ALL_CONFIRM_MS = 5000;

// Two clicks within five seconds delete every missing asset of the city.
function DeleteAllMissingAssetsButton({ text, count }: { text: SectionText; count: number }) {
    const [confirming, setConfirming] = React.useState(false);

    React.useEffect(() => {
        if (!confirming) {
            return;
        }

        const timer = setTimeout(() => setConfirming(false), DELETE_ALL_CONFIRM_MS);
        return () => clearTimeout(timer);
    }, [confirming]);

    React.useEffect(() => {
        if (count === 0) {
            setConfirming(false);
        }
    }, [count]);

    return (
        <IconToolButton
            icon="trash"
            disabled={count === 0}
            selected={confirming}
            marker={confirming}
            tooltipTitle={confirming
                ? text("DeleteAllMissingAssetsConfirm", "Click again to delete")
                : text("DeleteAllMissingAssets", "Delete all missing assets")}
            tooltipText={text(
                "DeleteAllMissingAssetsTooltip",
                "Deletes all {count} missing assets in the city, hidden ones included. Click twice within five seconds. Missing assets cannot be restored with undo."
            ).replace("{count}", String(count))}
            onSelect={() => {
                if (confirming) {
                    setConfirming(false);
                    trigger(mod.id, BindingKeys.deleteAllMissingAssets);
                } else {
                    setConfirming(true);
                }
            }}
        />
    );
}
