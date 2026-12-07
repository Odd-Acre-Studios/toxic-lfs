#!/usr/bin/env bash
# Storage used per project prefix in the toxic-lfs bucket.
#
#   scripts/usage.sh
#
# Lists every object (all pages) and sums sizes per top-level prefix with awk. Objects at the bucket
# root should never exist; if any do, they're reported as "(bucket root)".
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

require_aws
BUCKET="$(storage_bucket)"
echo "Bucket: $BUCKET" >&2

awsr s3api list-objects-v2 --bucket "$BUCKET" --query 'Contents[].[Key, Size]' --output text \
  | awk -F'\t' '
      function human(b,   u, i) { split("B KiB MiB GiB TiB", u, " "); i = 1; while (b >= 1024 && i < 5) { b /= 1024; i++ } return sprintf(i == 1 ? "%d %s" : "%.2f %s", b, u[i]) }
      $1 == "None" || NF < 2 { next }
      { p = (index($1, "/") ? substr($1, 1, index($1, "/") - 1) : "(bucket root)"); c[p]++; s[p] += $2; tc++; ts += $2 }
      END {
        printf "%-40s %10s %14s\n", "PROJECT", "OBJECTS", "SIZE"
        n = asorti(c, keys)
        for (i = 1; i <= n; i++) printf "%-40s %10d %14s\n", keys[i], c[keys[i]], human(s[keys[i]])
        printf "%-40s %10d %14s\n", "TOTAL", tc, human(ts)
        if ("(bucket root)" in c) print "WARNING: objects found at the bucket root" > "/dev/stderr"
      }'
