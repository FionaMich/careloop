# CareLoop v1 demo script (three minutes)

Long form, 1920 x 1080, for the GitHub release demo-2026-12-11 of the careloop repository. Status: written 2026-12-11 from docs/demo/2026-12-11-careloop-v1-demo-script.md. Voice: Fiona Narrator when ElevenLabs credits allow; Kokoro bf_emma as the fallback.

Every picture is a screenshot already checked into the repository's README (synthetic data only, no keys, no real names). Avoid the heteronyms listed in scripts/script_md.py.

## Opening

### t01 (6 s)
- Narration: CareLoop. Chronic care between visits.
- Visuals: Title card on the ink background, coral accent line.
- On screen: CareLoop

### a01 (15 s)
- Narration: CareLoop keeps people with hypertension, diabetes and heart failure on track between visits. Patients log readings and medicines in an offline-first app. Everything you are about to see is synthetic data, built in four days.
- Visuals: Three phone screens side by side: today, readings, medicines.
- On screen: Synthetic data only

## Deployment

### d01 (13 s)
- Narration: Nothing is deployed by hand. A merge builds, scans and signs every image, commits the tags, and Argo CD syncs the cluster on Azure Kubernetes Service. Twelve applications, all synced and healthy.
- Visuals: Argo CD applications list.
- On screen: GitHub Actions, then Argo CD

### d02 (9 s)
- Narration: Five services and the gateway, each with its own Postgres database and a workload identity instead of a password.
- Visuals: kubectl get pods across the platform namespaces.
- On screen: One database per service

### d03 (6 s)
- Narration: Certificates come from Let's Encrypt, renewed by cert-manager.
- Visuals: The TLS certificate check.
- On screen: TLS from Let's Encrypt

## The clinician's view

### w01 (13 s)
- Narration: This is the clinician's view that Epic launches. A risk-sorted worklist with the reason behind every flag. No names in the worklist, and no identifiers in any URL.
- Visuals: Web app worklist.
- On screen: The reason behind every flag

### w02 (12 s)
- Narration: Open a patient and you get the between-visit picture: the open case, the Epic chart with a stale ribbon when Epic is unreachable, and medicines with their high-risk tags.
- Visuals: Patient view, panned top to bottom.
- On screen: The between-visit picture

### j01 (13 s)
- Narration: The whole caseload as a journey: programme, first flag, priority, outcome. Counts only, so no patient is identifiable, and it is one endpoint in the care-coordination service.
- Visuals: The patient journeys Sankey, light theme.
- On screen: Patient journeys

### j02 (5 s)
- Narration: It follows the clinician's theme.
- Visuals: The same Sankey in dark mode.
- On screen: Patient journeys

## Staff in Power Apps

### p01 (9 s)
- Narration: Staff work in Power Apps on Dataverse. The same cases, the same reasons, sorted by risk.
- Visuals: Power Apps worklist.
- On screen: Power Apps on Dataverse

### p02 (8 s)
- Narration: Accepting a referral goes through a Power Automate approval.
- Visuals: The approval flow.
- On screen: Power Automate approval

### p03 (8 s)
- Narration: And a data loss prevention policy keeps the environment to business connectors only.
- Visuals: The DLP policy.
- On screen: DLP policy

## The assistant

### s01 (15 s)
- Narration: The patient assistant never answers from memory. Keyword, vector and graph retrieval, a grader that can say no, one rewrite, then claim-by-claim verification before anything reaches the patient.
- Visuals: The one-turn smoke transcript against the real model.
- On screen: Retrieve, grade, verify

### s02 (11 s)
- Narration: Here the answer about daily weight cites a path through the knowledge graph, from furosemide to daily weight, plus the readings behind it. The verify step checks every claim before it goes out.
- Visuals: The two-turn smoke run, panned to the second answer.
- On screen: Hand over when unsure

### s03 (8 s)
- Narration: The graph links a patient's medicines to the guideline sections that apply to them.
- Visuals: The Neo4j graph expansion for Ruth.
- On screen: Knowledge graph

## Observability

### o01 (11 s)
- Narration: Every stage and model call is a span: stage names, counts and token counts, never text. The same spans reach LangSmith for evaluation,
- Visuals: LangSmith runs table.
- On screen: Spans, never text

### o02 (7 s)
- Narration: and Application Insights through one OpenTelemetry collector.
- Visuals: Application Insights query.
- On screen: One collector, two sinks

## Scaling

### l01 (14 s)
- Narration: Load tests run before every release. KEDA took the readings service from one pod to three in under three minutes, and the result got worse, because the database is the limit.
- Visuals: KEDA scale-out figure.
- On screen: KEDA scaled 1 to 3 pods

### l02 (8 s)
- Narration: That number is in the README, because a real answer beats a flattering one.
- Visuals: The k6 run on AKS.
- On screen: Honest numbers

## Close

### e01 (9 s)
- Narration: Every step is documented with its screenshots in the README. Thank you for watching.
- Visuals: End card with the repository address.
- On screen: github.com/FionaMich/careloop
