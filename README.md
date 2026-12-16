# CareLoop

Chronic care between visits, for a fictional US health system connected to Epic. CareLoop keeps people with hypertension, diabetes and heart failure on track between appointments, and makes sure no abnormal reading or referral is lost.

**Every record in this repository is synthetic.** No real patient data is used anywhere, and every screen and generated document says so.

## At a glance

| | |
| --- | --- |
| Problem | Between visits, home readings go unread, medicines get missed and referrals fall through the cracks. The care team finds out at the next appointment, or in the emergency department. |
| What CareLoop does | Patients record readings and medicines in an offline-first app. Clinician-set thresholds turn readings into alerts. Alerts become cases on a risk-sorted worklist with the reason behind every flag. Clinicians see it inside Epic (SMART on FHIR, CDS Hooks) and in a Power Apps worklist. An assistant answers patients from their own care plan, with citations, and hands over to a person when unsure. |
| Shape | Eight C# microservices on .NET 10, each with its own PostgreSQL database, talking through versioned events with a transactional outbox and idempotent consumers; a YARP gateway in front; Python lab services for imaging and biosignals; React Native app; Power Apps for staff. |
| Runs on | Docker Compose on a laptop (`make up`); Azure Kubernetes Service in Central US through GitHub Actions, Terraform with OIDC and Argo CD. |
| AI | Claude through Anthropic's API with US-only processing, behind a safety gate; one retrieval pipeline (hybrid search, knowledge graph, corrective retrieval, claim-by-claim verification); every model call has a call card; every AI action is logged. |
| Proof | `make test-all` runs unit, integration, edge-case, end-to-end, contract, evaluation, chaos and load tests. Every edge case has an ID and a test with that ID; `make test-edge` prints the table. |

Status: closed on 14 December 2026 with CareLoop v1 (the core product and the Epic integration, including a live read of the Epic sandbox through SMART Backend Services), v2 (the Imaging Lab), v3 (the Biosignals Lab, the CareLoop Connector and clinician licence checks against a Verified ID fake) and the v4 chaincode, tested on a real four-organisation Fabric network in CI. The sections below describe the whole design; "How this was built" says what exists, and "Future work" lists what was designed but not built.

## Platforms and accounts, and what CareLoop builds on each

| Platform | What it is | What CareLoop builds there | Why this one |
| --- | --- | --- | --- |
| Microsoft Azure | Microsoft's cloud. CareLoop uses one tenant (identity directory) and one subscription (billing boundary) in Central US | AKS cluster for the services, PostgreSQL Flexible Server (one server, a database per service), Service Bus for events, Container Registry for signed images, Key Vault for secrets, Log Analytics and Application Insights for telemetry, a monthly budget with alerts | The C# and Azure pairing healthcare employers ask for; Entra ID, Power Platform and Foundry live in the same cloud |
| GitHub | Source control, issues, Actions, releases | The repository, one milestone per phase, tickets as issues, CI (guards, build, tests, edge-case table, image scans), the plan and deploy workflows that reach Azure through OIDC with no stored keys, releases with demo videos | GitOps: a merged pull request is the only path to the cluster |
| Epic on FHIR (open.epic) | Epic's developer programme: a sandbox Epic instance, FHIR R4 APIs, SMART on FHIR app registration, CDS Hooks and test patients | The `CareLoop Clinician` SMART on FHIR app (public client with PKCE), which launches inside the clinician's Epic chart, reads the patient's problems, medications, vitals, labs, allergies, care plan, encounters, goals and referrals, and shows CareLoop's between-visit picture; CDS Hooks cards for care gaps; an MCP server wrapping the same reads for CareLoop's agents; a backend services app that reads the sandbox with no sign-in | Epic is the record system of most large US health systems; a product that cannot live inside Epic does not get used |
| Anthropic (Claude API) | Hosted Claude models | The patient assistant and the lab agents' language steps, every call behind a safety gate and a call card, `inference_geo: "us"` so processing stays in the US | One provider for laptop and cloud; strong instruction following for cited, refuse-when-unsure answers |
| LangSmith | Tracing and evaluation for agents | Traces of every assistant turn: each retrieval stage and model call with hit counts, token counts and timings, and no prompt or answer text | A trace shows why the assistant said something without storing what was said |
| Microsoft Power Platform | Low-code apps and automation on Dataverse | The care-team worklist and referral desk as a model-driven app, approvals through Power Automate, data loss prevention policies | Clinicians and care coordinators already work in it; the staff app ships in hours, not weeks |
| Expo (React Native) | Build and distribution service for React Native apps | The patient app: medicines, reminders, readings, check-ins, case tracker, offline-first on encrypted SQLite | One codebase for iOS and Android; Expo handles signing and over-the-air updates |
| Docker | Containers | Every service as a multi-stage, non-root image; Compose runs the whole product on a laptop; Testcontainers starts real PostgreSQL and RabbitMQ for tests | The same image runs in tests, locally and on AKS |

Every account is opened the day it is needed, two-step verification is turned on first, and nothing is deployed by hand.

## Architecture

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/01-system-dark.png">
  <img alt="CareLoop system architecture. On the left, three front ends: the patient app (React Native), the clinician's SMART on FHIR app and CDS Hooks inside Epic, and the Power Apps worklist on Power Platform. The patient app and the Epic app call the YARP gateway over HTTPS; the gateway checks Entra ID tokens and routes to six services on AKS, each with its own PostgreSQL database: care-record, readings, epic-integration, imaging (Python), care-coordination and assistant. The gateway also feeds the Power Apps worklist sync. epic-integration reads the Epic on FHIR sandbox with FHIR R4; the assistant calls Claude through Anthropic's API with US-only processing. Services exchange events through Azure Service Bus (RabbitMQ locally), send OTLP telemetry to an OpenTelemetry Collector that exports to Application Insights, and the assistant sends agent traces to LangSmith. Bottom left, the Python labs: the Biosignals Lab, and the Imaging Lab whose ONNX model the imaging service loads." src=".github/readme/architecture/01-system.png">
</picture>

Drawn from what is deployed, not from the plan: the `ledger-gateway` and `biosignals` services run in Docker Compose and are tested, but they are not on AKS yet ([Future work](#future-work)), so they are not on the diagram. EHRbase (openEHR), Neo4j (GraphRAG), Ollama and the Hermes terminology server run in Docker Compose on a laptop only; on AKS their addresses are left empty and the services skip those steps.

Events carry identifiers only. A service that needs a name or a date of birth asks `care-record` through the gateway with the patient id. Each event is partitioned by patient id, so one patient's history stays in order while different patients are processed in parallel.

## Why each technology

| Choice | Why |
| --- | --- |
| .NET 10 minimal APIs, EF Core, Npgsql | The C# and Azure pairing many healthcare employers ask for; minimal APIs keep each service small enough to read in one sitting. |
| One PostgreSQL database per service | Ownership, not hardware: no service can read another's tables, so boundaries hold under deadline pressure. One server, many databases, until load or compliance says split (ADR 0003). |
| Wolverine with RabbitMQ locally and Azure Service Bus in the cloud | Transactional outbox and durable inbox out of the box, so a write and its event cannot disagree and a duplicate delivery does nothing. |
| YARP gateway | One front door for tokens, timeouts, rate limits and trace ids; services stay unaware of the outside. |
| Row-level security on `patient_id` | Defence in depth inside the database, so a bug in a query cannot widen what a session can see. |
| OpenTelemetry everywhere | One trace from the app to the database across every hop; the same exporter feeds Application Insights and LangSmith. |
| Claude through Anthropic's API, `inference_geo: "us"` | One provider for development and demo, US-only processing to match the residency register, keys only in user-secrets and Key Vault (ADR 0002). |
| Helm, Argo CD, Argo Rollouts, KEDA | Nothing reaches a cluster by hand; canaries roll back on SLO breach; workers scale on queue length and APIs on requests, including to zero. |
| Terraform with GitHub OIDC | No stored cloud keys; pull requests plan, approved merges apply. |
| React Native with Expo, encrypted SQLite | Patients lose signal; readings must save offline and sync with a written conflict rule per table. |
| Power Apps on Dataverse | The staff worklist is a model-driven app clinicians already know, with Power Automate approvals. |
| Hyperledger Fabric (v4) | Consent, referrals and AI provenance shared by four organisations that must not trust any one of them; only salted hashes and status on chain. |

## Testing

| Command | What it proves |
| --- | --- |
| `make test` | Unit tests, and integration tests against real PostgreSQL and RabbitMQ started by Testcontainers. |
| `make test-edge` | Every edge case by ID. A test named `EC_REC_001_...` carries the trait `Category=EdgeCase`; the report fails if any ID is red. |
| `make test-e2e` | Playwright journeys for the clinician web app in mock mode. A Maestro flow for the patient app is in `apps/mobile/.maestro/` but is not run by `make` yet; `make test-mobile` runs the app's unit tests (red-flag rules, sync queue, conflict rules). |
| `make test-contract` | Reserved for Pact contracts with ClaimFlow and PharmaTrace; there are none, because neither product calls CareLoop yet. It prints that and passes. |
| `make eval` | The assistant's 20-item golden set against `evals/thresholds.yaml` with a scripted model, plus the retrieval table (step 11). The Imaging Lab's thresholds are checked by `imaging-lab check-thresholds` (step 13). |
| `make chaos` | Not built. Toxiproxy fault injection is listed under Future work; the target prints that and passes. |
| `make load` | k6 against readings ingest (the busiest path), straight at the service because the gateway limits one client to 100 requests a minute; writes the summary to `artifacts/load/`. First result below under Scaling. |
| `make test-all` | All of the above, as CI runs it. |

Rules that keep tests trustworthy: fakes for every outside system (recorded Epic responses, fake senders), frozen clocks, fixed seeds, named personas shared by tests and demos ("Ruth, 72, heart failure, on warfarin"), property-based tests for parsers and rules (FsCheck), and test names that state the behaviour ("enrolling a deceased patient is refused").

A canary patient (`Canary Kipchoge`, MRN `CANARY-0001`) exists only so a test can prove that its name, email and MRN never reach a log, trace or queue message.

## Evaluation

The assistant's golden set (`evals/assistant/golden.jsonl`) holds 20 questions with the expected outcome (answer, refusal, handover or emergency path), the expected sources and the phrases an answer must never contain. `make eval` scores outcome correctness, source recall and must-not-contain, then retrieval recall@3 and MRR for keyword search, hybrid search, hybrid plus graph and the full corrective pipeline, so each stage's gain is visible. It runs with a scripted model, so it tests the pipeline and its rules rather than Claude; the live runs in step 11 cover the real model. The Imaging Lab has its own thresholds in the same file (AUROC, sensitivity, calibration, subgroup gaps, Dice, gate catch and false-alarm rates), checked against `labs/imaging/results/` and reported in step 13. Not built: a judge model scoring faithfulness and relevance against human labels, and cost per 100 conversations.

## Scaling

Services are stateless behind the gateway; state lives in each service's database and the queues. In dev, KEDA scales readings from one to three replicas on CPU, and the imaging worker from zero to two on the length of its Service Bus queue. Events are partitioned by patient id, so consumers can run in parallel without losing one patient's order. `make load` (on the laptop) and `make load-aks` (as a Job in the cluster) run k6 against readings ingest, the busiest path; the three runs below record requests per second, p95, error rate, replicas started, the bottleneck and what was done about it. The trade-off: microservices add network hops, eventual consistency and more to operate. This build accepts that to scale and deploy each service on its own, and keeps it in check with the outbox, idempotent handlers, tracing and per-service tests.

**First measurement, on the laptop (10 December 2026).** k6 ramped readings ingest from 20 to 300 requests a second for four and a half minutes against the Compose stack on a slow spinning disk.

| Measure | Result |
| --- | --- |
| Requests completed | 15,837 at 57 a second; 28,262 arrivals dropped because every virtual user was waiting |
| p95 latency | 11.6 s (median 0.47 s, minimum 13 ms) |
| Error rate | 46.9% |
| Bottleneck | Postgres. Commits took about 2 s on this disk, the readings pool grew until the server's 100 connection slots ran out (error 53300, 4,830 times), and care-coordination's sequential inbox consumer fell to under one message a second with a 6,600-message backlog |
| Fix | Every service's Npgsql pool is now capped at 20 by default in the shared platform, so one hot service cannot take the slots the other four need; the queue absorbed the spike instead of losing it (no dead letters); the per-patient-ordered consumer stays sequential by design and was not sharded by patient id. The same test ran again on AKS against Azure Database for PostgreSQL, below, where the disk is not the limit |

![k6 summary: 57 requests a second, p95 11.6 s, 47% failed, with the Postgres connection-slot error and the two-second COMMIT that explain it](.github/readme/12-compose-e2e/04-k6-baseline.jpg)

**Second measurement, on AKS (10 December 2026).** The same k6 script ran as a Job inside the cluster (`make load-aks`) against one readings replica, with Entra tokens for Postgres and events going out through Azure Service Bus. The database is the smallest burstable Flexible Server, Standard_B1ms.

| Measure | Result |
| --- | --- |
| Requests completed | 42,928 at 159 a second; 1,171 arrivals dropped (2.7%) when all 300 virtual users were busy during one six-second stall |
| p95 latency | 36 ms (median 9 ms, maximum 6.6 s) |
| Error rate | 0.03% (14 requests) |
| Bottleneck | Postgres again, at 60% CPU on one burstable vCPU with 39 connections; the stall is the server's write burst, not the service, whose pod stayed below 15% of its CPU limit |
| Fix | No change after this run. A second readings replica only helps with a bigger database tier, and the third run below confirms it |

A first run an hour earlier scored 62 requests a second with a p95 of 8 s, because a merge rebuilt every image and the canary replaced the readings pod mid-test; the deploy workflow now ignores Power Platform and app-only changes so a staff-app commit cannot roll the services.

![k6 summary from the AKS Job: 159 requests a second, p95 36 ms, 0.03% failed, 1,171 dropped iterations, with the Postgres CPU at 60% during the run](.github/readme/12b-aks-deploy/05-k6-aks.jpg)

**Third measurement, on AKS with KEDA (11 December 2026).** The readings chart now carries a KEDA ScaledObject with a CPU trigger (60% of the pod's CPU request, one to three replicas) in dev, and the same k6 Job ran again with it live.

| Measure | Result |
| --- | --- |
| Autoscaling | HPA target reached 171% of request; readings pods went from 1 to 2 at 08:04:54 and to 3 at 08:06:02, under three minutes into the ramp |
| Requests completed | 28,126 at 102 a second; 15,973 arrivals dropped |
| p95 latency | 7.9 s (median 8 ms, p90 53 ms, maximum 29.6 s) |
| Error rate | 0.70% |
| Bottleneck | Postgres B1ms at 92% CPU on 37 connections during the 300 requests a second stage, against 60% the day before with one replica. Three replicas tripled the concurrent queries on one burstable vCPU, so the autoscaler worked and the result got worse |
| Fix | The limit is the database. A General Purpose tier was not bought on the free trial, and the per-patient consumer was not sharded. This run shows that more readings replicas on their own do not help |

![KEDA scale-out evidence: the k6 summary beside a timeline of readings pods rising from one to three, with the Postgres CPU reading that explains the slower result](.github/readme/12b-aks-deploy/07-keda-scale-out.jpg)

![RabbitMQ management page during the run: care-coordination.inbox at 6,596 messages ready, 17 a second arriving and 0.4 a second delivered, every dead-letter queue at zero](.github/readme/12-compose-e2e/03-rabbitmq-backlog.jpg)

## Apps

| App | Who | What |
| --- | --- | --- |
| React Native (Expo) | Patients | Medicines and reminders, home readings, check-ins, a tracker for every open result or referral; works offline, never shows a booking as confirmed offline |
| SMART on FHIR web app | Clinicians, inside Epic | The patient's CareLoop picture next to the chart; a structured chronic-care review form |
| CDS Hooks cards | Clinicians, inside Epic | Care-gap alerts in the workflow |
| Power Apps worklist and referral desk | Care team | Risk-sorted cases with the reason behind each flag; approvals through Power Automate |
| Patient assistant | Patients | Answers from the patient's own plan and approved material, cited; hands over when unsure; red flags skip the model |

## Repository layout

```
services/
  shared/CareLoop.Platform/   health, telemetry, EF Core, messaging, outbox, inbox, log scrubber
  care-record/                patients, enrolments, medicines, openEHR adapter (src/, tests/, Dockerfile)
  readings/                   home readings, thresholds, alerts
  care-coordination/          cases, referrals, worklist
  epic-integration/           SMART on FHIR, FHIR reads, CDS Hooks, Epic FHIR MCP server, CareLoop Connector
  assistant/                  patient assistant and the retrieval pipeline
  imaging/                    Python inference service and worker for the Imaging Lab models
  biosignals/                 Python service for the Biosignals Lab gate and beat scorer
  ledger-gateway/             consent, referral and provenance checks, Verified ID fake
gateway/                      YARP, src/ and tests/, Dockerfile, chart
templates/careloop-service/   dotnet new template that generates a service, tests, Dockerfile, chart
apps/
  mobile/                     patient app, React Native with Expo
  web/                        clinician SMART on FHIR app and patient journeys, React with Vite, Playwright tests
  design-tokens/              ink and coral colours, type and spacing shared by both apps
labs/
  imaging/                    chest X-ray models, PatchCore gate, results and model card
  biosignals/                 ECG and PPG processing, abnormal-beat autoencoder, results
ledger/
  chaincode/                  consent, referral and AI provenance chaincode in TypeScript
  network/                    the four-organisation Fabric test network used in CI
power-platform/               Dataverse solution, the worklist and referral code components, setup scripts
evals/                        golden sets and thresholds
deploy/
  charts/<service>/           Helm charts
  argocd/                     app of apps
  load/                       the k6 Job for make load-aks
infra/                        Terraform: network, aks, postgres, messaging, registry, keyvault, imaging, observability, budget
.github/workflows/            ci, terraform-plan, deploy, destroy, fabric-network
.github/readme/<section>/     screenshots referenced below
scripts/                      guards, the edge-case report and the terminal screenshot renderer
Makefile                      the same command names in every product
```

## Running it

Requirements: Docker, .NET 10 SDK, `make`. No cloud account and no internet beyond pulling images.

```bash
make up          # PostgreSQL, RabbitMQ, OpenTelemetry collector, gateway and services
make seed        # deterministic synthetic personas and the canary record
make test        # unit and integration tests (Testcontainers)
make test-edge   # edge cases by ID
make down        # stop and remove volumes
```

The gateway listens on `http://localhost:8080`; each service also exposes `/openapi/v1.json` and a health page at `/health/ready`.

## How this was built

Each step adds its screenshots under `.github/readme/<section>/`, with alt text saying what the image proves. Every step is collapsed because the platform explainers and screenshots grow with each phase; open the ones you want to read. The order follows the build order, and the decisions that matter are summarised with each step.

<details>
<summary><strong>00. Accounts</strong>: Azure tenant, subscription, CLI, budget baseline, GitHub project</summary>

Azure on a tenant the owner controls, two-step verification on, the Azure CLI signed in by device code, resource providers registered. The free trial allows 4 vCPUs and refuses PostgreSQL Flexible Server and burstable VMs in East US 2, so the development region is Central US; the residency register records it. GitHub repository with triage labels, one milestone per phase and the day-1 tickets as issues.

![Azure subscription active and owned, in the owner's own directory](.github/readme/00-accounts/01-azure-subscription-active.jpg)

![Azure CLI signed in on the laptop through device code, with no password handled by any tool](.github/readme/00-accounts/02-azure-cli-signed-in.jpg)

![Billing account with no charges before any resource exists, the baseline every later cost is compared with](.github/readme/00-accounts/03-billing-account-no-charges.jpg)

</details>

<details>
<summary><strong>00b. Epic on FHIR</strong>: developer account, app registration, and FHIR, SMART and CDS Hooks explained</summary>

Developer account created on open.epic, then the `CareLoop Clinician` app registered as a public SMART on FHIR client (PKCE, no client secret) for clinicians and administrative users, with 22 FHIR R4 read APIs, CDS Hooks as the outgoing API and a local redirect URI for development. Epic issues two client IDs; the non-production one targets the sandbox and is the one the code uses (`.env.example`).

![Epic on FHIR developer account signed in, with no apps yet](.github/readme/04-epic-integration/01-epic-developer-account.jpg)

![App registration with the FHIR APIs selected, CDS Hooks outgoing and the local redirect URI](.github/readme/04-epic-integration/02-epic-app-apis-and-redirect.jpg)

![CareLoop Clinician created, showing the production and non-production client IDs Epic assigned](.github/readme/04-epic-integration/03-epic-app-created-client-ids.jpg)

![Epic's open.epic MCP server documentation, a Streamable HTTP server that answers questions about Epic's APIs](.github/readme/04-epic-integration/04-open-epic-mcp-docs.jpg)

**FHIR, SMART on FHIR and CDS Hooks in plain language.**

- **FHIR (Fast Healthcare Interoperability Resources)** is HL7's standard for exchanging health data over HTTP as JSON. Everything is a *resource* with a fixed shape: `Patient` (demographics), `Condition` (a problem such as hypertension), `MedicationRequest` (a prescription), `Observation` (a measurement: blood pressure, glucose, a lab value), `AllergyIntolerance`, `CarePlan`, `Goal`, `Encounter` (a visit), `ServiceRequest` (an order or referral), `CareTeam`, `Practitioner`. Resources reference each other by id (`Observation.subject` points at `Patient/123`). Searching is a GET with parameters, for example `Observation?patient=123&category=vital-signs&date=ge2026-11-01`, and the answer is a `Bundle`. Codes come from standard terminologies: SNOMED CT for problems, LOINC for observations and labs, RxNorm for medicines, so "systolic blood pressure" is `8480-6` whichever vendor wrote it. R4 is the version Epic and the US Core profiles use; US Core narrows each resource to what US systems must support.
- **Epic's flavour.** Epic exposes many of the same resources under different *contexts* (`Condition (Problems)` versus `Condition (Encounter Diagnosis)`); an app asks for exactly the contexts it needs, which is what the 22 incoming APIs above are. Epic uses its own ids, so a patient's FHIR id is never an MRN; CareLoop stores Epic's id alongside its own.
- **SMART on FHIR** is how an app gets permission to read FHIR data on behalf of a signed-in user without ever seeing a password. It is OAuth 2.0 with healthcare rules. *EHR launch*: the clinician clicks CareLoop inside Epic, Epic opens the app with a `launch` token and the FHIR base URL; the app reads `/.well-known/smart-configuration` to find the authorise and token endpoints, redirects the browser to Epic's authorise endpoint with its client id, the requested *scopes* and a PKCE challenge; Epic shows consent, redirects back to the registered redirect URI with a code; the app exchanges the code (plus the PKCE verifier) for an access token and the *launch context* (`patient`, `encounter`, `fhirUser`). Scopes are of the form `patient/Observation.read` (data for the launched patient), `user/Patient.read` (whatever this user may see), `openid fhirUser` (who the user is) and `offline_access` (a refresh token). A *public client* like a browser app cannot keep a secret, so PKCE replaces the client secret; that is why no secret exists for this registration. Standalone launch is the same flow without the `launch` token, used for the patient-facing app.
- **CDS Hooks** is the standard for a record system to *call out* to a decision support service at a moment in the clinician's workflow (a *hook*, such as `patient-view` or `order-select`). Epic sends a small JSON request with the context and optionally *prefetched* FHIR resources; the service answers with *cards* (a summary, a detail, a source, an indicator of info, warning or critical, and optional suggestions or links). CareLoop's care-gap service answers `patient-view` with cards such as "three home blood pressure readings above threshold since the last visit, open case in CareLoop" and a link that SMART-launches the app. Cards never carry patient identifiers beyond what Epic already sent.
- **open.epic MCP.** Epic also runs a Model Context Protocol server at `https://mcp.open.epic.com` (Streamable HTTP) that returns open.epic documentation: API specifications, interface summaries, tutorials and FAQs. It handles no patient data and gives no guidance; it is a documentation tool for AI clients. It is registered in the coding agent's configuration as `open-epic` so the agent building this repository reads Epic's own specifications instead of guessing. It is distinct from Epic's *Connectors*, which let Epic's AI assistants call outside apps over MCP; CareLoop's own Connector is step 18.

</details>

<details>
<summary><strong>01. Repository, CI and test harness</strong>: Makefile, guards, edge-case report</summary>

The `Makefile` defines the standard commands. The few that were never built (`make chaos`, `make test-contract`, `make cluster-up`) print that and exit cleanly, so `make test-all` does not claim tests that do not exist. CI runs three jobs in order: guards (gitleaks, forbidden-file check, no AI attribution in commits), build and test with the edge-case table written to the job summary, then image build and vulnerability scan per service. Pre-commit hooks run the same guards on the laptop.

![GitHub Actions run 15 on main, all green: guards in 7 seconds, build and test in under two minutes, then four container images built and scanned, 3 minutes 15 seconds in total](.github/readme/01-repo-ci/01-ci-green.jpg)

Principles applied: a pipeline is the executable definition of done; a failing test must explain itself; what must never be committed is enforced by a check, not by discipline.

</details>

<details>
<summary><strong>02. Service platform and the first three services</strong>: shared library, template, care-record, readings, care-coordination, gateway, Compose</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/02-messaging-dark.png">
  <img alt="How services talk. A home reading goes from the patient app over HTTPS through the YARP gateway to the readings service, which checks thresholds and saves the reading, the alert and an outbox row in one transaction in its own readings database. The outbox publishes AlertRaised.v1, keyed by patient id, to Azure Service Bus (RabbitMQ locally). care-coordination receives it and writes the case and an inbox row to its own database, so a repeated message is applied once. Messages that keep failing after retries move to a dead-letter queue." src=".github/readme/architecture/02-messaging.png">
</picture>

**The shared platform** (`services/shared/CareLoop.Platform`) is what every service gets by calling `builder.AddCareLoopService<TDb>()`: OpenTelemetry traces, metrics and logs with a *patient-data scrubber* that runs before every log sink (the default logging providers are removed so nothing can bypass it); EF Core with snake_case naming, a migrator role that owns the schema and an application role that cannot change it; row-level security keyed on `patient_id` through a session setting; Wolverine messaging over RabbitMQ with a durable outbox (an event is written in the same transaction as the row that caused it, then sent) and a durable inbox (`processed_events` keyed by event id, so a redelivered event is a no-op); problem-details errors, with business-rule and unique-key conflicts mapped to 409 and malformed bodies to 400; health endpoints that report the database and the broker; an OpenAPI document. Events carry enums as names, a `Version`, an `OccurredAt` and a `PartitionKey` (the patient id) so a consumer can keep per-patient order.

**The template.** `dotnet new careloop-service -n <name>` generates a service, its tests (integration fixture with Testcontainers, a canary test, an idempotency test), a chiselled non-root Dockerfile and a Helm chart with a KEDA `ScaledObject`. `readings` and `care-coordination` were generated from it, which is why the three services look alike.

**care-record** owns patients, programme enrolments and medicines. MRNs, doses and schedules are value types parsed at the boundary, so the domain never sees a raw string; high-risk medicines (warfarin, tapering doses) come from a rule table; MRN search is a POST so an identifier never appears in a URL; a deceased patient cannot be enrolled or prescribed (409). Events: `PatientRegistered`, `PatientEnrolled`, `MedicinePrescribed`. A deterministic seeder loads five named personas and the canary record, and is safe to run twice.

**readings** ingests home measurements (blood pressure, glucose, weight, heart rate), rejects impossible values with the rule that failed (422), stores UTC plus the device offset, and evaluates clinician thresholds per programme: fixed ranges, a rise-within-days rule (heart failure weight gain of more than 2 kg in 3 days) and a consecutive-readings requirement. One open alert per patient and kind; later breaches attach to it instead of opening another, and a closed alert lets the next breach open a new one. Thresholds are editable over `PUT /v1/thresholds/{programme}/{metric}`. Events: `ReadingRecorded`, `AlertRaised`, `AlertClosed`. A k6 script for the ingest path and a KEDA trigger on the queue are used by the load tests under Scaling.

**care-coordination** turns alerts and enrolments into cases for the care team: one open case per patient, a priority from a rule table over care tier and alert kind, reasons attached to the case, assignment, acknowledgement and closure with an outcome code, and a worklist sorted by priority. Events: `CaseOpened`, `CaseClosed`.

**The gateway** (YARP) is the only public entry: one route per service with per-route timeouts, problem-details errors, a rate limit, and token checks behind a flag so local runs need no identity provider. Two edge cases live here: a service that is down fails only its own route (503), and an upstream that hangs returns 504 with a trace id and no partial write.

**Running locally.** `make up` starts PostgreSQL 17, RabbitMQ 4, an OpenTelemetry collector and the services from Docker Compose; `make seed` loads the personas through care-record's `--seed` mode.

**What the tests prove.** All three suites run against real PostgreSQL and RabbitMQ containers. The containers are reused between runs and keep their data in memory, because on a laptop with a shingled disk creating a container can take minutes; the first run pays that once.

![Platform and care-record: 54 tests passing against real PostgreSQL and RabbitMQ](.github/readme/02-service-platform/01-care-record-tests.jpg)

![Readings: 48 tests passing, including the threshold, alert and canary edge cases](.github/readme/02-service-platform/02-readings-tests.jpg)

![Care-coordination: 25 tests passing on the first run after the contracts were reconciled](.github/readme/02-service-platform/03-care-coordination-tests.jpg)

![make test-edge: all fifteen edge-case IDs passing in one run across the whole solution](.github/readme/02-service-platform/04-edge-case-report.jpg)

**Edge cases closed in this step** (`make test-edge` prints the same table):

| ID | Case | Where |
| --- | --- | --- |
| EC-REC-001 | Enrolling a deceased patient is refused with 409 | care-record |
| EC-REC-002 | Twins with the same name and birth date are distinct records, each found by MRN | care-record |
| EC-REC-003 | Prescribing for a deceased patient is refused; warfarin is high risk, metformin is not | care-record |
| EC-MSG-001 | The same event delivered twice is applied once | every service |
| EC-MSG-002 | An older event version is ignored | readings |
| EC-GOV-001 | A canary value written through the logger never reaches the log sink | readings, template |
| EC-GOV-002 | The canary patient leaves no value in logs, spans or queue messages | care-record |
| EC-MSG-003 | Broker unavailable when a write commits: the reading is still recorded and the alert raised (HTTP 201), the event waits in the Postgres outbox, and it is delivered when RabbitMQ comes back. Tested by stopping the broker application inside its container mid-test | readings |
| EC-READ-001 | Impossible readings are rejected with the rule that failed | readings |
| EC-READ-002 | Future and daylight-saving-gap timestamps are handled | readings |
| EC-READ-003 | Thresholds apply only to enrolled programmes | readings |
| EC-READ-004 | Repeated high readings do not open new alerts; a closed alert lets the next breach open one | readings |
| EC-COORD-001 | An alert for a patient with an open case updates that case | care-coordination |
| EC-COORD-002 | A closed alert cannot be acknowledged | care-coordination |
| EC-SVC-001 | One service down fails only its own route | gateway |
| EC-SVC-002 | A hanging upstream returns 504 with a trace id | gateway |

**Things that went wrong and what they taught.** A request type had a method named `TryParse`, which minimal APIs treat as a route-binding hook, so every endpoint failed at startup with a 500; the fix was a rename, the lesson is that framework conventions apply to names, not just attributes. The seeder reused one outbox across five personas and Wolverine silently dropped every event after the first flush; each persona now gets its own scope. A Wolverine handler class that did not end in `Handler` was never discovered, and the test that depended on it only passed because its wait helper gave up quietly; the helper now fails loudly. Running three container-backed suites in parallel on a shingled laptop disk wedged Docker twice; suites now run one at a time and reuse their containers.

Principles applied: parse at the boundary and keep the domain typed; make every operation idempotent; one aggregate per transaction with the event in the same commit; prove it works before merging.

</details>

<details>
<summary><strong>03. Infrastructure as code and GitOps</strong>: Terraform, OIDC workflows, Argo CD</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/03-cicd-dark.png">
  <img alt="From pull request to cluster. A pull request runs the CI checks (tests and an image scan) and Terraform plan; after the merge a person approves the production environment gate, then the deploy workflow signs in to Azure with OIDC and no stored keys, runs Terraform apply on the Azure resources in Central US, pushes images signed with cosign and with an SBOM attached to Container Registry, and commits the new image tags to the deploy folder in GitHub. Argo CD watches that folder and syncs Azure Kubernetes Service, which pulls the signed images and rolls them out as a canary." src=".github/readme/architecture/03-cicd.png">
</picture>

Terraform in `infra/` describes the spoke network, an AKS cluster (Free tier control plane, one small node pool, workload identity, the KEDA and Azure Policy add-ons), PostgreSQL Flexible Server (one server, one database and login per service), Service Bus, Container Registry, Key Vault, Log Analytics and a budget with alerts, all in Central US. Two GitHub identities federate through OIDC: one may only plan, one may apply; no cloud key is stored anywhere. The plan workflow comments on pull requests; the deploy workflow applies on merge, builds and signs images, and commits image tags into `deploy/`, where an Argo CD app of apps syncs ingress-nginx, cert-manager, Argo Rollouts and the service charts.

![GitHub Actions run of terraform-plan.yml on pull request 38: the scan job (format, validate, tflint, Checkov) and the plan job both passed, in 39 seconds](.github/readme/03-infra-gitops/01-terraform-plan-run.jpg)

![The plan the workflow posted on pull request 38 as a comment: "Terraform plan (dev): Changes to apply after merge", with the full plan folded under Show plan](.github/readme/03-infra-gitops/02-terraform-plan-comment.jpg)

Checkov runs in report-only mode and still lists ten findings on that run, on the AKS cluster, the imaging storage account and the Machine Learning workspace. Some are real gaps for a dev cluster (no private API server, no authorised IP ranges), some look like false positives (the Azure Policy add-on is on). Clearing them and turning report-only off is listed under Future work.

The cluster this created, its first Argo CD sync and the platform running on it are in step 12b.

</details>

<details>
<summary><strong>04. Epic integration</strong>: SMART on FHIR launch, FHIR R4 reads, polling, recorded sandbox fakes</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/04-epic-dark.png">
  <img alt="Epic integration. On the left, Epic on FHIR: the authorize endpoint, the FHIR R4 API with the sandbox charts, and the CDS Hooks client that fires on patient-view. In the middle, the epic-integration service: the SMART launch starts OAuth 2.0 with PKCE and a single-use session; the sync and poller read FHIR R4 with a read-back check and store a compact summary in the epic database; the CDS service checks Epic's signed JWT, returns care-gap cards and resolves SNOMED CT codes through Hermes (Compose only); the MCP server serves four read-only tools from the stored summaries. On the right, the assistant calls the MCP server as its client, and the service publishes EpicPatientMerged.v1 to Azure Service Bus." src=".github/readme/architecture/04-epic.png">
</picture>

The `epic-integration` service links a CareLoop patient to an Epic chart. A clinician opens CareLoop from inside Epic (an EHR launch, carrying `iss` and `launch`) or on their own (a standalone launch). The service fetches Epic's SMART discovery document, creates a PKCE verifier and a single-use launch session bound to the signed-in patient, and redirects the browser to Epic's authorize page. Epic sends the browser back with a code; the service exchanges it for tokens as a public client and stores them encrypted with ASP.NET Core Data Protection. The patient identity always comes from the session the service created, never from the query string Epic returns.

A sync then reads Patient, Condition, MedicationRequest, Observation and AllergyIntolerance, maps them with the Firely SDK into one compact read model (codes, statuses and measurements only, no names, birth dates or MRNs), reads the Patient again to make sure the chart did not change under it, and stores the result as JSON with the version it was read against. A poller asks Epic only for Conditions and Observations changed since the last watermark and runs the full sync only when something came back. Reads go through a resilient HTTP client: a 10 second attempt timeout, three retries with jitter that honour `Retry-After`, and a circuit breaker.

What this proves, each with a test named after its edge case:

| Edge case | Behaviour |
| --- | --- |
| EC-EPIC-001 | Epic outage during a sync answers 503 after three retries, writes nothing, and the last good summary stays readable marked stale |
| EC-EPIC-002 | A patient merged in Epic repoints the link to the surviving chart and publishes `EpicPatientMerged.v1` exactly once |
| EC-EPIC-003 | An expired access token is refreshed once and the read succeeds; a second 401 is answered 401 with no retry storm |
| EC-EPIC-004 | A chart that changed between read and read-back triggers exactly one re-read |
| EC-GOV-003 | No access token, refresh token, authorization code or PKCE verifier reaches a log, proven against the captured log sink |

Tests: 29 in total, 9 without Docker (an RFC 7636 PKCE test vector, two FsCheck properties, five Firely mapping tests over the fixtures) and 20 against Postgres, RabbitMQ and a WireMock fake of Epic serving recorded-shape synthetic responses. No test calls fhir.epic.com.

Principles applied: read before write and read back after; the client never trusts a redirect's query string for identity; failures of an outside system are mapped once at the boundary to problem details that never echo the vendor's body; secrets at rest are encrypted by the platform, not by hand.

</details>

<details>
<summary><strong>04b. Epic and SMART on FHIR, step by step</strong>: how Epic is built, the OAuth 2.0 launch CareLoop performs, and the mistakes worth knowing</summary>

**How Epic is put together.** Five names come up in every Epic conversation.

| Part | What it is | Where CareLoop meets it |
| --- | --- | --- |
| Hyperspace | The desktop client clinicians work in all day; Hyperdrive is its newer browser-based shell | An EHR launch starts here: the clinician clicks CareLoop in the patient's chart |
| Chronicles | Epic's operational database, the live record every screen reads and writes | Never directly; every read goes through Interconnect |
| Interconnect | Epic's web services layer: FHIR, OAuth 2.0, CDS Hooks and Epic's own APIs | `https://fhir.epic.com/interconnect-fhir-oauth/` in the sandbox; the base URL arrives as `iss` |
| Clarity | A relational copy of Chronicles, extracted nightly, for reporting | Not used: reporting data is a day old and needs a database login no app gets |
| Caboodle | Epic's data warehouse built on Clarity | Not used, for the same reason |

open.epic is the public programme and documentation; Epic on FHIR (fhir.epic.com) is where an app is registered and tested; Showroom is where finished apps are listed for Epic customers.

**The launch CareLoop performs**, as the code does it (`services/epic-integration/src/CareLoop.EpicIntegration/Api/EpicIntegrationApi.cs`). The numbers match the usual SMART sequence diagrams: CareLoop's gateway is the reverse proxy, Interconnect is both the authorisation server and the FHIR server, and Chronicles is the operational database behind them.

```mermaid
sequenceDiagram
    actor U as Clinician (browser or Hyperspace)
    participant W as CareLoop web app
    participant G as Gateway (YARP)
    participant E as epic-integration
    participant A as Epic OAuth 2.0 (Interconnect)
    participant F as Epic FHIR R4 (Interconnect)
    participant C as Chronicles
    U->>W: 0. Open CareLoop (EHR launch adds iss and launch)
    W->>G: 1. GET /epic-integration/v1/smart/authorize?patientId&iss[&launch or &epicPatient]
    G->>E: 2. Forward (token check, rate limit)
    E->>F: 3. GET {iss}/.well-known/smart-configuration
    F-->>E: authorize and token endpoints
    E->>E: 4. New PKCE verifier, single-use session row keyed by state
    E-->>U: 5. 302 to authorize: client_id, redirect_uri, scope, state, aud=iss, code_challenge (S256)
    U->>A: 6. Sign in and approve (the provider test user in the sandbox)
    A-->>U: 7. 302 to redirect_uri with code and state
    U->>E: 8. GET /smart/callback?code&state (via the gateway)
    E->>A: 9. POST token: code, code_verifier, client_id (public client, no secret)
    A-->>E: access_token, refresh_token, expires_in, scope, patient (EHR launch only)
    opt Standalone launch: the chart the clinician chose
        E->>F: GET Patient/{epicPatient} with the new token
        F-->>E: 200 links it, 403 or 404 ends the launch
    end
    E->>E: 10. Encrypt tokens (Data Protection), link CareLoop patient to Epic patient id
    E->>F: 11. Sync: Patient, Condition, MedicationRequest, Observation, AllergyIntolerance
    F->>C: read
    C-->>F: chart data
    F-->>E: FHIR Bundles, mapped to a compact summary with no names
```

**Why each step is there.**

- **Discovery (3).** The app never hard-codes Epic's endpoints. Every Epic customer has its own Interconnect URL, and `iss` tells the app which one launched it; the `.well-known/smart-configuration` document then names the authorise and token endpoints.
- **`state` (4, 7).** A random value stored before the redirect and required on the way back. It ties the callback to a launch this service started, so an attacker cannot paste their own code into a clinician's session. CareLoop also binds the CareLoop patient to the session row, so the patient never comes from the redirect's query string.
- **PKCE (4, 9).** A browser app cannot keep a client secret, so it proves it is the same app that started the flow: it sends a hash of a random verifier at step 5 and the verifier itself at step 9. Epic supports only the S256 method. That is why this registration has no secret at all.
- **`aud` (5).** The FHIR base URL the token is for. Epic requires it from the May 2023 release when a launch context is requested; it stops a token minted for one server being replayed at another.
- **Scopes.** CareLoop asks for `openid fhirUser offline_access` and the `patient/*.read` scopes it needs. Epic decides what is granted from the request *and* the APIs ticked on the app page at fhir.epic.com, then returns the granted list in the token response's `scope` field. Read that field; never assume the request was honoured. In the sandbox, `scope=openid` alone is enough to sign in.
- **Token lifetime.** The token response says how long the access token lives in `expires_in` (Epic's examples show 3240 seconds, about 54 minutes). CareLoop stores the expiry and, on a 401, refreshes once with the refresh token and retries; a second 401 surfaces as "Epic sign-in expired" (edge case EC-EPIC-003). An EHR launch rarely needs a refresh, because the token usually outlives the clinician's visit to the app.
- **Tokens at rest (10).** Access and refresh tokens are encrypted with ASP.NET Core Data Protection before they touch PostgreSQL and are never logged (EC-GOV-003).

**EHR launch versus standalone launch.** In an EHR launch, Hyperspace opens CareLoop with `iss` and a `launch` token; CareLoop adds the `launch` scope and passes the token back, and Epic replies with the patient and encounter already chosen. In a standalone launch there is no `launch` token and, for a clinician, no chart open, so Epic's token response names no patient (Epic includes `patient` only when one is in context at launch). CareLoop therefore asks the clinician to choose one of Epic's sandbox test patients before signing in, stores that choice on the server in the launch session, and after the code exchange reads `Patient/{id}` with the new token. Only if Epic answers does CareLoop link the chart; a refusal ends the launch with "Epic did not confirm access" and nothing is linked. A token that does name a patient always wins over the stored choice. The Epic sandbox does not give developers a Hyperspace desktop, so CareLoop is tested with the standalone launch against Epic's provider test users; the EHR launch path is covered by tests against a WireMock fake of Epic.

**Mistakes worth knowing, from building this.**

- Signing in on Epic's authorise page with the fhir.epic.com developer account fails. That account manages app registrations; the page wants a *test user* (a provider for a clinician app, a MyChart patient for a patient app), listed on Epic's test patients page.
- A new or edited client ID takes time to reach the sandbox; an "invalid client" straight after registering is usually propagation, not a bug.
- Two client IDs come with every app. The non-production one works against the sandbox; the production one does nothing until an Epic customer activates the app.

**Opening the sign-in yourself.** With `make up` running and the web app on port 5173, open `http://localhost:5173/epic-integration/v1/smart/authorize?patientId=<a CareLoop patient id>&iss=https%3A%2F%2Ffhir.epic.com%2Finterconnect-fhir-oauth%2Fapi%2FFHIR%2FR4`, sign in as one of Epic's provider test users, and the callback links the chart. `POST /epic-integration/v1/patients/{id}/epic/sync` then reads it.


**Without a sign-in: SMART Backend Services.** A second Epic app, "CareLoop Backend Services" (non-production client id `afbfc2fd-efd5-409b-a0b2-94503664b34f`), lets `epic-integration` read a sandbox chart with no person signing in. The service signs a short JWT with its own EC P-384 key (ES384, `kid` and `jku` in the header, `iss` and `sub` set to the client id, four minutes to live) and exchanges it at Epic's token endpoint with `grant_type=client_credentials`. Epic checks the signature against the public key set at the `jku` address, which is committed in `.well-known/epic-jwks-nonprod.json` and registered through a URL pinned to its commit. The private key never enters the repository. The access token stays in memory and is replaced once if Epic answers 401 (EC-EPIC-008).

The app has six read-only R4 APIs and no write API. Epic returned these scopes: `system/Patient.read`, `system/Condition.read`, `system/MedicationRequest.read`, `system/Observation.read` and `system/AllergyIntolerance.read`. Because a backend app may read any patient it is allowed to see, a link is created only by `POST /v1/patients/{id}/epic/backend-link`, and only after Epic returns that Patient; an unknown or malformed id links nothing (EC-EPIC-007). The gateway gives that one route its own `care-team` policy: with Entra sign-in on, only a token carrying the app role `CareTeam` gets through (a signed-in patient or a token with no role gets 403); with sign-in off, as on the dev cluster today, the route answers 401 to everyone, so a link can only be made from inside the cluster (EC-EPIC-009). Every other Epic route keeps the ordinary gateway policy. The decision and its trade-off are in ADR 0020.

| Check against the real Epic sandbox (14 December 2026) | Result |
| --- | --- |
| Token request with the signed assertion | Bearer token, 3600 seconds, the five `system/*.read` scopes |
| `Patient/{id}` for Epic's synthetic test patient Camila Lopez | 200 |
| Problem list, active medication orders, vital signs, allergies | 200 each, with entries |

![A terminal run against the real Epic on FHIR sandbox: the backend token request returns a Bearer token with five system read scopes, five FHIR reads of the synthetic test patient return HTTP 200, and the opt-in live test in epic-integration passes with none skipped](.github/readme/04-epic-integration/05-backend-services-live.jpg)

New sandbox apps are refused with `invalid_client` until Epic has synced them; here that took under half an hour after "Save & Ready for Sandbox". To repeat the live check, set `EPIC_BACKEND_PRIVATE_KEY_PATH` to the key and run `dotnet test --filter EpicSandboxLiveTests` in `services/epic-integration`; without the variable the test is skipped, so CI never calls Epic.

Both runtimes carry the backend settings. In Docker Compose they come from the git-ignored `.env` (`EPIC_BACKEND_CLIENT_ID`, `EPIC_BACKEND_KEY_ID`, `EPIC_BACKEND_JWKS_URL` and `EPIC_BACKEND_PRIVATE_KEY_PATH`); `make up` reads the key file and hands the PEM text to the container, because the non-root container user cannot read a mode 600 file through a bind mount, and with no client id the backend stays off. On AKS the private key lives in Key Vault as `epic-backend-private-key`, written once by `make epic-backend-key KEY=<file>` from a short-lived pod inside the cluster (the vault has only a private endpoint), and the Secrets Store CSI driver mounts it read-only at `/mnt/key-vault` with the pod's workload identity; the client id, key id and JWK Set URL are plain config in `values-dev.yaml`.

Resources: Epic's OAuth 2.0 tutorial (fhir.epic.com/Documentation?docId=oauth2), the SMART App Launch specification (hl7.org/fhir/smart-app-launch), RFC 7636 for PKCE, and Medblocks' introduction to SMART on FHIR.

</details>

<details>
<summary><strong>05. CDS Hooks care-gap cards and SNOMED CT through Hermes</strong>: rules decide every card, the EHR's signed request is checked first</summary>

Epic calls `POST /cds-services/careloop-care-gaps` on the `patient-view` hook. The service checks the EHR's signed JWT (issuer allow-list, the issuer's JWKS, audience, expiry and a one-use `jti`), reads the prefetched Conditions and Observations, and fetches anything missing from the allow-listed FHIR server only, otherwise it answers 412. Three rules decide every card, with no model involved: hypertension needs a blood pressure in the last 90 days, diabetes an HbA1c in 180 days, heart failure a weight in 30 days. Each card carries a summary, the date the measurement was last seen, its source and a SMART link that opens the CareLoop app in the chart.

Whether a problem-list code counts as, say, hypertension is a SNOMED CT question ("is this concept a kind of 38341003?"), answered by a Hermes terminology server with a 24-hour cache. Only codes go to Hermes, never a patient. When Hermes is down the rules fall back to ICD-10 prefixes and the fallback is logged. A deceased patient gets no cards, and prefetched resources about any other patient are ignored.

Principles applied: rules, not a model, for anything a clinician acts on; verify the caller before reading the body; read the minimum and only from an allow-listed server; a dependency failure degrades visibly, never silently (EC-CDS cases).

</details>

<details>
<summary><strong>06. Epic FHIR MCP server</strong>: four read-only tools for CareLoop's own agents, patient from the session, never from the model</summary>

`epic-integration` serves `/mcp` with the official MCP C# SDK (Streamable HTTP, stateless). Four tools, all marked read-only, idempotent and closed-world: `epic_conditions`, `epic_medications`, `epic_vital_signs` and `epic_allergies`. None takes an argument. The patient comes from the `X-CareLoop-Patient-Id` header the calling service sets from the verified session, so a model cannot ask for someone else's chart by writing a different ID into a tool call; without the header the server answers 401. Answers are codes, values and dates with `linked`, `syncedAt` and `stale` flags, served from the stored Epic summary and refreshed with the patient's SMART token when it is older than the staleness window.

`make test-mcp` drives the server with the official MCP client: the tool list and annotations, the refusal without a patient, an unlinked patient, a stale summary and no names in any response. `make mcp-inspector` opens MCP Inspector against it.

Principles applied: identity from the session, never from a model's arguments; read-only by default, with a write needing an ADR and a person; tool descriptions short and exact; responses carry identifiers and codes, not personal details (EC-MCP cases).

</details>

<details>
<summary><strong>07. openEHR store in EHRbase</strong>: the blood pressure review saved as an openEHR composition and read back with AQL</summary>

EHRbase 2.40 runs beside the services with its own PostgreSQL database. On start-up `care-record` uploads the openEHR Blood Pressure template (from medblocks/openFHIR, Apache-2.0) and keeps retrying until EHRbase answers. The clinician's review form in the SMART app posts systolic, diastolic and the measurement time to `care-record`. The domain checks the numbers (systolic 50 to 300, diastolic 20 to 200 and below systolic, no time in the future), refuses a deceased patient, finds or creates the patient's EHR (the subject is the CareLoop patient id in a `careloop` namespace, never a name) and commits a FLAT composition. Reading back is one parameterised AQL query over the archetype paths, newest first. When EHRbase is down nothing is saved and the clinician sees "The clinical record store is not available. Nothing was saved; try again shortly."; posts are never retried automatically, so a slow commit cannot be stored twice.

Medblocks UI was checked first: its last release was May 2023 and it ships Lit web components rather than React, so the one form was built by hand in the app's own design language. openFHIR mapping is deferred: it is alpha, and the one mapping CareLoop needs already exists in code (ADR 0014).

![The chronic-care review form in the SMART app: systolic and diastolic fields, the measurement time, and the list of reviews read back from EHRbase](.github/readme/08-web-app/07-chronic-care-review.jpg)

Principles applied: a standard clinical model (archetypes and templates) for data that must outlive the app; validate at the boundary; parameterised queries only; never retry an unsafe write (EC-OEHR cases).

</details>

<details>
<summary><strong>08b. SMART on FHIR web app and design tokens</strong>: the clinician view Epic launches, ink and coral, light and dark</summary>

`apps/design-tokens` is the single source of CareLoop's look: a palette of deep indigo-navy, warm coral, paper white and charcoal, with a dark theme that inverts to ink. The tokens live in one JSON file; a 50-line build writes CSS custom properties, a TypeScript module and a React Native module, and a test computes WCAG contrast for 16 colour pairs in each theme and fails the build under 4.5:1. The bright coral had to darken in light mode to pass with white text; it survives in dark mode.

`apps/web` is the React app Epic launches at `/launch`. It forwards the launch to the backend, lands on the patient after the callback with no code or token left in the browser history, and shows four panels that each load on their own: the between-visit picture (open alerts, latest readings with the previous five), the open case, the Epic chart (with a stale ribbon when the service could not reach Epic), and medicines with high-risk tags. The worklist shows no names on purpose. Mock mode replaces fetch with a route table of three synthetic personas so the whole flow runs with no service, gateway or Epic sandbox, which is how the Playwright suite and these screenshots run.

![The launch page opened without Epic's iss and launch values explains what a SMART launch is and offers the worklist](.github/readme/08-web-app/01-launch-error-state.jpg)

![Patient view in light mode: a weight alert in coral, latest readings, an open urgent case, a stale Epic chart ribbon and medicines with a high-risk tag](.github/readme/08-web-app/02-patient-view-light.jpg)

![The same patient view in dark mode, toggled from the top bar and persisted across reloads](.github/readme/08-web-app/03-patient-view-dark.jpg)

![The worklist ordered most urgent first, each row linking to the patient without showing a name](.github/readme/08-web-app/04-worklist.jpg)

Six Playwright tests cover the launch error state, the launch flow, the callback, the patient view, dark mode persistence and worklist order; they run in mock mode in about twelve seconds. The client types are copied from the services' response records, so a shape change in C# shows up as a TypeScript error here.

Principles applied: design tokens as data with a test, not a style guide as prose; every panel fails independently so one slow service never blanks the page; nothing secret or personal in a URL.

</details>

<details>
<summary><strong>08c. Patient journeys</strong>: a year of 960 synthetic patients as an explorable six-stage Sankey, counts only</summary>

**Why this chart exists.** CareLoop's promise is that no abnormal reading is lost between visits. A worklist shows today; it cannot show whether the promise held over a year. The journey chart answers the questions a nurse manager or a clinical lead asks in a governance meeting: which programmes generate the most work, which flags turn urgent, how long an urgent patient waits for a first human contact, and where cases stall without an outcome. Each of those is a band you can follow with a finger, which a table of numbers cannot do. It is also the evidence for the brief's measure, "time to first contact after a flag".

**What it shows.** Every case opened in the window (30, 90 or 365 days), from the patient's programme, through care tier, the flag that opened the case, the priority the rule table gave it, the time to first contact (within 4 hours, same day, 1 to 3 days, over 3 days, not needed because the alert settled first, awaiting contact) and the outcome (resolved by call, resolved at a visit, escalated to GP, no action needed, or still open). Above the chart sit five headline numbers: patients (or cases in the current selection), median hours from flag to first acknowledgement, the share of urgent cases reached within 4 hours, open cases nobody has acknowledged, and the share closed. Under it, the eight most common complete routes.

**How to read it.** Hover any node and the exact cases that passed through it light up all the way to the outcome, with partial ribbons drawn over the bands, so you see where that group came from and where it went, not just its neighbours. Click a node to filter to it; filters in one stage are OR, filters across stages are AND, and each shows as a chip you can remove. The stage chips fold a stage away and merge the routes either side, for a simpler picture. Counts and shares toggle. A strip above the chart names the focused node and breaks it down into "came from" and "went to".

**Where the data comes from.** A deterministic cohort of 1,000 synthetic people (`services/shared/CareLoop.Platform/SyntheticCohort.cs`, seeded by hashing a fixed string with each index, so every run produces the same people) is registered and enrolled by care-record's `--seed-cohort` mode; 960 are enrolled in a programme. care-coordination's `--seed-cohort` mode then backfills a year of cases through the domain's own methods (open, acknowledge, assign, close), with priorities from the real rule table and contact times drawn per priority, so the chart is fed by the same code paths as live cases. Both modes are idempotent: a second run adds nothing. `GET /v1/journeys/sankey` returns the nodes, links and every distinct six-stage path with its count; the browser filters and projects those paths itself, so filtering is instant and the server never sends a row per patient.

The walkthrough below is the one recorded in the demo video: the whole year in light and dark mode, then, in dark mode, a programme traced on hover, the same programme selected, and narrowed to its urgent cases.

![The whole year in light mode: 1,438 synthetic cases from 960 patients across six stages, with the headline numbers and the most common routes](.github/readme/08-web-app/05-journeys-light.jpg)

![The same year in dark mode, which the rest of the walkthrough uses](.github/readme/08-web-app/06-journeys-dark.jpg)

![Hovering Heart failure lights only the heart failure cases through every later stage, with partial ribbons showing exactly where they went](.github/readme/08-web-app/07-journeys-trace-heart-failure.jpg)

![Heart failure selected as a filter: 357 cases, the headline numbers recomputed for the selection, and the breakdown strip showing the tier split](.github/readme/08-web-app/08-journeys-heart-failure.jpg)

![Heart failure and Urgent selected together: 152 cases, 86 per cent reached within 4 hours, and most escalated to a GP or resolved by a call](.github/readme/08-web-app/09-journeys-heart-failure-urgent.jpg)

**Privacy.** The response carries stage labels and counts, never an id, a name or a date per person, and a test asserts it. Counts are an aggregate, which is why the page needs no patient-level permission; before real data it needs a minimum cell size (suppress any path under 10) so a rare route cannot point at one person.

**Tests.** care-coordination: the journey fold is property-tested (paths sum to cases, every path has six stages, each node equals the sum of the paths through it), the contact bands have a theory test, and the backfill has its own class (a rerun adds nothing, at most one live case per patient, priorities match the rule table, acknowledgement never precedes opening, every closed case has an outcome); 39 tests in the affected classes. Playwright: the explorer test (hover, filter, clear, fold, routes, no names on the page) and the walkthrough that writes the five screenshots above.

Principles applied: aggregate on the server, explore on the client from exact paths rather than pairwise links, so a trace is never a guess; colour only where it means something (priority and contact use the same status tones as the worklist, everything else is ink); a seed that goes through the domain, not around it.

</details>

<details>
<summary><strong>08. Patient mobile app</strong>: Expo and React Native, offline first, encrypted SQLite, on-device red flags</summary>

`apps/mobile` is the patient's app: five tabs with icons (Today, Medicines, Readings, Check-in and Care) and a profile screen behind the avatar. It is offline first. Every reading is written to a local SQLCipher-encrypted SQLite database first (a 32-byte key generated on the device and kept in the secure store) and queued in an outbox; the outbox flushes oldest first when the network is back, uses the reading's own id as the idempotency key so a retry never records twice, stops at the first network failure, and drops anything the server rejected for good. Each table module opens with its written conflict rule: readings are append only, medicine events are last writer wins by device time, the care plan is server wins. A referral is never shown as confirmed until the clinic confirms it. Signing out wipes the local store.

Red flags are checked on the device before anything else: systolic at or above 180 or diastolic at or above 120, glucose under 3.0 or over 25 mmol/L, pulse under 40 or over 130 show an emergency banner that tells the patient to call 911 or the care team and never reach any assistant. The rules are a pure function with their own tests. The same ink and coral tokens drive both colour schemes through the React Native build of `apps/design-tokens`, and every screen carries the synthetic data label.

<table>
<tr>
<td><img src=".github/readme/08-mobile-app/01-today-light.jpg" alt="Today screen in light mode: the synthetic data tag, the dose due now with Taken and Missed, doses taken so far, and the latest blood pressure, pulse and weight cards; tab bar with icons" width="260"></td>
<td><img src=".github/readme/08-mobile-app/02-medicines-light.jpg" alt="Medicines screen in light mode: furosemide and warfarin with each dose time, Taken and Missed, and warfarin tagged that the care team decides on missed doses" width="260"></td>
<td><img src=".github/readme/08-mobile-app/03-readings-light.jpg" alt="Readings screen in light mode: blood pressure, pulse, glucose and weight choices, the entry form and the history marked sent" width="260"></td>
</tr>
<tr>
<td><img src=".github/readme/08-mobile-app/04-check-in-light.jpg" alt="Check-in screen in light mode: how do you feel compared with last week, three symptom switches and an optional note" width="260"></td>
<td><img src=".github/readme/08-mobile-app/05-care-light.jpg" alt="Care screen in light mode: open flagged results with their progress from care team alerted to closed, and referrals" width="260"></td>
<td><img src=".github/readme/08-mobile-app/06-today-dark.jpg" alt="Today screen in dark mode, the same layout on ink with the coral accent" width="260"></td>
</tr>
</table>

Tests: 43 Jest tests over the red-flag rules, medicines-due logic, the outbox queue and the conflict rules, plus a TypeScript check, run by `make test-mobile` and in CI without a device. A Maestro flow records a reading in airplane mode, checks it is waiting to send with no emergency banner, then syncs it. The screenshots come from the web export of the same code rendered at phone size with the gateway mocked.

Principles applied: the device is a data store, so it holds the minimum, encrypts it and wipes it; a write is local first and idempotent on retry; every synced table states its conflict rule in code, not in a wiki.

</details>

<details>
<summary><strong>11. Patient assistant</strong>: safety gate first, grounded answers, claim-by-claim verification, every call logged</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/06-assistant-dark.png">
  <img alt="The patient assistant, in order. A patient question first meets the safety gate, which applies rules with no model; a red flag returns the emergency text or a handover with no model call. Safe questions get the care context (no identifiers), then retrieval, which uses EmbeddingGemma vectors through Ollama, the Neo4j guideline graph, and a corrective grade-and-rewrite step. Claude then answers with US-only processing, a second call verifies the answer claim by claim, and the patient gets a cited reply or a handover. Every model call is logged to ai_events with ids and token counts but no text." src=".github/readme/architecture/06-assistant.png">
</picture>

The `assistant` service answers a patient's question from their own care plan, readings and a small approved corpus, and nothing else. It works in this order:

1. **Safety gate before any model.** Red flags (chest pain, stroke signs, trouble breathing, fainting, self-harm, glucose under 3 or over 25, blood pressure over 180/120) return the emergency text with the configured number and never reach a model. Warfarin, insulin dosing, tapering, missed or extra doses return a handover to the care team. Nineteen gate cases are tested.
2. **Minimum necessary context.** The model sees the question after identifier scrubbing, the care plan as tagged facts (programmes, medicines, doses, schedules, high-risk flags, alert and case states), recent readings by date, and at most three corpus sections after an injection filter. No name, record number, email, birth date, staff free text or conversation history.
3. **Answer, then verify.** A second call receives the same sources and the numbered candidate sentences and returns a strict JSON array of booleans. A sentence with no supporting source is removed; an answer with nothing left becomes a handover.
4. **Every call logged, never the text.** The `ai_events` table keeps ids, role, model, provider, region, token counts, latency, outcome and source tags. Both calls carry `inference_geo: us` and a `max_tokens` cap; the model per role comes from one `ModelFor(role)` function. Audit rows survive a conversation delete.

Claude is called through the official Anthropic C# SDK. Microsoft Agent Framework was evaluated and deferred: the assistant has no tool loop, and the per-request governance is simplest on the SDK's own request parameters; the model gateway interface is the seam to add it later.

![Terminal output of the assistant smoke test: one live question answered in five sentences, each cited to the home blood pressure corpus section, with the answer and verify calls both on claude-opus-5-5 in the US region and their token counts and latency](.github/readme/11-assistant/01-live-smoke.jpg)

Tests: 45 in total. 35 unit tests cover the gate, the must-refuse cases (a diagnosis, stopping a medicine, missed-dose advice), the injection filter, verdict parsing and the exact request parameters; 9 integration tests cover the conversation API against real Postgres and RabbitMQ, including another patient's conversation answering 404 and a missing session header answering 401; one evaluation test runs a 20-item golden set against `evals/thresholds.yaml` with a scripted model (20 of 20 on outcome, source recall and must-not-contain) and is what `make eval` runs. Edge cases EC-AI-001 to EC-AI-004 each have a named test. The tests found two real bugs before any live call: the sentence splitter attached a trailing citation tag to the next sentence, which would have failed every verification, and the SDK's model enum serialised as quoted JSON in the audit row.

Principles applied: identity from the session, never from the model; refuse by rule before you reason by model; verify claim by claim and drop what is unsupported; log what happened, not what was said.

**The retrieval pipeline (section 11b).** The first slice found corpus sections by keyword alone, which breaks the moment a patient says "my scales" instead of "daily weight". The pipeline now runs four stages, each timed and counted so the evaluation can say what it adds:

1. **Hybrid search.** The BM25 keyword scorer and a vector search over EmbeddingGemma embeddings (`embeddinggemma:300m` through a local Ollama container, 768 dimensions, model name and dimension recorded with the index) run side by side, and reciprocal rank fusion merges the two ranked lists. When no embedder is configured the vector stage is skipped and the trace says so; a turn never fails because the embedder is down.
2. **GraphRAG.** A Neo4j knowledge graph holds the approved guidance as a map: programmes, medicines, reading kinds and conditions linked to the corpus sections about them (`GUIDED_BY`, `RELEVANT_TO`, `EXPLAINED_IN`, `MONITORS`, `TREATED_BY`). It is built idempotently from front matter at the top of each corpus file, so the corpus stays the single source of truth, and it holds no patient data at all: the patient's own programme, medicine and reading names are the query anchors, sent as Cypher parameters. One or two hops from those anchors reach sections no search would rank, because the question never mentioned them.
3. **Corrective step.** A capped grade call (128 tokens, US processing) answers one question: are these sources enough? If not, one rewrite call turns the question into a better search query and the stages run again. Still not enough: the assistant says it could not find the answer and points to the care team, with no answer call at all. The grader can only say yes or no; it cannot add or reorder sources.
4. **Verification** as before, claim by claim.

![Neo4j Browser showing the whole guideline knowledge graph: 18 connected nodes across Programme, Medicine, ReadingKind, Condition and Section labels and 32 relationships of five types, built from the corpus front matter](.github/readme/11-assistant/02-neo4j-guideline-graph.jpg)

The second picture is the expansion the graph stage runs for Ruth's persona (heart failure, weight readings, furosemide): from those three anchors, one and two hops reach the daily weight section both through the programme and through the medicine, plus the when-to-contact section, which is exactly the material a "why does the nurse care about my scales" question needs and a keyword search misses.

![Neo4j Browser showing the two-hop expansion from the HeartFailure, Weight and Furosemide anchors: 13 relationships reaching the daily weight, when to contact and blood pressure sections](.github/readme/11-assistant/03-graph-expansion-ruth.jpg)

Every stage and every model call is an OpenTelemetry span carrying stage name, hit count, milliseconds, model and token counts under the gen_ai conventions, never prompt or answer text; set `LANGSMITH_API_KEY` and the same spans also reach LangSmith. The LangSmith workspace is in the US region, and the smoke runner exports the same spans, so one corrective turn appears there as `retrieval keyword`, `retrieval fusion`, `retrieval grade` with its `chat grade` child, `retrieval rewrite` and the second pass.

![Ten LangSmith runs from one corrective turn, pulled from the LangSmith API: stage spans and their model-call children with token counts, every run with null inputs and no answer text](.github/readme/11-assistant/05-langsmith-runs.jpg)

Locally `make up` starts Neo4j and `docker compose --profile ai up` adds Ollama (`make ollama-pull` fetches the model).

The live run below asks two questions. The first is the one from the earlier smoke test; the second, "why does the nurse care about my scales", never says weight, heart failure or furosemide. The keyword and vector stages still find the daily weight section, the graph stage reaches it through Ruth's medicine (cited as `graph: Furosemide -> daily-weight`), the grader passes it in one pass, and the answer ties the guidance to her two most recent weights and the open case. The stage table under each answer is what `ai_events.retrieval_stages` stores: names, hit counts and milliseconds, no text. The vector stage's five seconds is the one-time index build while Ollama loads the model; the second question's graph expansion took 45 ms.

![Two live smoke transcripts: each shows the question, the cited answer, a stage table with keyword, vector, graph, fusion and grade hit counts and milliseconds, the grade verdict, and the Grade, Answer and Verify calls on claude-opus-5-5 in the US region with token counts and latency](.github/readme/11-assistant/04-pipeline-smoke.jpg)

`make eval` now prints a retrieval table alongside the outcome table, scored four ways over the same golden set with a deterministic hashing embedder and an in-memory graph (so it proves the pipeline logic, not the embedding model):

| configuration | items | recall@3 | MRR | corrected turns |
| --- | --- | --- | --- | --- |
| keyword only | 11 | 91 % | 0.86 | 0 |
| hybrid (keyword + vector) | 11 | 91 % | 0.79 | 0 |
| hybrid + graph | 11 | 100 % | 0.85 | 0 |
| full pipeline (corrective on) | 11 | 100 % | 0.85 | 0 |

What the table shows: the graph stage lifts recall to 100 % (the four new golden items are the ones that need it); the hashing embedder used offline lowers MRR, which is why the real-embedding smoke above matters; and the corrective step corrected nothing here because the scripted grader always finds an overlap, so its behaviour is proven by unit tests instead (one rewrite and a second pass; two insufficient grades hand over with no answer call; correction switched off). Thresholds for the full configuration are recall@3 90 % and MRR 0.80 in `evals/thresholds.yaml`.

Tests after this slice: 67 (was 45), including a Neo4j integration test through Testcontainers that loads the graph twice and proves the MERGE loader is idempotent, span tests that assert no prompt text reaches a tag, edge cases EC-AI-005 (insufficient after a rewrite hands over) and EC-AI-006 (graph store down skips the stage and still answers), and one the live run earned: an embedder timeout surfaces as a cancellation exception, which the first version let through and which crashed the turn; the stage is now skipped unless the caller itself cancelled.

On AKS both are off by default, so the cloud build runs keyword retrieval with the corrective step, because no managed Neo4j was added; ADR 0007 records the choices, and the two new model calls have call cards like the first two.

</details>

<details>
<summary><strong>12. The whole stack on one laptop</strong>: <code>make up</code>, <code>make seed</code>, one reading through five services</summary>

Issue #13 was the first time every service ran together from Compose: PostgreSQL, RabbitMQ, the OpenTelemetry collector, the YARP gateway and the five .NET services, nine containers behind one port. The first start on this laptop's slow disk took longer than the health checks allowed, so Postgres and RabbitMQ now have a `start_period` that covers `initdb`; the same images start in seconds on a normal disk.

![docker compose ps: nine containers, every service healthy, each service on its own port behind the gateway on 8080](.github/readme/12-compose-e2e/01-compose-ps.jpg)

The journey below is one synthetic persona, Daniel (hypertension, medium tier), and one home blood pressure reading sent through the gateway. The `readings` service stores it, matches the programme threshold and raises an alert; `AlertRaised.v1` leaves through the outbox and over RabbitMQ; `care-coordination` opens a high-priority case on the worklist with the alert as its reason; the `assistant` answers the patient's question from that live reading, the case state and two corpus sections, with every sentence cited; a warfarin question is handed over by the gate before any model runs; and `ai_events` shows the two model calls (answer and verify) on `claude-opus-5-5` in the US region with their tokens and latency, and the gate decision with no model at all.

![Terminal transcript: a 178 over 108 reading returns 201 with an alert id, the alerts list shows it Raised at tier Medium, the care-coordination worklist shows an open High priority case with an AlertRaised reason, the assistant answers with four citations, the warfarin question returns a Handover, and the ai_events table lists the Answer, Verify and Gate rows](.github/readme/12-compose-e2e/02-journey.jpg)

Two things broke on the way and both were environment, not code: a Postgres volume created before the service list grew held only the first service's database and logins, so the four newer services failed authentication (the init script runs once, on an empty volume; `make down` removes the volume); and `.dockerignore` excluded every Markdown file, which silently dropped the assistant's corpus from the image and turned the first question into a 500. The corpus is now the one Markdown exception.

Principles applied: integrate early and run the real thing; health checks describe reality, not hope; an ignored file is a build input too.

</details>

<details>
<summary><strong>12b. On AKS</strong>: Terraform from GitHub Actions with OIDC, signed images, Argo CD syncing the cluster from <code>deploy/</code></summary>

The deploy workflow (`.github/workflows/deploy.yml`) is the only path to the cloud. On a merge to `main` it runs `terraform apply` with a federated token (no stored cloud keys), builds every service image from the repository root, scans it with Trivy, attaches an SBOM, signs it with cosign, and commits the new tags into `deploy/charts/<service>/values-dev.yaml`. Argo CD watches that folder and syncs the cluster; the `production` environment gate means a person approves each run.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/01-azure-dark.png">
  <img alt="CareLoop on Azure in Central US, resource group rg-careloop-dev-cus. Along the top, outside the virtual network: Container Registry (signed images only), Azure Service Bus (topics and inbox queues), Application Insights with Log Analytics, a Storage account for studies and models, and Azure Machine Learning as the model registry. Inside vnet-careloop-dev-cus, the snet-aks subnet holds the AKS cluster aks-careloop-dev-cus: patients and clinicians reach ingress-nginx over HTTPS (TLS by cert-manager), then the YARP gateway, then the seven CareLoop deployments; KEDA, Argo Rollouts, Argo CD and the OpenTelemetry Collector run beside them. The services exchange events with Service Bus, reach PostgreSQL Flexible Server in the snet-pe subnet through a private endpoint with Entra authentication, and Key Vault sits in the same subnet for CSI secrets. The collector sends OTLP to Application Insights. Outside Azure, GitHub Actions pushes signed images to the registry using OIDC and Terraform, and Argo CD pulls the image tags from the deploy folder in GitHub." src=".github/readme/architecture/01-azure.png">
</picture>

Everything in the resource group was created by Terraform from GitHub Actions; every pod signs in with its own workload identity, so the cluster holds no stored secrets, and the database and Key Vault have no public endpoint.

![kubectl get pods across the cluster: Argo CD, ingress, cert-manager and the five CareLoop services listed, with the Argo CD application list showing each service application Synced](.github/readme/12b-aks-deploy/01-platform-pods.jpg)

![Argo CD application detail: the care-record application Synced and Progressing, the pod in CreateContainerConfigError with the event "secret care-record-secrets not found", the point where the charts still expected a Key Vault secret](.github/readme/12b-aks-deploy/02-argocd-sync.jpg)

Three runs failed before one passed, each for a reason now fixed in code: Azure stores the Postgres Entra administrator name truncated, so Terraform wanted to replace it every run (now ignored); the tags job ran `yq` against a values file that did not exist yet on a first deploy (now created first); and a transitive `Microsoft.Bcl.Cryptography` 10.0.2 tripped the vulnerability gate in CI (now pinned to the patched release). A fourth failed when the Azure CLI's own polling of the in-cluster Argo CD install returned an error after the install had worked; that step now retries.

The pods above were waiting for a secret that nothing should ever write. Azure Database for PostgreSQL on this cluster accepts Entra sign-in only, so the platform library now asks the pod's workload identity for a token and hands it to Npgsql as a rotating password, and Wolverine talks to Azure Service Bus with the same identity (topics per service, a subscription per inbox, created by Terraform). The result is a namespace with no Secret objects at all, every service Running, and the gateway answering on the public ingress.

![kubectl get pods in the careloop namespace: the five services and the gateway all Running on the same image tag; the Argo CD application list Synced; and curl against the public gateway's ready endpoint returning every service up](.github/readme/12b-aks-deploy/03-live-platform.jpg)

![Terminal proof of no stored credentials: kubectl get secrets returns nothing in the careloop namespace, the service account carries its workload identity client id, the Postgres server shows Entra on and password sign-in off, and the Service Bus subscriptions are active](.github/readme/12b-aks-deploy/04-workload-identity.jpg)

Two defects showed up only on the real cluster: the gateway image declared its user by name, which Kubernetes cannot prove is non-root (fixed with the numeric uid the .NET base image exports), and epic-integration refused to start without its Epic client id and SMART redirect address, which the dev values now carry. One replica per service in dev, because the canary step briefly doubles the pods and the two-node cluster has no room for more.

The ingress asks cert-manager for a Let's Encrypt certificate through a ClusterIssuer that Argo CD syncs like everything else. Two things stood in the way, both visible in Git: Azure Policy refused the ACME solver pod because it runs in the workload namespace from a registry that is not ours (the policy now admits that one image), and Argo CD reported cert-manager as drifted because AKS's admission enforcer edits the webhook (ignored). The gateway now answers over HTTPS with HSTS on, and `make load-aks` in the Scaling section ran against this cluster.

![Terminal proof of TLS: the gateway-tls certificate Ready, an HTTP/2 response with Strict-Transport-Security from the public host, the Let's Encrypt issuer and validity dates from openssl, and the ready endpoint over https listing every service up](.github/readme/12b-aks-deploy/06-tls.jpg)

Principles applied: a pipeline you can rerun is worth more than one that worked once; fail on known vulnerabilities, then fix the dependency rather than the gate.


**Closing the section (11 December).** The assistant reads its Anthropic key from Key Vault through the CSI driver and workload identity, and answered a live chat on the cluster. The OpenTelemetry collector got its own workload identity and mounts the Application Insights connection string the same way, exports traces, metrics and logs with the `azuremonitor` exporter, and deletes `db.query.text` before anything leaves the cluster. Within an hour Application Insights held about 30,000 requests, 190,000 dependencies, 30,000 traces and 6,000 metrics from the five services, most of them from the KEDA load run.

![Application Insights query output: requests by service and route and dependencies by service and type, all five services present, route templates only](.github/readme/12b-aks-deploy/08-app-insights.jpg)

`make deploy` runs the deploy workflow by hand and `make destroy` runs a destroy workflow (`terraform destroy` with the same OIDC identity, behind the same approval gate, after typing `destroy-dev`). Sigstore's transparency log returned 500 on three runs in a row; the signing step now retries rather than ship an image whose signature has no log entry. Cost so far for the whole Azure estate, month to date: 3.55 USD (2.89 virtual machines, 0.52 virtual network, 0.12 container registry; Postgres and Service Bus inside their free allowances), under a 150 USD budget alert.

</details>

<details>
<summary><strong>10. Power Apps care-team worklist and referral desk</strong>: Dataverse tables from code, a model-driven app, a React code component in the CareLoop design language</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/05-power-dark.png">
  <img alt="The care team's side. care-coordination's worklist is read through the gateway by sync_worklist.py, which sends ids and codes only and upserts them into Dataverse (cases, case reasons, referrals) inside the Power Platform environment in the North America geography. The model-driven app shows them in views and forms, and the Cases view uses the CareLoop worklist control, a PCF component built on the design tokens. A new referral starts a Power Automate approval flow that waits for the care team lead to approve or reject it." src=".github/readme/architecture/05-power.png">
</picture>

The staff side is a model-driven Power App on Dataverse, built entirely from scripts in `power-platform/scripts/` so it can be recreated in any environment: `schema.py` creates the publisher, solution, choice sets and three tables (Case, Case reason, Referral) with alternate keys for idempotent upserts; `views_forms.py` shapes the views and forms; `sync_worklist.py` pushes the live care-coordination worklist in (ids and codes only, never names); `seed_referrals.py` and `seed_bulk.py` fill it with a deterministic synthetic dataset of 120 cases, 219 reasons and 60 referrals so every view has something to show. `make power-schema` and `make power-sync` run them.

The default grids on two views are replaced by Power Apps component framework controls written in React against the shared design tokens (`apps/design-tokens`), so the staff app looks like the rest of CareLoop rather than a stock grid. The worklist (`power-platform/pcf/worklist/`) on the Cases view opens with the number of open cases and a bar showing how they split by priority, then tabs for all open, urgent and high, and unassigned work, each with its count. Every row carries a priority rail, the patient id, programme and tier, the first reason behind the flag with its rule code, whether anyone has acknowledged it, the owner (unassigned work stands out) and how long the case has waited. The referral desk (`power-platform/pcf/referrals/`) on the Open referrals view groups referrals into overdue, due this week and later, soonest first, and draws each one on its sent, accepted, seen and closed track, so a coordinator sees at a glance which referrals nobody has accepted yet. `views_forms.py` binds both controls to their views in code, listing the control before the stock grid so it becomes the default, and gives the case and referral forms a header with priority or urgency, state, owner and the key date. `make power-pcf` builds, tests and pushes both controls.

`theme.py` (`make power-theme`) gives the app the CareLoop look: a modern theme with the ink header and the CareLoop logo, and a site map whose Worklist, Referral desk and Case reasons entries carry Lucide icons. Model-driven theming stops at the header, the font and the accent colour; the page canvas and the navigation pane stay Microsoft's, and there is no supported dark mode for them, which is why the two controls paint their own paper-coloured surface.

![The Cases view rendered by the CareLoop worklist control under the ink CareLoop header: "79 open cases", a priority bar with Urgent 18, High 18, Medium 31 and Low 12, tabs for All open, Urgent and high, and Unassigned, a "Synthetic data" badge, and rows with a coloured priority rail, an eight-character patient id, programme and tier, the reason with its rule code such as GLUCOSE-GT-15, whether it was acknowledged, the owner and the days waited](.github/readme/10-power-apps-staff/01-worklist.jpg)

![The same worklist on the Unassigned tab: 31 cases with no owner, most urgent first, each owner shown as "Unassigned" in the accent colour so a coordinator sees what nobody has picked up](.github/readme/10-power-apps-staff/01b-worklist-unassigned.jpg)

![Case SYN-027 opened from the worklist: a form header showing Urgent priority, Open state, no assignee and the time it was opened, the ids-and-codes details section, and a "Why this case is on the worklist" subgrid listing a missed check-in and two readings outside the clinician's threshold](.github/readme/10-power-apps-staff/02-case-form.jpg)

![The Open referrals view rendered by the CareLoop referral desk control: "50 open referrals", "30 overdue, 20 waiting for the receiving team to accept", and an Overdue group where each referral shows its specialty and reference, patient id and sent date, urgency, a four-stop sent, accepted, seen and closed track filled to its current stage, who accepted it or "Not accepted yet", and how many days overdue it is](.github/readme/10-power-apps-staff/03-referrals.jpg)

![Active case reasons view: 222 rows of alert, missed check-in and overdue referral reasons with their codes and observed time](.github/readme/10-power-apps-staff/04-case-reasons.jpg)

Every sent referral has to be accepted by a person before anything else happens to it. That approval is a Power Automate cloud flow, `Referral acceptance approval`, created by `power-platform/scripts/flow.py` straight into the solution rather than drawn in the designer: a Dataverse trigger on Referral rows whose status is Sent, an Approvals "start and wait" step assigned to the account in the `cl_ReferralApprover` environment variable, and a condition that marks the row Accepted with the responder's account on approve, or writes the decline and its comment into the notes on reject. The approval text carries the referral title, specialty, urgency and due date only; nothing about the patient leaves Dataverse. The flow definition and the environment variable are exported with the rest of the solution; the variable's value stays out of Git so each environment names its own approver.

![The flow in the Power Automate designer: trigger "When a referral is sent", then "Start and wait for an approval", then an "Approved" condition whose True branch runs "Mark referral accepted" and whose False branch holds one action](.github/readme/10-power-apps-staff/05-approval-flow.jpg)

![The flow's 28-day run history: four runs on 10 December, all Succeeded, each lasting between 44 seconds and four and a half minutes while a person answered the approval](.github/readme/10-power-apps-staff/06-approval-runs.jpg)

What crossed into Dataverse is the minimum: case and reason ids, patient ids, codes and status. No names, no readings, no free text from a patient. The environment sits in the North America geography (the tenant only offers macro-region placement, so it landed in Canada), recorded in the residency register. A data loss prevention policy, scoped to this environment alone, is the last control: seven connectors sit in the Business group (both Dataverse connectors, Approvals, Notifications, Office 365 Users and Outlook, Teams), the seventeen Microsoft 365 connectors the platform refuses to block stay in Non-business, and the other 1,869 connectors are Blocked, with Blocked as the default for anything Microsoft adds later. So no flow or app in the environment can carry a Dataverse row to an outside service. The policy was created once in the admin center and `power-platform/scripts/dlp.py` keeps its groups right through the governance API, because the admin center's connector search offers the legacy Dataverse connector under the same name and the first version of the policy suspended the approval flow for exactly that reason.

![The policy editor's connector step: Business (7), Non-business (17) and Blocked (1869) as the default group, with SharePoint and OneDrive for Business shown among the unblockable Microsoft 365 connectors in Non-business](.github/readme/10-power-apps-staff/07-dlp-policy.jpg)

Principles applied: build the staff app the way the services are built, from code that reruns; the design system is the brand, so the code component borrows the same tokens; the least data that answers the question is the data that moves.

</details>

<details>
<summary><strong>13. Imaging Lab</strong>: pretrained DenseNet-121 and a lung U-Net, PatchCore as the safety gate, a Python service behind a queue, a report draft the clinician rewrites</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/readme/architecture/07-imaging-dark.png">
  <img alt="The imaging service. A clinician, for research use only, uploads a film through the YARP gateway, which checks the care team, to the FastAPI imaging API. The API stores the film in the Storage account and puts the study id on an Azure Service Bus queue. The imaging worker reads the film and the ONNX models from Storage, runs the safety gate (quality rules and PatchCore), then DenseNet and U-Net for findings and Grad-CAM, and writes the results to the imaging database. On request, the API asks the LangGraph report agent for a draft, which calls Claude with US-only processing; a clinician rewrites and signs every report." src=".github/readme/architecture/07-imaging.png">
</picture>

CareLoop v2 adds chest X-ray support for clinicians. Everything here is research use on public, de-identified data (Kermany pneumonia set, CC BY 4.0; NLM Montgomery and Shenzhen sets), and every result is clinician-only and labelled as such. The lab lives in `labs/imaging` (Python 3.12, uv, CPU-only PyTorch); the service in `services/imaging` (FastAPI) runs the exported ONNX models with no torch at all.

**Data first.** A DICOM reader keeps an allow-list of acquisition tags and drops everything else; a planted canary name and ID never reach the manifest (EC-IMG-003). OpenCV rules reject over- and under-exposed, flat, tiny and rotated films with a reason a clinician can read (EC-IMG-002); CLAHE and Otsu give a first lung mask and a rough cardiothoracic ratio. Splits are hashed from the file path with a fixed seed, so the same film lands in the same split on every machine without a saved list.

**The classifier, measured.** A TorchXRayVision DenseNet-121 (`densenet121-res224-all`) stays frozen; a class-weighted logistic head is trained on its 1,024 features from 4,139 Kermany training films, the operating point is chosen on 876 validation films for a sensitivity of 0.90, and everything below is reported on films the head never saw. Expected calibration error uses ten bins; the confidence interval is a 1,000-sample bootstrap.

| Split | n | Prevalence | AUROC (95% CI) | Sensitivity | Specificity | ECE |
| --- | --- | --- | --- | --- | --- | --- |
| Kermany test (internal, paediatric pneumonia) | 809 | 0.74 | 0.992 (0.987 to 0.995) | 0.870 | 0.995 | 0.050 |
| Montgomery (external, adult tuberculosis) | 138 | 0.42 | 0.802 (0.723 to 0.873) | 0.379 | 0.963 | 0.099 |
| Shenzhen (external, adult tuberculosis) | 662 | 0.51 | 0.520 (0.476 to 0.562) | 0.119 | 0.979 | 0.306 |

![ROC curves for the abnormality head: Kermany test at AUROC 0.992, Montgomery external at 0.802 and Shenzhen external at 0.520 against the chance diagonal, showing the drop from the training population to adult tuberculosis films](.github/readme/13-imaging-lab/01-classifier-roc.jpg)

![Reliability diagram on the Kermany test split: observed abnormal fraction against predicted probability across ten bins with an expected calibration error of 0.050, the model slightly under-confident in the middle bins](.github/readme/13-imaging-lab/02-classifier-calibration.jpg)

![Grad-CAM overlays on four Kermany test films: two normal films at p 0.02 and 0.06 and two pneumonia films at p 1.00 and 0.99, the heat concentrated in the lung fields on the pneumonia films](.github/readme/13-imaging-lab/03-classifier-gradcam.jpg)

Three things the numbers say that the headline AUROC does not. The threshold chosen for 0.90 sensitivity on validation gives 0.870 on the test split, below the 0.90 bar in `evals/thresholds.yaml`, so the operating point is reported as a miss, not rounded up. The external sets are adult tuberculosis films and the training set is paediatric pneumonia: the head is near chance on Shenzhen and badly calibrated there (ECE 0.31), which is the plainest case for the safety gate and the clinician-only rule. Kermany carries no sex and only one age band, so the subgroup report is empty on the internal split; on Montgomery the AUROC is 0.91 for women and 0.70 for men, a gap far wider than the 0.05 the thresholds allow, and the model card says so. None of this is tuned away: the result is what a frozen backbone and a linear head give on a CPU in an afternoon, and it is the baseline the external validation step exists to expose.

The lung U-Net (MONAI, 256 px, trained from scratch on 111 Montgomery films for 40 epochs on the CPU) reaches a mean Dice of 0.958 on the 27 held-out films, minimum 0.869 and fifth percentile 0.910, against the 0.90 bar in `evals/thresholds.yaml`. It passes on the mean and on the fifth percentile; one film falls under the bar and is listed in the model card as not yet inspected.

![Four Montgomery test films with the manual lung mask outlined in grey and the U-Net prediction in coral, Dice 0.984, 0.951, 0.968 and 0.968, the two outlines overlapping on every lung field](.github/readme/13-imaging-lab/04-unet-montgomery.jpg)

The mask is what the service uses to measure the cardiothoracic ratio and to crop the classifier's Grad-CAM to the lung fields, so a Dice miss shows up as a wrong ratio rather than a wrong diagnosis. The training set is small and all from one hospital, which is why the per-film minimum is reported next to the mean.

**The anomaly gate, measured.** PatchCore is written directly over the same frozen DenseNet-121: patch features from dense blocks 2 and 3, a 10 percent greedy coreset from 400 training normals, and the score is the largest distance from any patch to its nearest normal patch. The gate threshold is the 95th percentile of validation-normal scores, chosen on normals only, so it needs no abnormal films to recalibrate. A convolutional autoencoder (reconstruction error at 128 px) is kept as the baseline. Both are measured on 207 test normals, 300 test pneumonia films and 66 generated unsuitable films (rotated, inverted, cropped, over-exposed and defocused normals, plus six public-domain photographs).

| Metric | PatchCore | Autoencoder | Bar |
| --- | --- | --- | --- |
| Finding AUROC, normal versus pneumonia (95% bootstrap CI) | 0.896 (0.869 to 0.923) | 0.209 (0.172 to 0.248) | 0.80 |
| Gate false alarm rate on test normals | 0.043 | 0.082 | 0.05 |
| Unsuitable films caught by the model alone | 0.924 | 0.439 | reported |
| Pneumonia films sent to a person before the classifier | 0.547 | 0.033 | reported |

![Two histograms of anomaly scores, PatchCore on the left and the autoencoder on the right, with test normals in grey, pneumonia in coral and the generated unsuitable films in ink; the dotted gate threshold separates the PatchCore normals from most unsuitable films, while the autoencoder histograms overlap](.github/readme/13-imaging-lab/05-anomaly-scores.jpg)

![Four PatchCore patch maps: a normal film scoring 27 that passes the gate, a pneumonia film scoring 41 with the hot patches over the consolidated lung, a photograph of coins scoring 66, and an over-exposed film scoring 37, the last three routed to a person](.github/readme/13-imaging-lab/06-anomaly-maps.jpg)

**How to read the anomaly score.** The score is a distance, not a probability. The frozen DenseNet turns a 224 px film into a 28 by 28 grid of 1,536-number patch descriptors (one per 8 by 8 pixel region, each describing the texture and edges around it, pooled from dense blocks 2 and 3). The memory bank holds the descriptors of 400 normal training films, thinned to the 31,360 (10 percent) that best cover the rest. Scoring a new film means asking, for each of its 784 patches, how far the nearest normal patch in the bank is; the film's score is the largest of those distances, so one patch of never-seen texture is enough to raise it, and a film that looks like a normal film everywhere stays low. The gate threshold, 33.6, is the 95th percentile of validation-normal scores: the service accepts that one normal film in twenty will be sent to a person, and in return needs no abnormal films to set the line.

**What the histograms show.** Test normals (grey) cluster between 25 and 33, pneumonia films (coral) sit higher and wider, 28 to 50, and the generated unsuitable films (ink) run from 33 to 86. Two things follow. The coral and grey distributions overlap, which is why the finding AUROC is 0.90 rather than 1.0, and the coral mass to the right of the dotted line is the 55 percent of pneumonia films the gate sends to a person before the classifier runs. The ink films sit almost entirely right of the line, which is the gate's main job; the five that fall left of it are defocused films, because blur removes exactly the fine texture the patch distance measures, and those are caught by the sharpness rule instead. The autoencoder panel is the lesson: its score is pixel reconstruction error at 128 px, and a hazy pneumonia film reconstructs better than a crisp normal film, so coral sits left of grey and the AUROC is 0.21, below chance. Reconstruction error measures how much fine detail an image has, not how normal it is.

**What the patch maps show.** Each map is the 28 by 28 grid of nearest-normal distances, upsampled to 224 px and laid over the film with the inferno colour scale: dark purple for patches with a close match in the bank, through orange, to yellow for the patches furthest from anything normal. The colour scale is stretched separately for each film, so yellow means "the most unusual part of this film", not a fixed distance; the score in each title is the absolute number, and it is the only thing the gate compares with the threshold. Read that way: on the normal film (score 27, under the line) even the warmest patches are close to normal, so its brightest areas carry no meaning beyond ordinary variation between films. On the pneumonia film (score 41) the warm region sits over the patient's right lung, on the left of the image, where the consolidation hides the usual vessel pattern; this is the "where" the service shows a clinician next to the score. On the photograph of coins (score 66) the coin faces stand out against the dark background, and its most unusual patch is twice as far from the bank as the threshold allows. The over-exposed film (score 37) has no single hot spot: washing out the bone edges moves many patches a little way from normal, and the largest of those distances is enough to cross the line. A map is evidence for a person, not a diagnosis: a warm patch says "this texture is unusual for a normal film", and the clinician decides what it is.

The gate the service runs is the quality rules followed by PatchCore, and either one routes a film to a person, so `imaging-lab gate-eval` measures that combination through the same ONNX path the service uses. Combined, it catches 66 of 66 unsuitable films (PatchCore alone misses 5 of the 12 defocused ones; the new sharpness rule catches all 12) at a false alarm rate of 0.043 on test normals, against bars of 0.95 and 0.05. Measuring the rules on real films also exposed a mistake from section 13: the lung-mask rules (lung fraction, rotation) and an aspect limit of 1.6, all set on synthetic films, rejected 28 percent of real normal films and 77 percent of real pneumonia films. The Otsu lung mask fails on many paediatric films, so those two checks now flag instead of reject, PatchCore catches rotated films (12 of 12), and the aspect limit moved to 2.2, above the 99th percentile of real films; the rules now stop no real test normals. The autoencoder's AUROC of 0.21 is below chance: pneumonia films, being hazier, reconstruct better than crisp normals, which is the plainest demonstration that reconstruction error is a baseline, not a detector. One number to carry forward: PatchCore sends 55 percent of pneumonia films to a person before the classifier sees them, which is the gate doing its second job (findings the classifier was never trained for) and also means the classifier's test numbers describe the films that pass the gate.


**Principles applied.** Measure before modelling, and define the metric before training: the operating point is chosen for sensitivity on the validation split and reported on a test split the model never saw. Pretrained over trained from zero: the DenseNet backbone stays frozen and only a logistic head learns the label, which a laptop CPU does in minutes and cannot overfit badly. Calibration matters as much as discrimination, so the reliability diagram and expected calibration error sit next to the AUROC. Report by subgroup (sex, age band) with bootstrap confidence intervals, and say when the gap is wider than the threshold. A gate before the model is a control the model cannot talk its way past: anomaly detection runs first and sends unusual images to a person. Every result names the exact weights that produced it (name, version, SHA-256, threshold), so a disagreement between model versions is visible, not mysterious (EC-IMG-006). Weights are artefacts, not code: they travel through a private Blob container and the Azure Machine Learning registry, never inside the signed image. The queue absorbs a spike and the worker is idempotent, so a redelivered message is harmless and a failing film is dead-lettered where someone can see it (EC-IMG-005). Row level security decides who sees a study before any application code runs (EC-IMG-009). The model drafts; a person reports: the agent sees eight allow-listed numbers, code removes any sentence with an unsupported number or a diagnostic word, and the clinician's own text is what is stored, with the edit recorded (EC-IMG-007, EC-IMG-008).

</details>

<details>
<summary><strong>17. Biosignals Lab</strong>: a quality gate before any number, heart rate and HRV, an abnormal-beat autoencoder tested on people it never saw, activity from a phone's accelerometer</summary>

The lab lives in `labs/biosignals` (Python 3.12, uv, NeuroKit2, CPU-only PyTorch for training, ONNX Runtime for scoring). It uses three public, de-identified research datasets: the MIT-BIH Arrhythmia Database and the BIDMC PPG and Respiration Dataset (both ODC-By 1.0, PhysioNet) and the UCI Human Activity Recognition dataset (CC BY 4.0). Results are research use and clinician-only. `make bio-test` runs the 31 tests on synthetic signals with no download; `make bio-data` and `make bio-train` reproduce every number below.

**The gate comes first.** A recording that is too short, flat (lead off), missing samples, clipped, noisy, sampled under 100 Hz, or that gives a heart rate outside 25 to 250 bpm is refused with its reasons, and nothing is scored (EC-BIO-001 to EC-BIO-006). NeuroKit2's built-in quality score rated heavy muscle noise "Excellent", so the gate uses two measures a clinician can follow: the kurtosis of the baseline-free signal (a clean ECG is spiky, noise is not) and the share of samples stuck at the amplifier's limits. On real Holter recordings it accepted 1,319 of 1,320 thirty-second windows.

**The beat detector, measured on new people.** An autoencoder learns to copy normal heartbeats only; an unusual beat comes back wrong, and how wrong is the score. Training and testing follow the inter-patient split used in the literature (de Chazal: 22 people to train, 22 different people to test, paced records left out), because testing on beats from people the model has already seen gives scores near 0.99 that mean nothing. The threshold is set at 95 percent specificity on held-out normal beats from the training people.

| Measure, 49,692 beats from 22 unseen people | Value (95% CI, bootstrap by person) |
| --- | --- |
| AUROC | 0.849 (0.740 to 0.944) |
| Sensitivity at the threshold | 0.611 (0.382 to 0.846) |
| Specificity at the threshold | 0.884 (0.802 to 0.949) |
| Ventricular beats caught | 0.883 |
| Supraventricular beats caught | 0.254 |
| AUROC, women / men | 0.707 / 0.918 |
| AUROC, under 45 / 45 to 64 / 65 and over | 0.999 / 0.903 / 0.800 |

![Left: histogram of beat scores on a log scale for 49,692 beats from 22 people the model never saw, normal beats in grey with two humps near 0.002 and 0.006, abnormal beats in coral with a small hump under the threshold and a larger one near 0.03, and the threshold dashed at 0.0146; right: the training curve over eight epochs, validation error lowest at epoch 3, which is the model kept, and the training average above it and jumping](.github/readme/17-biosignals-lab/01-beat-scores.jpg)

**How to read the beat score.** Each beat is cut out as 252 samples around its peak (0.7 seconds at 360 Hz). Its baseline is removed, and it is divided by its own recording's typical beat height. Two timing numbers are added: how early the beat came, and how long the pause after it was, each compared with the median of that person's last 16 gaps. The autoencoder squeezes those 254 numbers through 8 and rebuilds them. The score is the mean squared difference between the beat and its rebuilt copy. Around 0.001 means the copy is almost exact; around 0.1 means the beat is unlike anything the model learned. It is an error, not a probability. The threshold, 0.0146, is the score that 95 percent of normal beats from five held-out training people stay under. It was fixed before the test people were scored, and setting it needs no abnormal beats.

**What the histogram shows.** The x axis is logarithmic, so each labelled tick is ten times the one before. Grey is the 44,240 normal beats of the 22 test people, coral is their 5,452 abnormal beats, and the dashed line is the threshold. Everything right of the line is flagged: 61 percent of the coral and 12 percent of the grey.

- **The grey has two humps because people differ.** For nine of the 22, the typical normal beat scores 0.0014 to 0.003, well clear of the line. For the rest it scores 0.004 to 0.02. For records 111, 117 and 232 the typical normal beat sits near or above the line. Four people produce 68 percent of all the normal beats wrongly flagged, and record 117 alone produces 29 percent. A false alarm here is mostly a property of one person's ordinary ECG, which is why the specificity interval is wide.
- **The coral has two humps too.** The right one, near 0.03, is ventricular beats: median score 0.032, 88 percent flagged. The left one sits under the line among the grey. It is 1,745 abnormal beats scoring under 0.01: 1,251 supraventricular, 345 fusion and 149 ventricular. The median supraventricular beat scores 0.0063 and the median normal beat 0.0041, so no threshold on this score can separate them.

**What the training curve shows.** The model learned from 36,825 normal beats of 17 people and held back a random tenth to watch. Validation error (coral) is measured on that held-back tenth after each epoch. It was lowest at epoch 3 (0.0034) and did not improve for the next five epochs, so training stopped at epoch 8 and the epoch 3 weights were kept.

The training line (grey) is the average error over the epoch while the weights are still changing. It sits above validation and swings because of a handful of extreme beats. Scored with the final model, 10 of the 36,825 training beats carry 42 percent of the total error. One beat in record 207 has an error of 75.7, against a median of 0.0014. Squaring the errors lets those few beats dominate the average, so it swings from epoch to epoch while the error on typical beats barely moves. A random tenth usually misses them: across 200 random tenths, the median average error is 0.0034, the same as the validation line.

Both curves measure fit on people the model has already seen. The histogram on the left is the test that counts.

![Two 10-second ECG strips from two women the model never saw. Top, record 119: every second or third beat is ventricular, early, wide and followed by a long pause, and all five are shaded as flagged. Bottom, record 232: a steady run of supraventricular beats, only the last of eleven flagged, plus a normal beat after a long pause](.github/readme/17-biosignals-lab/03-ecg-strips.jpg)

**What the strips show.** These are two 10-second stretches from two of the test people, both women (aged 51 and 76), drawn by `biosignals-lab plot-figures` from the committed model. The trace is the ECG. The letter above each beat is the cardiologists' label in the database: N normal, V ventricular, S supraventricular. A shaded band means the model flagged that beat.

- **Top, record 119: 5 of 5 flagged, no false alarms.** Every second or third beat is ventricular. Each one arrives early (0.55 seconds after the previous beat, against about 0.9 normally), is wide and tall, and is followed by a long pause (1.3 seconds). Both its shape and its timing are unusual. The five ventricular beats score 0.078 to 0.155, five to eleven times the threshold; the normal beats between them score 0.002 to 0.0075.
- **Bottom, record 232: 1 of 11 flagged.** This is a run of supraventricular beats, 0.71 to 0.75 seconds apart. Each one is an ordinary narrow beat, the kind the model learned to rebuild. Because they come in a steady run, the median of the last 16 gaps settles on the run's own pace, so the timing numbers read as ordinary. They score 0.004 to 0.006, about a third of the threshold.
- **The two shaded beats in record 232 are flagged for pauses, not shape.** The normal beat at 1.8 seconds follows a 1.85-second pause and scores 0.0148, just over the 0.0146 line. The last supraventricular beat is followed by a 2.77-second pause.

This is the detector's main weakness in one picture. It compares each gap with the person's own recent gaps, so a sustained fast rhythm becomes the new normal. A rule that compares gaps with the person's resting rate, or a model that sees a longer stretch of the recording, is the natural next step.

**What changed the result.** The first version scaled every beat to the same height, as many tutorials do, and scored 0.73 with 1.7 percent of ventricular beats caught: the scaling erased the very thing that makes a ventricular beat abnormal, its size. Dividing each beat by its own recording's typical beat height keeps that difference (0.85), and adding two timing features, how early the beat came and how long the pause after it was, helps the premature beats (0.87 on the comparison set). The detector is still weak on supraventricular beats, which look normal and differ mainly in timing, and that explains the gap between women and men. Supraventricular beats are 80 percent of the women's abnormal test beats (1,652 of 2,070), against 5 percent of the men's (176 of 3,308), whose abnormal beats are mostly ventricular (2,743). Record 232 alone holds 1,382 of the 1,837 supraventricular test beats. It does not meet a promotion bar and is reported as it is.

**Heart rate from a finger sensor.** On BIDMC (53 intensive care recordings, 30-second windows against the bedside monitor) the PPG heart rate answers 94.6 percent of windows and misses by an RMSE of 1.82 bpm, MAE 0.89 bpm, MSE 3.30 bpm squared. RMSE is the headline because it is in beats per minute and punishes the occasional big miss a clinician would notice; MAE says the typical miss is under one beat. The error is higher for people 65 and over (RMSE 2.29) than under 45 (0.81).

**Activity.** A logistic regression on the 561 UCI HAR features, split by person, recognises six activities with accuracy 0.951 and macro F1 0.951. Sitting and standing are the main confusion (recall 0.87 for sitting), as expected from a waist sensor that barely moves in either.

**Principles applied.** Refuse before you measure: a gate that says "this signal cannot be read" is safer than a number from noise. Split by person, never by beat or window, or the score measures memory. Train on normal only and set the threshold on normal data, so the detector needs no abnormal examples to recalibrate. Report confidence intervals by person and results by sex and age band, and say when a subgroup falls short. Every result names the model file and its SHA-256. Public datasets only; no model or vendor call.

</details>

<details>
<summary><strong>17b. Biosignals service</strong>: the lab's gate and beat scorer behind an API, rules set the priority, Claude writes one checked sentence from numbers only</summary>

`services/biosignals` (FastAPI, SQLAlchemy, Alembic, its own Postgres database with row-level security by care team) takes one ECG recording, runs the lab's quality gate and the ONNX beat scorer, and stores numbers only: never the samples. A small LangGraph graph then triages it.

```mermaid
flowchart LR
  R[Recording] --> G{Quality gate}
  G -- refused --> P1[Priority: repeat]
  G -- readable --> S[Heart rate and beat scores]
  S --> Rules[Rules set the priority]
  Rules --> F[Facts: numbers only]
  F --> C[Claude writes one sentence]
  C --> V{Checked: one sentence, numbers from the facts, no diagnosis words}
  V -- passes --> Done[Stored with the priority]
  V -- fails --> T[Rule text used instead] --> Done
```

- **The model never decides.** Thresholds a clinician can read set the priority (urgent, soon, routine, repeat). Claude only explains it, and a sentence that names a number not in the facts, or uses a word such as "diagnosis", is replaced by the rule text (EC-BIO-009).
- **What the model sees.** Heart rate, beat counts, the share of flagged beats and the priority. No patient id, staff id, name, date or sample is sent, and a test checks the prompt for them. The call goes to Claude through Anthropic's API with US-only processing and a 120-token cap. It is traced in LangSmith when a key is set, and each call is logged to `ai_events` with token counts only.
- **Refused before processing.** More than ten minutes of samples, or any NaN or infinity, is a 422 that names the field and never echoes the input (EC-BIO-007). An unreadable recording gets priority "repeat" and its numbers are never used (EC-BIO-008).

`make bio-service-test` runs the API and triage tests with no key and no network.

<img src=".github/readme/17b-biosignals-service/01-service-tests.jpg" alt="Terminal: all 14 biosignals service tests pass, including EC-BIO-007 (a non-finite recording refused before processing), EC-BIO-008 (an unusable recording never triaged on numbers) and EC-BIO-009 (the model cannot change the priority)" width="820">

</details>

<details>
<summary><strong>18. CareLoop Connector</strong>: a second MCP server for Epic's AI assistants, four read-only tools, the patient from the open chart only</summary>

Epic's AI assistants call outside apps over MCP. The Connector is that outside app: `/connector/mcp` on `epic-integration`, sharing one MCP registration with the Epic FHIR MCP server but offering a different tool set per path.

| Tool | Answers |
| --- | --- |
| `careloop_care_gaps` | Open care gaps, evaluated from a live Epic read with the same rules as the CDS Hooks cards |
| `careloop_latest_readings` | The latest blood pressure, weight, glucose and heart rate from the last 30 days |
| `careloop_open_referrals` | Open referral and abnormal-result cases with their priority |
| `careloop_between_visit_summary` | Reading ranges, open alerts, cases, referrals and gaps in one answer |

- **No tool takes a patient argument.** The patient comes from the chart Epic has open (`X-Epic-Patient-Id`), mapped through `epic_links`. A token issued for one chart cannot read another (EC-CON-002), and two CareLoop patients linked to one Epic record answer "unlinked" rather than guess (EC-CON-003).
- **Partial answers say so.** If readings, care coordination or Epic is down, the answer is marked incomplete instead of silently missing a section (EC-CON-004).
- **No identifiers in answers.** Every answer is checked in tests for the patient's ids.

<img src=".github/readme/18-epic-connector/01-connector-tests.jpg" alt="Terminal: the Connector tests pass, including EC-CON-001 to EC-CON-004; the MCP run shows 13 tests, 0 failed" width="820">

</details>

<details>
<summary><strong>19. Verified clinician licences</strong>: a clinician approves an AI result only with a verified credential presentation</summary>

`ledger-gateway` checks a clinician's licence before an approval reaches the ledger. The check sits behind an interface whose three calls match Entra Verified ID's Request Service API: offer issuance, request a presentation, read the verified presentation. Today it runs against a fake; the live setup is Fiona's step.

- An approval without a completed presentation is refused with 403 and nothing is written (EC-VID-001).
- An expired or revoked licence does not verify (EC-VID-002).
- Each presentation backs one approval, so a captured request id cannot be replayed (EC-VID-003).
- The ledger stores the SHA-256 of the credential id, never a name or licence number.

<img src=".github/readme/19-verified-credentials/01-ledger-gateway-tests.jpg" alt="Terminal: all 20 ledger-gateway tests pass, including EC-VID-001 and EC-VID-002 for licence checks and EC-LED-009 and EC-LED-010 for erasure and salted hashes" width="820">

</details>

<details>
<summary><strong>22 to 26. Care network ledger</strong>: consent, referral and AI provenance chaincode on a real four-organisation Fabric network, and the gateway every service uses</summary>

`ledger/chaincode` holds three TypeScript contracts (fabric-contract-api 2.5) for four organisations: a hospital, a specialist clinic, an imaging centre and a pharmacy. `make chain` builds them and runs the unit tests against a fake world state.

| Contract | What it records | Rules it enforces |
| --- | --- | --- |
| `consent` | Grant and revoke per patient, purpose and recipient organisation | Only the custodian organisation may change a consent; no record means no; a replayed grant changes nothing |
| `referral` | sent, accepted, seen, closed between two organisations | Only the side allowed may make each move; the pointer to the off-chain record goes to a private data collection the two organisations share |
| `provenance` | Model, dataset, input and output hashes for every Imaging and Biosignals result, and the clinician's approval | Written once, approved once; verification recomputes the output hash and says whether it still matches |

```mermaid
sequenceDiagram
  participant S as A CareLoop service
  participant L as ledger-gateway
  participant DB as Salt store (Postgres)
  participant C as Ledger (consent contract)
  S->>L: may data for this patient go to the specialist clinic for a referral?
  L->>DB: salt for this patient id
  DB-->>L: salt, or none
  L->>C: IsAllowed(SHA-256(salt + id), referral, SpecialistClinicMSP)
  C-->>L: true or false
  L-->>S: allowed or not
```

- **Only hashes go on the ledger.** Each patient has a random salt held only by `ledger-gateway`; the ledger sees `SHA-256(salt + patient id)`. Deleting the salt is how erasure works: the hashes stay, but nothing links them to the patient and no consent matches again (EC-LED-009, EC-LED-010).
- **The organisation comes from identity, not from a request.** On Fabric it is the submitter's certificate; in `ledger-gateway` it is the instance's configured MSP id.
- **`ledger-gateway` is internal.** It has no route on the public gateway, because its calls change consent and erase links.
- **`ledger-gateway` still uses an in-memory ledger.** It applies the same rules and is tested case by case against the chaincode's edge cases. The Fabric Gateway client is its second implementation, not built yet.

<img src=".github/readme/22-care-network-ledger/01-chaincode-tests.jpg" alt="Terminal: make chain runs the consent, provenance and referral contract tests, 17 passed in 3 files" width="820">

**On a real network.** `make chain-network` (`ledger/network/`) starts Hyperledger Fabric 2.5 in Docker: one Raft orderer and one peer each for the hospital, specialist clinic, imaging centre and pharmacy, on one channel with TLS everywhere. It installs the chaincode on all four peers, and each organisation approves it with the referral private data collections and an endorsement policy of any two organisations. Then it runs the care journey with real transactions. The `fabric-network` GitHub Actions workflow runs it on every change under `ledger/`, so the 1.5 GB of Fabric images never reach a laptop.

| What the run proves | How |
| --- | --- |
| Endorsement policy is enforced by the network | A consent grant endorsed by one organisation is invalidated with `ENDORSEMENT_POLICY_FAILURE` and leaves nothing behind (EC-LED-011) |
| Private data stays between the two parties | The clinic reads the referral pointer; the pharmacy's peer refuses with Fabric's private data read check, and the pointer never appears in public state |
| Contract rules hold on chain | A replayed Send, the sender accepting its own referral and a second provenance record are each refused (EC-LED-005, EC-LED-007) |
| Provenance catches a changed result | The recorded output verifies; a changed output does not (EC-LED-003) |
| Revoked consent stops the next check | After Revoke, IsAllowed is false on the clinic's and the pharmacy's peers (EC-LED-002) |
| One organisation down does not stop the others | With the pharmacy peer stopped, imaging and hospital record and approve a result; once restarted, the pharmacy catches up and all four peers report the same ledger height |

Identities come from `cryptogen`, a stand-in for Fabric CA, and the orderer is a single Raft node; both are enough to prove the contracts and policies, not a production topology.

<img src=".github/readme/22-care-network-ledger/03-fabric-network-run.jpg" alt="Terminal: the fabric-network GitHub Actions run on 14 December 2026, 22 checks passed on four peers, including endorsement failure, private data refusal, a peer stopped and caught up, and equal ledger height 13 on every peer" width="820">

</details>

## Future work

CareLoop closed on 14 December 2026 with these items designed but not built, or built and tested but not deployed:

- **Biosignals on AKS and into the worklist**: the `biosignals` service runs in Docker Compose; its chart exists but is not in the Argo CD list yet, and a triaged recording does not yet raise a worklist case. MQTT device ingest is not built.
- **CareLoop Connector with a real Epic context**: the Connector is tested with a mock MCP client and the `X-Epic-Patient-Id` header. Epic's Agent Factory contract (how the patient context and token arrive) is confirmed only from the public documentation, so the header mapping may change once Epic grants test access.
- **Entra Verified ID, live**: `ledger-gateway` checks clinician licences through an interface that runs against a fake today. The live implementation needs the issuer authority, the credential type, an app registration and a public callback, which are Fiona's steps.
- **Fabric in the cluster, Fabric CA and Caliper**: the chaincode runs on a four-organisation network in CI (`make chain-network`). Still to do: Fabric CA in place of `cryptogen`, a three-node Raft orderer, the Fabric Gateway client in `ledger-gateway` (in-memory today), Caliper benchmarks, and the network on AKS.
- **Foundry Toolbox, and EHRbase, openFHIR, Neo4j and Hermes on AKS**: these run on a laptop only.
- **Gateway sign-in on AKS and the CareTeam role**: the dev gateway runs with Entra token checks off, so the Epic backend link route is refused there and links are made from inside the cluster. Turning sign-in on needs the gateway's Entra app registration, a `CareTeam` app role assigned to care-team staff, and the web app sending tokens.
- **Operations hardening**: SLOs with burn-rate alerts, golden-signal dashboards, synthetic monitoring and runbooks.
- **The rest of the test harness**: Toxiproxy chaos tests (`make chaos`), a kind and Tilt local cluster (`make cluster-up`), the Maestro patient-app flow inside `make test-e2e`, and Pact contracts once ClaimFlow or PharmaTrace call CareLoop.
- **Deeper evaluation**: a judge model for faithfulness and relevance checked against human labels, LangSmith experiments and online evaluators, and cost per 100 conversations.
- **Database scaling**: a General Purpose PostgreSQL tier and the per-patient consumer sharded by patient id, the two changes the load tests point to.
- **Checkov clean-up**: triage the ten findings on the plan run (step 03), fix the real ones, suppress the false positives with a reason, and turn report-only off.

## Branches and releases

`main` is protected by a repository ruleset: nobody can force-push to it or delete it. Work arrives through pull requests that must pass CI (guards, build and test, patient app tests, imaging lab tests, imaging service tests, biosignals lab tests) before merging; this is a working rule rather than a ruleset, because the deploy job commits image tags straight to `main` with the workflow token, and on a personal-account repository a ruleset cannot exempt that token. A deploy key with ruleset bypass would make the rule enforceable. One branch and one pull request per ticket, named `<issue>-<slug>`, with test results and screenshots in the description. Each phase ends with a tag and a `demo-YYYY-MM-DD` release carrying the demo video.

### Demo video: CareLoop v1 (11 December 2026)

[![Three-minute CareLoop v1 demo: the patient app, Argo CD on AKS, the clinician web app and patient journeys, Power Apps, the assistant pipeline, LangSmith and Application Insights, and the KEDA load result](.github/readme/12b-aks-deploy/09-demo-video.jpg)](https://github.com/FionaMich/careloop/releases/download/demo-2026-12-11/careloop-v1-demo-2026-12-11.mp4)

Release [`demo-2026-12-11`](https://github.com/FionaMich/careloop/releases/tag/demo-2026-12-11). Three minutes, 1920 by 1080, narrated. Every frame is a screenshot from this README or live `kubectl` output from the dev cluster; synthetic data only, no keys, no real names. The video is built from code rather than screen-recorded: a Remotion composition reads a scene script, each scene's narration is voiced and word-timed, and the render is reproducible, so the next phase's video is a script change and a render.

### Demo video: CareLoop v2 Imaging Lab (11 December 2026)

[![Three-minute Imaging Lab demo: quality rules, the PatchCore safety gate, the classifier and lung U-Net with their measured results, and a real upload on AKS that the gate routes to a person](.github/readme/13-imaging-lab/07-demo-video.jpg)](https://github.com/FionaMich/careloop/releases/download/demo-2026-12-11-imaging/careloop-v2-imaging-demo-2026-12-11.mp4)

Release [`demo-2026-12-11-imaging`](https://github.com/FionaMich/careloop/releases/tag/demo-2026-12-11-imaging). Three minutes, narrated. Every number comes from `labs/imaging/results/`, and the sensitivity of 0.87 is shown as a miss against its 0.90 target rather than rounded up. The service scene is a real upload to the imaging service on AKS: the synthetic film passes the quality rules, the gate scores it 47.95 against a threshold of 33.63, the classifier never runs, and the result still names each model and the hash of its weights.

### Demo video: CareLoop v4 care network (12 December 2026)

[![Two-minute care network demo: the CareLoop Connector's four read-only tools, the biosignals service where rules decide and the model only explains, the consent, referral and AI provenance contracts with their 17 tests, and approvals that need a verified licence](.github/readme/22-care-network-ledger/02-demo-video.jpg)](https://github.com/FionaMich/careloop/releases/download/demo-2026-12-12-network/careloop-v4-network-demo-2026-12-12.mp4)

Release [`demo-2026-12-12-network`](https://github.com/FionaMich/careloop/releases/tag/demo-2026-12-12-network). Two minutes, narrated. Every terminal is real test output from 12 December 2026, with long test names shortened to fit. It says plainly what runs against a stand-in: the ledger rules run without a Fabric network, and licence checks run against a fake in place of Entra Verified ID.

### Demo video: CareLoop v3 Biosignals Lab (12 December 2026)

[![Two-minute Biosignals Lab demo: the quality gate, two ECG strips from people the model never saw with all five ventricular beats flagged and ten of eleven supraventricular beats missed, and the measured results](.github/readme/17-biosignals-lab/02-demo-video.jpg)](https://github.com/FionaMich/careloop/releases/download/demo-2026-12-12-biosignals/careloop-v3-biosignals-demo-2026-12-12.mp4)

Release [`demo-2026-12-12-biosignals`](https://github.com/FionaMich/careloop/releases/tag/demo-2026-12-12-biosignals). Two minutes, narrated. Every number comes from `labs/biosignals/results/`. The ECG strips are two people the model never saw, scored by the committed model: the strip where it misses supraventricular beats is shown as well as the one it gets right.

### Demo video: the patient app (11 December 2026)

[![Ninety-second patient app demo: Ruth marks a dose, a missed warfarin dose goes to her care team, label-based missed-dose help for furosemide with its source, a reading synced, a check-in sent, the case tracker and sign-out](.github/readme/08-mobile-app/07-demo-video.jpg)](https://github.com/FionaMich/careloop/releases/download/demo-2026-12-11-app/careloop-app-demo-2026-12-11.mp4)

Release [`demo-2026-12-11-app`](https://github.com/FionaMich/careloop/releases/tag/demo-2026-12-11-app). Ninety seconds, narrated. Unlike the v1 video, this one is a single continuous recording of the app running against the local stack after `make seed`, captured with Playwright and cut into scenes by offset, so every screen shows real data flowing through the services. Synthetic persona and a 555 demo number only.

## Licence

MIT. See [LICENSE](LICENSE).
