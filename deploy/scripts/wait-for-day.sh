#!/usr/bin/env bash
# During the initial split Terraform creates Day after the first image is available.
set -euo pipefail
: "${RESOURCE_GROUP:?}" "${DAY_APP:?}"
# Star is independent after the one-time handoff. Check its ready revision, not a failed candidate.
if [[ -n "${STAR_APP:-}" ]]; then
  ready=$(az containerapp show -g "$RESOURCE_GROUP" -n "$STAR_APP" --query properties.latestReadyRevisionName -o tsv)
  host=$(az containerapp revision show -g "$RESOURCE_GROUP" -n "$STAR_APP" --revision "$ready" \
    --query "properties.template.containers[?name=='api'].env[] | [?name=='VEDIC_API_HOST'].value | [0]" -o tsv)
  if [[ "$host" == star ]]; then exit 0; fi
fi

for attempt in {1..60}; do
  if fqdn=$(az containerapp show -g "$RESOURCE_GROUP" -n "$DAY_APP" --query properties.configuration.ingress.fqdn -o tsv) && [[ -n "$fqdn" ]]; then
    # Day deployments must also be able to repair an unhealthy revision.
    if [[ -z "${STAR_APP:-}" ]]; then exit 0; fi
    curl --fail --silent --show-error --retry 5 --retry-all-errors --max-time 60 "https://$fqdn/health/ready"
    exit 0
  fi
  echo "Day origin unavailable (attempt $attempt of 60). Waiting for provisioning."
  sleep 30
done
echo "::error::Day was unavailable. Check the infrastructure apply and the deployment identity."
exit 1
