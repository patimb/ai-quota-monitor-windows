param(
    [switch]$StatusLine,
    [string]$Workspace = (Join-Path $env:LOCALAPPDATA 'AI Quota Monitor\Antigravity CLI')
)

$ErrorActionPreference = 'Stop'
$dataFolder = Join-Path $env:LOCALAPPDATA 'AI Quota Monitor'

if ($StatusLine) {
    $data = [Console]::In.ReadToEnd() | ConvertFrom-Json
    if ($data.product -ne 'antigravity') { return }

    $quota = @{}
    foreach ($id in 'gemini-5h', 'gemini-weekly') {
        $bucket = $data.quota.$id
        $fraction = $bucket.remaining_fraction
        if (($fraction -is [ValueType]) -and ($fraction -isnot [bool]) -and $fraction -ge 0 -and $fraction -le 1 -and $bucket.disabled -ne $true) {
            $entry = @{ remaining_fraction = $fraction }
            if ($bucket.reset_time -is [datetime]) {
                $entry.reset_time = $bucket.reset_time.ToString('o')
            } elseif ($bucket.reset_time -is [string]) {
                $entry.reset_time = $bucket.reset_time
            }
            if ($bucket.reset_in_seconds -is [ValueType] -and $bucket.reset_in_seconds -isnot [bool]) {
                $entry.reset_in_seconds = $bucket.reset_in_seconds
            }
            $quota[$id] = $entry
        }
    }

    New-Item -ItemType Directory -Path $dataFolder -Force | Out-Null
    $snapshot = Join-Path $dataFolder 'antigravity-quota.json'
    $temporary = "$snapshot.$PID.tmp"
    try {
        $report = @{ capturedAt = (Get-Date -Format o); quota = $quota }
        if ($data.model.display_name -is [string]) {
            $report.model = @{ display_name = $data.model.display_name }
            if ($data.model.effort -is [string]) { $report.model.effort = $data.model.effort }
        }
        $report |
            ConvertTo-Json -Depth 4 -Compress |
            Set-Content -LiteralPath $temporary -Encoding UTF8
        Move-Item -LiteralPath $temporary -Destination $snapshot -Force
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
    }
    return
}

$agy = Get-Command agy.exe -CommandType Application -ErrorAction SilentlyContinue
$executable = if ($agy) { $agy.Source } else { Join-Path $env:LOCALAPPDATA 'agy\bin\agy.exe' }
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'Install the official Antigravity CLI before starting the quota feed.'
}

New-Item -ItemType Directory -Path $Workspace -Force | Out-Null
$exportName = "ai-quota-monitor-export-$PID.ps1"
$exportPath = Join-Path (Resolve-Path -LiteralPath $Workspace).Path $exportName
$command = "powershell.exe -NoProfile -NonInteractive -File .\$exportName -StatusLine"
$settingsPath = Join-Path $env:TEMP "ai-quota-monitor-agy-$PID.json"
@{ statusLine = @{ type = 'command'; command = $command; stack_with_default = $true } } |
    ConvertTo-Json -Depth 4 -Compress |
    Set-Content -LiteralPath $settingsPath -Encoding ASCII
Push-Location -LiteralPath $Workspace
try {
    Copy-Item -LiteralPath $PSCommandPath -Destination $exportPath
    & $executable --settings $settingsPath
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $exportPath) { Remove-Item -LiteralPath $exportPath }
    Remove-Item -LiteralPath $settingsPath
}
