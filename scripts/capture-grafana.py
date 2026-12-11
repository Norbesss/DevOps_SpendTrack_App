"""Capture real Grafana panel query responses from the local SpendTrack stack."""

import argparse
import base64
import datetime as dt
import json
import pathlib
import urllib.request


ROOT = pathlib.Path(__file__).resolve().parents[1]
BASE = "http://127.0.0.1:3000"


def password_from_env() -> str:
    for line in (ROOT / ".env").read_text(encoding="utf-8").splitlines():
        if line.startswith("GRAFANA_PASSWORD="):
            return line.split("=", 1)[1]
    raise RuntimeError("GRAFANA_PASSWORD missing from local .env")


def request(path: str, password: str, payload: dict | None = None) -> dict:
    auth = base64.b64encode(f"admin:{password}".encode()).decode()
    data = None if payload is None else json.dumps(payload).encode()
    req = urllib.request.Request(
        BASE + path,
        data=data,
        headers={
            "Authorization": "Basic " + auth,
            "Content-Type": "application/json",
        },
    )
    with urllib.request.urlopen(req, timeout=20) as response:
        return json.load(response)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("phase", choices=["normal", "incident", "recovered", "normal-traffic", "incident-traffic", "recovered-traffic", "normal-final", "incident-final", "recovered-final"])
    args = parser.parse_args()
    now = dt.datetime.now(dt.timezone.utc)
    output = ROOT / "evidence" / "monitoring" / f"dashboard-{args.phase}-{now:%Y%m%d}.json"
    if output.exists():
        raise FileExistsError(f"Refusing to overwrite earlier capture: {output}")
    password = password_from_env()
    dashboard = request("/api/dashboards/uid/spendtrack-overview", password)["dashboard"]
    datasource = request("/api/datasources/name/Prometheus", password)
    panels = []
    for panel in dashboard["panels"]:
        targets = []
        for index, target in enumerate(panel.get("targets", [])):
            query = {
                "queries": [
                    {
                        "refId": chr(65 + index),
                        "datasource": {"uid": datasource["uid"]},
                        "expr": target["expr"],
                        "instant": True,
                        "range": False,
                        "format": "table",
                        "intervalMs": 15000,
                        "maxDataPoints": 100,
                    }
                ],
                "from": "now-5m",
                "to": "now",
            }
            targets.append({"expr": target["expr"], "response": request("/api/ds/query", password, query)})
        panels.append({"id": panel["id"], "title": panel["title"], "targets": targets})
    capture = {
        "captured_at_utc": now.isoformat(),
        "phase": args.phase,
        "dashboard_uid": dashboard["uid"],
        "datasource_name": datasource["name"],
        "panels": panels,
    }
    output.write_text(json.dumps(capture, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"captured {len(panels)} Grafana panels: {output.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
