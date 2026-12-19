#!/usr/bin/env bash
# Prints the tag for the merge, or nothing when it gets none. Arguments: the newest version tag (v1.2.3, or empty for
# none yet) and the merged pull request's labels, one per argument. The labels (DEVELOPMENT.md, "Versions and tags"):
#   major-release  v1.2.3 -> v2.0.0
#   minor-release  v1.2.3 -> v1.3.0
#   no-tag         no tag; the change goes out with the next tagged merge
#   none of these  v1.2.3 -> v1.2.4
# More than one of them is an error: check-labels.yml stops such a pull request before it is merged.
set -euo pipefail
last=${1:-v0.0.0}
shift || true
bump=patch
count=0
for label in "$@"; do
  case "$label" in
    major-release) bump=major; count=$((count + 1)) ;;
    minor-release) bump=minor; count=$((count + 1)) ;;
    no-tag)        bump=none;  count=$((count + 1)) ;;
    *)             ;;  # enhancement, bug and other labels do not touch the version
  esac
done
if [[ "$count" -gt 1 ]]; then
  echo "Use at most one of major-release, minor-release and no-tag." >&2
  exit 2
fi
if ! [[ "$last" =~ ^v([0-9]+)\.([0-9]+)\.([0-9]+)$ ]]; then
  echo "Not a version tag: '$last'" >&2
  exit 2
fi
major=${BASH_REMATCH[1]}; minor=${BASH_REMATCH[2]}; patch=${BASH_REMATCH[3]}
case "$bump" in
  major) echo "v$((major + 1)).0.0" ;;
  minor) echo "v$major.$((minor + 1)).0" ;;
  patch) echo "v$major.$minor.$((patch + 1))" ;;
  none)  ;;
  *)     echo "Unknown bump '$bump'" >&2; exit 2 ;;
esac
