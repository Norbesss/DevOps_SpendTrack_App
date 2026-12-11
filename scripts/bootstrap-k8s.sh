#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
for tool in docker kind kubectl tofu; do command -v "$tool" >/dev/null || { echo "Missing $tool" >&2; exit 2; }; done
docker info >/dev/null
if ! kind get clusters | grep -Fxq spendtrack; then
  kind create cluster --name spendtrack --config infra/kind/cluster.yaml --image kindest/node:v1.32.0@sha256:c48c62eac5da28cdadcf560d1d8616cfa6783b58f0d94cf63ad1bf49600cb027
fi
current="$(kubectl config current-context)"
[[ "$current" == kind-spendtrack ]] || { echo "Refusing context $current" >&2; exit 2; }
(
  cd infra/tofu
  tofu init
  tofu fmt -check -recursive
  tofu validate
  tofu plan
  tofu apply -auto-approve
)
for env in dev prod; do
  ns="spendtrack-$env"
  [[ "$(kubectl get namespace "$ns" -o jsonpath='{.metadata.labels.app\.kubernetes\.io/part-of}')" == spendtrack ]] || { echo "Namespace $ns is not owned by SpendTrack" >&2; exit 2; }
  if ! kubectl -n "$ns" get secret spendtrack-db >/dev/null 2>&1; then
    password="$(od -An -N24 -tx1 /dev/urandom | tr -d ' \n')"
    kubectl -n "$ns" create secret generic spendtrack-db --from-literal="password=$password" >/dev/null
    unset password
  fi
done
echo 'Dedicated namespaces and runtime DB secrets are ready.'
