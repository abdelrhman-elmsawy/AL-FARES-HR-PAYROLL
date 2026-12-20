#!/usr/bin/env bash
set -euo pipefail

TOKEN="${1:?manager bearer token is required}"
EMPLOYEE_ID="${2:?employee id is required}"
TODAY="${3:?transaction date is required}"
API_BASE="${4:-http://127.0.0.1:5087}"

auth=(-H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json")
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# Numeric enum values outside the declared direction set must not enter the ledger.
jq -n --arg employee "$EMPLOYEE_ID" --arg date "$TODAY" \
  '{employeeId:$employee,type:"adjustment",direction:999,amount:1,transactionDate:$date,description:"CI invalid direction test"}' \
  > "$tmp/invalid-direction.json"
status="$(curl --silent --output "$tmp/invalid-direction-result.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" --data @"$tmp/invalid-direction.json" "$API_BASE/api/finance/transactions")"
test "$status" = "400"

# Two simultaneous identical creates must produce one ledger row and one idempotent replay.
jq -n --arg employee "$EMPLOYEE_ID" --arg date "$TODAY" \
  '{employeeId:$employee,type:"adjustment",direction:"addsToEmployeeBalance",amount:17,transactionDate:$date,description:"CI concurrent idempotency test",idempotencyKey:"ci-finance-concurrent-001"}' \
  > "$tmp/concurrent-adjustment.json"

curl --silent --output "$tmp/concurrent-one.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" --data @"$tmp/concurrent-adjustment.json" "$API_BASE/api/finance/transactions" \
  > "$tmp/concurrent-one.status" &
first_create_pid=$!
curl --silent --output "$tmp/concurrent-two.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" --data @"$tmp/concurrent-adjustment.json" "$API_BASE/api/finance/transactions" \
  > "$tmp/concurrent-two.status" &
second_create_pid=$!
wait "$first_create_pid"
wait "$second_create_pid"

first_create_status="$(cat "$tmp/concurrent-one.status")"
second_create_status="$(cat "$tmp/concurrent-two.status")"
if ! { [ "$first_create_status" = "201" ] && [ "$second_create_status" = "200" ]; } \
  && ! { [ "$first_create_status" = "200" ] && [ "$second_create_status" = "201" ]; }; then
  echo "Concurrent idempotent creates returned HTTP $first_create_status and $second_create_status"
  cat "$tmp/concurrent-one.json" "$tmp/concurrent-two.json"
  exit 1
fi

if [ "$first_create_status" = "201" ]; then
  concurrent_adjustment_id="$(jq -r '.id' "$tmp/concurrent-one.json")"
else
  concurrent_adjustment_id="$(jq -r '.id' "$tmp/concurrent-two.json")"
fi
test -n "$concurrent_adjustment_id" && test "$concurrent_adjustment_id" != "null"
jq -e --arg id "$concurrent_adjustment_id" '.id == $id' "$tmp/concurrent-one.json" "$tmp/concurrent-two.json"

status="$(curl --silent --output "$tmp/concurrent-adjustment-rejected.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" -d '{"decision":"rejected","notes":"CI concurrency cleanup"}' \
  "$API_BASE/api/finance/transactions/$concurrent_adjustment_id/review")"
test "$status" = "200"
jq -e '.status == "rejected"' "$tmp/concurrent-adjustment-rejected.json"

jq -n --arg employee "$EMPLOYEE_ID" --arg date "$TODAY" \
  '{employeeId:$employee,type:"advance",amount:500,transactionDate:$date,description:"CI advance ledger test",idempotencyKey:"ci-finance-advance-001"}' \
  > "$tmp/advance.json"

status="$(curl --silent --output "$tmp/advance-created.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" --data @"$tmp/advance.json" "$API_BASE/api/finance/transactions")"
if [ "$status" != "201" ]; then
  echo "Advance creation returned HTTP $status"
  cat "$tmp/advance-created.json"
  exit 1
fi
advance_id="$(jq -r '.id' "$tmp/advance-created.json")"
jq -e '.status == "pending" and .wasExisting == false' "$tmp/advance-created.json"

status="$(curl --silent --output "$tmp/advance-duplicate.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" --data @"$tmp/advance.json" "$API_BASE/api/finance/transactions")"
test "$status" = "200"
jq -e --arg id "$advance_id" '.id == $id and .wasExisting == true' "$tmp/advance-duplicate.json"

status="$(curl --silent --output "$tmp/advance-approved.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" -d '{"decision":"approved","notes":"CI approval"}' \
  "$API_BASE/api/finance/transactions/$advance_id/review")"
test "$status" = "200"
jq -e '.status == "approved" and .approvedByUserId != null' "$tmp/advance-approved.json"

jq -n --arg employee "$EMPLOYEE_ID" --arg date "$TODAY" \
  '{employeeId:$employee,type:"bonus",amount:100,transactionDate:$date,description:"CI bonus ledger test",idempotencyKey:"ci-finance-bonus-001"}' \
  > "$tmp/bonus.json"
status="$(curl --silent --output "$tmp/bonus-created.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" --data @"$tmp/bonus.json" "$API_BASE/api/finance/transactions")"
test "$status" = "201"
bonus_id="$(jq -r '.id' "$tmp/bonus-created.json")"

status="$(curl --silent --output "$tmp/bonus-approved.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" -d '{"decision":"approved","notes":"CI bonus approval"}' \
  "$API_BASE/api/finance/transactions/$bonus_id/review")"
test "$status" = "200"
jq -e '.status == "approved"' "$tmp/bonus-approved.json"

curl --silent --show-error --fail -H "Authorization: Bearer $TOKEN" \
  "$API_BASE/api/finance/summary?employeeId=$EMPLOYEE_ID&from=$TODAY&to=$TODAY" \
  > "$tmp/summary-before-reversal.json"
jq -e '.additions == 100 and .deductions == 500 and .netMovement == -400 and .pendingCount == 0' \
  "$tmp/summary-before-reversal.json"

status="$(curl --silent --output "$tmp/reversal.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" -d '{"reason":"CI reverse approved advance"}' \
  "$API_BASE/api/finance/transactions/$advance_id/reverse")"
if [ "$status" != "201" ]; then
  echo "Reversal returned HTTP $status"
  cat "$tmp/reversal.json"
  exit 1
fi
reversal_id="$(jq -r '.id' "$tmp/reversal.json")"
jq -e '.status == "approved"' "$tmp/reversal.json"

status="$(curl --silent --output "$tmp/double-reversal.json" --write-out '%{http_code}' -X POST \
  "${auth[@]}" -d '{"reason":"CI duplicate reverse"}' \
  "$API_BASE/api/finance/transactions/$advance_id/reverse")"
test "$status" = "409"

curl --silent --show-error --fail -H "Authorization: Bearer $TOKEN" \
  "$API_BASE/api/finance/summary?employeeId=$EMPLOYEE_ID&from=$TODAY&to=$TODAY" \
  > "$tmp/summary-after-reversal.json"
jq -e '.additions == 600 and .deductions == 500 and .netMovement == 100 and .pendingCount == 0' \
  "$tmp/summary-after-reversal.json"

curl --silent --show-error --fail -H "Authorization: Bearer $TOKEN" \
  "$API_BASE/api/finance/transactions?employeeId=$EMPLOYEE_ID&from=$TODAY&to=$TODAY" \
  > "$tmp/transactions.json"
jq -e --arg advance "$advance_id" --arg bonus "$bonus_id" --arg reversal "$reversal_id" \
  'any(.[]; .id == $advance and .status == "reversed") and any(.[]; .id == $bonus and .status == "approved") and any(.[]; .id == $reversal and .type == "reversal" and .status == "approved")' \
  "$tmp/transactions.json"

echo "Financial ledger smoke tests passed."
