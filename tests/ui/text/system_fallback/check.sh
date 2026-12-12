#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")"; pwd)
root=$(cd "$here/../../../.."; pwd)
source "$root/tests/lib/runtime.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
check_build_bridge "$work" text
check_runtime_path "$work"
python3 "$here/check.py" "$work/libnetdot2d.so" "$root/tools/NetDot2D.Cli/Authoring/Fonts/OpenSans_SemiBold.woff2"
