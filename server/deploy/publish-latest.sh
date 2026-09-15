#!/usr/bin/env bash
set -euo pipefail
command -v python3 >/dev/null || { printf '%s\n' 'python3 is required' >&2; exit 1; }
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)
exec python3 "$script_dir/publish_latest.py" "$@"
