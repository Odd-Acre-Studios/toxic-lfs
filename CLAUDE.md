# CLAUDE.md — toxic-lfs

toxic-lfs is Matt's long-lived, self-hosted Git LFS server for all his game projects. It's a fork of
[alanedwardes/Estranged.Lfs](https://github.com/alanedwardes/Estranged.Lfs) (MIT), running on AWS
(API Gateway + Lambda + S3) in **us-east-1**. There's one endpoint and one bucket, and each game repo
stores its files under its own project prefix.

- GitHub: **`Odd-Acre-Studios/toxic-lfs`** (public, a fork). Matt's GitHub org is `Odd-Acre-Studios`,
  and new game repos go there too. The personal account `matthewjenner` is not where this lives.
- Local clone: `E:/code/toxic-lfs`. Remotes: `origin` = the org fork, `upstream` = Estranged.Lfs.
- Branches: our `main`; upstream's default is `master`.
- Machine: Windows, Git Bash, AWS CLI as IAM user `matt`.

**Keep the docs current.** When anything about the setup changes (repo location, phase status,
decisions, infra, scripts), update this file and `README.md` in the same piece of work.

## Operating rules (these override defaults)

1. Work in phases. Stop at the end of each phase, summarize, and wait for Matt's "go".
2. **Allowed without asking:** read-only commands (list/describe/get, `git status`, `git config --list`),
   and editing, building and testing code and scripts inside this repo (`dotnet build`, `dotnet test`).
3. **Everything else is a proposal Matt approves first:** machine config (git config at any level,
   credential helpers, Credential Manager, env vars, installed tools); any AWS create/change/delete
   (including `deploy.sh`, `delete-project.sh --delete`, `teardown.sh`); any GitHub action (push, repo
   settings, secrets); deleting files outside this repo. For each one, show **the exact command**, what
   it does in one sentence (and explain any non-obvious part), whether it can be undone, and how. Batch
   related commands, but never more than one phase's worth.
4. Before changing config, show its current value and save a backup under `E:/code/scratch/`.
5. **Never print or log the LFS password.** Matt types it himself.
6. If something fails or surprises you, stop and show Matt. Don't work around it.
7. **Never run `git commit`** (Matt's global rule). Stage focused changes and give Matt a one-line
   `git commit -m "..."` (imperative, about 50–72 chars, no trailers). Keep our changes in separate,
   focused commits on top of upstream so merges stay easy.
8. Admin-only Windows steps: give Matt the exact commands to run in an admin PowerShell.

## Syncing upstream

On `main`: run `git fetch upstream`, review the incoming commits with `git log main..upstream/master`,
then `git merge upstream/master`. Resolve conflicts while keeping our per-project routing, the 501 lock
responses and our template/script changes. Run `dotnet test`, and show Matt the result before any push
or redeploy. **Never rebase or force-push `main`.**

## Where things live (target layout; update as built)

- `src/`: upstream library. Our changes: a `{project}` route segment on the objects and locks
  controllers, project-name validation, per-request S3 key prefix `<project>/<oid>`, and the locks
  routes returning 501.
- `hosting/`: upstream Lambda host (`Estranged.Lfs.Hosting.Lambda`).
- `tests/Estranged.Lfs.Tests`: tests for routing, validation, key prefix and 501 locks.
- `infra/toxic-lfs.yaml`: our CloudFormation template (based on upstream's 6.1.0 `git-lfs.yaml`).
- `scripts/`: `deploy.sh`, `new-project.sh`, `usage.sh`, `delete-project.sh`, `teardown.sh` (bash,
  Git Bash-safe).

## Design requirements

- Stack, Lambda function and API are all named `toxic-lfs`. The API Gateway stage is `lfs`. Runtime
  `dotnet10`. Tag every resource `system=toxic-lfs`.
- The storage bucket `toxic-lfs-storage-${AWS::AccountId}` keeps `DeletionPolicy: Retain` (deliberately).
  It also has: Block Public Access, SSE-S3, versioning off, and abort incomplete multipart uploads
  after 7 days.
- The artifacts bucket `toxic-lfs-artifacts-${AWS::AccountId}` is private; `deploy.sh` creates it if
  it's missing. Upload each zip under a unique key (commit SHA or content hash).
- The IAM role allows only `s3:GetObject`/`s3:PutObject` on `storage/*`, `s3:ListBucket` on the storage
  bucket, and basic logging. Never `AmazonS3FullAccess`.
- The stack owns the log group `/aws/lambda/toxic-lfs` (14-day retention). The password parameter is
  `NoEcho`. The output `LfsBaseUrl` is `https://.../lfs`, with no project segment.
- CloudFront is off (`LFS_CLOUDFRONT_DOMAIN` unset).
- Repo `.lfsconfig`: `url = https://<api-id>.execute-api.us-east-1.amazonaws.com/lfs/<project>`,
  `locksverify = false`, and never any credentials.
- Project names must match `^[a-z0-9][a-z0-9-]{1,62}$`. Reject a missing or bad project; nothing may be
  written to the bucket root.
- Credentials: one login saved via Git Credential Manager (`credential.helper=manager`), keyed by host
  only (no `useHttpPath`). No global `lfs.url`.
- Nothing secret in this public repo: no password, account ID or API ID.

## Gotchas (learned the hard way)

- Upstream's template points the Lambda zip at `ae-infrastructure-${AWS::Region}`, which exists only in
  eu-west-1. We host our own zip in a private bucket.
- Upstream's `POST locks/verify` returns 404, but git-lfs only disables lock checks by itself on 501.
  Never mark files `lockable` (git-lfs makes them read-only, and Blender/Unreal can't save them).
- CloudFormation only updates the Lambda when the code's `S3Key` changes, so use a unique key per build.
- Build the zip with `dotnet lambda package`. Windows PowerShell 5.1 `Compress-Archive` can write
  backslash paths that break on Linux.
- Without `s3:ListBucket`, S3 returns 403 instead of 404 for a missing object, and that status is
  passed straight to clients.
- The auth filter splits `user:password` on `:` and decodes the header as ISO-8859-1, so the username
  and password must be ASCII with no `:`. The password should be long and alphanumeric.
- Git Bash: no `bc` (use `awk`). `list-objects-v2 --query 'sum(...)'` gives one total per page, so sum
  raw values with `awk`. Set `MSYS_NO_PATHCONV=1` for AWS args starting with `/`. Bash `cmdkey /list`
  output is unreliable (encoding), so use `cmd //c "cmdkey /list | findstr ..."`.
- `git lfs env` run outside a repo creates a stray `lfs/` folder in the current directory.
- GitHub Actions: `actions/checkout` with `lfs: true` ignores `.lfsconfig`. Use `lfs: false`, then
  `git lfs pull`. Never write the password to disk (no `_netrc`).
- GitHub Free: org-level secrets don't reach private repos. Plan: the org runner's own Windows account
  saves the toxic-lfs login in its Credential Manager, so game repos need no LFS secrets.

## Status

- Phase 1 (inventory) and Phase 2 (teardown of the old LFS server): **done** on 2026-12-06. The old
  stack, buckets, log group, the old endpoint's credential, its git config entries and the old
  repo-level Actions runner are all removed. Config backups are in `E:/code/scratch/*-before.txt`.
  Archived local repos still point at the dead endpoint, on purpose.
- Repo transferred to `Odd-Acre-Studios` on 2026-12-06.
- **Next: Phase 3**: code changes and tests, `infra/`, `scripts/`, README, then a deploy proposal.
  Then Phase 3b (point this machine at toxic-lfs) and Phase 4 (end-to-end test using a local bare repo
  and the projects `lfs-selftest` and `lfs-selftest-b`).
- Later, a separate project: a generic org-level self-hosted runner for UE/Unity/Godot builds, using
  labels and a dedicated runner account.
