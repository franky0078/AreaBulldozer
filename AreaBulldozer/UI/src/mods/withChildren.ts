import React from "react";

// Children always stay an array so other mods (e.g. Better Bulldozer) can append with push().
export function withChildren(
    result: React.ReactElement,
    before: React.ReactNode[],
    after: React.ReactNode[]
): React.ReactElement {
    return React.cloneElement(result, {
        children: [
            ...before,
            ...React.Children.toArray(result.props?.children),
            ...after,
        ],
    });
}
