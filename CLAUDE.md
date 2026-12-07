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
8. Admin-only Windows steps: give Matt the exact commands to run in an admin PowerShell 7 (`pwsh`).
   Use Windows PowerShell 5.1 only if something truly requires it, and say why.

## Syncing upstream

On `main`: run `git fetch upstream`, review the incoming commits with `git log main..upstream/master`,
then `git merge upstream/master`. Resolve conflicts while keeping our per-project routing, the 501 lock
responses and our template/script changes. Run `dotnet test`, and show Matt the result before any push
or redeploy. **Never rebase or force-push `main`.**

## Where things live

- `src/Estranged.Lfs.Data/LfsProject.cs`: project-name and OID validation, plus `ObjectKey(project, oid)`,
  which returns `<project>/<oid>`.
- `src/Estranged.Lfs.Data/ObjectManager.cs` and `IObjectManager.cs`: these methods take `project`. The
  manager passes `<project>/<oid>` as the key to `IBlobAdapter`, so **neither adapter changed** (the S3
  adapter still prepends its fixed `KeyPrefix`, which is unset). An invalid OID gets a per-object 422
  error.
- `src/Estranged.Lfs.Api/Controllers/`: `ObjectsController` is routed at `{project}/objects`.
  `LocksController` is routed at `{project}/locks` (`GET`, `POST`, `POST verify`, `POST {id}/unlock`) and
  every route returns 501.
- `src/Estranged.Lfs.Api/Filters/ValidateProjectAttribute.cs`: answers 400 for a bad `{project}`. It runs
  after the global `BasicAuthFilter`, so unauthenticated callers get 401. A missing project matches no
  route, so it gets 404.
- `hosting/Estranged.Lfs.Hosting.Lambda`: upstream host, unchanged. `Startup.cs` doesn't set `KeyPrefix`.
- `tests/Estranged.Lfs.Tests/Api/RoutingTests.cs` (an in-memory TestServer) and `Data/*Tests.cs`.
- `infra/toxic-lfs.yaml`: the CloudFormation template (based on upstream's 6.1.0 `git-lfs.yaml`).
- `scripts/lib.sh` (shared helpers), plus `deploy.sh`, `new-project.sh`, `usage.sh`, `delete-project.sh`
  and `teardown.sh`.
- `.config/dotnet-tools.json`: pins Amazon.Lambda.Tools 7.0.0. `.gitattributes` pins `*.sh`/`*.yaml`/`*.yml`
  to LF.
- `README.md`: the user-facing docs: deploy, password setup, the new-project checklist, the CI snippet
  and the gotchas.

## Editing upstream files

Upstream stores some files with CRLF line endings and a BOM. Edit them in place (minimal edits). Never
rewrite a whole upstream file with Write, because the line-ending change makes every line differ and
breaks merges. There's deliberately no `* text=auto` in `.gitattributes`, for the same reason. Keep
toxic-lfs changes marked with a `// toxic-lfs:` comment where that helps future merges.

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
- Locks: git-lfs 2.13–3.8.1 (`locking/locks.go`) treats **404 or 501** from `locks/verify` as "no
  locking API" and silently writes `lfs.<url>.locksverify=false` to the repo's local config. The
  brief's claim that only 501 works was wrong for these versions. We return 501 anyway, to be explicit.
  Never mark files `lockable` (git-lfs makes them read-only, and Blender/Unreal can't save them).
- AWS CLI text output on Windows ends in `\r\n`. Scripts strip it (`awsr` in `scripts/lib.sh`).
- Escaped-backslash patterns (`grep '\\'`, `[[ $x == *\\* ]]`) proved unreliable in Git Bash and can
  silently never match. To test for a backslash, compare against a variable: `bs='\'; [[ $x == *"$bs"* ]]`.
- .NET regex `$` matches before a trailing `\n`, so anchor validation regexes with `\A`…`\z`.
- The storage bucket is `Retain`, so after `teardown.sh` a redeploy fails until the bucket is removed by
  hand. A Deployment is a snapshot: rename `RestDeployment` if `RestApi.Body` changes.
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
- git-lfs sends its first request in each process without credentials and retries after the 401.
  Upstream's `BasicAuthFilter` logs that as `[Error] ... Error getting Basic credentials` (twice per
  request), so one or two of these per push or pull is normal. A wrong password logs
  `Error from DictionaryAuthenticator`. Real faults show up as exceptions or timeouts.
- In Git Bash, `sort` uses the locale (`assets/` sorts before `Content/`). Use `LC_ALL=C sort` when
  comparing against a fixed list.

## Status

- Phase 1 (inventory) and Phase 2 (teardown of the old LFS server): **done** on 2026-12-06. The old
  stack, buckets, log group, the old endpoint's credential, its git config entries and the old
  repo-level Actions runner are all removed. Its config backups were deleted after Phase 4.
  Archived local repos still point at the dead endpoint, on purpose.
- Repo transferred to `Odd-Acre-Studios` on 2026-12-06.
- Phase 3: **done** on 2026-12-06. Stack `toxic-lfs` was deployed from commit `87067b0`
  (`CREATE_COMPLETE`). Get the base URL from the stack output `LfsBaseUrl`; the API ID stays out of
  this public repo. Verified: role has only the two inline policies, buckets block public access and use
  SSE-S3, log group retention is 14 days, and calls without credentials get 401 (missing project: 404).
  Amazon.Lambda.Tools was removed from the NuGet cache afterwards.
- Matt doesn't want leftover tooling: after a deploy, propose removing Amazon.Lambda.Tools from the
  NuGet cache (`~/.nuget/packages/amazon.lambda.tools`). `deploy.sh` deletes its local `build/` zip
  itself, and runs `dotnet tool restore` again next time, so removal is safe.
- The LFS username is `toxic`. Matt keeps the password in his password manager and always types it
  himself.
- Phase 3b (machine tooling): **done** on 2026-12-06. Matt ran a temporary PowerShell script outside
  Claude Code, because the Git installer replaces bash.exe. The script has since been deleted.
  `winget upgrade Git.Git` took git 2.55.0 to 2.56.1.windows.2, git-lfs 3.7.1 to 3.8.1 (fixes
  CVE-2026-105803) and Git Credential Manager 2.8.0 to 3.1.0 (marked pre-release upstream). The
  installer's only system gitconfig change was `http.sslcainfo`, which moved from `mingw64` to `ucrt64`.
  `git lfs install` was run again. The `toxic` login was saved by a silent prompt, and its Credential
  Manager entry is `git:https://<api-id>.execute-api.us-east-1.amazonaws.com`, the only `execute-api`
  entry. GCM also added `credential.https://<api-id>...provider=generic` to the global gitconfig, which
  is expected. Verified: `credential.helper=manager` at system and global level, no `useHttpPath` for
  this host, no global `lfs.url`. Its log and backups were deleted after Phase 4.
- Phase 4 (end-to-end test): **done** on 2026-12-06, and every check passed. Matt ran a reviewed test
  script, which made the commits in throwaway repos, and Claude did the read-only checks. Results: a
  168 MB push went straight to S3 at about 39 MB/s with no credential prompt and no lock warnings. All
  objects landed under their project prefix. The SHA-256 of every file matched after
  `GIT_LFS_SKIP_SMUDGE=1` clone + `git lfs pull`. Wrong password got 401, no project 404, `Bad_Name`
  400, and `locks/verify` 501. `usage.sh` showed the two projects separately, and `delete-project.sh`
  removed only its own prefix. The Lambda logs showed no faults. After cleanup the bucket was empty
  again, and the scratch test folder was deleted.
- toxic-lfs is ready for game repos (see README "Starting a new game project").
- No CI for `main`, by decision (2026-12-06). Matt makes changes by hand with a local `dotnet test`,
  and upstream's `.github/workflows/dotnet-core.yml` only runs on `master`. If outside PRs ever arrive,
  add a separate small workflow file rather than editing upstream's.
- The org's self-hosted runner for UE/Unity/Godot builds now lives in its own private repo,
  `Odd-Acre-Studios/build-runner` (local `E:/code/build-runner`), with its setup notes, gotchas and selftest.
  Its account saves the toxic-lfs login in its own Credential Manager, and its selftest pulls an LFS fixture
  from the toxic-lfs project `build-runner`. Phases R1–R5 were done on 2026-12-07, with the selftest passing.

## End-to-end test (Phase 4; re-run after a redeploy or an upstream merge)

Work in `E:/code/scratch/toxic-lfs-test`, with no GitHub involved: use a **local bare repo** as
`origin`, so git data goes to the bare repo and LFS data goes to toxic-lfs. Matt makes every commit,
even in throwaway repos. So write the steps that need commits or pushes (1–4, 6–8) as a script that Matt
reviews and runs. The script writes PASS/FAIL lines to a results file and everything to a log. Claude
then does the read-only checks (5, 8's `usage.sh`, 10) and writes a marker file. After that, Matt runs
a second, reviewed cleanup script (9, 11), which refuses to start without the marker. Never print the
password. If something fails, show the evidence and a proposed fix before changing anything.

1. Set up project `lfs-selftest` with the files from `scripts/new-project.sh lfs-selftest --url
   <LfsBaseUrl> --out <dir>`. Commit `.gitattributes` first.
2. Add test files: a 1 KB binary, a 10 MB random `.uasset`, a ~150 MB random `.pak`, a `.png` with a
   space in its name, and a `.json` file that must stay **out** of LFS.
3. Before pushing, check that `git lfs ls-files` lists exactly the binaries, that `git show HEAD:<path>`
   returns a pointer for an LFS file, and that the `.json` isn't in LFS.
4. Push. It must **not** ask for credentials (the saved login covers it), and there must be no lock
   warnings.
5. In S3, every object must be under `lfs-selftest/`, with nothing at the bucket root.
6. Clone from the bare repo into a second folder with `GIT_LFS_SKIP_SMUDGE=1`, run `git lfs pull`, and
   check that every file's SHA-256 matches the original.
7. Negative tests: a wrong password gets 401, a URL without a project segment is rejected, and a bad
   project name (`Bad_Name`) is rejected. Also check that `/<project>/locks/verify` with valid
   credentials returns 501, without printing the password: use the credential helper, never echo it.
8. Repeat steps 1–4 briefly as `lfs-selftest-b`, then check that `scripts/usage.sh` shows both projects
   separately.
9. Run `scripts/delete-project.sh lfs-selftest-b` as a dry run, then with `--delete`. Confirm that only
   that prefix is gone.
10. Check the Lambda's CloudWatch logs (`/aws/lambda/toxic-lfs`; use `MSYS_NO_PATHCONV=1`) for errors
    during the whole run.
11. Clean up: delete both test prefixes and the scratch folder. Keep the password saved in Credential
    Manager.
