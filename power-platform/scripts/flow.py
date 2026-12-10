"""Create (or update) the "Referral acceptance approval" cloud flow in the CareLoopStaff solution.

Trigger: a Referral row is added or modified while its status is Sent.
Action: Approvals "Start and wait" assigned to the maker; on Approve the row becomes Accepted
and Accepted by is set to the responder. The approval text carries the referral name, specialty
and urgency only; no patient details leave Dataverse (edge case EC-ref-02).

Run: AZURE_CONFIG_DIR=... python3 flow.py [--off]
"""
from __future__ import annotations

import json
import sys

from dataverse import call

NAME = "Referral acceptance approval"
SENT, ACCEPTED = 543210000, 543210001
DV_REF = "cl_sharedcommondataserviceforapps_35318"
APPROVALS_REF = "cl_sharedapprovals"
DV_API = "/providers/Microsoft.PowerApps/apis/shared_commondataserviceforapps"
APPROVALS_API = "/providers/Microsoft.PowerApps/apis/shared_approvals"
APPROVER_VAR = "cl_ReferralApprover"          # environment variable: who receives referral approvals
APPROVER_PARAM = f"Referral approver ({APPROVER_VAR})"
AUTH = "@parameters('$authentication')"

APPROVAL = "Start_and_wait_for_an_approval"
TITLE = "@{concat('Referral ', triggerOutputs()?['body/cl_name'], ': ', triggerOutputs()?['body/cl_specialty'])}"
DETAILS = ("@{concat('Urgency: ', coalesce(triggerOutputs()?['body/_cl_urgency_label'], 'not set'), "
           "'. Due by: ', coalesce(triggerOutputs()?['body/cl_dueby'], 'not set'), "
           "'. Synthetic data; open the referral in the CareLoop staff app for the case.')}")


def definition() -> dict:
    return {
        "$schema": "https://schema.management.azure.com/providers/Microsoft.Logic/schemas/2016-06-01/workflowdefinition.json#",
        "contentVersion": "1.0.0.0",
        "parameters": {"$connections": {"defaultValue": {}, "type": "Object"},
                       "$authentication": {"defaultValue": {}, "type": "SecureObject"},
                       APPROVER_PARAM: {"defaultValue": "", "type": "String",
                                        "metadata": {"schemaName": APPROVER_VAR,
                                                     "description": "Work account that receives referral acceptance requests"}}},
        "triggers": {
            "When_a_referral_is_sent": {
                "type": "OpenApiConnectionWebhook",
                "inputs": {
                    "host": {"connectionName": "shared_commondataserviceforapps",
                             "operationId": "SubscribeWebhookTrigger", "apiId": DV_API},
                    "parameters": {"subscriptionRequest/message": 4,  # added or modified
                                   "subscriptionRequest/entityname": "cl_referral",
                                   "subscriptionRequest/scope": 4,    # organization
                                   "subscriptionRequest/filterexpression": f"cl_status eq {SENT}"},
                    "authentication": AUTH,
                },
            }
        },
        "actions": {
            APPROVAL: {
                "type": "OpenApiConnectionWebhook",
                "runAfter": {},
                "inputs": {
                    "host": {"connectionName": "shared_approvals",
                             "operationId": "StartAndWaitForAnApproval", "apiId": APPROVALS_API},
                    "parameters": {"approvalType": "Basic",
                                   "WebhookApprovalCreationInput/title": TITLE,
                                   "WebhookApprovalCreationInput/assignedTo": f"@parameters('{APPROVER_PARAM}')",
                                   "WebhookApprovalCreationInput/details": DETAILS,
                                   "WebhookApprovalCreationInput/enableNotifications": True,
                                   "WebhookApprovalCreationInput/enableReassignment": True},
                    "authentication": AUTH,
                },
            },
            "Approved": {
                "type": "If",
                "runAfter": {APPROVAL: ["Succeeded"]},
                "expression": {"and": [{"equals": [f"@outputs('{APPROVAL}')?['body/outcome']", "Approve"]}]},
                "actions": {
                    "Mark_referral_accepted": {
                        "type": "OpenApiConnection",
                        "runAfter": {},
                        "inputs": {
                            "host": {"connectionName": "shared_commondataserviceforapps",
                                     "operationId": "UpdateRecord", "apiId": DV_API},
                            "parameters": {"entityName": "cl_referrals",
                                           "recordId": "@triggerOutputs()?['body/cl_referralid']",
                                           "item/cl_status": ACCEPTED,
                                           "item/cl_acceptedby": f"@coalesce(outputs('{APPROVAL}')?['body/responses']?[0]?['responder']?['email'], outputs('{APPROVAL}')?['body/responses']?[0]?['responder']?['userPrincipalName'])"},
                            "authentication": AUTH,
                        },
                    }
                },
                "else": {
                    "actions": {
                        "Note_rejection": {
                            "type": "OpenApiConnection",
                            "runAfter": {},
                            "inputs": {
                                "host": {"connectionName": "shared_commondataserviceforapps",
                                         "operationId": "UpdateRecord", "apiId": DV_API},
                                "parameters": {"entityName": "cl_referrals",
                                               "recordId": "@triggerOutputs()?['body/cl_referralid']",
                                               "item/cl_notes": f"@concat('Acceptance declined by ', coalesce(outputs('{APPROVAL}')?['body/responses']?[0]?['responder']?['email'], outputs('{APPROVAL}')?['body/responses']?[0]?['responder']?['userPrincipalName']), ': ', coalesce(outputs('{APPROVAL}')?['body/responses'][0]?['comments'], 'no comment'))"},
                                "authentication": AUTH,
                            },
                        }
                    }
                },
            },
        },
    }


def client_data() -> str:
    return json.dumps({
        "properties": {
            "connectionReferences": {
                "shared_commondataserviceforapps": {"runtimeSource": "embedded",
                                                     "connection": {"connectionReferenceLogicalName": DV_REF},
                                                     "api": {"name": "shared_commondataserviceforapps"}},
                "shared_approvals": {"runtimeSource": "embedded",
                                     "connection": {"connectionReferenceLogicalName": APPROVALS_REF},
                                     "api": {"name": "shared_approvals"}},
            },
            "definition": definition(),
        },
        "schemaVersion": "1.0.0.0",
    })


def ensure_approver_variable() -> None:
    """A per-environment value, so the maker's address never sits in the exported solution."""
    me, _ = call("GET", "WhoAmI")
    user, _ = call("GET", f"systemusers({me['UserId']})?$select=internalemailaddress")
    defs, _ = call("GET", f"environmentvariabledefinitions?$select=environmentvariabledefinitionid&$filter=schemaname eq '{APPROVER_VAR}'")
    if defs["value"]:
        def_id = defs["value"][0]["environmentvariabledefinitionid"]
    else:
        _, h = call("POST", "environmentvariabledefinitions",
                    {"schemaname": APPROVER_VAR, "displayname": "Referral approver", "type": 100000000,
                     "description": "Work account that receives referral acceptance requests"}, solution=True)
        def_id = h["OData-EntityId"].rsplit("(", 1)[1].rstrip(")")
    vals, _ = call("GET", f"environmentvariablevalues?$select=environmentvariablevalueid&$filter=_environmentvariabledefinitionid_value eq {def_id}")
    body = {"value": user["internalemailaddress"],
            "EnvironmentVariableDefinitionId@odata.bind": f"/environmentvariabledefinitions({def_id})"}
    if vals["value"]:
        call("PATCH", f"environmentvariablevalues({vals['value'][0]['environmentvariablevalueid']})", {"value": body["value"]})
    else:
        call("POST", "environmentvariablevalues", body, solution=True)


def main() -> None:
    ensure_approver_variable()
    body = {"name": NAME, "category": 5, "type": 1, "primaryentity": "none",
            "description": "Routes every sent referral to a person for acceptance. Synthetic data only.",
            "clientdata": client_data()}
    existing, _ = call("GET", f"workflows?$select=workflowid,statecode&$filter=name eq '{NAME}' and category eq 5")
    if existing["value"]:
        wid = existing["value"][0]["workflowid"]
        call("PATCH", f"workflows({wid})", {"statecode": 0, "statuscode": 1})
        call("PATCH", f"workflows({wid})", body, solution=True)
        print("updated", wid)
    else:
        _, h = call("POST", "workflows", body, solution=True)
        wid = h["OData-EntityId"].rsplit("(", 1)[1].rstrip(")")
        print("created", wid)
    if "--off" not in sys.argv:
        call("PATCH", f"workflows({wid})", {"statecode": 1, "statuscode": 2})
        w, _ = call("GET", f"workflows({wid})?$select=statecode,statuscode")
        print("state", w["statecode"], w["statuscode"])
    print(f"https://make.powerautomate.com/environments/49aed37f-a943-edb4-8c50-45690e9facf4/flows/{wid}/details")


if __name__ == "__main__":
    main()
