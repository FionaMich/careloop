"""Brands the CareLoop staff app: ink and coral theme, logo, table icons and a named sitemap (idempotent).

Run: python3 power-platform/scripts/theme.py   (make power-theme)
Everything is a web resource or an app setting in the CareLoopStaff solution, so it travels with the export.
"""
from __future__ import annotations

import base64

from dataverse import call

APP = "cl_CareLoopcareteam"
INK, INK_HOVER, INK_PRESSED, PAPER, CORAL = "#1B2240", "#2A3466", "#121831", "#FAFAF7", "#E0674F"

# Header and buttons in ink; coral is kept for the content (priority, overdue), never the chrome.
THEME = f"""<CustomTheme basePaletteColor="{INK}" lockPrimary="true"
  font="'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif"
  logoWebResource="cl_/careloop/logo.svg" logoTooltip="CareLoop care team">
  <AppHeaderColors background="{INK}" foreground="{PAPER}"
    backgroundHover="{INK_HOVER}" foregroundHover="#FFFFFF"
    backgroundPressed="{INK_PRESSED}" foregroundPressed="#FFFFFF"
    backgroundSelected="{INK_HOVER}" foregroundSelected="#FFFFFF" />
</CustomTheme>"""

# The loop mark: an open ring closing on a coral point, the moment a case is picked up.
LOGO = f"""<svg xmlns="http://www.w3.org/2000/svg" width="156" height="48" viewBox="0 0 156 48">
  <circle cx="20" cy="24" r="9" fill="none" stroke="{PAPER}" stroke-width="3" stroke-dasharray="44 13" stroke-linecap="round" transform="rotate(-40 20 24)"/>
  <circle cx="27.6" cy="17.4" r="3" fill="{CORAL}"/>
  <text x="38" y="30" font-family="'Segoe UI Variable Display','Segoe UI',system-ui,sans-serif" font-size="17" font-weight="600" letter-spacing="-0.2" fill="{PAPER}">CareLoop</text>
</svg>"""


def lucide(paths: str) -> str:
    return ('<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24" fill="none" '
            f'stroke="{INK}" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round">{paths}</svg>')


ICONS = {  # Lucide (ISC licence): clipboard-list, send, flag
    "cl_case": ("case", lucide('<rect width="8" height="4" x="8" y="2" rx="1"/><path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"/><path d="M12 11h4"/><path d="M12 16h4"/><path d="M8 11h.01"/><path d="M8 16h.01"/>')),
    "cl_referral": ("referral", lucide('<path d="M14.536 21.686a.5.5 0 0 0 .937-.024l6.5-19a.496.496 0 0 0-.635-.635l-19 6.5a.5.5 0 0 0-.024.937l7.93 3.18a2 2 0 0 1 1.112 1.11z"/><path d="m21.854 2.147-10.94 10.939"/>')),
    "cl_casereason": ("reason", lucide('<path d="M4 22V4a1 1 0 0 1 .4-.8A6 6 0 0 1 8 2c3 0 5 2 7.333 2q2 0 3.067-.8A1 1 0 0 1 20 4v10a1 1 0 0 1-.4.8A6 6 0 0 1 16 16c-3 0-5-2-8-2a6 6 0 0 0-4 1.528"/>')),
}

NAV = [("Care team", [("cl_case", "Worklist"), ("cl_referral", "Referral desk")]),
       ("Records", [("cl_casereason", "Case reasons")])]

SETTINGS = {"CustomThemeDefinition": "cl_/careloop/theme.xml", "NewLookAlwaysOn": "true", "HeaderAndNavigationRefresh": "1"}


def webresource(name: str, display: str, kind: int, content: str) -> str:
    body = {"name": name, "displayname": display, "webresourcetype": kind,
            "content": base64.b64encode(content.encode()).decode()}
    found, _ = call("GET", f"webresourceset?$select=webresourceid&$filter=name eq '{name}'")
    if found["value"]:
        wid = found["value"][0]["webresourceid"]
        call("PATCH", f"webresourceset({wid})", body)
    else:
        _, h = call("POST", "webresourceset", body, solution=True)
        wid = h["OData-EntityId"].split("(")[1].rstrip(")")
    print("web resource", name)
    return wid


def icons():
    for table, (slug, svg) in ICONS.items():
        name = f"cl_/careloop/icons/{slug}.svg"
        webresource(name, f"CareLoop {slug} icon", 11, svg)
        meta, _ = call("GET", f"EntityDefinitions(LogicalName='{table}')")
        if meta.get("IconVectorName") != name:
            meta["IconVectorName"] = name
            meta.pop("@odata.context", None)
            call("PUT", f"EntityDefinitions(LogicalName='{table}')", meta, headers={"MSCRM.MergeLabels": "true"}, solution=True)
        print("icon", table)


def app_ids() -> tuple[str, str]:
    """The app module and site map ids; checked before anything is written so a missing app leaves nothing half-applied."""
    app, _ = call("GET", f"appmodules?$select=appmoduleid&$filter=uniquename eq '{APP}'")
    site, _ = call("GET", f"sitemaps?$select=sitemapid&$filter=sitemapnameunique eq '{APP}'")
    if not app["value"] or not site["value"]:
        raise SystemExit(f"App {APP} not found in this environment: create the care-team app first (make power-schema).")
    return app["value"][0]["appmoduleid"], site["value"][0]["sitemapid"]


def sitemap(site_id: str):
    groups = "".join(
        f'<Group Id="g_{i}" IsProfile="false"><Titles><Title LCID="1033" Title="{title}" /></Titles>'
        + "".join(f'<SubArea Id="s_{table}" Entity="{table}" Client="All" AvailableOffline="true" PassParams="false">'
                  f'<Titles><Title LCID="1033" Title="{label}" /></Titles></SubArea>' for table, label in items)
        + "</Group>"
        for i, (title, items) in enumerate(NAV))
    xml = (f'<SiteMap IntroducedVersion="7.0.0.0"><Area Id="careteam" ShowGroups="true">'
           f'<Titles><Title LCID="1033" Title="Care team" /></Titles>{groups}</Area></SiteMap>')
    call("PATCH", f"sitemaps({site_id})",
         {"sitemapxml": xml, "showhome": False, "showpinned": False, "showrecents": True, "enablecollapsiblegroups": False})
    print("sitemap", APP)


def settings(app_id: str):
    for unique, value in SETTINGS.items():
        d, _ = call("GET", f"settingdefinitions?$select=settingdefinitionid&$filter=uniquename eq '{unique}'")
        def_id = d["value"][0]["settingdefinitionid"]
        existing, _ = call("GET", f"appsettings?$select=appsettingid&$filter=_settingdefinitionid_value eq {def_id} and _parentappmoduleid_value eq {app_id}")
        if existing["value"]:
            call("PATCH", f"appsettings({existing['value'][0]['appsettingid']})", {"value": value})
        else:
            call("POST", "appsettings", {"value": value, "uniquename": f"cl_{APP}_{unique}"[:100],
                                         "settingdefinitionid@odata.bind": f"/settingdefinitions({def_id})",
                                         "parentappmoduleid@odata.bind": f"/appmodules({app_id})"}, solution=True)
        print("setting", unique, "=", value)


if __name__ == "__main__":
    app_id, site_id = app_ids()
    webresource("cl_/careloop/theme.xml", "CareLoop theme", 4, THEME)
    webresource("cl_/careloop/logo.svg", "CareLoop logo", 11, LOGO)
    icons()
    sitemap(site_id)
    settings(app_id)
    call("POST", "PublishAllXml", {})
    # PublishAllXml leaves the app module and its sitemap on their old published copy; publish them by id.
    call("POST", "PublishXml", {"ParameterXml": f"<importexportxml><sitemaps><sitemap>{site_id}</sitemap></sitemaps></importexportxml>"})
    call("POST", "PublishXml", {"ParameterXml": f"<importexportxml><appmodules><appmodule>{app_id}</appmodule></appmodules></importexportxml>"})
    print("published")
