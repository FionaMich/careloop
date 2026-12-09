#!/usr/bin/env bash
# Installs Argo CD and hands control to the root app. The deploy workflow runs it inside the
# cluster with `az aks command invoke`, so it needs no network path to the Kubernetes API.
# Safe to re-run: helm upgrade --install and kubectl apply both converge.
# Expects argocd-values.yaml and root.yaml in the working directory.
set -euo pipefail

ARGOCD_CHART_VERSION="${ARGOCD_CHART_VERSION:-10.20.6}"

helm repo add argo https://argoproj.github.io/argo-helm >/dev/null
helm repo update >/dev/null
helm upgrade --install argocd argo/argo-cd \
  --version "$ARGOCD_CHART_VERSION" \
  --namespace argocd --create-namespace \
  --values argocd-values.yaml \
  --wait --timeout 8m

kubectl apply -f root.yaml
