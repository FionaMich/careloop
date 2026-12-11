// What each scene of the CareLoop v1 demo shows. Pictures in remotion/public/careloop are copies of the README
// screenshots in .github/readme, already checked for synthetic data and no secrets.
export type Visual =
	| {kind: 'title'; title: string; sub: string}
	| {kind: 'end'; title: string; sub: string}
	| {kind: 'phones'; srcs: string[]}
	// A screenshot in a window frame; tall pictures pan down over the scene, wide ones zoom in gently.
	| {kind: 'shot'; src: string; move?: 'pan' | 'zoom'; bare?: boolean}
	// Real command output from the cluster, typed in line by line.
	| {kind: 'term'; title: string; lines: string[]};

export const visuals: Record<string, Visual> = {
	t01: {kind: 'title', title: 'CareLoop', sub: 'Chronic care between visits, connected to Epic'},
	a01: {kind: 'phones', srcs: ['01-today-light', '02-readings-light', '03-medicines-light']},
	d01: {kind: 'term', title: 'aks-careloop-dev-cus, 11 December 2026', lines: ["$ kubectl get applications -n argocd", "NAME                         SYNC STATUS   HEALTH STATUS", "argo-rollouts                Synced        Healthy", "careloop-assistant           Synced        Healthy", "careloop-care-coordination   Synced        Healthy", "careloop-care-record         Synced        Healthy", "careloop-epic-integration    Synced        Healthy", "careloop-gateway             Synced        Healthy", "careloop-readings            Synced        Healthy", "cert-manager                 Synced        Healthy", "cluster-issuer               Synced        Healthy", "ingress-nginx                Synced        Healthy", "observability                Synced        Healthy", "root                         Synced        Healthy"]},
	d02: {kind: 'term', title: 'namespace careloop', lines: ["$ kubectl get pods -n careloop", "NAME                                 READY  STATUS    AGE", "assistant-7898f5d55f-2hjbs           1/1    Running   48m", "care-coordination-54598dd996-f4mqr   1/1    Running   48m", "care-record-d4f96bff-hllp5           1/1    Running   49m", "epic-integration-5c9b694ddd-tcqjg    1/1    Running   47m", "gateway-ffcf85689-dpjbr              1/1    Running   49m", "readings-84b998c8bd-rgtgc            1/1    Running   48m", "", "$ kubectl get sa -n careloop   # Entra workload identity, no password", "NAME                 WORKLOAD-IDENTITY", "assistant            33dc0343-...   -> its own Postgres database", "care-coordination    25a3ce38-...   -> its own Postgres database", "care-record          3d85be70-...   -> its own Postgres database", "epic-integration     3e429a56-...   -> its own Postgres database", "readings             26a7cd4e-...   -> its own Postgres database"]},
	d03: {kind: 'shot', src: '06-tls', bare: true},
	w01: {kind: 'shot', src: '04-worklist'},
	w02: {kind: 'shot', src: '02-patient-view-light', move: 'pan'},
	j01: {kind: 'shot', src: '05-journeys-light'},
	j02: {kind: 'shot', src: '06-journeys-dark'},
	p01: {kind: 'shot', src: '01-worklist'},
	p02: {kind: 'shot', src: '05-approval-flow'},
	p03: {kind: 'shot', src: '07-dlp-policy'},
	s01: {kind: 'shot', src: '01-live-smoke', bare: true},
	s02: {kind: 'shot', src: '04-pipeline-smoke', move: 'pan'},
	s03: {kind: 'shot', src: '03-graph-expansion-ruth'},
	o01: {kind: 'shot', src: '05-langsmith-runs', bare: true},
	o02: {kind: 'shot', src: '08-app-insights', bare: true},
	l01: {kind: 'shot', src: '07-keda-scale-out', bare: true},
	l02: {kind: 'shot', src: '05-k6-aks', bare: true},
	e01: {kind: 'end', title: 'github.com/FionaMich/careloop', sub: 'Every step documented, with its screenshots'},
};

// Natural pixel sizes, so the frame can place and pan each picture without loading it first.
export const sizes: Record<string, [number, number]> = {
	'01-today-light': [780, 1688], '02-readings-light': [780, 1688], '03-medicines-light': [780, 1688],
	'02-argocd-sync': [1390, 804], '01-platform-pods': [1047, 738], '06-tls': [1400, 474],
	'04-worklist': [1280, 860], '02-patient-view-light': [1280, 1382], '05-journeys-light': [1440, 900], '06-journeys-dark': [1440, 900],
	'01-worklist': [1299, 599], '05-approval-flow': [1299, 599], '07-dlp-policy': [999, 499],
	'04-pipeline-smoke': [1120, 1072], '01-live-smoke': [776, 496], '03-graph-expansion-ruth': [1299, 655],
	'05-langsmith-runs': [1400, 580], '08-app-insights': [1400, 620], '07-keda-scale-out': [1400, 560], '05-k6-aks': [1273, 386],
};
