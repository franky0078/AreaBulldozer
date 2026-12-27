import React from "react";
import styles from "./AreaBulldozerCompact.module.scss";
import { VanillaComponentResolver } from "./VanillaComponentResolver";
import { AreaBulldozerIcon, AreaBulldozerIconType } from "./AreaBulldozerIcons";
import { AreaBulldozerTooltip } from "./AreaBulldozerTooltip";

// Shared building blocks of the tool panel sections.
export type SectionText = (key: string, fallback: string) => string;

const BASE_FIELD = 50;

export const ToolPanelContext = React.createContext({ scale: 1, compact: false });

export function clamp(value: number, min: number, max: number) {
    return Math.min(max, Math.max(min, value));
}

interface IconToolButtonProps {
    icon: AreaBulldozerIconType;
    selected?: boolean;
    disabled?: boolean;
    faded?: boolean;
    marker?: boolean;
    tooltipTitle: string;
    tooltipText?: string;
    onSelect: () => void;
}

export function iconButtonSize(compact: boolean, scale: number): number {
    return Number(((compact ? 24 : 28) * scale).toFixed(1));
}

export function toolIconSize(compact: boolean, scale: number, extraSize = 0): number {
    return ((compact ? 16 : 18) + extraSize) * scale;
}

export function IconToolButton({
    icon,
    selected = false,
    disabled = false,
    faded = false,
    marker = false,
    tooltipTitle,
    tooltipText,
    onSelect,
}: IconToolButtonProps) {
    const resolver = VanillaComponentResolver.instance;
    const theme = resolver.toolButtonTheme;
    const { scale, compact } = React.useContext(ToolPanelContext);
    const buttonSize = iconButtonSize(compact, scale);

    const buttonStyle: React.CSSProperties = {
        width: `${buttonSize.toFixed(1)}rem`,
        height: `${buttonSize.toFixed(1)}rem`,
    };

    const iconSize = toolIconSize(compact, scale);
    const iconStyle: React.CSSProperties = {
        width: `${iconSize.toFixed(1)}rem`,
        height: `${iconSize.toFixed(1)}rem`,
    };

    const className = [
        theme?.button ?? "",
        styles.iconButton,
        selected
            ? marker
                ? styles.iconButtonMarkerSelected
                : styles.iconButtonSelected
            : "",
        disabled ? styles.iconButtonDisabled : "",
        disabled && faded ? styles.iconButtonFaded : "",
    ]
        .filter(Boolean)
        .join(" ");

    const button = (
        <button
            type="button"
            className={className}
            style={buttonStyle}
            aria-label={tooltipTitle}
            aria-pressed={selected}
            aria-disabled={disabled}
            onClick={(event) => {
                event.preventDefault();
                event.stopPropagation();

                if (!disabled) {
                    onSelect();
                }
            }}
        >
            <span className={styles.iconGraphic} style={iconStyle}>
                <AreaBulldozerIcon type={icon} />
            </span>
        </button>
    );

    return <AreaBulldozerTooltip title={tooltipTitle} description={tooltipText}>{button}</AreaBulldozerTooltip>;
}

export function CompactToolSection({
    title,
    children,
    compact,
    scale,
    titleClassName,
    titleOffset,
}: {
    title: string;
    children: JSX.Element | JSX.Element[];
    compact?: boolean;
    scale?: number;
    titleClassName?: string;
    titleOffset?: number;
}) {
    const Section = VanillaComponentResolver.instance.Section;
    const context = React.useContext(ToolPanelContext);
    const panel = { compact: context.compact, scale: scale ?? context.scale };
    const isCompact = compact ?? panel.compact;
    const titleClasses = [
        isCompact ? styles.sectionTitle : "",
        titleClassName,
    ].filter(Boolean).join(" ");
    // Compact titles have a fixed size; normal titles scale relative to the game's title font.
    const titleStyle: React.CSSProperties | undefined = panel.scale === 1
        ? undefined
        : {
            fontSize: isCompact ? `${(14 * panel.scale).toFixed(1)}rem` : `${panel.scale.toFixed(3)}em`,
            top: titleOffset === undefined ? undefined : `${(titleOffset * panel.scale).toFixed(1)}rem`,
        };
    const sectionTitle = titleClasses || titleStyle
        ? <span className={titleClasses || undefined} style={titleStyle}>{title}</span>
        : title;

    return (
        <Section title={sectionTitle}>
            {children}
        </Section>
    );
}

// The game's tool panel has a fixed width; widen or narrow it with the panel scale.
export function PanelWidthScaler({ scale, panelClass }: { scale: number; panelClass?: string }) {
    const marker = React.useRef<HTMLDivElement>(null);

    React.useLayoutEffect(() => {
        const container = marker.current?.parentElement ?? null;
        const themeClass = panelClass?.split(" ").find(Boolean);
        let panel: HTMLElement | null = container;
        while (panel && themeClass && !panel.classList?.contains(themeClass)) {
            panel = panel.parentElement;
        }

        const targets = [container, panel].filter(
            (element, index, all): element is HTMLElement => !!element && all.indexOf(element) === index);
        const reset = () => targets.forEach(element => {
            element.style.width = "";
            element.style.minWidth = "";
            element.style.maxWidth = "";
        });

        reset();
        if (scale !== 1) {
            // Measure every element at its natural width first, then apply.
            const widths = targets.map(element => element.getBoundingClientRect().width * scale);
            targets.forEach((element, index) => {
                if (widths[index] <= 0) return;
                const width = `${widths[index].toFixed(1)}px`;
                element.style.width = width;
                element.style.minWidth = width;
                element.style.maxWidth = width;
            });
        }

        return reset;
    }, [scale, panelClass]);

    return <div ref={marker} style={{ display: "none" }} />;
}

interface StepperProps {
    value: string;
    narrow?: boolean;
    wide?: boolean;
    decreaseTooltip: string;
    increaseTooltip: string;
    tooltipText?: string;
    onDecrease: () => void;
    onIncrease: () => void;
}

// Read-only value box in the style of the stepper field.
export function ValueField({ value }: { value: string }) {
    const { scale, compact } = React.useContext(ToolPanelContext);
    const fontSize = compact ? 11 : 12;
    const style: React.CSSProperties = {
        minWidth: `${(84 * scale).toFixed(1)}rem`,
        height: `${iconButtonSize(compact, scale).toFixed(1)}rem`,
        fontSize: `${(fontSize * scale).toFixed(1)}rem`,
    };

    return (
        <div className={[styles.valueFieldWide, styles.valueField].join(" ")} style={style}>
            {value}
        </div>
    );
}

export function Stepper({
    value,
    narrow = false,
    wide = false,
    decreaseTooltip,
    increaseTooltip,
    tooltipText,
    onDecrease,
    onIncrease,
}: StepperProps) {
    const numberFieldClass =
        VanillaComponentResolver.instance.mouseToolOptionsTheme?.numberField;

    const { scale, compact } = React.useContext(ToolPanelContext);
    const buttonSize = iconButtonSize(compact, scale);

    const fieldWidth = wide ? 84 : narrow ? BASE_FIELD * 0.85 : BASE_FIELD;
    const fontSize = compact ? 11 : 12;
    const fittedFontSize = wide && value.length > 13 ? fontSize - 1 : fontSize;
    const fieldStyle: React.CSSProperties = {
        minWidth: `${(fieldWidth * scale).toFixed(1)}rem`,
        height: `${buttonSize.toFixed(1)}rem`,
        fontSize: `${(fittedFontSize * scale).toFixed(1)}rem`,
    };

    return (
        <>
            <IconToolButton
                icon="minus"
                tooltipTitle={decreaseTooltip}
                tooltipText={tooltipText}
                onSelect={onDecrease}
            />

            <div
                className={[
                    wide ? styles.valueFieldWide : numberFieldClass ?? "",
                    styles.valueField,
                    narrow ? styles.valueFieldNarrow : "",
                ]
                    .filter(Boolean)
                    .join(" ")}
                style={fieldStyle}
            >
                {value}
            </div>

            <IconToolButton
                icon="plus"
                tooltipTitle={increaseTooltip}
                tooltipText={tooltipText}
                onSelect={onIncrease}
            />
        </>
    );
}
