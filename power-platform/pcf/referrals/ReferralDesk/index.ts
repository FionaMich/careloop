import { IInputs, IOutputs } from "./generated/ManifestTypes";
import { ReferralDesk as ReferralDeskView, ReferralDeskProps } from "./ReferralDesk";
import * as React from "react";

export class ReferralDesk implements ComponentFramework.ReactControl<IInputs, IOutputs> {
    public init(context: ComponentFramework.Context<IInputs>): void {
        context.mode.trackContainerResize(true);
        // The grid pages at 50; the desk groups every open referral, so it loads them all.
        context.parameters.referrals.paging.setPageSize(250);
    }

    public updateView(context: ComponentFramework.Context<IInputs>): React.ReactElement {
        const dataset = context.parameters.referrals;
        if (!dataset.loading && dataset.paging.hasNextPage) dataset.paging.loadNextPage();
        const props: ReferralDeskProps = {
            dataset,
            dark: context.fluentDesignLanguage?.isDarkTheme ?? false,
            open: (id) => void context.navigation.openForm({ entityName: dataset.getTargetEntityType(), entityId: id }),
        };
        return React.createElement(ReferralDeskView, props);
    }

    public getOutputs(): IOutputs {
        return {};
    }

    public destroy(): void {
        // The platform unmounts the React tree of a virtual control; nothing else to release.
    }
}
