# Shared helpers for toxic-lfs scripts. Source this; don't run it.
# Git Bash notes: no `bc` (use awk); AWS CLI text output on Windows ends lines with \r\n, so every
# captured value goes through `tr -d '\r'`; MSYS_NO_PATHCONV=1 is set per command where an argument
# starts with "/" (Git Bash would otherwise rewrite it into a Windows path).

set -euo pipefail

TOXIC_REGION="us-east-1"
TOXIC_STACK="toxic-lfs"
TOXIC_PROJECT_PATTERN='^[a-z0-9][a-z0-9-]{1,62}$'

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

die() { echo "error: $*" >&2; exit 1; }

# aws with the fixed region and CR stripped from output.
awsr() { aws --region "$TOXIC_REGION" "$@" | tr -d '\r'; }

require_aws() {
  local arn
  if ! arn="$(awsr sts get-caller-identity --query Arn --output text 2>/dev/null)"; then
    die "AWS credentials aren't working (aws sts get-caller-identity failed). Fix your AWS CLI login and retry."
  fi
  echo "AWS identity: $arn" >&2
}

account_id() { awsr sts get-caller-identity --query Account --output text; }

artifacts_bucket() { echo "toxic-lfs-artifacts-$(account_id)"; }

validate_project() {
  local project="${1:-}"
  [[ -n "$project" ]] || die "missing project name"
  # bash =~ uses POSIX ERE, where $ anchors at the true end of the string.
  [[ "$project" =~ $TOXIC_PROJECT_PATTERN ]] || die "invalid project name '$project': must match $TOXIC_PROJECT_PATTERN (lowercase letters, digits, '-'; 2-63 chars)"
}

stack_output() {
  local key="$1" value
  value="$(awsr cloudformation describe-stacks --stack-name "$TOXIC_STACK" \
    --query "Stacks[0].Outputs[?OutputKey=='$key'].OutputValue | [0]" --output text 2>/dev/null)" \
    || die "stack '$TOXIC_STACK' not found in $TOXIC_REGION. Deploy it first (scripts/deploy.sh)."
  [[ -n "$value" && "$value" != "None" ]] || die "stack '$TOXIC_STACK' has no output '$key'"
  echo "$value"
}

storage_bucket() { stack_output StorageBucketName; }

human_bytes() { awk -v b="${1:-0}" 'BEGIN { split("B KiB MiB GiB TiB", u, " "); i = 1; while (b >= 1024 && i < 5) { b /= 1024; i++ } printf (i == 1 ? "%d %s" : "%.2f %s"), b, u[i] }'; }

# Prints "<count> <bytes>" for every object under a prefix ("" = whole bucket). Handles pagination:
# the CLI fetches every page and prints one "key<TAB>size" line per object; awk sums the raw values.
prefix_totals() {
  local bucket="$1" prefix="$2"
  awsr s3api list-objects-v2 --bucket "$bucket" --prefix "$prefix" \
    --query 'Contents[].[Key, Size]' --output text \
    | awk -F'\t' '$1 != "None" && NF >= 2 { c++; s += $2 } END { printf "%d %d\n", c, s }'
}
