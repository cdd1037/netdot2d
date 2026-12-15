#!/usr/bin/env bash
set -euo pipefail
if [[ $# == 1 && "${1:-}" == --probe-marker ]]; then
    echo 'CLI qualified probe'
    exit 0
fi
root="$(cd "$(dirname "$0")/../../.." && pwd)"
w="$(mktemp -d)"
echo "CLI usage evidence: $w"
cli=(dotnet run --project "$root/tools/NetDot2D.Cli" --)

"${cli[@]}" init --help | grep -F 'init [PROJECT] [--version VERSION]'
"${cli[@]}" dev native bridge --help | grep -F -- '--profile full|silent|core'
"${cli[@]}" dev shaders --help | grep -F 'dev shaders PACK'
"${cli[@]}" check list workflow/SourceEntry | grep -Fx 'SourceEntry'
"${cli[@]}" check list audio/audio_transport | grep -Fx 'audio_transport'
"${cli[@]}" check probe workflow/CliUsage --probe-marker | grep -Fx 'CLI qualified probe'

usage_error() {
    if "${cli[@]}" "$@" >"$w/rejected.log" 2>&1; then
        echo "Expected a usage error: $*" >&2
        exit 1
    else
        test "$?" -eq 2
    fi
}

usage_error run
usage_error build
usage_error publish
usage_error check unit
usage_error init --version "1.0</Project>"
usage_error dev build
usage_error dev publish
usage_error export fake res://fake.tscn --include-notices --include-notices
usage_error dev shaders setup one two
usage_error check list workflow/../ui
usage_error check probe workflow/../ui
usage_error dev native bridge "$w/bridge" --profile full audio
usage_error dev native bridge "$w/bridge" --profile silent mp3
test ! -e "$w/bridge"

echo 'PASS CLI nested help, module selectors and native profile validation'
