#!/usr/bin/env bash
# Delete one project's LFS objects (its <project>/ prefix). DRY RUN by default.
#
#   scripts/delete-project.sh <project>            # show what would be deleted
#   scripts/delete-project.sh <project> --delete   # delete, after typing the project name to confirm
#
# Only keys under "<project>/" are touched (the trailing slash means "game" never matches "game-2").
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

project="" delete=false
for arg in "$@"; do
  case "$arg" in
    --delete) delete=true ;;
    -h|--help) sed -n '2,7p' "$0"; exit 0 ;;
    -*) die "unknown option $arg" ;;
    *) [[ -z "$project" ]] || die "only one project name"; project="$arg" ;;
  esac
done
validate_project "$project"

require_aws
BUCKET="$(storage_bucket)"
PREFIX="$project/"

read -r count bytes < <(prefix_totals "$BUCKET" "$PREFIX")
echo "s3://$BUCKET/$PREFIX: $count objects, $(human_bytes "$bytes")"

if [[ "$count" -eq 0 ]]; then
  echo "Nothing to delete."
  exit 0
fi

if ! $delete; then
  echo "Dry run: nothing deleted. Re-run with --delete to remove these objects."
  exit 0
fi

read -rp "This permanently deletes them. Type the project name to confirm: " typed
[[ "$typed" == "$project" ]] || die "confirmation didn't match; nothing deleted"

awsr s3 rm "s3://$BUCKET/$PREFIX" --recursive --only-show-errors

read -r left _ < <(prefix_totals "$BUCKET" "$PREFIX")
[[ "$left" -eq 0 ]] || die "$left objects still under $PREFIX"
echo "Deleted $count objects from s3://$BUCKET/$PREFIX"
