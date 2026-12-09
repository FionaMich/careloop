# CareLoop

Chronic care between visits, for a fictional US health system connected to Epic. CareLoop keeps people with hypertension, diabetes and heart failure on track between appointments, and makes sure no abnormal reading or referral is lost.

**Every record in this repository is synthetic.** No real patient data is used anywhere, and every screen and generated document says so.

## At a glance

| | |
| --- | --- |
| Problem | Between visits, home readings go unread, medicines get missed and referrals fall through the cracks. The care team finds out at the next appointment, or in the emergency department. |
| What CareLoop does | Patients record readings and medicines in an offline-first app. Clinician-set thresholds turn readings into alerts. Alerts become cases on a risk-sorted worklist with the reason behind every flag. Clinicians see it inside Epic (SMART on FHIR, CDS Hooks) and in a Power Apps worklist. An assistant answers patients from their own care plan, with citations, and hands over to a person when unsure. |
| Shape | Eight C# microservices on .NET 10, each with its own PostgreSQL database, talking through versioned events with a transactional outbox and idempotent consumers; a YARP gateway in front; Python lab services for imaging and biosignals; React Native app; Power Apps for staff. |
| Runs on | Docker Compose on a laptop (`make up`); Azure Kubernetes Service in East US 2 through GitHub Actions, Terraform with OIDC and Argo CD. |
| AI | Claude through Anthropic's API with US-only processing, behind a safety gate; one retrieval pipeline (hybrid search, knowledge graph, corrective retrieval, claim-by-claim verification); every model call has a call card; every AI action is logged. |
| Proof | `make test-all` runs unit, integration, edge-case, end-to-end, contract, evaluation, chaos and load tests. Every edge case has an ID and a test with that ID; `make test-edge` prints the table. |

Status: day 1 of a three-day MVP build (9 December 2026). The sections below describe the whole design; "How this was built" says what exists today.

## Architecture

```mermaid
flowchart LR
  subgraph Patients
    app[React Native app<br/>offline-first]
  end
  subgraph Clinicians
    epic[Epic<br/>SMART on FHIR app, CDS Hooks]
    pa[Power Apps worklist<br/>Dataverse]
  end
  gw[YARP gateway<br/>Entra ID tokens, timeouts, trace ids]
  app --> gw
  epic --> gw
  pa --> gw
  subgraph Services["Services on AKS, one PostgreSQL database each"]
    cr[care-record<br/>patients, programmes, medicines]
    rd[readings<br/>readings, thresholds, alerts]
    cc[care-coordination<br/>cases, referrals, worklist]
    ei[epic-integration<br/>FHIR reads, CDS Hooks, MCP]
    as[assistant<br/>Claude, retrieval, safety gate]
    lg[ledger-gateway<br/>Fabric, Verified ID]
    im[imaging<br/>Python, ONNX]
    bs[biosignals<br/>Python, ECG and PPG]
  end
  gw --> cr & rd & cc & ei & as
  bus[(Service Bus / RabbitMQ<br/>events, outbox, inbox)]
  cr <--> bus
  rd <--> bus
  cc <--> bus
  ei <--> bus
  as <--> bus
  lg <--> bus
  im <--> bus
  bs <--> bus
  ei --> sandbox[Epic FHIR sandbox]
  as --> claude[Claude, US-only]
  otel[OpenTelemetry<br/>Application Insights, LangSmith]
  Services -.-> otel
```

Events carry identifiers only. A service that needs a name or a date of birth asks `care-record` through the gateway with the patient id. Each event is partitioned by patient id, so one patient's history stays in order while different patients are processed in parallel.

## Why each technology

| Choice | Why, in one breath |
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
| `make test-e2e` | Playwright for web, Maestro for the mobile app, one journey per demo scenario (day 2). |
| `make test-contract` | Pact contracts between products. |
| `make eval` | The assistant's golden set against `evals/thresholds.yaml`; CI blocks a merge below them (day 2). |
| `make chaos` | Toxiproxy: killed consumers, cut networks, latency, duplicates, clock skew (day 3). |
| `make load` | k6 against readings ingest and the worklist, recording requests per second, p95 latency, error rate and replica count (day 3). |
| `make test-all` | All of the above, as CI runs it. |

Rules that keep tests trustworthy: fakes for every outside system (recorded Epic responses, fake senders), frozen clocks, fixed seeds, named personas shared by tests and demos ("Ruth, 72, heart failure, on warfarin"), property-based tests for parsers and rules (FsCheck), and test names that state the behaviour ("enrolling a deceased patient is refused").

A canary patient (`Canary Kipchoge`, MRN `CANARY-0001`) exists only so a test can prove that its name, email and MRN never reach a log, trace or queue message.

## Evaluation

The assistant and the lab agents are measured, not trusted. Versioned golden sets in `evals/` hold questions with expected tools, sources and answers, red-team prompts and must-refuse items. Retrieval is scored by recall@k and MRR, answers by faithfulness, relevance and context precision, plus tool-call, refusal and handover correctness, latency and cost per 100 conversations. Plain retrieval, graph expansion and the full corrective pipeline are scored separately so the README can say what each stage adds. The judge model differs from the model judged and is checked against human labels. Results land here from day 2.

## Scaling

Services are stateless behind the gateway; state lives in each service's database and the queues. KEDA scales APIs on HTTP requests and workers on queue length, down to zero when idle. Events partitioned by patient id let consumers run in parallel without losing order. `make load` runs before every release and the numbers (requests per second, p95, error rate, replicas started, the bottleneck found and the fix) are recorded per service. The honest trade-off: microservices add network hops, eventual consistency and more to operate; this build pays that on purpose to show independent scaling, and controls it with the outbox, idempotent handlers, contract tests, tracing and chaos tests.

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
  care-record/                src/, tests/, Dockerfile
  readings/
  care-coordination/
gateway/                      YARP, src/ and tests/, Dockerfile, chart
templates/careloop-service/   dotnet new template that generates a service, tests, Dockerfile, chart
deploy/
  charts/<service>/           Helm charts
  argocd/                     app of apps
infra/                        Terraform: network, aks, postgres, messaging, registry, keyvault, observability, budget
.github/workflows/            ci, terraform-plan, deploy
.github/readme/<section>/     screenshots referenced below
scripts/                      guards, edge-case report, interview list
evals/                        golden sets and thresholds (day 2)
apps/mobile/                  React Native (day 2)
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

Each step adds its screenshots under `.github/readme/<section>/`, with alt text saying what the image proves. The order follows the build order; the plan for each step, its edge cases and its decisions live in private build notes, and the decisions that matter are summarised here.

### 00. Accounts

Azure on a tenant the owner controls, two-step verification on, the Azure CLI signed in by device code, resource providers registered, resource names and regions decided (East US 2, paired with Central US). GitHub repository with triage labels, one milestone per phase and the day-1 tickets as issues.

![Azure subscription active and owned, in the owner's own directory](.github/readme/00-accounts/01-azure-subscription-active.jpg)

![Azure CLI signed in on the laptop through device code, with no password handled by any tool](.github/readme/00-accounts/02-azure-cli-signed-in.jpg)

![Billing account with no charges before any resource exists, the baseline every later cost is compared with](.github/readme/00-accounts/03-billing-account-no-charges.jpg)

### 01. Repository, CI and test harness

The `Makefile` defines the fourteen standard commands; the ones that belong to later days say so and exit cleanly so `make test-all` stays honest. CI runs three jobs in order: guards (gitleaks, forbidden-file check, no AI attribution in commits), build and test with the edge-case table written to the job summary, then image build and vulnerability scan per service. Pre-commit hooks run the same guards on the laptop.

Principles applied: a pipeline is the executable definition of done; a failing test must explain itself; private notes stay private by a check, not by discipline.

### 02. Service platform and the first services

In progress: shared platform library, `dotnet new careloop-service` template, `care-record`, `readings`, `care-coordination`, the gateway and Docker Compose. Screenshots and the edge-case table follow when they are green.

### 03. Infrastructure as code and GitOps

In progress: Terraform for the spoke network, AKS, PostgreSQL Flexible Server, Service Bus, Container Registry, Key Vault, monitoring and a budget; the plan workflow on pull requests and the deploy workflow on merge, both through OIDC; Argo CD app of apps.

## Branches and releases

`main` is protected: pull requests only, required checks, one approving review. One branch and one pull request per ticket, named `<issue>-<slug>`, with test results and screenshots in the description. Each phase ends with a tag and a `demo-YYYY-MM-DD` release carrying the demo video.

## Licence

MIT. See [LICENSE](LICENSE).
