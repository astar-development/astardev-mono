#!/usr/bin/env bash
# Remove bin, obj, debug and release folders below a root folder (case-insensitive).
# Usage: clean-build-dirs.sh [root] [--delete]   (without --delete it only lists them)
set -euo pipefail

root="."
delete=false
for arg in "$@"; do
  case "$arg" in
    --delete) delete=true ;;
    *) root="$arg" ;;
  esac
done

# Skip .git and node_modules. -prune stops find from going inside a folder it matched.
find "$root" \
  \( -name .git -o -name node_modules \) -prune -o \
  -type d \( -iname bin -o -iname obj -o -iname debug -o -iname release \) -prune -print0 |
while IFS= read -r -d '' dir; do
  if $delete; then
    rm -rf -- "$dir" && echo "removed $dir"
  else
    echo "would remove $dir"
  fi
done
