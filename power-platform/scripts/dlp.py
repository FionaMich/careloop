"""Create or update the data loss prevention policy for the CareLoop dev environment.

Only the connectors the staff solution needs sit in the business (Confidential) group; every other
connector is blocked, so no flow or app in this environment can move Dataverse rows to an outside
service. Tenant-admin call through the Power Platform governance API; token from the Azure CLI.

Run: AZURE_CONFIG_DIR=... python3 dlp.py
"""
from __future__ import annotations

import json
import re
import subprocess
import sys
import urllib.error
import urllib.request

ENV = "49aed37f-a943-edb4-8c50-45690e9facf4"
NAME = "CareLoop US dev: health data stays in Dataverse"
BASE = "https://api.bap.microsoft.com/providers/PowerPlatform.Governance/v2/policies"
BUSINESS = {
    "shared_commondataserviceforapps": "Microsoft Dataverse",
    "shared_commondataservice": "Microsoft Dataverse (legacy)",
    "shared_approvals": "Standard approvals",
    "shared_flowpush": "Notifications",
    "shared_office365users": "Office 365 Users",
    "shared_office365": "Office 365 Outlook",
    "shared_teams": "Microsoft Teams",
}


def token() -> str:
    return subprocess.run(["az", "account", "get-access-token", "--resource", "https://service.powerapps.com/",
                           "--query", "accessToken", "-o", "tsv"], check=True, capture_output=True, text=True).stdout.strip()


def call(method: str, url: str, body=None):
    req = urllib.request.Request(url, data=json.dumps(body).encode() if body else None, method=method,
                                 headers={"Authorization": f"Bearer {token()}", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            raw = r.read()
            return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode(errors="replace")


def connector(key: str, name: str) -> dict:
    return {"id": f"/providers/Microsoft.PowerApps/apis/{key}", "name": name, "type": "Microsoft.PowerApps/apis"}


def regroup(existing: dict, unblockable: set[str]) -> dict:
    """Business keeps the allow list; every other connector the platform lets us block is blocked.
    Unblockable (trusted Microsoft 365) connectors stay in non-business, as the platform requires."""
    seen = {c["id"]: c for g in existing["connectorGroups"] for c in g["connectors"]}
    business = [seen.get(f"/providers/Microsoft.PowerApps/apis/{k}", connector(k, v)) for k, v in BUSINESS.items()]
    rest = [c for i, c in seen.items() if i not in {b["id"] for b in business}]
    general = [c for c in rest if c["name"] in unblockable]
    blocked = [c for c in rest if c not in general]
    return dict(existing, displayName=NAME, defaultConnectorsClassification="Blocked",
                connectorGroups=[{"classification": "Confidential", "connectors": business},
                                 {"classification": "General", "connectors": general},
                                 {"classification": "Blocked", "connectors": blocked}],
                environmentType="OnlyEnvironments",
                environments=[{"id": f"/providers/Microsoft.BusinessAppPlatform/scopes/admin/environments/{ENV}",
                               "name": ENV, "type": "Microsoft.BusinessAppPlatform/scopes/environments"}])


def main() -> None:
    status, listing = call("GET", BASE)
    assert status == 200, (status, listing)
    match = [p["policyDefinition"] for p in listing["value"] if p["policyDefinition"]["displayName"] == NAME]
    assert match, "create the policy once in the admin center (the create route rejects this body shape); this script then keeps it right"
    name = match[0]["name"]
    status, full = call("GET", f"{BASE}/{name}")
    assert status == 200, (status, full)
    unblockable: set[str] = set()
    for _ in range(3):
        body = dict(full, policyDefinition=regroup(full["policyDefinition"], unblockable))
        status, out = call("PATCH", f"{BASE}/{name}", body)
        if status in (200, 201):
            groups = {g["classification"]: len(g["connectors"]) for g in out["policyDefinition"]["connectorGroups"]}
            print("updated", name, groups)
            return
        text = out if isinstance(out, str) else json.dumps(out)
        quoted = re.search(r"trusted connectors: '([^']*)'", text)  # CannotBlockTrustedConnector lists display names
        found = {n.strip() for n in quoted.group(1).split(",")} if quoted else set()
        if not found - unblockable:
            print(status, text[:1500]); sys.exit(1)
        unblockable |= found
        print("cannot block, moving to non-business:", sorted(found))


if __name__ == "__main__":
    main()
