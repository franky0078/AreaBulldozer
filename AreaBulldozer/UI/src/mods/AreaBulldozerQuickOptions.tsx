import React from "react";
import { trigger } from "cs2/api";
import mod from "mod.json";

import {
    BindingKeys,
    confirmLargeSelection$,
    deleteBuildingSubObjects$,
    deleteNetworkSubObjects$,
    largeSelectionThreshold$,
    undoLimit$,
    markerBackgroundDarkness$,
    protectAssetVegetation$,
    protectOwnedObjects$,
    selectionLineThickness$,
    showStatusHidden$,
    showStatusSelected$,
    showStatusUndo$,
    UI_SCALE_MIN,
    UI_SCALE_MAX,
    UI_SCALE_STEP,
    uiScale$,
    useCompactToolPanel$,
    useFilterProfiles$,
} from "../bindings";
import { closeToolWindow } from "./AreaBulldozerColorEditorState";
import styles from "./AreaBulldozerColorEditor.module.scss";
import { useSafeValue } from "./useSafeValue";
import { AreaBulldozerTooltip } from "./AreaBulldozerTooltip";

const THRESHOLD_MIN = 50;
const THRESHOLD_MAX = 2000;
const THRESHOLD_STEP = 10;
// Same ranges as the sliders in the game options.
const DARKNESS_MIN = 10;
const DARKNESS_MAX = 70;
const DARKNESS_STEP = 5;
const LINE_THICKNESS_MIN = 10;
const LINE_THICKNESS_MAX = 150;
const LINE_THICKNESS_STEP = 5;

type StepperKey =
    | typeof BindingKeys.setUIScale
    | typeof BindingKeys.setUndoLimit
    | typeof BindingKeys.setLargeSelectionThreshold
    | typeof BindingKeys.setMarkerBackgroundDarkness
    | typeof BindingKeys.setSelectionLineThickness;

interface QuickOptionsProps {
    text: (key: string, fallback: string) => string;
    dragging: boolean;
    onDragStart: (event: React.MouseEvent<HTMLDivElement>) => void;
}

export function AreaBulldozerQuickOptions({ text, dragging, onDragStart }: QuickOptionsProps) {
    const compact = useSafeValue("useCompactToolPanel$", useCompactToolPanel$, false);
    const uiScale = useSafeValue("uiScale$", uiScale$, 100);
    const profilesEnabled = useSafeValue("useFilterProfiles$", useFilterProfiles$, true);
    const confirm = useSafeValue("confirmLargeSelection$", confirmLargeSelection$, true);
    const includeBuilding = useSafeValue("deleteBuildingSubObjects$", deleteBuildingSubObjects$, false);
    const protectVegetation = useSafeValue("protectAssetVegetation$", protectAssetVegetation$, true);
    const includeNetwork = useSafeValue("deleteNetworkSubObjects$", deleteNetworkSubObjects$, false);
    const protectOwned = useSafeValue("protectOwnedObjects$", protectOwnedObjects$, true);
    const undoLimit = useSafeValue("undoLimit$", undoLimit$, 5);
    const threshold = useSafeValue("largeSelectionThreshold$", largeSelectionThreshold$, 250);
    const darkness = useSafeValue("markerBackgroundDarkness$", markerBackgroundDarkness$, 40);
    const lineThickness = useSafeValue("selectionLineThickness$", selectionLineThickness$, 65);
    const showSelected = useSafeValue("showStatusSelected$", showStatusSelected$, true);
    const showUndo = useSafeValue("showStatusUndo$", showStatusUndo$, true);
    const showHidden = useSafeValue("showStatusHidden$", showStatusHidden$, true);

    const title = text("ToolOptionsTitle", "Options");
    const sizeLabel = text("ToolOptionsSize", "UI size");
    const scaleLabel = text("ToolOptionsScale", "UI scale");
    const displayLabel = text("ToolOptionsDisplay", "Display");
    const safetyLabel = text("ToolOptionsSafety", "Safety");
    const thresholdLabel = text("ToolOptionsThreshold", "Confirmation threshold");
    const normalLabel = text("ToolOptionsNormal", "Normal");
    const compactLabel = text("ToolOptionsCompact", "Compact");
    const safetyOptions = [
        {
            key: BindingKeys.setDeleteBuildingSubObjects,
            label: text("ToolOptionsIncludeBuilding", "Include building sub-objects"),
            description: text("ToolOptionsIncludeBuildingTooltip", "Allows the selected object types when they belong to a building. The matching object filter must also be enabled. Sub-objects may regenerate after building updates."),
            enabled: includeBuilding,
        },
        {
            key: BindingKeys.setProtectAssetVegetation,
            label: text("ProtectAssetVegetation", "Protect asset vegetation"),
            description: text("ProtectAssetVegetationTooltip", "Keeps plants that belong to buildings or other assets when deleting with the vegetation filter."),
            enabled: protectVegetation,
        },
        {
            key: BindingKeys.setDeleteNetworkSubObjects,
            label: text("ToolOptionsIncludeNetwork", "Include network sub-objects"),
            description: text("ToolOptionsIncludeNetworkTooltip", "Allows the selected object types when they belong to a road or another network. The matching object filter must also be enabled. Sub-objects may regenerate later."),
            enabled: includeNetwork,
        },
        {
            key: BindingKeys.setProtectOwnedObjects,
            label: text("ToolOptionsProtectOwned", "Protect owned objects"),
            description: text("ToolOptionsProtectOwnedTooltip", "Protects owned objects whose owner is not recognized as a building or network. This safety option should remain enabled."),
            enabled: protectOwned,
        },
        {
            key: BindingKeys.setConfirmLargeSelection,
            label: text("ToolOptionsConfirm", "Confirm large deletions"),
            description: text("ToolOptionsConfirmTooltip", "Requires a second click within five seconds when the configured number of objects is selected. The selection shape turns yellow while confirmation is pending."),
            enabled: confirm,
        },
    ];
    const closeLabel = text("ToolOptionsClose", "Close options");

    const buttonClass = (selected: boolean) =>
        selected ? `${styles.stateButton} ${styles.stateButtonSelected}` : styles.stateButton;

    // Same tooltip as the tool panel: stays inside the screen and does not flicker.
    const withTooltip = (control: JSX.Element, label: string, description?: string) => (
        <AreaBulldozerTooltip title={label} description={description}>
            {control}
        </AreaBulldozerTooltip>
    );

    const renderToggle = (key: string, label: string, description: string, enabled: boolean) =>
        withTooltip(
            <div className={styles.optionsRow}>
                <span className={label.length > 25 ? styles.longLabel : undefined}>{label}</span>
                <div className={styles.optionsButtons}>
                    <button
                        type="button"
                        className={buttonClass(enabled)}
                        role="switch"
                        aria-label={label}
                        aria-checked={enabled}
                        onClick={() => trigger(mod.id, key, !enabled)}
                    >
                        {enabled ? text("ToolOptionsOn", "On") : text("ToolOptionsOff", "Off")}
                    </button>
                </div>
            </div>,
            label,
            description
        );

    const renderStepper = (
        key: StepperKey,
        label: string,
        value: number,
        min: number,
        max: number,
        step: number,
        unit = "",
        description?: string
    ) =>
        withTooltip(
            <div className={styles.optionsRow} role="group" aria-label={label}>
                <span className={label.length > 25 ? styles.longLabel : undefined}>{label}</span>
                <div className={styles.optionsButtons}>
                    <button
                        type="button"
                        className={styles.thresholdButton}
                        aria-label={`${label} −`}
                        disabled={value <= min}
                        onClick={() => trigger(mod.id, key, Math.max(min, value - step))}
                    >
                        −
                    </button>
                    <span className={styles.thresholdValue}>{value}{unit}</span>
                    <button
                        type="button"
                        className={styles.thresholdButton}
                        aria-label={`${label} +`}
                        disabled={value >= max}
                        onClick={() => trigger(mod.id, key, Math.min(max, value + step))}
                    >
                        +
                    </button>
                </div>
            </div>,
            label,
            description
        );

    return (
        <div className={styles.editor} role="dialog" aria-label={title}>
            <div
                className={[
                    styles.titleRow,
                    styles.titleRowDraggable,
                    dragging ? styles.titleRowDragging : "",
                ].filter(Boolean).join(" ")}
                onMouseDown={onDragStart}
            >
                <strong>{title}</strong>
                {withTooltip(
                    <button
                        type="button"
                        className={styles.optionsClose}
                        aria-label={closeLabel}
                        onMouseDown={event => event.stopPropagation()}
                        onClick={closeToolWindow}
                    >
                        <svg viewBox="0 0 16 16" aria-hidden="true">
                            <path d="M4 4l8 8M12 4l-8 8" fill="none" stroke="#fff" strokeWidth="2" strokeLinecap="round" />
                        </svg>
                    </button>,
                    closeLabel
                )}
            </div>

            <div className={styles.optionsRow} role="group" aria-label={sizeLabel}>
                <span>{sizeLabel}</span>
                <div className={styles.optionsButtons}>
                    {withTooltip(
                        <button
                            type="button"
                            className={buttonClass(!compact)}
                            aria-pressed={!compact}
                            onClick={() => trigger(mod.id, BindingKeys.setUseCompactToolPanel, false)}
                        >
                            {normalLabel}
                        </button>,
                        normalLabel,
                        text("ToolOptionsNormalTooltip", "Uses the standard size for buttons, icons, and headings.")
                    )}
                    {withTooltip(
                        <button
                            type="button"
                            className={buttonClass(compact)}
                            aria-pressed={compact}
                            onClick={() => trigger(mod.id, BindingKeys.setUseCompactToolPanel, true)}
                        >
                            {compactLabel}
                        </button>,
                        compactLabel,
                        text("ToolOptionsCompactTooltip", "Makes buttons, icons, and headings smaller so the tool panel takes up less space.")
                    )}
                </div>
            </div>

            {renderStepper(
                BindingKeys.setUIScale, scaleLabel, uiScale, UI_SCALE_MIN, UI_SCALE_MAX, UI_SCALE_STEP, "%",
                text("ToolOptionsScaleTooltip", "Scales the Area Bulldozer window from 75 to 150 percent. Lower values provide more space; higher values improve readability on high-resolution displays.")
            )}

            {renderToggle(
                BindingKeys.setUseFilterProfiles,
                text("UseFilterProfiles", "Use filter profiles"),
                text("UseFilterProfilesTooltip", "Shows or hides the filter profile menu in the tool. Saved profiles are kept."),
                profilesEnabled
            )}

            <div role="group" aria-label={displayLabel}>
                <div className={styles.optionsGroupTitle}>{displayLabel}</div>
                {renderStepper(
                    BindingKeys.setMarkerBackgroundDarkness,
                    text("BackgroundDarkness", "Background darkness"),
                    darkness,
                    DARKNESS_MIN,
                    DARKNESS_MAX,
                    DARKNESS_STEP,
                    "%",
                    text("BackgroundDarknessTooltip", "Sets the game-view dimming strength in percent.")
                )}
                {renderStepper(
                    BindingKeys.setSelectionLineThickness,
                    text("SelectionLineThickness", "Selection line thickness"),
                    lineThickness,
                    LINE_THICKNESS_MIN,
                    LINE_THICKNESS_MAX,
                    LINE_THICKNESS_STEP,
                    "",
                    text("SelectionLineThicknessTooltip", "Sets a fixed outline thickness for the circular and square selection shapes. The thickness no longer changes with the selection size.")
                )}
                {renderToggle(
                    BindingKeys.setShowStatusSelected,
                    text("ShowStatusSelected", "Show selected count"),
                    text("ShowStatusSelectedTooltip", "Shows how many objects are selected in the status line."),
                    showSelected
                )}
                {renderToggle(
                    BindingKeys.setShowStatusUndo,
                    text("ShowStatusUndo", "Show undo info"),
                    text("ShowStatusUndoTooltip", "Shows objects without undo and the result of the last deletion and undo in the status line."),
                    showUndo
                )}
                {renderToggle(
                    BindingKeys.setShowStatusHidden,
                    text("ShowStatusHidden", "Show hidden count"),
                    text("ShowStatusHiddenTooltip", "Shows how many selected objects are hidden by the game, e.g. under roads or buildings."),
                    showHidden
                )}
            </div>

            <div role="group" aria-label={safetyLabel}>
                <div className={styles.optionsGroupTitle}>{safetyLabel}</div>
                {safetyOptions.map(({ key, label, description, enabled }) => (
                    <React.Fragment key={key}>
                        {renderToggle(key, label, description, enabled)}
                    </React.Fragment>
                ))}

                {renderStepper(
                    BindingKeys.setUndoLimit,
                    text("UndoLimit", "Undo steps"),
                    undoLimit, 1, 50, 1, "",
                    text("UndoLimitHint", "Keep 1–50 deletion steps. Default 5. Lowering the limit discards the oldest steps.")
                )}
                {renderStepper(
                    BindingKeys.setLargeSelectionThreshold,
                    thresholdLabel,
                    threshold,
                    THRESHOLD_MIN,
                    THRESHOLD_MAX,
                    THRESHOLD_STEP,
                    "",
                    text("ToolOptionsThresholdTooltip", "Sets the number of selected objects at which a second confirmation is required.")
                )}
            </div>
        </div>
    );
}
