"""Shared Dataverse Web API client for the CareLoop staff solution scripts.

The token comes from the Azure CLI (``az account get-access-token``) so no secret is ever
written to disk by these scripts. Set CARELOOP_DATAVERSE_URL to the environment URL.
"""
from __future__ import annotations

import json
import os
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request

ORG = os.environ.get("CARELOOP_DATAVERSE_URL", "https://org91a7f1b6.crm3.dynamics.com").rstrip("/")
API = f"{ORG}/api/data/v9.2"
SOLUTION = "CareLoopStaff"
LANG = 1033


def token() -> str:
    out = subprocess.run(
        ["az", "account", "get-access-token", "--resource", ORG, "--query", "accessToken", "-o", "tsv"],
        check=True, capture_output=True, text=True,
    )
    return out.stdout.strip()


_TOKEN = None


def call(method: str, path: str, body=None, headers=None, solution: bool = False):
    global _TOKEN
    _TOKEN = _TOKEN or token()
    url = path if path.startswith("http") else API + "/" + urllib.parse.quote(path, safe="/?=&$'(),:")
    h = {
        "Authorization": f"Bearer {_TOKEN}",
        "Accept": "application/json",
        "OData-MaxVersion": "4.0",
        "OData-Version": "4.0",
        "Content-Type": "application/json; charset=utf-8",
    }
    if solution:
        h["MSCRM.SolutionUniqueName"] = SOLUTION
    h.update(headers or {})
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(url, data=data, method=method, headers=h)
    try:
        with urllib.request.urlopen(req, timeout=300) as r:
            raw = r.read()
            return (json.loads(raw) if raw else None), dict(r.headers)
    except urllib.error.HTTPError as e:
        detail = e.read().decode(errors="replace")
        if e.code == 404:
            return None, {"status": 404}
        print(f"{method} {path} -> {e.code}\n{detail[:2000]}", file=sys.stderr)
        raise


def label(text: str):
    return {"@odata.type": "Microsoft.Dynamics.CRM.Label",
            "LocalizedLabels": [{"@odata.type": "Microsoft.Dynamics.CRM.LocalizedLabel", "Label": text, "LanguageCode": LANG}]}
