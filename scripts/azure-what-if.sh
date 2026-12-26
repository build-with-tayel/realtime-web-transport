#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

environment="${1:?Usage: azure-what-if.sh <dev|staging|prod> <subscription-id>}"
subscription="${2:?Provide the Azure subscription ID explicitly.}"
case "$environment" in dev|staging|prod) ;; *) echo 'Invalid environment' >&2; exit 1 ;; esac

command -v az >/dev/null || { echo 'Azure CLI is required.' >&2; exit 1; }
az account show --subscription "$subscription" --query '{subscription:id,tenant:tenantId}' --output table
az deployment sub what-if \
  --subscription "$subscription" \
  --name "preview-webtransport-$environment" \
  --location eastus2 \
  --parameters "infra/$environment.bicepparam" \
  --validation-level ProviderNoRbac
