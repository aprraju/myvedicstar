#!/bin/sh
set -eu
# Never enable shell tracing: the Entra token is a database password. Everything printed here is a NAME or a
# STATUS. No token, password, header or env VALUE is ever emitted - the LEAK-CANARY test enforces that.

missing_vars=""
# SIX required names. IDENTITY_ENDPOINT and IDENTITY_HEADER are NOT here: the Container Apps
# managed-identity sidecar provides them at runtime, and their port is undocumented - so requiring them meant
# aborting on a value the platform was always going to supply, and declaring them would have overridden the
# real value with a guess. They are READ where used (below), not required here.
for var in AZURE_CLIENT_ID Database__Host Database__Name \
           Database__Username Database__AppRoleName Database__AppRoleObjectId; do
  eval "value=\${$var:-}"
  if [ -z "$value" ]; then
    missing_vars="$missing_vars $var"
  fi
done
if [ -n "$missing_vars" ]; then
  echo "migrate.sh: missing required environment variable(s):${missing_vars}" >&2
  exit 2
fi
: "${AZURE_CLIENT_ID:?Required}"
: "${Database__Host:?Required}"
: "${Database__Name:?Required}"
: "${Database__Username:?Required}"
: "${Database__AppRoleName:?Required}"
: "${Database__AppRoleObjectId:?Required}"

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)

# Which step are we in. Set before each numbered stage; the failure probe names it. "preflight" is the state
# before step 1 starts, so a trap firing that early cannot read an unset variable under set -u.
current_step='preflight'

# Bounded probe: runs on ANY exit, before the shell dies. It reports the step name and whether the database host
# serves a TCP connection. It never prints a token, password, header or env value - only a step name, a host
# NAME, and reachable/unreachable. Capped at 5s so a failed deploy cannot hang on a probe.
on_exit() {
  status=$?
  if [ "$status" -eq 0 ]; then
    echo "migrate.sh: completed all steps (exit 0)"
    exit 0
  fi
  # A missing sidecar is explained in its own message above; a reachability probe would add a line that is
  # true and misleading, so it is skipped for that one cause.
  #                      ^ DECISION, not an accident: a PREFLIGHT abort (exit 2) never reaches the probe
  #                        either, because the missing-variable line IS the whole diagnosis and a database
  #                        reachability verdict there would be the same noise. Do not "fix" this by making
  #                        the probe unconditional - add the case deliberately if that ever becomes wrong.
  if [ "${sidecar_missing:-0}" -eq 1 ]; then
    exit "$status"
  fi
  echo "---- migration step probe (on failure) ----"
  echo "  failed at step: $current_step"
  echo "  exit status:    $status"
  if command -v nc >/dev/null 2>&1; then
    if nc -z -w 5 "$Database__Host" 5432 >/dev/null 2>&1; then
      echo "  database host '$Database__Host' port 5432: reachable"
    else
      echo "  database host '$Database__Host' port 5432: NOT reachable"
    fi
  else
    echo "  database host '$Database__Host': reachability not probed (nc unavailable)"
  fi
  echo "---- end probe ----"
  exit "$status"
}
trap on_exit EXIT

echo "migrate.sh: starting"

# Step 1: exchange the workload identity for an Entra token. The token becomes PGPASSWORD and is never echoed.
current_step='entra-token-exchange'
echo "  [1/3] exchanging workload identity for a database token"
# The curl binary is overridable ONLY so the test can install a stub without fighting PATH lookup. It defaults
# to the real curl, so production behaviour is unchanged; nothing about the token flow differs.
# Present at runtime only when the container runs with a managed-identity sidecar. Their absence is not a
# template bug, so it must not be reported as one: name the actual condition instead of exiting 2.
if [ -z "${IDENTITY_ENDPOINT:-}" ] || [ -z "${IDENTITY_HEADER:-}" ]; then
  # The explanation goes FIRST and the probe is suppressed: a database reachability line is irrelevant to a
  # missing sidecar, and it is 'NOT reachable' every time this happens - a confidently-wrong detail of exactly
  # the kind this issue exists to remove. The most important sentence must not be the last one.
  sidecar_missing=1
  echo "migrate.sh: IDENTITY_ENDPOINT/IDENTITY_HEADER are not set - this container is not running with" >&2
  echo "  a managed-identity sidecar. The job needs a UserAssigned identity for the platform to provide them." >&2
  exit 3
fi
curl_bin=${MIGRATE_CURL:-curl}
PGPASSWORD=$("$curl_bin" --fail --silent --show-error --get "$IDENTITY_ENDPOINT" \
  --data-urlencode 'resource=https://ossrdbms-aad.database.windows.net' \
  --data-urlencode 'api-version=2019-08-01' \
  --data-urlencode "client_id=$AZURE_CLIENT_ID" \
  -H "X-IDENTITY-HEADER: $IDENTITY_HEADER" | jq -er '.access_token | select(type == "string" and length > 0)')
export PGPASSWORD
echo "  [1/3] token acquired"

export PGSSLROOTCERT=/etc/ssl/certs/ca-certificates.crt
export PGHOST="$Database__Host" PGDATABASE=postgres PGUSER="$Database__Username" PGSSLMODE=verify-full

# Step 2: bootstrap roles against the maintenance database.
current_step='bootstrap-roles'
echo "  [2/3] applying bootstrap-roles.sql"
psql -v app_role="$Database__AppRoleName" \
  -v app_object_id="$Database__AppRoleObjectId" \
  -v app_database="$Database__Name" -v migrator_role="$Database__Username" \
  -f "$script_dir/bootstrap-roles.sql"
echo "  [2/3] bootstrap-roles.sql applied"

# Step 3: apply the idempotent SQL generated by EF Core, without tokens in argv.
current_step='apply-migrations'
echo "  [3/3] applying migrations.sql"
export PGDATABASE="$Database__Name"
psql -v ON_ERROR_STOP=1 -f "$script_dir/migrations.sql"
echo "  [3/3] migrations.sql applied"

unset PGPASSWORD
current_step='done'
