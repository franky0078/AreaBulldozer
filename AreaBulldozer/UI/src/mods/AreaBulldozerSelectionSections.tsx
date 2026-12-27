import React from "react";
import { bindValue, trigger } from "cs2/api";
import mod from "mod.json";
import styles from "./AreaBulldozerCompact.module.scss";
import { useSafeValue } from "./useSafeValue";
import { AreaBulldozerTooltip } from "./AreaBulldozerTooltip";
import {
    clamp,
    CompactToolSection,
    IconToolButton,
    iconButtonSize,
    SectionText,
    Stepper,
    ToolPanelContext,
} from "./AreaBulldozerToolPanelControls";
import {
    BindingKeys,
    brushRadius$,
    deletionUndoCount$,
    deletionUndoSteps$,
    undoLimit$,
    lastDeletionWithoutUndo$,
    lastUndoRestored$,
    lastUndoSkipped$,
    lineWidth$,
    polylineRounding$,
    selectionShape$,
    showStatusHidden$,
    showStatusSelected$,
    showStatusUndo$,
    squareRotationDegrees$,
    undoPreviewHidden$,
    undoPreviewTotal$,
    undoPreviewWithoutUndo$,
    undoPreviewWithoutUndoKinds$,
    useCurvedPolyline$,
} from "../bindings";

const SHAPE_CIRCLE = 0;
const SHAPE_SQUARE = 1;
const SHAPE_TRIANGLE = 2;
const SHAPE_POLYLINE = 4;
const MAIN_FILTER_COLUMNS = 8;
const areaOperation$ = bindValue<number>(mod.id, "areaOperation", 0);
const areaTargetCount$ = bindValue<number>(mod.id, "areaTargetCount", 0);
const areaConfirmation$ = bindValue<boolean>(mod.id, "areaConfirmation", false);

// Bit positions follow SpatialCandidateKind in the tool.
const UNDO_PREVIEW_KIND_LABELS = [
    ["MissingAssets", "Missing assets"],
    ["VegetationShort", "Vegetation"],
    ["Buildings", "Buildings"],
    ["Cars", "Cars"],
    ["Roads", "Roads"],
    ["Paths", "Pedestrian paths"],
    ["Railways", "Railway tracks"],
    ["SurfacesShort", "Surfaces"],
    ["StaticObjectsShort", "Props / markers"],
    ["SpawnLocations", "Spawn locations"],
    ["AssetLanes", "Asset lanes / SubLanes"],
    ["SubElements", "Sub-elements"],
    ["Utilities", "Utilities"],
] as const;

export const freeAreaPolygon$ = bindValue<boolean>(
    mod.id,
    "freeAreaPolygon",
    false
);

const freeAreaPolygonPointCount$ = bindValue<number>(
    mod.id,
    "freeAreaPolygonPointCount",
    0
);

const RADIUS_MIN = 5;
const RADIUS_MAX = 200;
const RADIUS_STEP = 5;

const LINE_WIDTH_MIN = 2;
const LINE_WIDTH_MAX = 100;
const LINE_WIDTH_STEP = 2;

const POLYLINE_ROUNDING_MIN = 10;
const POLYLINE_ROUNDING_MAX = 100;
const POLYLINE_ROUNDING_STEP = 10;

const ROTATION_STEP = 15;

// Status text follows the panel scale like the buttons.
function scaledStatusStyle(scale: number): React.CSSProperties | undefined {
    if (scale === 1) return undefined;
    const line = `${(14 * scale).toFixed(1)}rem`;
    return {
        fontSize: `${(11 * scale).toFixed(1)}rem`, lineHeight: line, height: line, flex: `0 0 ${line}`,
        marginTop: `${(8 * scale).toFixed(1)}rem`, marginLeft: `${(-76 * scale).toFixed(1)}rem`,
    };
}

// Undo, selection shape, size, polyline style and rotation.
export function AreaBulldozerSelectionSections({ text }: { text: SectionText }) {
    const { scale, compact } = React.useContext(ToolPanelContext);
    const undoLimit = useSafeValue("undoLimit$", undoLimit$, 5);
    const operation = useSafeValue("areaOperation$", areaOperation$, 0);
    const targetCount = useSafeValue("areaTargetCount$", areaTargetCount$, 0);
    const confirming = useSafeValue("areaConfirmation$", areaConfirmation$, false);
    const setOperation = (value: number) => trigger(mod.id, "setAreaOperation", value);
    const deletionUndoCount = useSafeValue("deletionUndoCount$", deletionUndoCount$, 0);
    const undoPreviewTotal = useSafeValue("undoPreviewTotal$", undoPreviewTotal$, 0);
    const undoPreviewWithoutUndo = useSafeValue("undoPreviewWithoutUndo$", undoPreviewWithoutUndo$, 0);
    const undoPreviewWithoutUndoKinds = useSafeValue("undoPreviewWithoutUndoKinds$", undoPreviewWithoutUndoKinds$, 0);
    const lastDeletionWithoutUndo = useSafeValue("lastDeletionWithoutUndo$", lastDeletionWithoutUndo$, 0);
    const lastUndoRestored = useSafeValue("lastUndoRestored$", lastUndoRestored$, 0);
    const lastUndoSkipped = useSafeValue("lastUndoSkipped$", lastUndoSkipped$, 0);
    const deletionUndoSteps = useSafeValue("deletionUndoSteps$", deletionUndoSteps$, 0);
    const undoPreviewHidden = useSafeValue("undoPreviewHidden$", undoPreviewHidden$, 0);
    const showStatusSelected = useSafeValue("showStatusSelected$", showStatusSelected$, true);
    const showStatusUndo = useSafeValue("showStatusUndo$", showStatusUndo$, true);
    const showStatusHidden = useSafeValue("showStatusHidden$", showStatusHidden$, true);
    const brushRadius = useSafeValue("brushRadius$", brushRadius$, 30);
    const selectionShape = useSafeValue("selectionShape$", selectionShape$, SHAPE_CIRCLE);
    const freeAreaPolygon = useSafeValue("freeAreaPolygon$", freeAreaPolygon$, false);
    const freeAreaPolygonPointCount = useSafeValue("freeAreaPolygonPointCount$", freeAreaPolygonPointCount$, 0);
    const lineWidth = useSafeValue("lineWidth$", lineWidth$, 10);
    const useCurvedPolyline = useSafeValue("useCurvedPolyline$", useCurvedPolyline$, false);
    const polylineRounding = useSafeValue("polylineRounding$", polylineRounding$, 50);
    const squareRotationDegrees = useSafeValue("squareRotationDegrees$", squareRotationDegrees$, 0);

    const unsupportedKinds = undoPreviewWithoutUndoKinds === 0
        ? ""
        : UNDO_PREVIEW_KIND_LABELS.filter((_, index) => (undoPreviewWithoutUndoKinds & (1 << index)) !== 0)
            .map(([key, fallback]) => text(key, fallback))
            .join(" · ");

    // Each part can be switched off in the options window.
    const showPreviewWithoutUndo = showStatusUndo && undoPreviewWithoutUndo > 0;
    const selectionPreview = undoPreviewTotal === 0 ? "" : [
        showStatusSelected && operation === 0
            ? text("UndoPreviewSelection", "{total} selected").replace("{total}", String(undoPreviewTotal))
            : "",
        showPreviewWithoutUndo
            ? text("UndoPreviewWithoutUndo", "{count} without undo").replace("{count}", String(undoPreviewWithoutUndo))
            : "",
        showStatusHidden && undoPreviewHidden > 0
            ? text("UndoPreviewHidden", "{count} hidden").replace("{count}", String(undoPreviewHidden))
            : "",
    ].filter(Boolean).join(" · ");

    let undoResult = "";
    if (showStatusUndo && (lastUndoRestored > 0 || lastUndoSkipped > 0)) {
        undoResult = lastUndoSkipped > 0
            ? text("UndoResult", "Undo: {restored} restored · {skipped} skipped")
                .replace("{restored}", String(lastUndoRestored))
                .replace("{skipped}", String(lastUndoSkipped))
            : text("UndoResultRestored", "Undo: {restored} restored")
                .replace("{restored}", String(lastUndoRestored));
    }

    const deletionStatus = showStatusUndo && lastDeletionWithoutUndo > 0
        ? text("DeletedWithoutUndo", "Deleted without undo: {count}")
            .replace("{count}", String(lastDeletionWithoutUndo))
        : "";
    // The live selection count wins; the last deletion result shows when nothing is selected.
    const selectionStatus = selectionPreview || deletionStatus;
    const selectionStatusWarning = selectionPreview ? showPreviewWithoutUndo : deletionStatus !== "";
    const selectionDetails = [selectionPreview ? deletionStatus : "", showPreviewWithoutUndo ? unsupportedKinds : ""]
        .filter(Boolean)
        .join(" · ");

    const setRadius = (next: number) =>
        trigger(
            mod.id,
            BindingKeys.setBrushRadius,
            clamp(next, RADIUS_MIN, RADIUS_MAX)
        );

    const setLineWidth = (next: number) =>
        trigger(
            mod.id,
            BindingKeys.setLineWidth,
            clamp(next, LINE_WIDTH_MIN, LINE_WIDTH_MAX)
        );

    const setCurvedPolyline = (enabled: boolean) =>
        trigger(
            mod.id,
            BindingKeys.setUseCurvedPolyline,
            enabled
        );

    const setPolylineRounding = (next: number) =>
        trigger(
            mod.id,
            BindingKeys.setPolylineRounding,
            clamp(
                next,
                POLYLINE_ROUNDING_MIN,
                POLYLINE_ROUNDING_MAX
            )
        );

    const setShape = (shape: number) => {
        if (freeAreaPolygon) {
            trigger(
                mod.id,
                "setFreeAreaPolygon",
                false
            );
        }

        trigger(
            mod.id,
            BindingKeys.setSelectionShape,
            shape
        );
    };

    const setFreeAreaPolygon = () => {
        trigger(
            mod.id,
            "setFreeAreaPolygon",
            true
        );
    };

    const setRotation = (next: number) =>
        trigger(
            mod.id,
            BindingKeys.setSquareRotationDegrees,
            ((next % 360) + 360) % 360
        );

    const isFreeAreaPolygon =
        freeAreaPolygon;

    const isPolyline =
        selectionShape === SHAPE_POLYLINE &&
        !isFreeAreaPolygon;

    const isSquare =
        selectionShape === SHAPE_SQUARE &&
        !isFreeAreaPolygon;

    const isTriangle =
        selectionShape === SHAPE_TRIANGLE &&
        !isFreeAreaPolygon;

    const isCircle =
        selectionShape === SHAPE_CIRCLE &&
        !isFreeAreaPolygon;

    const isRotatable =
        isSquare || isTriangle;

    const usesCorridorWidth =
        isPolyline;

    const sizeTitle = isPolyline
        ? text(
            "MultiPointLineWidth",
            "Multi-point line width"
        )
        : isSquare
            ? text(
                "HalfSide",
                "Square size"
            )
            : isTriangle
                ? text(
                    "TriangleSize",
                    "Triangle size"
                )
                : text(
                    "Radius",
                    "Radius"
                );

    return (
        <>
            <CompactToolSection title={text("Selection", "Selection")} titleClassName={styles.selectionTitle} titleOffset={-11}>
                <div
                    className={styles.selectionControls}
                    style={{ width: `${MAIN_FILTER_COLUMNS * (iconButtonSize(compact, scale) + 4)}rem` }}
                >
                    <div className={styles.selectionButtons}>
                        <IconToolButton
                            icon="undo"
                            disabled={deletionUndoCount === 0}
                            tooltipTitle={text("UndoDeletion", "Undo last deletion")}
                            tooltipText={[
                                text(
                                    "UndoDeletionTooltip",
                                    "Undoes the last bulldoze action ({count}). Buildings are rebuilt. Passenger cars and their trailers are restored where possible. Roads, pedestrian paths and railway tracks are restored with their connections."
                                ).replace("{count}", String(deletionUndoCount)),
                                text(
                                    "UndoDeletionSteps",
                                    "Steps available: {steps} of {max}. Changing a filter clears the undo history."
                                )
                                    .replace("{steps}", String(deletionUndoSteps))
                                    .replace("{max}", String(undoLimit)),
                            ].join(" ")}
                            onSelect={() => trigger(mod.id, BindingKeys.undoDeletion)}
                        />
                        <IconToolButton icon="combine" selected={operation !== 0}
                            tooltipTitle={text("CombineAreas", "Combine areas")}
                            tooltipText={text("CombineHelp", "Mark objects, then use + or − to adjust the selection. Select the checkmark to prepare deletion.")}
                            onSelect={() => setOperation(operation === 0 ? 1 : 0)} />
                        <div className={styles.selectionShapes}>
                            <IconToolButton
                                icon="circle"
                                selected={isCircle}
                                tooltipTitle={text("Circle", "Circle")}
                                tooltipText={text(
                                    "CircleTooltip",
                                    "Round selection area around the cursor."
                                )}
                                onSelect={() => setShape(SHAPE_CIRCLE)}
                            />

                            <IconToolButton
                                icon="square"
                                selected={isSquare}
                                tooltipTitle={text("Square", "Square")}
                                tooltipText={text(
                                    "SquareTooltip",
                                    "Square selection area, rotatable by holding the right mouse button."
                                )}
                                onSelect={() => setShape(SHAPE_SQUARE)}
                            />

                            <IconToolButton
                                icon="triangle"
                                selected={isTriangle}
                                tooltipTitle={text("Triangle", "Triangle")}
                                tooltipText={text(
                                    "TriangleTooltip",
                                    "Equilateral selection area around the cursor. Size is measured from the center to a corner. Hold the right mouse button and move horizontally to rotate it."
                                )}
                                onSelect={() => setShape(SHAPE_TRIANGLE)}
                            />

                            <IconToolButton
                                icon="polyline"
                                selected={isPolyline}
                                tooltipTitle={text(
                                    "MultiPointLine",
                                    "Multi-point line"
                                )}
                                tooltipText={text(
                                    "MultiPointLineTooltip",
                                    "Corridor using 2 to 25 points with straight or rounded transitions. Left click adds points. Double-click the final point to finish and delete. Right click removes the last point; Esc cancels the whole selection."
                                )}
                                onSelect={() => setShape(SHAPE_POLYLINE)}
                            />

                            <IconToolButton
                                icon="polygon"
                                selected={isFreeAreaPolygon}
                                tooltipTitle={text(
                                    "FreeAreaPolygon",
                                    "Freeform area"
                                )}
                                tooltipText={text(
                                    "FreeAreaPolygonTooltip",
                                    "Define a freeform deletion area using an unlimited number of corner points. Left-click to place points. Click the first point or double-click to close the polygon and delete everything inside it. Right-click removes the last point, and Esc cancels the current selection. Self-intersecting edges are prevented automatically."
                                )}
                                onSelect={setFreeAreaPolygon}
                            />
                        </div>
                    </div>
                    {operation !== 0 && (
                        <div className={styles.selectionButtons} style={{ marginTop: "4rem" }}>
                            <span className={confirming ? styles.undoWarning : styles.undoStatus}
                                style={{ fontSize: `${10 * scale}rem`, lineHeight: `${13 * scale}rem`, flex: "1 1 0", minWidth: 0, whiteSpace: "normal" }}>
                                {confirming ? text("AreaConfirm", "Confirm") : showStatusSelected && targetCount > 0
                                    ? text("UndoPreviewSelection", "{total} selected").replace("{total}", String(targetCount))
                                    : ""}
                            </span>
                            <div className={styles.selectionShapes}>
                                <IconToolButton icon="replaceArea" selected={operation === 1}
                                    tooltipTitle={text("AreaReplace", "Replace selection")}
                                    onSelect={() => setOperation(1)} />
                                <IconToolButton icon="plus" selected={operation === 2}
                                    tooltipTitle={text("AreaAdd", "Add area")}
                                    onSelect={() => setOperation(2)} />
                                <IconToolButton icon="minus" selected={operation === 3}
                                    tooltipTitle={text("AreaRemove", "Subtract area")}
                                    onSelect={() => setOperation(3)} />
                                <IconToolButton icon="reviewArea" selected={operation === 4} disabled={!targetCount}
                                    tooltipTitle={text("AreaReview", "Confirm selection")}
                                    tooltipText={text("AreaApply", "Click on the map to delete the highlighted selection. Press Esc to discard it.")}
                                    onSelect={() => setOperation(4)} />
                                <IconToolButton icon="clearArea" tooltipTitle={text("AreaClear", "Discard selection")}
                                    onSelect={() => setOperation(5)} />
                            </div>
                        </div>
                    )}
                    {operation === 4 && (
                        <div style={{ fontSize: `${11 * scale}rem`, whiteSpace: "normal", color: "#ffcd73" }}>
                            {text("AreaApply", "Click on the map to delete the highlighted selection. Press Esc to discard it.")}
                        </div>
                    )}
                    <div className={styles.selectionStatusRow} style={scaledStatusStyle(scale)}>
                        <div className={styles.undoStatusColumn}>
                            {undoResult && (
                                <AreaBulldozerTooltip title={undoResult}>
                                    <span
                                        className={lastUndoSkipped > 0 ? styles.undoWarning : styles.undoStatus}
                                        tabIndex={0}
                                    >
                                        {undoResult}
                                    </span>
                                </AreaBulldozerTooltip>
                            )}
                        </div>
                        <div className={styles.selectionStatusColumn}>
                            {selectionStatus && (
                                <AreaBulldozerTooltip title={selectionStatus} description={selectionDetails}>
                                    <span
                                        className={selectionStatusWarning
                                            ? styles.undoWarning
                                            : styles.undoStatus}
                                        tabIndex={0}
                                    >
                                        {selectionStatus}
                                    </span>
                                </AreaBulldozerTooltip>
                            )}
                        </div>
                    </div>
                </div>
            </CompactToolSection>

            {!isFreeAreaPolygon && (
                <CompactToolSection title={sizeTitle}>
                    {usesCorridorWidth ? (
                        <Stepper
                            value={`${lineWidth} m`}
                            decreaseTooltip={text(
                                "DecreaseLineWidth",
                                "Make corridor narrower"
                            )}
                            increaseTooltip={text(
                                "IncreaseLineWidth",
                                "Make corridor wider"
                            )}
                            onDecrease={() =>
                                setLineWidth(
                                    lineWidth -
                                    LINE_WIDTH_STEP
                                )
                            }
                            onIncrease={() =>
                                setLineWidth(
                                    lineWidth +
                                    LINE_WIDTH_STEP
                                )
                            }
                        />
                    ) : (
                        <Stepper
                            value={`${brushRadius} m`}
                            decreaseTooltip={text(
                                "DecreaseSize",
                                "Shrink selection"
                            )}
                            increaseTooltip={text(
                                "IncreaseSize",
                                "Grow selection"
                            )}
                            onDecrease={() =>
                                setRadius(
                                    brushRadius -
                                    RADIUS_STEP
                                )
                            }
                            onIncrease={() =>
                                setRadius(
                                    brushRadius +
                                    RADIUS_STEP
                                )
                            }
                        />
                    )}
                </CompactToolSection>
            )}

            {isFreeAreaPolygon && (
                <CompactToolSection
                    title={
                        text(
                            "FreeAreaPolygon",
                            "Freeform area"
                        ) +
                        ` · ${freeAreaPolygonPointCount} ` +
                        text(
                            "PolygonPoints",
                            "points"
                        )
                    }
                >
                    <></>
                </CompactToolSection>
            )}

            {isPolyline && (
                <CompactToolSection title={text("PolylineStyle", "Line style")}>
                    <IconToolButton
                        icon="straight"
                        selected={!useCurvedPolyline}
                        tooltipTitle={text("PolylineStraight", "Straight")}
                        tooltipText={text(
                            "PolylineStraightTooltip",
                            "Connects all placed points with straight segments."
                        )}
                        onSelect={() => setCurvedPolyline(false)}
                    />

                    <IconToolButton
                        icon="curve"
                        selected={useCurvedPolyline}
                        tooltipTitle={text("PolylineCurved", "Curve")}
                        tooltipText={text(
                            "PolylineCurvedTooltip",
                            "Rounds the transitions between placed points. The curve stays controlled between the adjacent segments and does not overshoot."
                        )}
                        onSelect={() => setCurvedPolyline(true)}
                    />
                </CompactToolSection>
            )}

            {isPolyline && useCurvedPolyline && (
                <CompactToolSection title={text("PolylineRounding", "Curve rounding")}>
                    <Stepper
                        value={`${polylineRounding} %`}
                        decreaseTooltip={text(
                            "DecreasePolylineRounding",
                            "Decrease rounding"
                        )}
                        increaseTooltip={text(
                            "IncreasePolylineRounding",
                            "Increase rounding"
                        )}
                        onDecrease={() =>
                            setPolylineRounding(
                                polylineRounding -
                                POLYLINE_ROUNDING_STEP
                            )
                        }
                        onIncrease={() =>
                            setPolylineRounding(
                                polylineRounding +
                                POLYLINE_ROUNDING_STEP
                            )
                        }
                    />
                </CompactToolSection>
            )}

            {isRotatable && (
                <CompactToolSection title={text("Rotation", "Rotation")}>
                    <Stepper
                        narrow
                        value={`${Math.round(squareRotationDegrees)}°`}
                        decreaseTooltip={text(
                            "RotateLeft",
                            "Rotate counter-clockwise"
                        )}
                        increaseTooltip={text(
                            "RotateRight",
                            "Rotate clockwise"
                        )}
                        onDecrease={() =>
                            setRotation(
                                squareRotationDegrees -
                                ROTATION_STEP
                            )
                        }
                        onIncrease={() =>
                            setRotation(
                                squareRotationDegrees +
                                ROTATION_STEP
                            )
                        }
                    />
                </CompactToolSection>
            )}
        </>
    );
}
