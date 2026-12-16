SHELL := /bin/bash
.SHELLFLAGS := -eo pipefail -c
.DEFAULT_GOAL := help
DOTNET ?= $(shell command -v dotnet 2>/dev/null || echo $(HOME)/.dotnet/dotnet)
COMPOSE := docker compose

.PHONY: help lab-test lab-data bio-test bio-service-test bio-data bio-train imaging-test imaging-models-push imaging-key load-imaging load-imaging-aks interview ollama-pull power-schema power-sync power-export power-pcf power-theme new-service test-template up down seed seed-cohort test test-edge test-e2e test-contract eval chaos load load-aks assistant-key epic-backend-key cluster-up screenshots chain chain-network chain-bench deploy destroy test-all build mobile test-mobile

help: ## List commands
	@grep -E '^[a-z-]+:.*## ' $(MAKEFILE_LIST) | awk -F ':.*## ' '{printf "  %-14s %s\n", $$1, $$2}'

up: ## Whole stack in Docker Compose with fakes for every outside service
	@key=$$(sed -n 's/^EPIC_BACKEND_PRIVATE_KEY_PATH=//p' .env 2>/dev/null); \
	EPIC_BACKEND_PRIVATE_KEY_PEM="$$( [ -n "$$key" ] && cat "$$key" )" $(COMPOSE) up --build -d
	@echo "gateway: http://localhost:8080  care-record: 8091  readings: 8092  care-coordination: 8093  epic-integration: 8094  assistant: 8095 (809x so Expo Metro keeps 8081)  rabbitmq: http://localhost:15672"

down: ## Stop the stack and drop its volumes
	$(COMPOSE) down -v

new-service: ## Generate a service from the template: make new-service NAME=kebab-name
	@test -n "$(NAME)" || { echo "usage: make new-service NAME=kebab-name"; exit 1; }
	./scripts/new-service.sh $(NAME)

test-template: ## Generate a throwaway service from the template, build it and lint its chart
	./templates/test.sh

build: ## Build every .NET project
	$(DOTNET) build CareLoop.sln -c Release --nologo

seed: ## Deterministic synthetic personas and canary records (stack must be up)
	$(COMPOSE) run --rm seed
	$(COMPOSE) run --rm seed-readings

seed-cohort: ## 1,000 synthetic patients and a year of their cases for the journey chart (stack must be up)
	$(COMPOSE) run --rm seed-cohort
	$(COMPOSE) run --rm seed-cohort-cases

test: ## Unit and integration tests (Testcontainers starts real Postgres and RabbitMQ)
	$(DOTNET) test --solution CareLoop.sln --report-xunit-trx --results-directory artifacts/tests

test-edge: ## Only the edge-case tests, printed as a table of IDs
	@mkdir -p artifacts
	$(DOTNET) test --solution CareLoop.sln --filter-trait "Category=EdgeCase" --output Detailed --ignore-exit-code 8 | tee artifacts/edge-cases.log
	@./scripts/edge-case-report.sh artifacts/edge-cases.log

test-e2e: ## End-to-end journeys (Playwright for the web app in mock mode)
	cd apps/web && npm ci --no-audit --no-fund && npx playwright install chromium && npx playwright test

test-contract: ## Pact contract tests between products
	@echo "no Pact contracts: no other product calls CareLoop, see README Future work"; exit 0

test-mcp: ## Contract tests for every MCP server tool: schemas, scopes, refusals, no personal data (Epic FHIR MCP server today)
	$(DOTNET) test services/epic-integration/tests/CareLoop.EpicIntegration.Tests/CareLoop.EpicIntegration.Tests.csproj --filter-trait "Category=Mcp" --output Detailed

mcp-inspector: ## Open MCP Inspector for the local Epic FHIR MCP server (make up first)
	@echo "In the Inspector: transport Streamable HTTP, URL http://localhost:8094/mcp, header X-CareLoop-Patient-Id = a seeded CareLoop patient id"
	npx -y @modelcontextprotocol/inspector

eval: ## AI evaluation suite: evals/assistant/golden.jsonl against evals/thresholds.yaml, offline with the scripted model
	$(DOTNET) test services/assistant/tests/CareLoop.Assistant.Tests/CareLoop.Assistant.Tests.csproj --filter-trait "Category=Eval" --output Detailed

ollama-pull: ## Fetch the local embedding model into the ollama volume (docker compose --profile ai up -d ollama first)
	docker compose --profile ai exec ollama ollama pull embeddinggemma:300m

chaos: ## Fault injection with Toxiproxy
	@echo "no chaos suite: not built, see README Future work"; exit 0

LOAD_BASE_URL ?= http://readings:8080
KEY_VAULT ?= kv-careloop-dev-8a56
interview: ## Print the interview questions with the file that answers each (docs/interview/, kept outside the repository)
	@[ -d docs/interview ] && sed -n '/^| Question/,$$p' docs/interview/README.md || echo "docs/interview is not present in this checkout"

load: ## k6 on the busiest path, readings ingest, straight at the service (the gateway limits one client to 100 requests a minute); stack must be up; results in artifacts/load/
	mkdir -p artifacts/load
	docker run --rm --network careloop_default -u $$(id -u) \
	  -v $(PWD)/services/readings/load:/scripts:ro -v $(PWD)/artifacts/load:/out \
	  -e BASE_URL=$(LOAD_BASE_URL) grafana/k6 run --summary-export /out/readings-ingest.json /scripts/ingest.js

load-imaging: ## k6 on the imaging path (upload, then wait for the queued result); stack must be up with trained models in labs/imaging/models; results in artifacts/load/
	mkdir -p artifacts/load
	cd labs/imaging && uv run imaging-lab sample-png ../../services/imaging/load/sample-chest.pgm
	docker run --rm --network careloop_default -u $$(id -u) \
	  -v $(PWD)/services/imaging/load:/scripts:ro -v $(PWD)/artifacts/load:/out \
	  -e BASE_URL=$(or $(IMAGING_BASE_URL),http://imaging:8080) -e IMAGE=/scripts/sample-chest.pgm grafana/k6 run --summary-export /out/imaging-upload.json /scripts/upload.js

imaging-test: ## Imaging service tests (FastAPI, pipeline on tiny ONNX models, row level security against a throwaway Postgres)
	cd services/imaging && uv sync --extra dev -q && uv run ruff check . && uv run pytest

imaging-models-push: ## Upload the trained model files (ONNX, sidecars, PatchCore bank) from labs/imaging/models to the models Blob container the imaging pods pull at startup
	az storage blob upload-batch --auth-mode login --overwrite -d models -s labs/imaging/models \
	  --account-name $(or $(IMAGING_STORAGE_ACCOUNT),stcareloopdevcus8a56) --pattern '*.onnx' && \
	az storage blob upload-batch --auth-mode login --overwrite -d models -s labs/imaging/models \
	  --account-name $(or $(IMAGING_STORAGE_ACCOUNT),stcareloopdevcus8a56) --pattern '*.json' && \
	az storage blob upload-batch --auth-mode login --overwrite -d models -s labs/imaging/models \
	  --account-name $(or $(IMAGING_STORAGE_ACCOUNT),stcareloopdevcus8a56) --pattern '*.npz'

imaging-key: ## Type the Anthropic key into Key Vault for report drafting; then set existingSecret in deploy/charts/imaging/values-dev.yaml
	infra/scripts/keyvault-secret.sh $(KEY_VAULT) anthropic-api-key

epic-backend-key: ## Copy the Epic backend private key file into Key Vault from inside the cluster: make epic-backend-key KEY=path/to/key.pem
	@test -n "$(KEY)" || { echo "usage: make epic-backend-key KEY=path/to/key.pem"; exit 1; }
	infra/scripts/keyvault-secret-file.sh $(KEY_VAULT) epic-backend-private-key "$(KEY)"

assistant-key: ## Type the Anthropic key into Key Vault (kv-careloop-dev-8a56) from inside the cluster; then set keyVault.enabled in deploy/charts/assistant/values-dev.yaml
	infra/scripts/keyvault-secret.sh $(KEY_VAULT) anthropic-api-key

load-imaging-aks: ## k6 imaging uploads inside AKS as a Job while recording imaging-worker replicas (KEDA on Service Bus); results in artifacts/load/
	mkdir -p artifacts/load
	cd labs/imaging && uv run imaging-lab sample-png ../../services/imaging/load/sample-chest.pgm
	kubectl create namespace load --dry-run=client -o yaml | kubectl apply -f -
	kubectl -n load create configmap k6-imaging --from-file=services/imaging/load/upload.js --from-file=services/imaging/load/sample-chest.pgm --dry-run=client -o yaml | kubectl apply --server-side --force-conflicts -f -
	kubectl -n load delete job k6-imaging-upload --ignore-not-found
	kubectl apply -f deploy/load/k6-imaging-job.yaml
	while ! kubectl -n load wait --for=condition=complete --timeout=1s job/k6-imaging-upload >/dev/null 2>&1 && ! kubectl -n load wait --for=condition=failed --timeout=1s job/k6-imaging-upload >/dev/null 2>&1; do \
	  echo "$$(date +%T) $$(kubectl -n careloop get deploy imaging-worker -o jsonpath='{.status.replicas} replicas, {.status.readyReplicas} ready')"; sleep 15; \
	done | tee artifacts/load/aks-imaging-replicas.txt
	kubectl -n load logs job/k6-imaging-upload | tee artifacts/load/aks-imaging-upload.txt

load-aks: ## k6 readings ingest run inside the AKS cluster as a Job (needs KUBECONFIG); summary in artifacts/load/aks-readings-ingest.txt
	mkdir -p artifacts/load
	kubectl apply -f deploy/load/k6-job.yaml --dry-run=client -o yaml >/dev/null
	kubectl create namespace load --dry-run=client -o yaml | kubectl apply -f -
	kubectl -n load create configmap k6-scripts --from-file=services/readings/load/ingest.js --dry-run=client -o yaml | kubectl apply -f -
	kubectl -n load delete job k6-readings-ingest --ignore-not-found
	kubectl apply -f deploy/load/k6-job.yaml
	kubectl -n load wait --for=condition=complete --timeout=10m job/k6-readings-ingest || true
	kubectl -n load logs job/k6-readings-ingest | tee artifacts/load/aks-readings-ingest.txt

cluster-up: ## Local kind cluster with Tilt
	@echo "no kind cluster: not built, see README Future work"; exit 0

screenshots: test-e2e ## Capture README screenshots from the end-to-end tests (written to .github/readme/08-web-app/)
	@ls .github/readme/08-web-app/

chain: ## Build and unit-test the consent, referral and provenance chaincode
	cd ledger/chaincode && npm ci && npm run build && npm test

chain-network: chain ## Run the chaincode on a real four-organisation Fabric network in Docker (pulls ~1.5 GB of images; CI runs it)
	ledger/network/run.sh

chain-bench: ## Caliper benchmarks need the Fabric network (future work)
	@echo "Caliper needs a running Fabric network; see README Future work"; exit 0

deploy: ## Run the deploy workflow by hand (Terraform apply, signed images, tags to deploy/); approve the production gate on GitHub
	gh workflow run deploy.yml --ref main
	@sleep 5; gh run list --workflow deploy.yml --limit 1

destroy: ## Remove the dev demo environment through the destroy workflow (asks for the confirm phrase, then the production gate)
	@read -rp "Type destroy-dev to remove every dev resource in Azure: " c && [ "$$c" = "destroy-dev" ] || { echo "cancelled"; exit 1; }
	gh workflow run destroy.yml --ref main -f confirm=destroy-dev
	@sleep 5; gh run list --workflow destroy.yml --limit 1

mobile: ## Start the patient app with Expo (set EXPO_PUBLIC_API_URL to the gateway, default http://localhost:8080)
	cd apps/mobile && npx expo start

test-mobile: ## Patient app unit tests: red-flag rules, sync queue, conflict rules (no device needed)
	cd apps/mobile && npx jest --ci

power-schema: ## Create or update the Dataverse tables, views and forms for the staff app (az login as the Power Platform user first)
	AZURE_CONFIG_DIR=$${AZURE_CONFIG_DIR:-$(HOME)/.azure-careloop-pp} python3 power-platform/scripts/schema.py && AZURE_CONFIG_DIR=$${AZURE_CONFIG_DIR:-$(HOME)/.azure-careloop-pp} python3 power-platform/scripts/views_forms.py

power-theme: ## Apply the CareLoop theme, logo and navigation icons to the care-team app, then publish it
	AZURE_CONFIG_DIR=$${AZURE_CONFIG_DIR:-$(HOME)/.azure-careloop-pp} python3 power-platform/scripts/theme.py

power-sync: ## Push the live worklist (ids and codes only) from the gateway into Dataverse, then the bulk synthetic cases and referrals
	AZURE_CONFIG_DIR=$${AZURE_CONFIG_DIR:-$(HOME)/.azure-careloop-pp} python3 power-platform/scripts/sync_worklist.py $${GATEWAY_URL:-http://localhost:8080} && AZURE_CONFIG_DIR=$${AZURE_CONFIG_DIR:-$(HOME)/.azure-careloop-pp} python3 power-platform/scripts/seed_referrals.py && AZURE_CONFIG_DIR=$${AZURE_CONFIG_DIR:-$(HOME)/.azure-careloop-pp} python3 power-platform/scripts/seed_bulk.py

power-export: ## Export the CareLoopStaff solution from Dataverse and unpack it as source under power-platform/solutions/
	$(HOME)/.dotnet/tools/pac solution export --name CareLoopStaff --path /tmp/CareLoopStaff.zip --managed false --overwrite
	$(HOME)/.dotnet/tools/pac solution unpack --zipfile /tmp/CareLoopStaff.zip --folder power-platform/solutions/CareLoopStaff --packagetype Unmanaged --allowDelete
	rm -f power-platform/solutions/CareLoopStaff/environmentvariabledefinitions/*/environmentvariablevalues.json  # per-environment values stay out of git
	rm -f /tmp/CareLoopStaff.zip

power-pcf: ## Build, test and push the worklist and referral desk code components to the current pac environment
	for c in worklist referrals; do (cd power-platform/pcf/$$c && npm test && PP_TOOLS_TELEMETRY_OPTOUT=1 pac pcf push --solution-unique-name CareLoopStaff) || exit 1; done

test-all: build test-template test test-edge test-mobile lab-test bio-test imaging-test test-e2e test-contract test-mcp eval chaos ## Everything, as CI runs it

lab-test: ## Imaging Lab unit and edge-case tests (labs/imaging, uv, CPU only, no dataset needed)
	cd labs/imaging && (test -d .venv || uv sync --extra dev --extra notebook) && .venv/bin/python -m pytest

bio-test: ## Biosignals Lab unit and edge-case tests (labs/biosignals, uv, CPU only, synthetic signals, no dataset needed)
	cd labs/biosignals && (test -d .venv || uv sync --extra dev) && .venv/bin/python -m pytest

bio-service-test: ## Biosignals service API and triage tests (SQLite, no model call, no key needed)
	cd services/biosignals && uv run --extra dev pytest -q

bio-data: ## Download MIT-BIH, BIDMC and UCI HAR (licences in labs/biosignals/data/LICENCES.md)
	cd labs/biosignals && .venv/bin/biosignals-lab download

bio-train: bio-data ## Train and evaluate the beat autoencoder, PPG heart rate and activity model; results in labs/biosignals/results
	cd labs/biosignals && .venv/bin/biosignals-lab train-beats && .venv/bin/biosignals-lab eval-hr && .venv/bin/biosignals-lab train-activity

lab-data: ## Download the public chest X-ray sets (licences in labs/imaging/data/LICENCES.md) and build the manifest
	cd labs/imaging && .venv/bin/imaging-lab download && .venv/bin/imaging-lab manifest
