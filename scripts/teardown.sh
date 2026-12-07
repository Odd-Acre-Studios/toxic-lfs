#!/usr/bin/env bash
# Delete the toxic-lfs stack (Lambda, API, role, log group). The storage bucket and the artifacts
# bucket are KEPT on purpose; this script only explains how to remove them by hand.
#
#   scripts/teardown.sh
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

require_aws

BUCKET="$(storage_bucket)"
ARTIFACTS="$(artifacts_bucket)"

echo "This deletes stack '$TOXIC_STACK' in $TOXIC_REGION. The LFS endpoint stops working for every repo."
read -rp "Type the stack name to confirm: " typed
[[ "$typed" == "$TOXIC_STACK" ]] || die "confirmation didn't match; nothing deleted"

awsr cloudformation delete-stack --stack-name "$TOXIC_STACK"
echo "Waiting for DELETE_COMPLETE..."
if ! awsr cloudformation wait stack-delete-complete --stack-name "$TOXIC_STACK"; then
  echo "Delete didn't complete. Failed events:" >&2
  awsr cloudformation describe-stack-events --stack-name "$TOXIC_STACK" \
    --query "StackEvents[?contains(ResourceStatus, 'FAILED')].[LogicalResourceId, ResourceStatusReason]" --output text >&2
  exit 1
fi
echo "Stack deleted."

cat <<EOF

Kept on purpose (DeletionPolicy: Retain / created outside the stack):
  - Storage bucket   s3://$BUCKET   (your LFS data)
  - Artifacts bucket s3://$ARTIFACTS (Lambda zips)

A redeploy will FAIL while the storage bucket still exists (the stack wants to create it).

To remove them by hand, only once you're sure the data is no longer needed (versioning is off,
so removing the current objects is enough):
  aws s3 rm s3://$BUCKET --recursive
  aws s3api delete-bucket --bucket $BUCKET
  aws s3 rm s3://$ARTIFACTS --recursive
  aws s3api delete-bucket --bucket $ARTIFACTS
EOF
