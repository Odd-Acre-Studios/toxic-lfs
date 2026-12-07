# toxic-lfs

A self-hosted [Git LFS](https://git-lfs.com/) server for all of Odd Acre Studios' game projects. It
has **one endpoint and one S3 bucket**, and each repo stores its files under its own project prefix
(`<project>/<oid>`), so every project can be measured and cleaned up on its own.

It runs on AWS (API Gateway REST API, a .NET 10 Lambda and S3) in **us-east-1**.

> **Credit:** this is a fork of [alanedwardes/Estranged.Lfs](https://github.com/alanedwardes/Estranged.Lfs)
> by Alan Edwardes (MIT; see [LICENSE](LICENSE)). The original design and setup guide are at
> https://alanedwardes.com/blog/posts/serverless-git-lfs-for-game-dev/. The library's own usage docs
> are in upstream's README.

## What's different from upstream

| | Upstream 6.1.0 | toxic-lfs |
|---|---|---|
| Routes | `/objects/batch` | `/<project>/objects/batch`. A missing project gets 404 and an invalid name gets 400, so nothing is ever written to the bucket root. |
| Storage key | `<oid>` | `<project>/<oid>`. Object IDs must be SHA-256 hex. |
| Locks | `POST /locks/verify` → 404 | All `/<project>/locks…` routes → **501 Not Implemented** |
| Lambda zip | Prebuilt, in an eu-west-1 bucket | Built from source, in our own private us-east-1 artifacts bucket |
| IAM | `AmazonS3FullAccess` | Get/Put on the storage bucket's objects, ListBucket on that bucket, logs on its own log group |
| Storage bucket | Default settings | Named, Block Public Access, SSE-S3, TLS-only, aborts incomplete uploads after 7 days, `Retain` |
| Logs | Created by Lambda, kept forever | `/aws/lambda/toxic-lfs`, owned by the stack, 14-day retention |
| API | Edge, no throttling | Regional, stage throttling (100 burst, 50 req/s) |

Project names must match `^[a-z0-9][a-z0-9-]{1,62}$`: lowercase letters, digits and `-`, 2–63
characters, starting with a letter or digit.

## Layout

| Path | What |
|---|---|
| `src/`, `hosting/` | Upstream library and Lambda host. Our changes: `LfsProject.cs`, `ObjectManager.cs`, `ObjectsController.cs`, `LocksController.cs`, `ValidateProjectAttribute.cs` |
| `tests/Estranged.Lfs.Tests` | Upstream tests, plus `Api/RoutingTests.cs` and `Data/*Tests.cs` for routing, validation, key prefix and 501 locks |
| `infra/toxic-lfs.yaml` | CloudFormation template (stack `toxic-lfs`) |
| `scripts/` | `deploy.sh`, `new-project.sh`, `usage.sh`, `delete-project.sh`, `teardown.sh` (bash, for Git Bash) |
| `.config/dotnet-tools.json` | Pins `Amazon.Lambda.Tools` (for `dotnet lambda package`) |

## Deploy

Prerequisites: the .NET 10 SDK, AWS CLI v2 logged in to the account, and Git Bash.

```bash
cd E:/code/toxic-lfs
scripts/deploy.sh
```

`deploy.sh` does the following:
1. Checks your AWS login.
2. Runs `dotnet test`.
3. Builds the zip with `dotnet lambda package` and rejects it if any path contains a backslash.
4. Uploads the zip to `toxic-lfs-artifacts-<account-id>` (a private bucket it creates on first run)
   under a unique key (`lambda/toxic-lfs-<commit>-<hash>.zip`).
5. Runs `aws cloudformation deploy`.
6. Prints `LfsBaseUrl`, which looks like `https://<api-id>.execute-api.us-east-1.amazonaws.com/lfs`.

On the **first deploy** it asks for the password with a silent prompt. Alternatively, set
`TOXIC_LFS_PASSWORD` in your shell for that one command. The password must be **at least 20
characters, letters and digits only**: the server splits `user:password` on `:`. The username
defaults to `toxic` (override it with `TOXIC_LFS_USERNAME`) and isn't a secret.

**Redeploys:** run `scripts/deploy.sh` again and press Enter at the password prompt to keep the
current password. Every build gets a new zip key, so CloudFormation always updates the Lambda code.

The password ends up as a Lambda environment variable, which anyone with console access to the
account can read. That's accepted for a solo setup. It's never written to this repo or to disk.

## Set the password on a machine (once per machine)

Git Credential Manager (`credential.helper=manager`) stores **one login per host**, and it covers
every project path under `/lfs/`. Don't set `credential.useHttpPath` for this host, and don't set a
global `lfs.url`. Run this yourself in a Git Bash window. It prompts silently, so the password never
appears on screen, in shell history (a heredoc with the password typed in *would* be saved to
`~/.bash_history`) or in the process list (`printf` is a bash builtin):

```bash
read -rsp 'toxic-lfs password: ' P; echo
printf 'protocol=https\nhost=%s\nusername=toxic\npassword=%s\n\n' \
  '<api-id>.execute-api.us-east-1.amazonaws.com' "$P" | git credential approve
unset P
```

To check it worked (this shows names only):
`cmd //c "cmdkey /list | findstr /i execute-api"` should list
`git:https://<api-id>.execute-api.us-east-1.amazonaws.com`.

## Starting a new game project

- [ ] Pick a project name (for example `my-game`) and run
      `scripts/new-project.sh my-game --url <LfsBaseUrl> --out <repo-dir>`. This writes `.lfsconfig`
      and a starter `.gitattributes`. Leave out `--out` to just print them.
- [ ] **Commit `.gitattributes` before the first binary.** LFS rules don't apply to files that were
      committed earlier.
- [ ] **Never use `lockable`.** There's no locking API, and git-lfs makes lockable files read-only
      until they're locked, so Blender and Unreal can't save them.
- [ ] **`.lfsconfig` never contains credentials.** Auth goes through the credential helper.
- [ ] Create the repo in the **Odd-Acre-Studios** org, private.
- [ ] `git lfs ls-files` after the first binary commit lists it, and `scripts/usage.sh` shows the
      project after the first push.

Generated `.lfsconfig`:

```ini
# No credentials in this file, ever. Auth goes through the git credential helper.
[lfs]
	url = "https://<api-id>.execute-api.us-east-1.amazonaws.com/lfs/<project>"
	locksverify = false
```

### GitHub Actions

`actions/checkout` with `lfs: true` ignores `.lfsconfig` and downloads from GitHub's LFS, so check out
without LFS and pull separately. The credentials only ever live in environment variables. The step
passes git a one-off credential helper for this command only, and the empty `credential.helper=` entry
first clears any machine helpers (such as Git Credential Manager), so nothing is written to disk and
nothing prompts.

```yaml
      - uses: actions/checkout@v7
        with:
          lfs: false

      - name: Pull LFS objects (toxic-lfs)
        shell: bash
        env:
          LFS_USERNAME: ${{ secrets.LFS_USERNAME }}
          LFS_PASSWORD: ${{ secrets.LFS_PASSWORD }}
          GIT_TERMINAL_PROMPT: "0"
        run: |
          git -c credential.helper= \
              -c credential.helper='!f() { test "$1" = get && printf "username=%s\npassword=%s\n" "$LFS_USERNAME" "$LFS_PASSWORD"; }; f' \
              lfs pull
```

On GitHub Free, org-level secrets aren't available to private repos, so you'd add these two secrets
to each repo. The plan for the org's self-hosted runner avoids that: its Windows account saves the
toxic-lfs login once in its own Credential Manager, and workflows then only need `lfs: false`
followed by a plain `git lfs pull`.

## Day-to-day scripts

| Command | What it does |
|---|---|
| `scripts/usage.sh` | Object count and size for each project (handles pagination) |
| `scripts/delete-project.sh <project>` | **Dry run:** shows what would be deleted |
| `scripts/delete-project.sh <project> --delete` | Deletes only `<project>/`, after you type the name to confirm |
| `scripts/teardown.sh` | Deletes the stack. It keeps the storage and artifacts buckets and prints how to remove them by hand. |

Every script except `new-project.sh` checks your AWS login first (`new-project.sh` doesn't touch AWS).

## Syncing with upstream

On `main`:

```bash
git fetch upstream
git log main..upstream/master      # review what's coming
git merge upstream/master
dotnet test Estranged.Lfs.sln
```

Keep our per-project routing, the 501 locks and our infra/scripts when resolving conflicts. Never
rebase or force-push `main`. Redeploy with `scripts/deploy.sh` afterwards.

## CloudFront (later)

Downloads currently go straight to S3 presigned URLs, so you pay S3 data-transfer-out. To cut that,
put a CloudFront distribution in front of the storage bucket and set `LFS_CLOUDFRONT_DOMAIN` (an
upstream 6.1.0 feature) on the Lambda through a new template parameter.

How it works: upstream only swaps the host name of the presigned S3 URL for the CloudFront domain, so
the request reaching S3 still carries the original S3 signature in its query string. **To verify when
we do this:** the distribution must forward every query string, and it must send S3 the S3 origin's
own `Host` header (not the viewer's), or the signature won't match. Caching gains little, because
every signature is unique. The saving comes from CloudFront's cheaper and partly free data transfer.
Check current AWS pricing, then test uploads and downloads with a real clone before switching repos
over.

## Gotchas

- **The endpoint ends in `/lfs`** (the stage name), and each repo appends `/<project>`.
- **Deleting the stack keeps the storage bucket** (`Retain`), and a redeploy will fail while it
  exists. Empty and delete it by hand only when you mean to (see `teardown.sh`'s output).
- **Lambda code only updates when `S3Key` changes.** `deploy.sh` uses a unique key per build.
- **API changes:** if you edit `RestApi.Body` in the template, rename `RestDeployment` so a new
  deployment is created.
- **Locks:** git-lfs (2.13 through 3.8.1, checked in its source) treats **404 or 501** from
  `locks/verify` as "no locking API". It then silently sets `lfs.<url>.locksverify=false` in that
  repo's local config. We return 501 to be explicit, and `.lfsconfig` sets `locksverify = false`
  anyway.
- **No `s3:ListBucket` means S3 returns 403 instead of 404** for missing objects, and that status
  goes straight to clients.
- **"Error getting Basic credentials" in the Lambda logs is normal.** git-lfs sends its first request
  without credentials and retries after the 401, and the auth filter logs that at error level. Look
  for exceptions or timeouts instead.
- **Zip packaging:** Windows PowerShell 5.1 `Compress-Archive` can write backslash paths that break
  on Linux. Use `deploy.sh` (`dotnet lambda package`). Upstream's `PublishLambda.ps1` isn't used.
- **Git Bash:** there's no `bc` (use `awk`), and AWS CLI text output ends in `\r\n` (strip it with
  `tr -d '\r'`). Set `MSYS_NO_PATHCONV=1` for AWS arguments that start with `/`. `cmdkey /list`
  output isn't reliably searchable from bash, so use `cmd //c "cmdkey /list | findstr ..."`.
- **Line endings:** `.gitattributes` pins `*.sh`/`*.yaml`/`*.yml` to LF. Scripts with CRLF break in
  Git Bash.
