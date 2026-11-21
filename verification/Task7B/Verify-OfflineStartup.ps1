$ErrorActionPreference = 'Stop'
$workspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$results = @()
foreach ($entry in @(
    @{ App = 'CitizenPortal'; Port = 18128; Connection = 'CitizenConnection' },
    @{ App = 'MunicipalityDesk'; Port = 18129; Connection = 'MunicipalityConnection' }
)) {
    $info = [System.Diagnostics.ProcessStartInfo]::new()
    $info.FileName = (Get-Command dotnet).Source
    $info.WorkingDirectory = Join-Path $workspace ("Baladi." + $entry.App)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.ArgumentList.Add((Join-Path $info.WorkingDirectory ("bin/Debug/net8.0/Baladi." + $entry.App + ".dll")))
    $info.ArgumentList.Add('--urls')
    $info.ArgumentList.Add("http://127.0.0.1:" + $entry.Port)
    # Use synthetic, unreachable infrastructure; never read or print local credentials.
    $info.Environment['ASPNETCORE_ENVIRONMENT'] = 'Production'
    $info.Environment['RabbitMq__HostName'] = '127.0.0.1'
    $info.Environment['RabbitMq__Port'] = '1'
    $info.Environment['RabbitMq__UserName'] = 'offline-verification'
    $info.Environment['RabbitMq__Password'] = 'synthetic-unused'
    $info.Environment[("ConnectionStrings__" + $entry.Connection)] =
        'Server=tcp:127.0.0.1,1;Database=unused;Integrated Security=true;Connect Timeout=1;Encrypt=false'
    $info.Environment['Logging__LogLevel__Default'] = 'Information'
    $info.Environment['Logging__EventLog__LogLevel__Default'] = 'None'
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    try {
        $ready = $false
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        while ([DateTime]::UtcNow -lt $deadline -and -not $process.HasExited) {
            try {
                $response = Invoke-WebRequest ("http://127.0.0.1:" + $entry.Port + "/") -TimeoutSec 2
                if ($response.StatusCode -eq 200) { $ready = $true; break }
            } catch { Start-Sleep -Milliseconds 200 }
        }
        if (-not $ready) { throw ($entry.App + ' failed offline startup') }
        $results += [pscustomobject]@{ Application = $entry.App; BrokerReachable = $false; HomeStatus = 200 }
        Write-Host ("PASS: " + $entry.App + ' returned HTTP 200 with RabbitMQ unavailable')
    } finally {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
        $process.WaitForExit()
        ($stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()) |
            Set-Content (Join-Path $PSScriptRoot ($entry.App + '-offline-startup.log'))
        $process.Dispose()
    }
}
$results | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot 'offline-startup-results.json')
Write-Host 'All started web processes stopped. No databases or RabbitMQ queues modified.'
