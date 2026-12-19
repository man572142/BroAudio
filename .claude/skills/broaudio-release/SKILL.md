---
name: broaudio-release
description: Cut a BroAudio release - bump the version, run the Jenkins release check (export, clean import, upgrade, build, smoke on every installed Unity), draft the GitHub release notes and Discord announcement, and hand over the Asset Store checklist. Use when the maintainer says "release", "ship 3.x.y", "bump the version" or asks for release notes or a Discord post.
---

# Release BroAudio

The pipeline itself lives in `CI/` (read `CI/README.md` once). This skill drives it and writes the words around it.
Work on `DEV_Unity6`. Stop and report at the first failure; never skip a failing step to keep going.

## 1. Pick and bump the version

1. Latest release: `gh api repos/man572142/BroAudio/releases/latest --jq .tag_name` (tags are plain `X.Y.Z`).
2. Propose the next version from what changed since that tag (step 4's sources): a new public API or feature is a
   minor bump, fixes only is a patch. Confirm the number with the maintainer before writing it.
3. Bump both, in one commit, and nothing else:
   - `Assets/BroAudio/package.json` `"version"`
   - `Assets/BroAudio/Editor/Utility/BroVersion.cs` `CodeBaseVersion`

   `python3 .github/scripts/check_version_consistency.py` must pass. Any `BroUpdater` step gated on a version
   (`currentVersion < new Version(...)`) for this release must name the version being released.
4. Commit `bump version to X.Y.Z` and push `DEV_Unity6` (or a branch + PR if the maintainer prefers). The GitHub
   `Tests` workflow then runs on it; its result is needed before step 5.

## 2. Run the Jenkins release check

Jenkins runs on the maintainer's Windows laptop (job `BroAudio-Release`, http://localhost:8080). It exports
`D:\UnityProjects\BroPackages\BroAudioX.Y.Z.unitypackage`, then per installed editor runs clean-import, upgrade
(from `BroAudio3.1.0.unitypackage`), build and smoke.

- **On the laptop** (local session, or Remote Control): trigger it with the token kept in the user's environment,
  never in the repo or in chat:
  `curl.exe -X POST -u "$env:JENKINS_USER:$env:JENKINS_API_TOKEN" "http://localhost:8080/job/BroAudio-Release/buildWithParameters"`
  then poll `http://localhost:8080/job/BroAudio-Release/lastBuild/api/json?tree=building,result,number` every few
  minutes (a full run takes one to two hours).
- **From a cloud session** (localhost is unreachable): ask the maintainer to click **Build with Parameters**, or
  start a Remote Control session on the laptop to run the commands above.
- If no token is set up yet, point to `CI/README.md` "Running it".

Read the result from `.../lastBuild/testReport/api/json` or `release-check-results.xml` in the Jenkins workspace.
Report a table of editor x check. For any failure, quote the failure message (it carries the log highlights) and
name the log under `release-logs/<editor>/`. Do not continue to step 3 on a failure unless the maintainer says so.

## 3. Merge to main

Only after the maintainer confirms. `main` is never pushed to directly. Merging goes through the
`merge-dev-to-main.yml` workflow (source `DEV_Unity6`; its default target is `pre-merge`, so ask which target the
maintainer wants before dispatching it), which strips the dev-only paths (`CI/`, tests, `.claude`, ...). The tag and
release are created in step 4, after the merge has landed on `main`.

## 4. Draft the release notes

Sources, in order of trust:
1. `Docs/Tests/FIXED_ISSUES.md` entries added since the last tag (`git diff <lastTag>..origin/DEV_Unity6 -- Docs/Tests/FIXED_ISSUES.md`).
2. `git log --no-merges <lastTag>..origin/DEV_Unity6` (fetch both first). Skip test-only, CI, docs-for-agents and
   refactor commits that change nothing a user sees.

Match the house style of the previous releases (read the last two with
`gh api repos/man572142/BroAudio/releases?per_page=2 --jq '.[].body'`):

```markdown
# Ver. X.Y.Z

### New Features

- Feature name: what the user can now do, in one sentence.

### Fixes

- `API()` or window name: what was wrong, from the user's side, and that it now works. One line each.
```

- Write for game developers using the package: name the public API or window, not internal classes.
- Keep the "Upgrading from v2.x.x to v3.x.x" section from the previous release at the end while 3.x is current.
- Omit an empty section.

Create it as a **draft** release so nothing is published without the maintainer:
`gh api repos/man572142/BroAudio/releases -f tag_name=X.Y.Z -f target_commitish=main -f name="BroAudio X.Y.Z" -F draft=true -f body=@notes.md`
(only once the merge to `main` has landed, so the tag points at the released tree). Give the maintainer the link.

## 5. Draft the Discord announcement

Paste-ready text in the reply (never posted by this skill). Short, friendly, under ~1200 characters:

```
🎉 **BroAudio X.Y.Z is out!**

✨ **New**
• one line per headline feature

🛠️ **Fixes**
• the 3-5 fixes users are most likely to have hit

📦 Asset Store: https://assetstore.unity.com/packages/tools/audio/bro-audio-257362
📝 Full notes: <GitHub release URL>
```

The Asset Store link is the one in `README.md`; don't invent other links.

## 6. Hand over the Asset Store upload (manual)

End with this checklist for the maintainer:

- [ ] Package: `D:\UnityProjects\BroPackages\BroAudioX.Y.Z.unitypackage` (from the Jenkins run, all checks green)
- [ ] Publisher Portal > BroAudio > create a new draft version and upload the package
- [ ] Version `X.Y.Z`, release notes = the GitHub notes (plain text)
- [ ] Submit for review; publish the GitHub draft release and post the Discord text once it's approved
