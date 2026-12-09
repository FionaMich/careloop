# Epic sandbox fixtures (synthetic)

Every file here is synthetic. The shapes follow Epic's R4 sandbox responses (resource ids like `eXYZ...`, `category`
and `meta` placement, component blood pressure), but the patient, names and values are invented; no file was copied
from a real chart and no file carries a real person's data. A top-level `_note` would make the JSON invalid FHIR, so
the label lives in the file names and here.

Placeholders filled by `FakeEpic` at registration: `{{BASE}}` (WireMock origin), `{{PATIENT}}`, `{{NEW}}` (surviving
patient after a merge), `{{VERSION}}`, `{{ACCESS}}`, `{{REFRESH}}`.

| File | Served at |
| --- | --- |
| `synthetic-smart-configuration.json` | `GET /fhir/.well-known/smart-configuration` |
| `synthetic-token-response.json` | `POST /oauth2/token` |
| `synthetic-patient.json` | `GET /fhir/Patient/{id}` |
| `synthetic-patient-merged.json` | `GET /fhir/Patient/{id}` when the record was merged (`active=false`, `link.replaced-by`) |
| `synthetic-condition-bundle.json` | `GET /fhir/Condition?patient=&category=problem-list-item` |
| `synthetic-medicationrequest-bundle.json` | `GET /fhir/MedicationRequest?patient=&status=active` |
| `synthetic-observation-bundle.json` | `GET /fhir/Observation?patient=&category=vital-signs&_sort=-date&_count=50` |
| `synthetic-allergyintolerance-bundle.json` | `GET /fhir/AllergyIntolerance?patient=` |
| `synthetic-empty-bundle.json` | Any search with `_lastUpdated=gt...` that finds nothing |
| `operationoutcome-401.json` | Expired or revoked access token |
| `operationoutcome-500.json` | Epic outage |

Tests never call fhir.epic.com. Re-record by hand against the sandbox test patients when Epic changes a shape.
