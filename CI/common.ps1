# Shared helpers for the release pipeline scripts. Windows PowerShell 5.1 compatible.
$ErrorActionPreference = 'Stop'

function Get-BroVersion([string]$RepoRoot) {
    $json = Get-Content -Raw -Path (Join-Path $RepoRoot 'Assets\BroAudio\package.json') | ConvertFrom-Json
    return [string]$json.version
}

function Quote-Arg([string]$a) {
    if ($a -match '[\s"]') { return '"' + ($a -replace '"', '\"') + '"' }
    return $a
}

# Runs an executable with a timeout and returns its exit code (-1 on timeout, after killing it).
function Invoke-Tool([string]$Exe, [string[]]$Arguments, [int]$TimeoutMinutes = 60) {
    $argLine = ($Arguments | ForEach-Object { Quote-Arg $_ }) -join ' '
    Write-Host ">> $Exe $argLine"
    $p = Start-Process -FilePath $Exe -ArgumentList $argLine -PassThru -NoNewWindow
    $null = $p.Handle # caches the handle so ExitCode is readable after exit
    if (-not $p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        Write-Host "!! Timed out after $TimeoutMinutes min, killing $($p.Id)"
        try { $p.Kill() } catch { }
        return -1
    }
    return $p.ExitCode
}

function Get-UnityExe([string]$HubEditors, [string]$Version) {
    return Join-Path $HubEditors "$Version\Editor\Unity.exe"
}

# Lines worth showing when a Unity step fails: compiler errors, exceptions, and our checkers' FAIL/RESULT lines.
function Get-LogHighlights([string]$LogFile, [int]$Max = 25) {
    if (-not (Test-Path $LogFile)) { return "(no log at $LogFile)" }
    $hits = Select-String -Path $LogFile -Pattern 'error CS\d+', 'Exception:', '\[BroReleaseCheck\]', '\[BroSmokeTest\]', 'Scripts have compiler errors', 'executeMethod class', 'Aborting batchmode' |
        Select-Object -First $Max | ForEach-Object { $_.Line.Trim() }
    if (-not $hits) { return "(nothing matched; see $LogFile)" }
    return ($hits -join "`n")
}
