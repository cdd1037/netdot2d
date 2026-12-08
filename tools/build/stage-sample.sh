#!/usr/bin/env bash
set -euo pipefail
tools="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$tools/../.." && pwd)"
workspace="${1:?isolated workspace}"
python3 "$tools/sync.py" "$root/samples" "${2:-$workspace/GodotDemo}"
python3 "$tools/sync.py" "$root/src/Contract" "$workspace/src/Contract"
