#!/usr/bin/env bash
# Build, test, package and deploy the toxic-lfs stack (us-east-1).
#
#   scripts/deploy.sh
#
# Password: read from TOXIC_LFS_PASSWORD if set, otherwise from a silent prompt. It's passed only
# to CloudFormation (as a NoEcho parameter) and is never written to disk or printed. On a redeploy
# you can press Enter to keep the current password.
# Username: TOXIC_LFS_USERNAME (default "toxic"). It isn't a secret.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
cd "$REPO_ROOT"

require_aws

USERNAME="${TOXIC_LFS_USERNAME:-toxic}"
[[ "$USERNAME" =~ ^[!-9\;-~]+$ ]] || die "username must be printable ASCII with no spaces or ':'"

stack_exists=false
if awsr cloudformation describe-stacks --stack-name "$TOXIC_STACK" --query 'Stacks[0].StackStatus' --output text >/dev/null 2>&1; then
  stack_exists=true
fi

# --- password (never echoed) ---
PASSWORD="${TOXIC_LFS_PASSWORD:-}"
if [[ -z "$PASSWORD" ]]; then
  if $stack_exists; then
    read -rsp "LFS password (press Enter to keep the current one): " PASSWORD; echo >&2
  else
    read -rsp "LFS password for the new stack: " PASSWORD; echo >&2
  fi
fi
if [[ -n "$PASSWORD" ]]; then
  [[ ${#PASSWORD} -ge 20 && "$PASSWORD" =~ ^[A-Za-z0-9]+$ ]] || die "password must be at least 20 characters, letters and digits only (no ':')"
elif ! $stack_exists; then
  die "a password is required for the first deploy"
fi

# --- test ---
echo "==> dotnet test" >&2
dotnet test Estranged.Lfs.sln --nologo -v q

# --- package (dotnet lambda package writes forward-slash zip paths that work on Linux) ---
echo "==> dotnet lambda package" >&2
mkdir -p build
ZIP="build/toxic-lfs-lambda.zip"
rm -f "$ZIP"
dotnet tool restore >/dev/null
dotnet lambda package \
  --project-location hosting/Estranged.Lfs.Hosting.Lambda \
  --configuration Release --framework net10.0 \
  --output-package "$ZIP" >/dev/null

# Belt and braces: refuse a zip with backslash paths, or one missing the entry assembly.
entries="$(unzip -Z1 "$ZIP" | tr -d '\r')"
# (Compare against a variable holding one backslash: escaped-backslash patterns in grep or [[ ]] were
#  unreliable in Git Bash and could silently skip this check.)
backslash='\'
[[ "$entries" != *"$backslash"* ]] || die "zip contains backslash paths; it would break on Lambda's Linux runtime"
grep -qx 'Estranged.Lfs.Hosting.Lambda.dll' <<<"$entries" || die "zip is missing Estranged.Lfs.Hosting.Lambda.dll at its root"

# Unique key per build so CloudFormation always updates the code: git commit + content hash.
GIT_SHA="$(git rev-parse --short=12 HEAD)"
[[ -z "$(git status --porcelain)" ]] || GIT_SHA="${GIT_SHA}-dirty"
ZIP_HASH="$(sha256sum "$ZIP" | cut -c1-16)"
CODE_KEY="lambda/toxic-lfs-${GIT_SHA}-${ZIP_HASH}.zip"

# --- artifacts bucket (private; created once) ---
ARTIFACTS="$(artifacts_bucket)"
if ! awsr s3api head-bucket --bucket "$ARTIFACTS" >/dev/null 2>&1; then
  echo "==> creating artifacts bucket $ARTIFACTS" >&2
  awsr s3api create-bucket --bucket "$ARTIFACTS" >/dev/null
  awsr s3api put-public-access-block --bucket "$ARTIFACTS" \
    --public-access-block-configuration BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true
  awsr s3api put-bucket-encryption --bucket "$ARTIFACTS" \
    --server-side-encryption-configuration '{"Rules":[{"ApplyServerSideEncryptionByDefault":{"SSEAlgorithm":"AES256"}}]}'
  awsr s3api put-bucket-tagging --bucket "$ARTIFACTS" --tagging 'TagSet=[{Key=system,Value=toxic-lfs}]'
fi

echo "==> uploading s3://$ARTIFACTS/$CODE_KEY" >&2
awsr s3 cp "$ZIP" "s3://$ARTIFACTS/$CODE_KEY" --only-show-errors
rm -rf build   # the uploaded copy in S3 is the one CloudFormation uses

# --- deploy ---
echo "==> aws cloudformation deploy ($TOXIC_STACK)" >&2
params=(CodeBucket="$ARTIFACTS" CodeKey="$CODE_KEY" GitLfsUsername="$USERNAME")
[[ -n "$PASSWORD" ]] && params+=(GitLfsPassword="$PASSWORD")
awsr cloudformation deploy \
  --stack-name "$TOXIC_STACK" \
  --template-file infra/toxic-lfs.yaml \
  --capabilities CAPABILITY_IAM \
  --tags system=toxic-lfs \
  --no-fail-on-empty-changeset \
  --parameter-overrides "${params[@]}"
unset PASSWORD params

echo
echo "LfsBaseUrl: $(stack_output LfsBaseUrl)"
echo "Each repo's .lfsconfig uses <LfsBaseUrl>/<project>. See scripts/new-project.sh."
