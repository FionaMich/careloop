"""Creates (idempotently) the CareLoopStaff publisher, solution, choices and tables in Dataverse.

Run: python3 power-platform/scripts/schema.py
The tables hold ids, codes and status only. Patient names never enter Dataverse; the app shows
the synthetic patient id and links back to the SMART web app for the chart.
"""
from __future__ import annotations

from dataverse import call, label

PREFIX_VALUE = 543210000  # option value prefix 54321 reserved by the CareLoop publisher


def ensure_publisher_and_solution():
    pubs, _ = call("GET", "publishers?$filter=uniquename eq 'careloop'&$select=publisherid")
    if pubs["value"]:
        pub = pubs["value"][0]["publisherid"]
    else:
        _, h = call("POST", "publishers", {
            "uniquename": "careloop", "friendlyname": "CareLoop", "customizationprefix": "cl",
            "customizationoptionvalueprefix": 54321, "description": "CareLoop chronic care platform (synthetic data only)"})
        pub = h["OData-EntityId"].split("(")[1].rstrip(")")
    sols, _ = call("GET", "solutions?$filter=uniquename eq 'CareLoopStaff'&$select=solutionid")
    if not sols["value"]:
        call("POST", "solutions", {
            "uniquename": "CareLoopStaff", "friendlyname": "CareLoop staff apps", "version": "1.0.0.0",
            "description": "Care-team worklist and referral desk", "publisherid@odata.bind": f"/publishers({pub})"})
    print("publisher and solution ready")


CHOICES = {
    "cl_priority": ("Priority", ["Low", "Medium", "High", "Urgent"]),
    "cl_casestate": ("Case state", ["Open", "In progress", "Closed"]),
    "cl_programme": ("Programme", ["Hypertension", "Diabetes", "Heart failure"]),
    "cl_caretier": ("Care tier", ["Low", "Medium", "High"]),
    "cl_reasonkind": ("Reason kind", ["Alert raised", "Missed check-in", "Referral overdue"]),
    "cl_referralstatus": ("Referral status", ["Sent", "Accepted", "Seen", "Closed"]),
    "cl_urgency": ("Urgency", ["Routine", "Soon", "Urgent"]),
}


def ensure_choices():
    for name, (display, options) in CHOICES.items():
        existing, _ = call("GET", f"GlobalOptionSetDefinitions(Name='{name}')?$select=Name")
        if existing:
            continue
        call("POST", "GlobalOptionSetDefinitions", {
            "@odata.type": "Microsoft.Dynamics.CRM.OptionSetMetadata", "Name": name, "DisplayName": label(display),
            "IsGlobal": True, "OptionSetType": "Picklist",
            "Options": [{"Value": PREFIX_VALUE + i, "Label": label(o)} for i, o in enumerate(options)]}, solution=True)
        print("choice", name)


def string(schema, display, length=100, description=None, required="None"):
    return {"@odata.type": "Microsoft.Dynamics.CRM.StringAttributeMetadata", "SchemaName": schema, "MaxLength": length,
            "FormatName": {"Value": "Text"}, "DisplayName": label(display), "RequiredLevel": {"Value": required},
            **({"Description": label(description)} if description else {})}


def memo(schema, display):
    return {"@odata.type": "Microsoft.Dynamics.CRM.MemoAttributeMetadata", "SchemaName": schema, "MaxLength": 4000,
            "Format": "TextArea", "DisplayName": label(display), "RequiredLevel": {"Value": "None"}}


def datetime(schema, display):
    return {"@odata.type": "Microsoft.Dynamics.CRM.DateTimeAttributeMetadata", "SchemaName": schema, "Format": "DateAndTime",
            "DateTimeBehavior": {"Value": "UserLocal"}, "DisplayName": label(display), "RequiredLevel": {"Value": "None"}}


def boolean(schema, display):
    return {"@odata.type": "Microsoft.Dynamics.CRM.BooleanAttributeMetadata", "SchemaName": schema, "DisplayName": label(display),
            "RequiredLevel": {"Value": "None"}, "DefaultValue": False,
            "OptionSet": {"@odata.type": "Microsoft.Dynamics.CRM.BooleanOptionSetMetadata",
                          "TrueOption": {"Value": 1, "Label": label("Yes")}, "FalseOption": {"Value": 0, "Label": label("No")}}}


def choice(schema, display, global_name):
    return {"@odata.type": "Microsoft.Dynamics.CRM.PicklistAttributeMetadata", "SchemaName": schema, "DisplayName": label(display),
            "RequiredLevel": {"Value": "None"}, "_global": global_name}


_IDS: dict[str, str] = {}


def bind_choice(col: dict) -> dict:
    """Dataverse binds a column to a global choice by MetadataId, not by name."""
    if "_global" not in col:
        return col
    name = col["_global"]
    if name not in _IDS:
        meta, _ = call("GET", f"GlobalOptionSetDefinitions(Name='{name}')?$select=MetadataId")
        _IDS[name] = meta["MetadataId"]
    return {k: v for k, v in col.items() if k != "_global"} | {"GlobalOptionSet@odata.bind": f"/GlobalOptionSetDefinitions({_IDS[name]})"}


TABLES = {
    "cl_case": {
        "schema": "cl_Case", "display": "Case", "plural": "Cases",
        "description": "A worklist case opened by care-coordination from alerts, missed check-ins or overdue referrals. Ids and codes only.",
        "name_label": "Case reference",
        "columns": [
            string("cl_ExternalId", "CareLoop case id", 36, "Id of the case in the care-coordination service", "ApplicationRequired"),
            string("cl_PatientId", "Patient id", 36, "Synthetic patient id; names are never stored here"),
            choice("cl_Programme", "Programme", "cl_programme"),
            choice("cl_Tier", "Care tier", "cl_caretier"),
            choice("cl_State", "State", "cl_casestate"),
            choice("cl_Priority", "Priority", "cl_priority"),
            datetime("cl_OpenedAt", "Opened at"),
            datetime("cl_ClosedAt", "Closed at"),
            string("cl_AssignedTo", "Assigned to (staff id)", 100),
            string("cl_OutcomeCode", "Outcome code", 100),
            memo("cl_ReasonSummary", "Why it is here"),
            datetime("cl_SyncedAt", "Synced from CareLoop at"),
        ],
        "key": ("cl_case_externalid", ["cl_externalid"]),
    },
    "cl_casereason": {
        "schema": "cl_CaseReason", "display": "Case reason", "plural": "Case reasons",
        "description": "One reason a case is on the worklist: an alert, a missed check-in or an overdue referral.",
        "name_label": "Reason",
        "columns": [
            string("cl_ExternalId", "CareLoop reason id", 36, None, "ApplicationRequired"),
            choice("cl_Kind", "Kind", "cl_reasonkind"),
            string("cl_Code", "Code", 100, "Threshold row id or reason code"),
            datetime("cl_ObservedAt", "Observed at"),
            boolean("cl_Acknowledged", "Acknowledged"),
            boolean("cl_AlertClosed", "Alert closed"),
        ],
        "key": ("cl_casereason_externalid", ["cl_externalid"]),
    },
    "cl_referral": {
        "schema": "cl_Referral", "display": "Referral", "plural": "Referrals",
        "description": "A referral the care team sends and tracks until the patient is seen. Accepting one needs an approval.",
        "name_label": "Referral",
        "columns": [
            string("cl_PatientId", "Patient id", 36, None, "ApplicationRequired"),
            string("cl_Specialty", "To specialty", 100, None, "ApplicationRequired"),
            choice("cl_Urgency", "Urgency", "cl_urgency"),
            choice("cl_Status", "Status", "cl_referralstatus"),
            datetime("cl_SentAt", "Sent at"),
            datetime("cl_DueBy", "Due by"),
            datetime("cl_SeenAt", "Seen at"),
            string("cl_AcceptedBy", "Accepted by (staff id)", 100),
            memo("cl_Notes", "Notes (no patient details)"),
        ],
        "key": None,
    },
}

LOOKUPS = [
    ("cl_case_casereason", "cl_case", "cl_casereason", "cl_Case", "Case"),
    ("cl_case_referral", "cl_case", "cl_referral", "cl_Case", "Case"),
]


def ensure_tables():
    for logical, t in TABLES.items():
        existing, _ = call("GET", f"EntityDefinitions(LogicalName='{logical}')?$select=LogicalName")
        if not existing:
            call("POST", "EntityDefinitions", {
                "@odata.type": "Microsoft.Dynamics.CRM.EntityMetadata", "SchemaName": t["schema"],
                "DisplayName": label(t["display"]), "DisplayCollectionName": label(t["plural"]),
                "Description": label(t["description"]), "OwnershipType": "UserOwned", "IsActivity": False,
                "HasActivities": False, "HasNotes": True, "PrimaryNameAttribute": "cl_name",
                "Attributes": [{**string("cl_Name", t["name_label"], 100), "IsPrimaryName": True}]}, solution=True)
            print("table", logical)
        have, _ = call("GET", f"EntityDefinitions(LogicalName='{logical}')/Attributes?$select=LogicalName")
        have = {a["LogicalName"] for a in have["value"]}
        for col in t["columns"]:
            if col["SchemaName"].lower() in have:
                continue
            call("POST", f"EntityDefinitions(LogicalName='{logical}')/Attributes", bind_choice(col), solution=True)
            print("  column", col["SchemaName"])
        if t["key"]:
            keys, _ = call("GET", f"EntityDefinitions(LogicalName='{logical}')/Keys?$select=SchemaName")
            if not any(k["SchemaName"] == t["key"][0] for k in keys["value"]):
                call("POST", f"EntityDefinitions(LogicalName='{logical}')/Keys",
                     {"SchemaName": t["key"][0], "DisplayName": label("CareLoop id"), "KeyAttributes": t["key"][1]}, solution=True)
                print("  key", t["key"][0])


def ensure_lookups():
    for schema, parent, child, lookup_schema, display in LOOKUPS:
        existing, _ = call("GET", f"RelationshipDefinitions(SchemaName='{schema}')?$select=SchemaName")
        if existing:
            continue
        call("POST", "RelationshipDefinitions", {
            "@odata.type": "Microsoft.Dynamics.CRM.OneToManyRelationshipMetadata", "SchemaName": schema,
            "ReferencedEntity": parent, "ReferencingEntity": child,
            "Lookup": {"@odata.type": "Microsoft.Dynamics.CRM.LookupAttributeMetadata", "SchemaName": lookup_schema,
                       "DisplayName": label(display), "RequiredLevel": {"Value": "None"}},
            "CascadeConfiguration": {"Assign": "Cascade", "Delete": "Cascade", "Merge": "NoCascade", "Reparent": "Cascade",
                                     "Share": "Cascade", "Unshare": "Cascade"},
            "AssociatedMenuConfiguration": {"Behavior": "UseCollectionName", "Group": "Details", "Order": 10000}}, solution=True)
        print("lookup", schema)


if __name__ == "__main__":
    ensure_publisher_and_solution()
    ensure_choices()
    ensure_tables()
    ensure_lookups()
    print("done")
