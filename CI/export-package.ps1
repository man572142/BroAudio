# Exports BroAudio<version>.unitypackage from this checkout with the editor in ProjectSettings/ProjectVersion.txt.
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [string]$OutputDir = 'D:\UnityProjects\BroPackages',
    [string]$HubEditors = 'C:\Program Files\Unity\Hub\Editor',
    [string]$LogDir = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..')).Path 'release-logs')
)
. (Join-Path $PSScriptRoot 'common.ps1')
# Jenkins passes empty strings on a job's first run, before it has read the Jenkinsfile's parameters.
if (-not $OutputDir) { $OutputDir = 'D:\UnityProjects\BroPackages' }
if (-not $HubEditors) { $HubEditors = 'C:\Program Files\Unity\Hub\Editor' }

$version = Get-BroVersion $RepoRoot
$editor = ((Get-Content (Join-Path $RepoRoot 'ProjectSettings\ProjectVersion.txt') | Select-String '^m_EditorVersion:\s*(\S+)').Matches[0].Groups[1].Value)
$unity = Get-UnityExe $HubEditors $editor
if (-not (Test-Path $unity)) { throw "Editor $editor (from ProjectVersion.txt) is not installed at $unity" }

$package = Join-Path $OutputDir "BroAudio$version.unitypackage"
# Always export fresh: an earlier package of this version is replaced. Delete it first so a failed export can't
# leave the old file behind looking like this run's output.
if (Test-Path $package) { Write-Host "Replacing existing $package"; Remove-Item -Force $package }

New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
$log = Join-Path $LogDir 'export.log'
$code = Invoke-Tool $unity @('-batchmode', '-nographics', '-quit', '-projectPath', $RepoRoot, '-logFile', $log,
    '-executeMethod', 'Ami.BroAudio.Editor.DevTool.PackageExporter.ExportBatch', '-broPackageOutputDir', $OutputDir) 90

if ($code -ne 0 -or -not (Test-Path $package)) {
    Write-Host (Get-LogHighlights $log)
    throw "Export failed (exit $code). Log: $log"
}
Write-Host "Exported $package with $editor"
