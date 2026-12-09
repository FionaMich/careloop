# Deploying CareLoop: pull request, merge, Argo CD, canary

Nothing reaches the cluster by hand. Every change travels the same four steps.

1. **A pull request plans.** A change under `infra/` runs `.github/workflows/terraform-plan.yml`. It checks formatting, runs tflint and Checkov, then runs `terraform plan` as a read-only identity and posts the result as a comment. Nothing is created.
2. **A merge applies and builds.** `.github/workflows/deploy.yml` runs on every push to `main`. It waits for your approval in the `production` GitHub environment. Then it runs `terraform apply` (only when `infra/` changed), builds an image for each folder in `services/` that has a Dockerfile, scans it with Trivy, writes an SBOM with Syft, pushes it to the container registry and signs it with cosign (keyless, using the workflow's own identity).
3. **Argo CD syncs.** The workflow commits the new image tag to `deploy/charts/<service>/values-dev.yaml`. Argo CD watches this repository, sees the commit and updates the service. Dev syncs automatically, with prune and self-heal, so a manual edit in the cluster is reverted.
4. **Argo Rollouts shifts traffic gradually.** Each service chart defines a `Rollout` with a canary strategy (for example 20, then 50, then 100 percent). If the service level objective analysis fails, the rollout aborts and traffic returns to the previous version.

No cloud key is stored anywhere. GitHub proves its identity to Azure with OIDC, and Azure trusts only two subjects: pull requests (read-only) and the `production` environment (apply).

## What is in this folder

| Path | Purpose |
| --- | --- |
| `argocd/root.yaml` | The app of apps. Applied once; it then watches `argocd/apps/`. |
| `argocd/apps/services.yaml` | One Application per service, generated from a list. Each points at `deploy/charts/<service>`. |
| `argocd/apps/ingress-nginx.yaml`, `cert-manager.yaml`, `argo-rollouts.yaml` | Platform add-ons from their upstream Helm repositories, with pinned chart versions. |
| `argocd/bootstrap/` | The one-off install of Argo CD itself. The deploy workflow runs it inside the cluster. |
| `policy/` | Notes on the cluster admission rules. The assignments are Terraform, in `infra/modules/aks/policy.tf`. |
| `charts/<service>/` | Helm charts produced by the service template. The workflow writes `values-dev.yaml`; do not edit it by hand. |

## What a service chart must provide

The service template has to follow this contract so the pipeline and the policies work:

- `values.yaml` has `image.repository` and `image.tag`. The workflow overrides both in `values-dev.yaml`.
- The Kubernetes service account is named after the service (for example `care-record`) and carries the label `azure.workload.identity/use: "true"` and the annotation `azure.workload.identity/client-id` set to the value from `terraform output service_identity_client_ids`.
- Every container sets CPU and memory limits (at most 1 CPU and 1Gi), runs as non-root, and is not privileged. The cluster refuses the pod otherwise.
- Images come only from the CareLoop container registry.

## Adding a service

Add the folder under `services/` with a Dockerfile, add its chart under `deploy/charts/`, and add its name to the list in `argocd/apps/services.yaml`. If it owns a database, also add it to `services` in `infra/variables.tf` so it gets a database and an identity.

## Bumping a platform add-on

Edit `targetRevision` in the matching file under `argocd/apps/` in a pull request. Argo CD applies it after the merge.
