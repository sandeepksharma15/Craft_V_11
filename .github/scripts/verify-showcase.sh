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

rendering=.github/scripts/verify-rendering.py
failures=0
for engine in chromium firefox webkit; do
    if ! python3 -u "$rendering" "$origin" --axe "$axe" --engines "$engine" 2>&1 | tee "$log.suite"; then
        echo "::error file=$rendering::$engine $(tail -15 "$log.suite" | tr '\n' ' ' | cut -c1-950)"
        failures=1
    fi
done
if [[ "$failures" == 1 ]]; then
    exit 1
fi

for suite in .github/scripts/verify-craft-*.py; do
    echo "Checking $suite"
    if ! python3 -u "$suite" "$origin" --axe "$axe" 2>&1 | tee "$log.suite"; then
        if [[ -n "${GITHUB_ACTIONS:-}" ]]; then
            echo "::error file=$suite::$(tail -12 "$log.suite" | tr '\n' ' ' | cut -c1-950)"
        fi
        exit 1
    fi
done
