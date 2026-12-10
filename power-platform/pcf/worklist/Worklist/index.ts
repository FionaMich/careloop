import { IInputs, IOutputs } from "./generated/ManifestTypes";
import { Worklist as WorklistView, WorklistProps } from "./Worklist";
import * as React from "react";

export class Worklist implements ComponentFramework.ReactControl<IInputs, IOutputs> {
    private container?: HTMLDivElement;

    public init(context: ComponentFramework.Context<IInputs>): void {
        context.mode.trackContainerResize(true);
        // The grid pages at 50; the worklist needs every open case to count and sort correctly.
        context.parameters.cases.paging.setPageSize(250);
    }

    public updateView(context: ComponentFramework.Context<IInputs>): React.ReactElement {
        const dataset = context.parameters.cases;
        if (!dataset.loading && dataset.paging.hasNextPage) dataset.paging.loadNextPage();
        const props: WorklistProps = {
            dataset,
            dark: context.fluentDesignLanguage?.isDarkTheme ?? false,
            open: (id) => void context.navigation.openForm({ entityName: dataset.getTargetEntityType(), entityId: id }),
        };
        return React.createElement(WorklistView, props);
    }

    public getOutputs(): IOutputs {
        return {};
    }

    public destroy(): void {
        this.container = undefined;
    }
}
