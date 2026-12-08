#!/usr/bin/env bash
set -euo pipefail

checks="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
usage() {
  echo "Usage: $0 [unit | smoke | list | probe NAME [ARG ...]]"
}

case "${1:-unit}" in
  unit) exec dotnet run --project "$checks/NetDot2D.Checks.csproj" -c Release ;;
  smoke) exec "$checks/../verify.sh" dev ;;
  list)
    for script in "$checks"/*.sh "$checks"/*/check.sh; do
      [[ -x "$script" && "$script" != "$checks/check.sh" ]] || continue
      if [[ "$script" == */check.sh ]]; then
        basename "$(dirname "$script")"
      else
        basename "$script" .sh
      fi
    done | LC_ALL=C sort
    ;;
  probe)
    name="${2:-}"
    if [[ "$name" =~ ^[[:alnum:]_][[:alnum:]_-]*$ && "$name" != check ]]; then
      for script in "$checks/$name.sh" "$checks/$name/check.sh"; do
        [[ ! -x "$script" ]] || exec "$script" "${@:3}"
      done
    fi
    printf 'Unknown probe: %s (run %s list)\n' "$name" "$0" >&2
    exit 2
    ;;
  -h|--help) usage ;;
  *) usage >&2; exit 2 ;;
esac
