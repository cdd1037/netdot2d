#!/usr/bin/env bash
set -euo pipefail

tests="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
modules=(audio platform rendering resources scene ui workflow)

usage() {
    echo "Usage: $0 [unit | smoke | release | list [MODULE] | probe NAME [ARG ...]]"
    echo "Modules: ${modules[*]}"
}

probe_entries() {
    local module dir script name
    for module in "${modules[@]}"; do
        [[ -z "${1:-}" || "$1" == "$module" || "$1" == "$module/"* ]] || continue
        dir="$tests/${1:-$module}"
        while IFS= read -r -d '' script; do
            [[ -x "$script" ]] || continue
            if [[ "$script" == */check.sh ]]; then
                name="$(basename "$(dirname "$script")")"
            else
                name="$(basename "$script" .sh)"
            fi
            printf '%s\t%s\n' "$name" "$script"
        done < <(find "$dir" -type f -name '*.sh' -print0)
    done
}

case "${1:-unit}" in
    unit) exec dotnet run --project "$tests/unit/NetDot2D.Checks.csproj" -c Release ;;
    smoke) exec "$tests/verify.sh" dev ;;
    release) exec "$tests/verify.sh" release ;;
    list)
        filter="${2:-}"
        if [[ -n "$filter" ]]; then
            [[ "$filter" =~ ^[a-z]+(/[a-z]+)?$ && " ${modules[*]} " == *" ${filter%%/*} "* && -d "$tests/$filter" ]] ||
              { usage >&2; exit 2; }
        fi
        probe_entries "$filter" | cut -f1 | LC_ALL=C sort
        ;;
    probe)
        name="${2:-}"
        matches=()
        while IFS=$'\t' read -r candidate script; do
            [[ "$name" != "$candidate" ]] || matches+=("$script")
        done < <(probe_entries)
        case "${#matches[@]}" in
            1) exec "${matches[0]}" "${@:3}" ;;
            0) printf 'Unknown probe: %s (run %s list)\n' "$name" "$0" >&2 ;;
            *) printf 'Duplicate probe name: %s\n' "$name" >&2 ;;
        esac
        exit 2 ;;
    -h|--help) usage ;;
    *) usage >&2; exit 2 ;;
esac
