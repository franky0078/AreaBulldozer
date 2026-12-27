import React, { useEffect } from "react";
import { ModuleRegistryExtend } from "cs2/modding";
import { useLocalization } from "cs2/l10n";
import styles from "./AreaBulldozerCompact.module.scss";
import { VanillaComponentResolver } from "./VanillaComponentResolver";
import { withChildren } from "./withChildren";
import { useSafeValue } from "./useSafeValue";
import { IconToolButton, PanelWidthScaler, ToolPanelContext } from "./AreaBulldozerToolPanelControls";
import { AreaBulldozerSelectionSections } from "./AreaBulldozerSelectionSections";
import { AreaBulldozerFilterSections } from "./AreaBulldozerFilterSections";
import {
    isToolActive$,
    launcherMode$,
    getToolPanelScale,
    uiScale$,
    useCompactToolPanel$,
    isEditorMode$,
} from "../bindings";
import {
    toggleToolWindow,
    useToolWindow,
} from "./AreaBulldozerColorEditorState";

// Shared controls live in AreaBulldozerToolPanelControls; kept here for existing imports.
export { CompactToolSection, iconButtonSize, toolIconSize } from "./AreaBulldozerToolPanelControls";

// Set to true only while debugging. Every UI console line goes through the game's logger,
// which sometimes throws a NullReferenceException in UnityLogger.Internal_WriteStream.
// Errors (console.error) are always written.
const DEBUG_LOG = false;

const UI_PREFIX = "AreaBulldozer.UI.";

const VANILLA_BULLDOZER_LAUNCHER_MODE = 1;

export const AreaBulldozerSections: ModuleRegistryExtend = (Component: any) => {
    return (props: any) => {
        const resolver = VanillaComponentResolver.instance;
        const Section = resolver.Section;

        const isToolActive = useSafeValue(
            "isToolActive$",
            isToolActive$,
            false
        );

        const launcherMode = useSafeValue(
            "launcherMode$",
            launcherMode$,
            0
        );

        const toolWindow = useToolWindow();
        const colorEditorOpen = toolWindow === "colors";
        const isEditorMode = useSafeValue("isEditorMode$", isEditorMode$, false);
        const compact = useSafeValue("useCompactToolPanel$", useCompactToolPanel$, false);

        const uiScalePercent = useSafeValue(
            "uiScale$",
            uiScale$,
            100
        );

        const { translate } = useLocalization();

        const text = (key: string, fallback: string) =>
            translate(`${UI_PREFIX}${key}`, fallback) ?? fallback;

        useEffect(() => {
            if (!isToolActive || !DEBUG_LOG) {
                return;
            }

            console.log(
                "[AreaBulldozer] Rendering sections. " +
                `Section=${typeof Section} ` +
                `ToolButtonTheme=${resolver.toolButtonTheme ? "ok" : "MISSING"} ` +
                `MouseToolOptionsTheme=${resolver.mouseToolOptionsTheme ? "ok" : "MISSING"} ` +
                `Tooltip=${typeof resolver.Tooltip}`
            );
        }, [isToolActive]);

        let result: JSX.Element | null = null;

        try {
            result = Component();
        }
        catch (error) {
            console.error(
                "[AreaBulldozer] MouseToolOptions (original) threw.",
                error
            );

            return null;
        }

        if (!isToolActive) {
            return result;
        }

        if (DEBUG_LOG && (result === null || result === undefined)) {
            console.log(
                "[AreaBulldozer] MouseToolOptions returned nothing - building own frame."
            );
        }

        if (typeof Section !== "function") {
            console.error(
                "[AreaBulldozer] Vanilla Section not available. Sections are skipped."
            );

            return result;
        }

        const scale = getToolPanelScale(uiScalePercent);

        const sections = (
            <ToolPanelContext.Provider key="area-bulldozer-sections" value={{ scale, compact }}>
                <PanelWidthScaler scale={scale} panelClass={resolver.mouseToolOptionsTheme?.mouseToolOptions} />
                {launcherMode !== VANILLA_BULLDOZER_LAUNCHER_MODE && !isEditorMode && (
                    <div className={styles.compactColorToolbar}>
                        <IconToolButton
                            icon="palette"
                            selected={colorEditorOpen}
                            tooltipTitle={
                                colorEditorOpen
                                    ? text(
                                        "CloseColorEditor",
                                        "Close color editor"
                                    )
                                    : text(
                                        "OpenColorEditor",
                                        "Open color editor"
                                    )
                            }
                            tooltipText={text(
                                "ColorEditorTooltip",
                                "Adjusts the selection, confirmation, deletion feedback, selected surface, and invalid polygon colors with a live preview."
                            )}
                            onSelect={() => toggleToolWindow("colors")}
                        />
                        <IconToolButton
                            icon="gear"
                            selected={toolWindow === "options"}
                            tooltipTitle={text("ToolOptionsTitle", "Options")}
                            onSelect={() => toggleToolWindow("options")}
                        />
                    </div>
                )}

                <AreaBulldozerSelectionSections text={text} />
                <AreaBulldozerFilterSections text={text} />
            </ToolPanelContext.Provider>
        );

        try {
            if (!result) {
                return (
                    <div className={resolver.mouseToolOptionsTheme?.mouseToolOptions}>
                        {[sections]}
                    </div>
                );
            }

            return withChildren(result, [], [sections]);
        }
        catch (error) {
            console.error(
                "[AreaBulldozer] Sections could not be attached.",
                error
            );

            return result;
        }
    };
};