#!/usr/bin/env bash
set -euo pipefail

axe=${1:?Pass a local axe.min.js file}
origin=http://127.0.0.1:5323
log=$(mktemp)
ASPNETCORE_ENVIRONMENT=Development DOTNET_ENVIRONMENT=Development \
    dotnet run --project Samples/Craft.CSS.Showcase --no-launch-profile --no-build -c Release --urls "$origin" >"$log" 2>&1 &
server=$!
trap 'kill -TERM "$server" 2>/dev/null || true' EXIT
for attempt in {1..60}; do
    if ! kill -0 "$server" 2>/dev/null || [[ "$attempt" == 60 ]]; then
        tail -60 "$log"
        exit 1
    fi
    if curl -fs "$origin/starters" >/dev/null; then
        break
    fi
    sleep 1
done

for suite in .github/scripts/verify-craft-*.py; do
    echo "Checking $suite"
    python3 "$suite" "$origin" --axe "$axe"
done
