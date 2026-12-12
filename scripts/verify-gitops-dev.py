"""Record a DEV GitOps deployment only after live sync, version and UC smoke checks."""

import argparse
import datetime as dt
import hashlib
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import urllib.parse
import urllib.request


ROOT = pathlib.Path(__file__).resolve().parents[1]


def command(*args: str) -> str:
    return subprocess.check_output(args, text=True, encoding="utf-8").strip()


def kube_json(namespace: str, *args: str) -> dict:
    return json.loads(command("kubectl", "-n", namespace, *args, "-o", "json"))


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--expected-version", required=True)
    parser.add_argument("--expected-commit", required=True)
    parser.add_argument("--base-url", default="http://127.0.0.1:18081")
    args = parser.parse_args()
    if not re.fullmatch(r"v\d+\.\d+\.\d+", args.expected_version):
        raise ValueError("expected-version must be a semver release tag")
    if not re.fullmatch(r"[a-f0-9]{40}", args.expected_commit):
        raise ValueError("expected-commit must be a full Git SHA")
    url = urllib.parse.urlsplit(args.base_url)
    if url.scheme != "http" or url.hostname not in ("127.0.0.1", "localhost"):
        raise ValueError("base-url must be a local port-forward")
    if command("kubectl", "config", "current-context") != "kind-spendtrack":
        raise RuntimeError("Wrong Kubernetes context")
    values = (ROOT / "deploy/gitops/dev/values.yaml").read_text(encoding="utf-8")
    match = re.search(r'(?m)^  digest: "(sha256:[a-f0-9]{64})"$', values)
    if not match:
        raise RuntimeError("DEV desired state has no published digest")
    digest = match.group(1)
    image = f"ghcr.io/norbesss/spendtrack@{digest}"
    app = kube_json("argocd", "get", "application", "spendtrack-dev")
    sync = app["status"]["sync"]
    health = app["status"]["health"]
    if sync["status"] != "Synced" or health["status"] != "Healthy":
        raise RuntimeError("Argo CD DEV is not Synced and Healthy")
    revisions = sync.get("revisions", [])
    if len(revisions) != 2 or len(set(revisions)) != 1 or not all(re.fullmatch(r"[a-f0-9]{40}", x) for x in revisions):
        raise RuntimeError("Argo CD multi-source revisions are missing or inconsistent")
    subprocess.run(["kubectl", "-n", "spendtrack-dev", "rollout", "status", "deployment/spendtrack-api", "--timeout=180s"], check=True)
    deployment = kube_json("spendtrack-dev", "get", "deployment", "spendtrack-api")
    desired = deployment["spec"]["replicas"]
    ready = deployment["status"].get("readyReplicas", 0)
    if desired != ready or desired != 1:
        raise RuntimeError("DEV deployment replicas are not ready")
    if deployment["status"].get("observedGeneration", 0) < deployment["metadata"]["generation"]:
        raise RuntimeError("DEV deployment generation is not observed")
    runtime_image = deployment["spec"]["template"]["spec"]["containers"][0]["image"]
    if runtime_image != image:
        raise RuntimeError("DEV deployment image differs from desired digest")
    pods = kube_json("spendtrack-dev", "get", "pods", "-l", "app=spendtrack-api")["items"]
    if len(pods) != desired or any(p["status"]["phase"] != "Running" for p in pods):
        raise RuntimeError("DEV API pod count or phase is wrong")
    pod_image_ids = [p["status"]["containerStatuses"][0]["imageID"] for p in pods]
    with urllib.request.urlopen(args.base_url + "/readyz", timeout=10) as response:
        if response.status != 200:
            raise RuntimeError("DEV port-forward readiness failed")
    with urllib.request.urlopen(args.base_url + "/version", timeout=10) as response:
        version = json.load(response)
    if version["version"] != args.expected_version or version["commit"] != args.expected_commit:
        raise RuntimeError("DEV runtime version or commit differs from release manifest")
    output_dir = ROOT / "evidence/gitops"
    output_dir.mkdir(parents=True, exist_ok=True)
    smoke_path = output_dir / "dev-smoke.log"
    proof_path = output_dir / "dev-verification.json"
    if smoke_path.exists() or proof_path.exists():
        raise FileExistsError("Archive earlier DEV proof before recording a new digest")
    if sys.platform == "win32":
        default_bash = pathlib.Path("C:/Program Files/Git/bin/bash.exe")
        bash = os.environ.get("BASH_BIN", str(default_bash) if default_bash.exists() else "bash")
    else:
        bash = os.environ.get("BASH_BIN", shutil.which("bash") or "bash")
    run = subprocess.run([bash, "scripts/smoke-test.sh"], cwd=ROOT, env={**os.environ, "SMOKE_BASE_URL": args.base_url}, capture_output=True, text=True, encoding="utf-8")
    smoke_path.write_text(
        run.stdout + run.stderr + f"\nEXIT_CODE={run.returncode}\n",
        encoding="utf-8",
        newline="\n"
    )
    if run.returncode:
        raise RuntimeError(f"DEV UC smoke failed; see {smoke_path}")
    proof = {
        "verified_at_utc": dt.datetime.now(dt.timezone.utc).isoformat(),
        "context": "kind-spendtrack",
        "namespace": "spendtrack-dev",
        "digest": digest,
        "runtime_image": runtime_image,
        "pod_image_ids": pod_image_ids,
        "runtime_version": version["version"],
        "runtime_commit": version["commit"],
        "argocd_sync": sync["status"],
        "argocd_health": health["status"],
        "source_revisions": revisions,
        "desired_replicas": desired,
        "ready_replicas": ready,
        "smoke_exit_code": run.returncode,
        "smoke_log_sha256": hashlib.sha256(smoke_path.read_bytes()).hexdigest(),
    }
    proof_path.write_text(json.dumps(proof, indent=2) + "\n", encoding="utf-8")
    print(f"DEV verified: {digest}; evidence/gitops/dev-verification.json")


if __name__ == "__main__":
    main()
