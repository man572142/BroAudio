# For each installed Unity editor: clean import, upgrade from an older BroAudio, Win64 build, and a smoke run of
# that build. Writes a JUnit report so Jenkins shows one row per editor and check. Windows PowerShell 5.1 compatible.
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [string]$PackageDir = 'D:\UnityProjects\BroPackages',
    [string]$OldPackage = 'BroAudio3.1.0.unitypackage',
    [string]$UnityVersions = '',          # comma-separated; empty = every editor under $HubEditors
    [string]$HubEditors = 'C:\Program Files\Unity\Hub\Editor',
    [string]$WorkRoot = 'D:\UnityProjects\Build\ReleaseCheck',
    [string]$CacheRoot = 'D:\UnityProjects\Build\ReleaseCheckCache', # per-editor shader cache kept between runs
    [string]$LogDir = '',
    [string]$ResultsFile = '',
    [switch]$SkipUpgrade,
    [switch]$SkipSmoke
)
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $PackageDir) { $PackageDir = 'D:\UnityProjects\BroPackages' }
if (-not $OldPackage) { $OldPackage = 'BroAudio3.1.0.unitypackage' }
if (-not $HubEditors) { $HubEditors = 'C:\Program Files\Unity\Hub\Editor' }
if (-not $WorkRoot) { $WorkRoot = 'D:\UnityProjects\Build\ReleaseCheck' }
if (-not $CacheRoot) { $CacheRoot = 'D:\UnityProjects\Build\ReleaseCheckCache' }
if (-not $LogDir) { $LogDir = Join-Path $RepoRoot 'release-logs' }
if (-not $ResultsFile) { $ResultsFile = Join-Path $RepoRoot 'release-check-results.xml' }

$version = Get-BroVersion $RepoRoot
$package = Join-Path $PackageDir "BroAudio$version.unitypackage"
$oldPackagePath = Join-Path $PackageDir $OldPackage
$checksDir = Join-Path $PSScriptRoot 'ReleaseChecks'
if (-not (Test-Path $package)) { throw "No package to check at $package. Run the export first." }
if (-not $SkipUpgrade -and -not (Test-Path $oldPackagePath)) { throw "Old package for the upgrade check not found: $oldPackagePath" }

if ($UnityVersions.Trim()) {
    $editors = $UnityVersions.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ }
} else {
    $editors = Get-ChildItem -Directory $HubEditors | Where-Object { Test-Path (Join-Path $_.FullName 'Editor\Unity.exe') } |
        Select-Object -ExpandProperty Name | Sort-Object
}
Write-Host "BroAudio $version on editors: $($editors -join ', ')"

New-Item -ItemType Directory -Force -Path $LogDir, $WorkRoot | Out-Null
$results = New-Object System.Collections.ArrayList

function Add-Result([string]$Editor, [string]$Name, [string]$Status, [double]$Seconds, [string]$Message = '') {
    [void]$results.Add([pscustomobject]@{ Editor = $Editor; Name = $Name; Status = $Status; Seconds = $Seconds; Message = $Message })
    Write-Host ("[{0}] {1} {2}: {3} ({4:N0}s)" -f $Status.ToUpper(), $Editor, $Name, $Message, $Seconds)
}

# Runs Unity steps in order; the first failing step fails the check and the rest are not run.
function Invoke-Check([string]$Editor, [string]$Name, [object[]]$Steps) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    foreach ($step in $Steps) {
        if ($step.Action) {
            try { & $step.Action; continue }
            catch { Add-Result $Editor $Name 'failed' $sw.Elapsed.TotalSeconds "$($step.Label): $_"; return $false }
        }
        $code = Invoke-Tool $step.Exe $step.Args $step.Timeout
        if ($code -ne 0 -and -not $step.Tolerant) {
            Add-Result $Editor $Name 'failed' $sw.Elapsed.TotalSeconds ("$($step.Label) exited $code`n" + (Get-LogHighlights $step.Log))
            return $false
        }
        if ($code -ne 0) { Write-Host "   $($step.Label) exited $code (tolerated)" }
    }
    Add-Result $Editor $Name 'passed' $sw.Elapsed.TotalSeconds
    return $true
}

function New-Step([string]$Label, [string]$Exe, [string[]]$Arguments, [string]$Log, [int]$Timeout = 45, [switch]$Tolerant) {
    return @{ Label = $Label; Exe = $Exe; Args = $Arguments; Log = $Log; Timeout = $Timeout; Tolerant = [bool]$Tolerant }
}

# The checker scripts go in only after BroAudio is imported: they compile against the new BroAudio API, so in the
# upgrade project they would break the old version's compile.
# A batchmode -createProject is emptier than a Unity Hub template: on Unity 6 it has no uGUI, which BroAudio's
# SoundVolume needs. Add it so the scratch project matches the "new project from Hub" a user starts from.
function Add-UguiStep([string]$Project, [string]$Editor) {
    $manifest = Join-Path $Project 'Packages\manifest.json'
    $ugui = '1.0.0'
    if ($Editor -match '^(\d+)\.' -and [int]$Matches[1] -ge 6000) { $ugui = '2.0.0' }
    return @{ Label = 'add com.unity.ugui'; Action = {
        if (Test-Path $manifest) { $json = Get-Content -Raw $manifest | ConvertFrom-Json }
        else { New-Item -ItemType Directory -Force -Path (Split-Path $manifest) | Out-Null; $json = [pscustomobject]@{ dependencies = [pscustomobject]@{} } }
        if (-not $json.dependencies.'com.unity.ugui') {
            $json.dependencies | Add-Member -NotePropertyName 'com.unity.ugui' -NotePropertyValue $ugui
            [IO.File]::WriteAllText($manifest, ($json | ConvertTo-Json -Depth 20))
        }
    }.GetNewClosure() }
}

# Player builds spend most of their time compiling shaders, and the compiled variants live in the project's
# Library, which a fresh project doesn't have. Only that cache is carried between runs (per editor version), so the
# projects stay clean: nothing of BroAudio's or of the project's own state comes along.
$shaderCacheItems = @('ShaderCache', 'ShaderCache.db')

function Restore-ShaderCacheStep([string]$Project, [string]$Editor) {
    $from = Join-Path $CacheRoot $Editor
    $to = Join-Path $Project 'Library'
    $items = $shaderCacheItems # GetNewClosure() captures only this function's locals, not script-scope variables
    return @{ Label = 'restore shader cache'; Action = {
        if (-not (Test-Path $from)) { Write-Host "   no shader cache yet for this editor"; return }
        New-Item -ItemType Directory -Force -Path $to | Out-Null
        $copied = 0
        foreach ($item in $items) {
            $src = Join-Path $from $item
            if (Test-Path $src) { Copy-Item -Recurse -Force $src $to; $copied++ }
        }
        Write-Host "   restored $copied shader cache item(s) from $from"
    }.GetNewClosure() }
}

function Save-ShaderCache([string]$Project, [string]$Editor) {
    $from = Join-Path $Project 'Library'
    $to = Join-Path $CacheRoot $Editor
    try {
        if (Test-Path $to) { Remove-Item -Recurse -Force $to }
        New-Item -ItemType Directory -Force -Path $to | Out-Null
        foreach ($item in $shaderCacheItems) {
            $src = Join-Path $from $item
            if (Test-Path $src) { Copy-Item -Recurse -Force $src $to }
        }
        Write-Host "   saved shader cache to $to"
    } catch {
        Write-Host "   could not save shader cache: $_"
    }
}

function Copy-ChecksStep([string]$Project) {
    $dest = Join-Path $Project 'Assets\BroReleaseChecks'
    $src = Join-Path $checksDir '*'
    return @{ Label = 'copy checks'; Action = { New-Item -ItemType Directory -Force -Path $dest | Out-Null; Copy-Item -Recurse -Force $src $dest }.GetNewClosure() }
}

foreach ($editor in $editors) {
    $unity = Get-UnityExe $HubEditors $editor
    if (-not (Test-Path $unity)) { Add-Result $editor 'setup' 'failed' 0 "Not installed: $unity"; continue }

    $root = Join-Path $WorkRoot $editor
    $logs = Join-Path $LogDir $editor
    if (Test-Path $root) { Remove-Item -Recurse -Force $root }
    New-Item -ItemType Directory -Force -Path $root, $logs | Out-Null
    $common = @('-batchmode', '-nographics')

    # 1. Clean import: empty project + new package compiles and sets itself up.
    $clean = Join-Path $root 'Clean'
    $cleanOk = Invoke-Check $editor 'clean-import' @(
        (New-Step 'create project' $unity ($common + @('-quit', '-createProject', $clean, '-logFile', "$logs\clean-1-create.log")) "$logs\clean-1-create.log"),
        (Add-UguiStep $clean $editor),
        (Restore-ShaderCacheStep $clean $editor),
        (New-Step 'import package' $unity ($common + @('-quit', '-projectPath', $clean, '-importPackage', $package, '-logFile', "$logs\clean-2-import.log")) "$logs\clean-2-import.log"),
        (Copy-ChecksStep $clean),
        (New-Step 'verify' $unity ($common + @('-projectPath', $clean, '-executeMethod', 'BroReleaseCheck.VerifyImport', '-broExpectedVersion', $version, '-logFile', "$logs\clean-3-verify.log")) "$logs\clean-3-verify.log" 20)
    )

    # 2. Upgrade: old package first, let it initialise, then the new one on top. -ignorecompilererrors does what the
    #    user does by hand when the old version doesn't compile on a newer editor (2.2.2 on Unity 6.6): batchmode
    #    would otherwise abort at startup and never import the new package. The final verify runs without it.
    if (-not $SkipUpgrade) {
        $upgrade = Join-Path $root 'Upgrade'
        Invoke-Check $editor 'upgrade' @(
            (New-Step 'create project' $unity ($common + @('-quit', '-createProject', $upgrade, '-logFile', "$logs\upgrade-1-create.log")) "$logs\upgrade-1-create.log"),
            (Add-UguiStep $upgrade $editor),
            (New-Step "import $OldPackage" $unity ($common + @('-quit', '-projectPath', $upgrade, '-ignorecompilererrors', '-importPackage', $oldPackagePath, '-logFile', "$logs\upgrade-2-import-old.log")) "$logs\upgrade-2-import-old.log" -Tolerant),
            (New-Step 'open with old version' $unity ($common + @('-quit', '-projectPath', $upgrade, '-ignorecompilererrors', '-logFile', "$logs\upgrade-3-open-old.log")) "$logs\upgrade-3-open-old.log" -Tolerant),
            (New-Step 'import new package' $unity ($common + @('-quit', '-projectPath', $upgrade, '-ignorecompilererrors', '-importPackage', $package, '-logFile', "$logs\upgrade-4-import-new.log")) "$logs\upgrade-4-import-new.log"),
            (Copy-ChecksStep $upgrade),
            (New-Step 'verify' $unity ($common + @('-projectPath', $upgrade, '-executeMethod', 'BroReleaseCheck.VerifyUpgrade', '-broExpectedVersion', $version, '-logFile', "$logs\upgrade-5-verify.log")) "$logs\upgrade-5-verify.log" 20)
        ) | Out-Null
    }

    # 3. Build the Demo scene from the clean project, then 4. run it.
    $exe = Join-Path $root 'Build\BroAudio.exe'
    if (-not $cleanOk) {
        Add-Result $editor 'build' 'skipped' 0 'clean-import failed'
        if (-not $SkipSmoke) { Add-Result $editor 'smoke' 'skipped' 0 'clean-import failed' }
        continue
    }
    $buildOk = Invoke-Check $editor 'build' @(
        (New-Step 'build Win64' $unity ($common + @('-quit', '-projectPath', $clean, '-buildTarget', 'Win64', '-executeMethod', 'BroReleaseCheck.BuildPlayer', '-broBuildPath', $exe, '-logFile', "$logs\build.log")) "$logs\build.log" 60)
    )
    if ($buildOk) { Save-ShaderCache $clean $editor }
    if ($SkipSmoke) { continue }
    if (-not $buildOk) { Add-Result $editor 'smoke' 'skipped' 0 'build failed'; continue }
    Invoke-Check $editor 'smoke' @(
        (New-Step 'run player' $exe @('-batchmode', '-nographics', '-broSmokeTest', '-logFile', "$logs\smoke-player.log") "$logs\smoke-player.log" 3)
    ) | Out-Null
}

# JUnit report: one suite per editor.
$xml = New-Object System.Text.StringBuilder
[void]$xml.AppendLine('<?xml version="1.0" encoding="UTF-8"?>')
[void]$xml.AppendLine("<testsuites name=`"BroAudio $version release check`">")
foreach ($group in ($results | Group-Object Editor)) {
    $failed = @($group.Group | Where-Object Status -eq 'failed').Count
    $skipped = @($group.Group | Where-Object Status -eq 'skipped').Count
    [void]$xml.AppendLine("  <testsuite name=`"Unity $($group.Name)`" tests=`"$($group.Count)`" failures=`"$failed`" skipped=`"$skipped`">")
    foreach ($r in $group.Group) {
        $t = '{0:F1}' -f $r.Seconds
        [void]$xml.Append("    <testcase classname=`"Unity $($r.Editor)`" name=`"$($r.Name)`" time=`"$t`">")
        $msg = [Security.SecurityElement]::Escape($r.Message)
        if ($r.Status -eq 'failed') { [void]$xml.Append("<failure message=`"$($r.Name) failed`">$msg</failure>") }
        if ($r.Status -eq 'skipped') { [void]$xml.Append("<skipped message=`"$msg`"/>") }
        [void]$xml.AppendLine('</testcase>')
    }
    [void]$xml.AppendLine('  </testsuite>')
}
[void]$xml.AppendLine('</testsuites>')
[IO.File]::WriteAllText($ResultsFile, $xml.ToString())

Write-Host ''
Write-Host "==== BroAudio $version release check ===="
foreach ($r in $results) { Write-Host ('{0,-14} {1,-13} {2,-8} {3,6:N0}s' -f $r.Editor, $r.Name, $r.Status.ToUpper(), $r.Seconds) }
$failedCount = @($results | Where-Object Status -eq 'failed').Count
if ($failedCount -gt 0) { Write-Host "$failedCount check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
