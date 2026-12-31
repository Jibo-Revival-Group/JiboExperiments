#!/usr/bin/env bash
# Optional health watchdog. Run as a user with access to this Docker Compose project.
# Schedule through the Linux host scheduler if desired.
set -euo pipefail

repo_dir="${OPENJIBO_REPO_DIR:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd -P)}"
cd -- "$repo_dir"

# Prevent scheduled invocations from overlapping without creating a lock file.
exec 9< .
flock -n 9 || exit 0
# The HTTP probe runs on this host, so the Compose project must also be local.
if [[ -z ${DOCKER_CONTEXT:-} && -n ${DOCKER_HOST:-} ]]; then
    endpoint=$DOCKER_HOST
else
    context=${DOCKER_CONTEXT:-$(docker context show)}
    endpoint=$(docker context inspect --format '{{.Endpoints.docker.Host}}' -- "$context")
fi
if [[ $endpoint != unix:///* || $endpoint == *$'\n'* || ! -S ${endpoint#unix://} ]]; then
    printf '%s\n' 'Watchdog requires a local Unix Docker socket.' >&2
    exit 1
fi
engine=(env -u DOCKER_CONTEXT -u DOCKER_HOST docker --host "$endpoint")
compose=("${engine[@]}" compose --profile self-hosted)

postgres_id=$("${compose[@]}" ps --status running --quiet postgres)
api_id=$("${compose[@]}" ps --status running --quiet api)

if [[ ! $postgres_id =~ ^[[:xdigit:]]{12,64}$ || ! $api_id =~ ^[[:xdigit:]]{12,64}$ ]]; then
    exit 0
fi

restart_current() {
    local service=$1 expected=$2 current
    current=$("${compose[@]}" ps --status running --quiet "$service")
    if [[ $current == "$expected" ]]; then
        "${engine[@]}" restart "$expected"
    fi
}

postgres_health=$("${engine[@]}" inspect --format '{{if .State.Health}}{{.State.Health.Status}}{{end}}' "$postgres_id")
case "$postgres_health" in
    unhealthy)
        printf '%s\n' 'OpenJibo PostgreSQL is unhealthy. Restarting this project container.'
        restart_current postgres "$postgres_id"
        exit 0
        ;;
    healthy) ;;
    *) exit 0 ;;
esac

api_address=$("${compose[@]}" port api 8080)
if [[ ! $api_address =~ ^(0\.0\.0\.0|127\.0\.0\.1|\[::\]|\[::1\]):([1-9][0-9]{0,4})$ ]]; then
    printf '%s\n' 'Watchdog requires a single local wildcard or loopback API binding.' >&2
    exit 1
fi
api_port=${BASH_REMATCH[2]}
case "${BASH_REMATCH[1]}" in
    0.0.0.0|127.0.0.1) api_host=127.0.0.1 ;;
    *) api_host='[::1]' ;;
esac
if (( api_port > 65535 )); then
    printf '%s\n' 'Watchdog received an invalid API port.' >&2
    exit 1
fi

curl_status=0
http_status=$(curl -q --noproxy '*' --silent --show-error --max-time 5 \
    --output /dev/null --write-out '%{http_code}' "http://$api_host:$api_port/health") || curl_status=$?
case "$curl_status:$http_status" in
    0:200) ;;
    0:5[0-9][0-9]|7:000|28:000|52:000|56:000)
        printf '%s\n' 'OpenJibo API liveness failed. Checking the project container before restart.'
        restart_current api "$api_id"
        ;;
    *)
        printf '%s\n' 'Watchdog could not classify the API probe result.' >&2
        exit 1
        ;;
esac
