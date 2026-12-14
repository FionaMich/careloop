# The care journey on the real network, in three phases so run.sh can stop and restart the pharmacy peer between them.
# Synthetic data only: every patient, pointer and model value below is a hash of a made-up string.
source /work/scripts/lib.sh

sha() { printf %s "$1" | sha256sum | cut -d' ' -f1; }
PATIENT=$(sha 'salt-ci:synthetic-patient-ruth')
POINTER=$(sha 'careloop://care-coordination/referrals/synthetic-ci-0001')
RESULT=res-ci-000001
OUTPUT=$(sha 'synthetic-imaging-output-0001')

invoke() { # submitter, endorsing orgs (comma list), function, JSON args, extra peer flags...
  local who=$1 peers=$2 fn=$3 args=$4; shift 4
  as_org "$who"
  # shellcheck disable=SC2046
  peer chaincode invoke -o "$ORDERER" --tls --cafile "$ORDERER_CA" -C "$CHANNEL" -n "$CC" $(peer_args ${peers//,/ }) \
    -c "{\"function\":\"$fn\",\"Args\":$args}" --waitForEvent "$@" 2>&1
}
query() { # organisation whose peer and identity answer, function, JSON args
  as_org "$1"
  peer chaincode query -C "$CHANNEL" -n "$CC" -c "{\"function\":\"$2\",\"Args\":$3}" 2>&1
}
ok() { # description, command...
  local d=$1 out; shift
  if ! out=$("$@"); then echo "FAIL  $d"; echo "$out"; exit 1; fi
  echo "PASS  $d"; LAST=$out
}
refused() { # description, expected text, command...
  local d=$1 want=$2 out; shift 2
  if out=$("$@"); then echo "FAIL  $d (it was accepted)"; echo "$out"; exit 1; fi
  if ! grep -q -- "$want" <<<"$out"; then echo "FAIL  $d (expected '$want')"; echo "$out"; exit 1; fi
  echo "PASS  $d"
  echo "        refused: $(grep -m1 -o -- "$want.*" <<<"$out" | cut -c1-110)"
}
is() { # description, expected, actual
  if [ "$2" != "$3" ]; then echo "FAIL  $1: expected '$2', got '$3'"; exit 1; fi
  echo "PASS  $1"
}

one() {
  echo "== consent"
  ok "hospital grants the clinic consent for a referral, endorsed by hospital and clinic" \
    invoke hospital hospital,clinic consent:Grant "[\"$PATIENT\",\"referral\",\"SpecialistClinicMSP\"]"
  is "the clinic's own peer answers IsAllowed true" true "$(query clinic consent:IsAllowed "[\"$PATIENT\",\"referral\",\"SpecialistClinicMSP\"]")"
  refused "EC-LED-011 a grant endorsed by one organisation only is invalidated" ENDORSEMENT_POLICY_FAILURE \
    invoke hospital hospital consent:Grant "[\"$PATIENT\",\"imaging-review\",\"ImagingCentreMSP\"]"
  is "the invalidated grant left nothing behind" false "$(query imaging consent:IsAllowed "[\"$PATIENT\",\"imaging-review\",\"ImagingCentreMSP\"]")"

  echo "== referral"
  local transient
  transient="{\"pointer\":\"$(printf %s "$POINTER" | base64 | tr -d '\n')\"}"
  ok "hospital sends a referral to the clinic with the pointer in the transient map" \
    invoke hospital hospital,clinic referral:Send "[\"ref-ci-00000001\",\"$PATIENT\",\"SpecialistClinicMSP\"]" --transient "$transient"
  refused "EC-LED-005 a replayed Send is refused" exists \
    invoke hospital hospital,clinic referral:Send "[\"ref-ci-00000001\",\"$PATIENT\",\"SpecialistClinicMSP\"]" --transient "$transient"
  refused "EC-LED-007 the sender cannot accept its own referral" not-party \
    invoke hospital hospital,clinic referral:Move '["ref-ci-00000001","accepted"]'
  ok "the clinic accepts, endorsed by both sides" invoke clinic clinic,hospital referral:Move '["ref-ci-00000001","accepted"]'
  is "the clinic reads the pointer from the two organisations' private collection" "$POINTER" "$(query clinic referral:Pointer '["ref-ci-00000001"]')"
  refused "the pharmacy cannot read the pointer" "read access" query pharmacy referral:Pointer '["ref-ci-00000001"]'
  local public
  public=$(query pharmacy referral:Get '["ref-ci-00000001"]')
  is "the pharmacy's copy of public state shows the referral as accepted" accepted "$(jq -r .state <<<"$public")"
  if grep -q "$POINTER" <<<"$public"; then echo "FAIL  the pointer leaked into public state"; exit 1; fi
  echo "PASS  the pointer never appears in public state"
}

two() {
  echo "== provenance while the pharmacy peer is down"
  ok "imaging records an AI result, endorsed by imaging and hospital" \
    invoke imaging imaging,hospital provenance:Record "[\"$RESULT\",\"imaging\",\"$(sha model-v1)\",\"$(sha dataset-v1)\",\"$(sha input-0001)\",\"$OUTPUT\"]"
  ok "hospital records the clinician approval" \
    invoke hospital hospital,imaging provenance:Approve "[\"$RESULT\",\"$(sha approval-0001)\",\"$(sha synthetic-credential-0001)\"]"
  is "the untouched output verifies" true "$(query hospital provenance:Verify "[\"$RESULT\",\"$OUTPUT\"]" | jq -r .matches)"
  is "EC-LED-003 a changed output does not verify" false "$(query hospital provenance:Verify "[\"$RESULT\",\"$(sha tampered-output)\"]" | jq -r .matches)"
  refused "a second Record for the same result is refused" exists \
    invoke imaging imaging,hospital provenance:Record "[\"$RESULT\",\"imaging\",\"$(sha model-v2)\",\"$(sha dataset-v1)\",\"$(sha input-0001)\",\"$(sha tampered-output)\"]"
  ok "EC-LED-002 hospital revokes the clinic's consent" \
    invoke hospital hospital,clinic consent:Revoke "[\"$PATIENT\",\"referral\",\"SpecialistClinicMSP\"]"
  is "the clinic's next check is false" false "$(query clinic consent:IsAllowed "[\"$PATIENT\",\"referral\",\"SpecialistClinicMSP\"]")"
}

three() {
  echo "== the pharmacy peer catches up"
  local got=""
  for _ in $(seq 1 20); do
    got=$(query pharmacy provenance:Get "[\"$RESULT\"]" | jq -r '.approval.approvedBy' 2>/dev/null || true)
    [ "$got" = HospitalMSP ] && break
    sleep 3
  done
  is "the restarted pharmacy peer has the approval written while it was down" HospitalMSP "$got"
  is "the pharmacy sees the revoked consent too" false "$(query pharmacy consent:IsAllowed "[\"$PATIENT\",\"referral\",\"SpecialistClinicMSP\"]")"
  echo "== ledger height per peer"
  local o h first=""
  for o in "${ORGS[@]}"; do
    as_org "$o"
    h=$(peer channel getinfo -c "$CHANNEL" 2>/dev/null | sed 's/^Blockchain info: //' | jq -r .height)
    echo "      peer0.$(domain "$o")  height $h"
    first=${first:-$h}
    [ "$h" = "$first" ] || { echo "FAIL  peers disagree on ledger height"; exit 1; }
  done
  echo "PASS  all four peers hold the same chain"
}

"$1"
