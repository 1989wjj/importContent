param(
    [switch]$KeepKafka
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$runDir = Join-Path $root ".tmp\run"

function Stop-RecordedProcess {
    param([string]$Name)

    $pidFile = Join-Path $runDir "$Name.pid"

    if (-not (Test-Path $pidFile)) {
        return
    }

    $processId = Get-Content $pidFile -ErrorAction SilentlyContinue | Select-Object -First 1

    if ($processId) {
        $process = Get-Process -Id $processId -ErrorAction SilentlyContinue

        if ($process) {
            Write-Host "Stopping $Name process $processId"
            Stop-Process -Id $processId -Force
        }
    }

    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

function Resolve-Docker {
    $command = Get-Command docker -ErrorAction SilentlyContinue

    if ($command) {
        return $command.Source
    }

    $candidate = "C:\Program Files\Docker\Docker\resources\bin\docker.exe"

    if (Test-Path $candidate) {
        return $candidate
    }

    return $null
}

Stop-RecordedProcess "content-import-api"
Stop-RecordedProcess "receiver-dashboard"

if (-not $KeepKafka) {
    $docker = Resolve-Docker

    if ($docker) {
        Write-Host "Stopping Kafka stack"
        & $docker compose down
    }
    else {
        Write-Host "Docker was not found; skipping Kafka shutdown."
    }
}

Write-Host "Local stack stopped."
