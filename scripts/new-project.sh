#!/usr/bin/env bash
# Print (or write) the .lfsconfig and starter .gitattributes for a new game repo.
#
#   scripts/new-project.sh <project> [--url <LfsBaseUrl>] [--out <repo-dir>]
#
# Doesn't touch AWS, so it skips the AWS login check the other scripts do. The base URL comes from
# --url or TOXIC_LFS_BASE_URL (the stack's LfsBaseUrl output, ending in /lfs). Without one, it prints
# a placeholder. With --out, it writes both files into that directory, refusing to overwrite.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

project="" base_url="${TOXIC_LFS_BASE_URL:-}" out=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --url) base_url="${2:-}"; shift 2 ;;
    --out) out="${2:-}"; shift 2 ;;
    -h|--help) sed -n '2,8p' "$0"; exit 0 ;;
    -*) die "unknown option $1" ;;
    *) [[ -z "$project" ]] || die "only one project name"; project="$1"; shift ;;
  esac
done

validate_project "$project"

if [[ -z "$base_url" ]]; then
  base_url="https://<api-id>.execute-api.us-east-1.amazonaws.com/lfs"
  echo "note: no --url or TOXIC_LFS_BASE_URL given; replace <api-id> below with your API ID" >&2
fi
base_url="${base_url%/}"
[[ "$base_url" == */lfs ]] || die "the base URL should be the stack's LfsBaseUrl and end in /lfs (got $base_url)"
[[ "$base_url" != *@* ]] || die "the base URL must not contain credentials"

lfsconfig() {
  cat <<EOF
# No credentials in this file, ever. Auth goes through the git credential helper.
[lfs]
	url = "$base_url/$project"
	locksverify = false
EOF
}

gitattributes() {
  cat <<'EOF'
# Commit this file BEFORE the first binary: LFS rules don't apply to files committed earlier.
# No "lockable": toxic-lfs has no locking API, and lockable files are read-only until locked.
* text=auto eol=lf

# Unreal Engine 5
*.uasset filter=lfs diff=lfs merge=lfs -text
*.umap   filter=lfs diff=lfs merge=lfs -text
*.uexp   filter=lfs diff=lfs merge=lfs -text
*.ubulk  filter=lfs diff=lfs merge=lfs -text
*.upk    filter=lfs diff=lfs merge=lfs -text
*.pak    filter=lfs diff=lfs merge=lfs -text

# Blender / Godot / interchange
*.blend  filter=lfs diff=lfs merge=lfs -text
*.glb    filter=lfs diff=lfs merge=lfs -text
*.fbx    filter=lfs diff=lfs merge=lfs -text

# Media
*.png    filter=lfs diff=lfs merge=lfs -text
*.jpg    filter=lfs diff=lfs merge=lfs -text
*.psd    filter=lfs diff=lfs merge=lfs -text
*.wav    filter=lfs diff=lfs merge=lfs -text
*.ogg    filter=lfs diff=lfs merge=lfs -text
*.mp4    filter=lfs diff=lfs merge=lfs -text

# Windows-only scripts keep CRLF
*.bat    text eol=crlf
*.cmd    text eol=crlf
*.ps1    text eol=crlf
EOF
}

if [[ -n "$out" ]]; then
  [[ -d "$out" ]] || die "--out directory '$out' doesn't exist"
  for f in .lfsconfig .gitattributes; do
    [[ ! -e "$out/$f" ]] || die "$out/$f already exists; not overwriting"
  done
  lfsconfig > "$out/.lfsconfig"
  gitattributes > "$out/.gitattributes"
  echo "wrote $out/.lfsconfig and $out/.gitattributes" >&2
else
  echo "===== .lfsconfig ====="
  lfsconfig
  echo
  echo "===== .gitattributes ====="
  gitattributes
fi
