#!/usr/bin/env bash
set -euo pipefail
[[ "$(kubectl config current-context)" == kind-spendtrack ]] || { echo 'Wrong Kubernetes context' >&2; exit 2; }
kubectl create namespace argocd --dry-run=client -o yaml | kubectl apply -f -
kubectl apply -n argocd --server-side --force-conflicts -f https://raw.githubusercontent.com/argoproj/argo-cd/v3.2.0/manifests/install.yaml
kubectl -n argocd rollout status deployment/argocd-server --timeout=300s
