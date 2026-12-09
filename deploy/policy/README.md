# Cluster admission policy

The AKS Azure Policy add-on runs Gatekeeper in the cluster and turns Azure Policy assignments into constraints. The assignments are written in Terraform, in `infra/modules/aks/policy.tf`, so a change to a rule goes through a reviewed pull request like any other.

| Rule | Built-in definition id | Scope | Effect |
| --- | --- | --- | --- |
| No privileged containers | `95edb821-ddaf-4404-9732-666045e056b4` | All namespaces except the system ones | Deny |
| CPU and memory limits required, at most 1 CPU and 1Gi | `e345eecc-fa47-480f-9e88-67dcc122b164` | `careloop` namespace | Deny |
| Images only from our container registry | `febd0533-8e55-448f-b837-bd0e06f16469` | `careloop` namespace | Deny |

Notes for whoever tunes these:

- The limits and registry rules cover only the `careloop` namespace. Argo CD, ingress-nginx and cert-manager are third-party charts that run from other registries and are not held to these rules.
- Allow about 15 minutes after the first apply for the add-on to sync the constraints. `kubectl get constrainttemplates` lists them once they arrive.
- Look up other built-in definitions with `az policy definition list --query "[?contains(displayName,'Kubernetes cluster')].{n:displayName,id:name}" -o table`.
- Not yet enforced: running as non-root and signature checks. Non-root is a Pod Security label on the namespace (`baseline` enforced, `restricted` warned). Signature verification needs an admission controller such as Ratify and is a follow-up.
