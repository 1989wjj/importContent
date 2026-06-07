param(
    [int]$ApiPort = 5000,
    [int]$DashboardPort = 5001,
    [switch]$SkipKafka,
    [switch]$ValidateOnly
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$runDir = Join-Path $root ".tmp\run"
$apiProject = Join-Path $root "src\ContentImport.Api\ContentImport.Api.csproj"
$receiverProject = Join-Path $root "src\ContentImport.ReceiverDashboard\ContentImport.ReceiverDashboard.csproj"

function Resolve-Executable {
    param(
        [string]$Name,
        [string[]]$Candidates = @()
    )

    $command = Get-Command $Name -ErrorAction SilentlyContinue

    if ($command) {
        return $command.Source
    }

    foreach ($candidate in $Candidates) {
        if (Test-Path $candidate) {
            return $candidate
        }
    }

    return $null
}

function Wait-Http {
    param(
        [string]$Url,
        [int]$TimeoutSeconds = 60
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)

    while ((Get-Date) -lt $deadline) {
        try {
            Invoke-RestMethod $Url -TimeoutSec 2 | Out-Null
            return
        }
        catch {
            Start-Sleep -Milliseconds 500
        }
    }

    throw "Timed out waiting for $Url"
}

function Wait-Tcp {
    param(
        [string]$HostName,
        [int]$Port,
        [int]$TimeoutSeconds = 120
    )

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)

    while ((Get-Date) -lt $deadline) {
        $client = [System.Net.Sockets.TcpClient]::new()

        try {
            $connect = $client.BeginConnect($HostName, $Port, $null, $null)

            if ($connect.AsyncWaitHandle.WaitOne(1000)) {
                $client.EndConnect($connect)
                return
            }
        }
        catch {
        }
        finally {
            $client.Dispose()
        }

        Start-Sleep -Seconds 1
    }

    throw "Timed out waiting for $HostName`:$Port"
}

function Start-DotNetService {
    param(
        [string]$Name,
        [string]$Project,
        [int]$Port,
        [hashtable]$Environment = @{}
    )

    $stdout = Join-Path $runDir "$Name.out.log"
    $stderr = Join-Path $runDir "$Name.err.log"
    $pidFile = Join-Path $runDir "$Name.pid"
    $envAssignments = @(
        "[Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Development', 'Process')"
    )

    foreach ($entry in $Environment.GetEnumerator()) {
        $key = [string]$entry.Key
        $value = ([string]$entry.Value).Replace("'", "''")
        $envAssignments += "[Environment]::SetEnvironmentVariable('$key', '$value', 'Process')"
    }

    $command = @(
        $envAssignments
        "& `"$dotnet`" run --project `"$Project`" --urls `"http://127.0.0.1:$Port`""
    ) -join "; "

    $process = Start-Process `
        -FilePath "powershell.exe" `
        -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", $command) `
        -WorkingDirectory $root `
        -RedirectStandardOutput $stdout `
        -RedirectStandardError $stderr `
        -WindowStyle Hidden `
        -PassThru

    Set-Content -Path $pidFile -Value $process.Id

    return $process
}

$dotnet = Resolve-Executable "dotnet"
$docker = Resolve-Executable "docker" @(
    "C:\Program Files\Docker\Docker\resources\bin\docker.exe"
)

if (-not $dotnet) {
    throw ".NET SDK was not found on PATH. Install .NET 8 SDK before running this stack."
}

if (-not $SkipKafka -and -not $docker) {
    throw "Docker was not found. Install/start Docker Desktop, then rerun this script. Use -SkipKafka only if you intentionally want the receiver to wait without a broker."
}

if ($ValidateOnly) {
    Write-Host "Prerequisites checked."
    Write-Host "dotnet: $dotnet"
    if ($docker) {
        Write-Host "docker: $docker"
    }
    else {
        Write-Host "docker: <skipped or unavailable>"
    }
    return
}

New-Item -ItemType Directory -Force -Path $runDir | Out-Null

if (-not $SkipKafka) {
    Write-Host "Starting Kafka stack..."
    & $docker compose up -d
    Wait-Tcp "127.0.0.1" 9092 180
    Write-Host "Kafka is reachable on 127.0.0.1:9092"
}
else {
    Write-Host "Skipping Kafka startup. Receiver dashboard will show WaitingForKafka."
}

Write-Host "Starting API on http://127.0.0.1:$ApiPort"
$api = Start-DotNetService `
    -Name "content-import-api" `
    -Project $apiProject `
    -Port $ApiPort `
    -Environment @{
        "Kafka__BootstrapServers" = "127.0.0.1:9092"
    }

Write-Host "Starting receiver dashboard on http://127.0.0.1:$DashboardPort"
$receiver = Start-DotNetService `
    -Name "receiver-dashboard" `
    -Project $receiverProject `
    -Port $DashboardPort `
    -Environment @{
        "Receiver__BootstrapServers" = "127.0.0.1:9092"
    }

Wait-Http "http://127.0.0.1:$ApiPort/health" 90
Wait-Http "http://127.0.0.1:$DashboardPort/health" 90

Write-Host ""
Write-Host "Local stack is running."
Write-Host "API Swagger:        http://127.0.0.1:$ApiPort/swagger"
Write-Host "Receiver dashboard: http://127.0.0.1:$DashboardPort/dashboard"
Write-Host "Kafka UI:           http://127.0.0.1:8081"
Write-Host "Logs:               $runDir"
Write-Host "API PID:            $($api.Id)"
Write-Host "Receiver PID:       $($receiver.Id)"
Write-Host ""
Write-Host "Trigger a demo import:"
Write-Host "curl.exe -X POST http://127.0.0.1:$ApiPort/imports -H `"Content-Type: application/json`" -d `"{\`"sourceSystem\`":\`"legacy-wcms\`",\`"maxDegreeOfParallelism\`":4,\`"failureReportLimit\`":25}`""
Write-Host ""
Write-Host "Stop with: .\scripts\stop-local-stack.ps1"
