# Release pipeline

Dev-only tooling. This folder never ships: `PackageExporter` exports only `Assets/BroAudio`, and
`merge-dev-to-main.yml` keeps `CI/` off `main`.

| File | What it does |
|---|---|
| `Jenkinsfile` | Jenkins Pipeline: export, then the release checks on every installed editor. |
| `export-package.ps1` | Runs `PackageExporter.ExportBatch` with the editor in `ProjectSettings/ProjectVersion.txt`. Writes `BroAudio<version>.unitypackage` to `D:\UnityProjects\BroPackages`; replaces an existing package of the same version. |
| `release-check.ps1` | Per editor: clean import, upgrade from `BroAudio3.1.0.unitypackage`, Win64 build of the Demo scene, smoke run of that build. Writes a JUnit report (`release-results/<editor>.xml` under Jenkins) and `release-logs/`. |
| `ReleaseChecks/` | C# copied into each scratch project's `Assets/` after BroAudio is imported: `BroReleaseCheck` (Editor: verify, build) and `BroSmokeTest` (player, inert without `-broSmokeTest`). Must compile on 2020.3. |

## One-time Jenkins setup

1. Jenkins dashboard (usually http://localhost:8080) > **New Item** > name `BroAudio-Release` (no spaces: Unity and
   PowerShell are happier with a space-free workspace path) > **Pipeline**.
2. **Pipeline** section: *Pipeline script from SCM* > Git > `https://github.com/man572142/BroAudio.git`,
   branch `*/DEV_Unity6`, script path `CI/Jenkinsfile`. No credentials needed (public repo).
3. Save, then **Build Now** once. The first run only registers the parameters (Jenkins reads them from the
   Jenkinsfile) and may fail or skip; from the second run on use **Build with Parameters**.

The first export run imports the whole project into the Jenkins workspace's `Library/`, so it is slow once; later
runs reuse it. Scratch projects go under `D:\UnityProjects\Build\ReleaseCheck\<editor>\` and are recreated each run.
Only the shader cache survives between runs: after a successful build, `Library\ShaderCache` is saved to
`D:\UnityProjects\Build\ReleaseCheckCache\<editor>\` and copied into the next run's fresh Clean project, because
compiling shaders is most of a player build's time. Delete that folder to force a cold build.

## Running it

**Build with Parameters**, defaults check every editor under `C:\Program Files\Unity\Hub\Editor`. Each editor
is its own stage, so the build's **Stages** / **Pipeline Overview** page shows which one is running or failed. The job page's
**Tests** tab shows one row per editor and check (clean-import, upgrade, build, smoke); each Unity log is under
**Build Artifacts > release-logs/<editor>/**. A failure in one editor does not stop the others.

Useful parameters: `UNITY_VERSIONS` to check a subset, `SKIP_EXPORT` to re-check the package already in
`BroPackages` without exporting again (an export always replaces the package of the same version), `SKIP_SMOKE` to stop after the builds.

To trigger it from a script (the `broaudio-release` skill does this), create an API token under your Jenkins user >
**Security** and keep it on this machine only (e.g. user environment variables `JENKINS_USER`, `JENKINS_API_TOKEN`):

```powershell
curl.exe -X POST -u "$env:JENKINS_USER:$env:JENKINS_API_TOKEN" "http://localhost:8080/job/BroAudio-Release/buildWithParameters?UNITY_VERSIONS="
```

## Running without Jenkins

```powershell
.\CI\export-package.ps1
.\CI\release-check.ps1 -UnityVersions 6000.6.11f1
```

## Things to watch on the first real run

- **Upgrade dialog in batchmode.** Upgrading from 2.x shows "Existing BroAudio Sound IDs must be upgraded"
  (`BroUpdater`). In batchmode Unity answers dialogs itself; the upgrade check's SoundSource test fails if that
  answer skipped the SoundID upgrade.
- **Smoke run under the Jenkins service.** Jenkins runs as SYSTEM with no desktop, so the player runs with
  `-batchmode -nographics`. If the player gets no audio device there, see `smoke-player.log`; the fallback is running
  the Jenkins service as your own user.
- **Old package on new editors.** 2.2.2 doesn't compile on Unity 6.6. The upgrade steps run with
  `-ignorecompilererrors` (what you'd do by hand: ignore the errors, import the new version); only the final
  verify, which runs without it, decides the result.
- **User data in batchmode.** BroAudio generates its settings and runs `BroUpdater` asynchronously after an
  import, which a `-quit` run exits before. The verify step calls `BroUserDataGenerator.CheckAndGenerateUserData()`
  itself, the same entry point the import uses.
