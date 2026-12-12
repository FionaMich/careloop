"""Shapes the default views and main forms for the CareLoop staff tables (idempotent).

Run: python3 power-platform/scripts/views_forms.py
Views carry the columns the worklist control reads; forms show every column and the case's reasons.
"""
from __future__ import annotations

import uuid
from xml.sax.saxutils import quoteattr

from dataverse import call

CLASS = {  # Dataverse form control class ids by column type
    "text": "{4273EDBD-AC1D-40d3-9FB2-095C621B552D}", "memo": "{E0DECE4B-6FC8-4a8f-A065-082708572369}",
    "choice": "{3EF39988-22BB-4f0b-BBBE-64B5A3748AEE}", "datetime": "{5B773807-9FB2-42db-97C3-7A91EFF8ADFF}",
    "bool": "{B0C6723A-8503-4fd7-BB28-C8A06AC933C2}", "lookup": "{270BD3DB-D9AF-4782-9025-509E298DEC0A}",
}
SUBGRID = "{E7A81278-8635-4d9e-8D4D-59480B391C5B}"

VIEWS = {
    "cl_case": {
        "name": "Open cases, most urgent first",
        "columns": [("cl_name", 140), ("cl_priority", 100), ("cl_patientid", 160), ("cl_programme", 120), ("cl_tier", 90),
                    ("cl_reasonsummary", 320), ("cl_state", 110), ("cl_assignedto", 140), ("cl_openedat", 150)],
        "order": '<order attribute="cl_priority" descending="true" /><order attribute="cl_openedat" descending="false" />',
        "filter": '<filter type="and"><condition attribute="statecode" operator="eq" value="0" /><condition attribute="cl_state" operator="ne" value="543210002" /></filter>',
        "control": ("cl_CareLoop.Worklist", "cases"),
    },
    "cl_casereason": {
        "name": "Active Case reasons",
        "columns": [("cl_name", 220), ("cl_case", 160), ("cl_kind", 140), ("cl_code", 220), ("cl_observedat", 150), ("cl_acknowledged", 110), ("cl_alertclosed", 110)],
        "order": '<order attribute="cl_observedat" descending="true" />',
        "filter": '<filter type="and"><condition attribute="statecode" operator="eq" value="0" /></filter>',
    },
    "cl_referral": {
        "name": "Open referrals",
        "columns": [("cl_name", 200), ("cl_patientid", 160), ("cl_specialty", 160), ("cl_urgency", 100), ("cl_status", 110), ("cl_sentat", 150), ("cl_dueby", 150), ("cl_acceptedby", 140)],
        "order": '<order attribute="cl_dueby" descending="false" />',
        "filter": '<filter type="and"><condition attribute="statecode" operator="eq" value="0" /><condition attribute="cl_status" operator="ne" value="543210003" /></filter>',
        "control": ("cl_CareLoop.ReferralDesk", "referrals"),
    },
}

FORMS = {
    "cl_case": [("cl_name", "text"), ("cl_externalid", "text"), ("cl_patientid", "text"), ("cl_programme", "choice"), ("cl_tier", "choice"),
                ("cl_priority", "choice"), ("cl_state", "choice"), ("cl_openedat", "datetime"), ("cl_closedat", "datetime"),
                ("cl_assignedto", "text"), ("cl_outcomecode", "text"), ("cl_reasonsummary", "memo"), ("cl_syncedat", "datetime"), ("ownerid", "lookup")],
    "cl_casereason": [("cl_name", "text"), ("cl_case", "lookup"), ("cl_kind", "choice"), ("cl_code", "text"), ("cl_observedat", "datetime"),
                      ("cl_acknowledged", "bool"), ("cl_alertclosed", "bool"), ("ownerid", "lookup")],
    "cl_referral": [("cl_name", "text"), ("cl_patientid", "text"), ("cl_case", "lookup"), ("cl_specialty", "text"), ("cl_urgency", "choice"),
                    ("cl_status", "choice"), ("cl_sentat", "datetime"), ("cl_dueby", "datetime"), ("cl_seenat", "datetime"),
                    ("cl_acceptedby", "text"), ("cl_notes", "memo"), ("ownerid", "lookup")],
}

# Shown in the form header so the state of a case or referral reads at a glance, above the details.
HEADER = {
    "cl_case": [("cl_priority", "choice"), ("cl_state", "choice"), ("cl_assignedto", "text"), ("cl_openedat", "datetime")],
    "cl_referral": [("cl_urgency", "choice"), ("cl_status", "choice"), ("cl_acceptedby", "text"), ("cl_dueby", "datetime")],
}


def labels_for(table: str) -> dict[str, str]:
    attrs, _ = call("GET", f"EntityDefinitions(LogicalName='{table}')/Attributes?$select=LogicalName,DisplayName")
    return {a["LogicalName"]: (a["DisplayName"].get("UserLocalizedLabel") or {}).get("Label", a["LogicalName"]) for a in attrs["value"]}


def bind(control: tuple[str, str] | None) -> str:
    """The code component that replaces the grid on web (0), phone (1) and tablet (2).

    The view designer writes the stock grid first, which keeps the grid as the default; listing the component first makes it the default.
    """
    if not control:
        return ""
    name, dataset = control
    per_device = "".join(f'<customControl name="{name}" formFactor="{f}"><parameters><data-set name="{dataset}">'
                         '<ViewId>00000000-0000-0000-0000-000000000000</ViewId></data-set></parameters></customControl>' for f in (0, 1, 2))
    return f'<controlDescriptions><controlDescription>{per_device}<customControl id="{SUBGRID}"><parameters/></customControl></controlDescription></controlDescriptions>'


def shape_views():
    for table, v in VIEWS.items():
        views, _ = call("GET", f"savedqueries?$filter=returnedtypecode eq '{table}' and querytype eq 0 and isdefault eq true&$select=savedqueryid,name")
        q = views["value"][0]
        cells = "".join(f'<cell name="{c}" width="{w}" />' for c, w in v["columns"])
        attrs = "".join(f'<attribute name="{c}" />' for c, _ in v["columns"])
        pk = f"{table}id"
        call("PATCH", f"savedqueries({q['savedqueryid']})", {
            "name": v["name"],
            "layoutxml": f'<grid name="resultset" object="0" jump="cl_name" select="1" icon="1" preview="1"><row name="result" id="{pk}">{cells}</row>{bind(v.get('control'))}</grid>',
            "fetchxml": f'<fetch version="1.0" mapping="logical"><entity name="{table}"><attribute name="{pk}" />{attrs}{v["order"]}{v["filter"]}</entity></fetch>',
        })
        print("view", table, "->", v["name"])


def cell(col: str, kind: str, label: str) -> str:
    return (f'<row><cell id="{{{uuid.uuid4()}}}"><labels><label description="{label}" languagecode="1033" /></labels>'
            f'<control id="{col}" classid="{CLASS[kind]}" datafieldname="{col}" /></cell></row>')


def header(table: str, labels: dict[str, str]) -> str:
    if table not in HEADER:
        return ""
    cells = "".join(f'<cell id="{{{uuid.uuid4()}}}"><labels><label description={quoteattr(labels.get(c, c))} languagecode="1033" /></labels>'
                    f'<control id="header_{c}" classid="{CLASS[k]}" datafieldname="{c}" disabled="true" /></cell>' for c, k in HEADER[table])
    return f'<header id="{{{uuid.uuid4()}}}" celllabelposition="Top" columns="{"1" * len(HEADER[table])}" labelwidth="115" celllabelalignment="Left"><rows><row>{cells}</row></rows></header>'


def shape_forms():
    for table, cols in FORMS.items():
        labels = labels_for(table)
        forms, _ = call("GET", f"systemforms?$filter=objecttypecode eq '{table}' and type eq 2&$select=formid,formxml")
        form = forms["value"][0]
        rows = "".join(cell(c, k, labels.get(c, c)) for c, k in cols)
        right = ""
        if table == "cl_case":
            right = (f'<section showlabel="true" showbar="false" id="{{{uuid.uuid4()}}}" IsUserDefined="1" columns="1"><labels><label description="Why this case is on the worklist" languagecode="1033" /></labels>'
                     f'<rows><row><cell id="{{{uuid.uuid4()}}}" showlabel="false" rowspan="8" auto="false"><labels><label description="Reasons" languagecode="1033" /></labels>'
                     f'<control id="reasons" classid="{SUBGRID}"><parameters><TargetEntityType>cl_casereason</TargetEntityType><RelationshipName>cl_case_casereason</RelationshipName>'
                     f'<AutoExpand>Fixed</AutoExpand><EnableQuickFind>false</EnableQuickFind><EnableViewPicker>false</EnableViewPicker><RecordsPerPage>10</RecordsPerPage></parameters></control></cell></row>'
                     + "<row />" * 7 + '</rows></section>')
        notes = (f'<section showlabel="false" showbar="false" id="{{{uuid.uuid4()}}}" IsUserDefined="0" height="auto"><labels><label description="Notes" languagecode="1033" /></labels>'
                 f'<rows><row><cell showlabel="false" rowspan="10" auto="false" id="{{{uuid.uuid4()}}}"><labels><label description="Timeline" languagecode="1033" /></labels>'
                 f'<control id="notescontrol" classid="{{06375649-c143-495e-a496-c962e5b4488e}}"><parameters><DefaultTabId>NotesTab</DefaultTabId></parameters></control></cell></row>'
                 + "<row />" * 9 + '</rows></section>')
        formxml = (f'<form><tabs><tab verticallayout="true" id="{{{uuid.uuid4()}}}" IsUserDefined="1"><labels><label description="Summary" languagecode="1033" /></labels>'
                   f'<columns><column width="50%"><sections><section showlabel="true" showbar="false" IsUserDefined="1" id="{{{uuid.uuid4()}}}" columns="11">'
                   f'<labels><label description="Details (ids and codes only; the chart holds names)" languagecode="1033" /></labels><rows>{rows}</rows></section></sections></column>'
                   f'<column width="50%"><sections>{right}{notes}</sections></column></columns></tab></tabs>{header(table, labels)}</form>')
        call("PATCH", f"systemforms({form['formid']})", {"formxml": formxml})
        print("form", table)


if __name__ == "__main__":
    shape_views()
    shape_forms()
    call("POST", "PublishAllXml", {})
    print("published")
