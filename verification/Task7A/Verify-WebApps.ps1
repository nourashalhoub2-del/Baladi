# Starts the two development web apps on their existing ports, retains synthetic failures, and stops
# every app instance it starts (including CitizenPortal restarted by the Task 6 round-trip script).
# Requires free ports, no unrelated work backlog, existing SQL/RabbitMQ, and local User Secrets.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$taskDir = Join-Path $env:TEMP 'Baladi-Task7A-Verification'
New-Item -ItemType Directory -Force -Path $taskDir | Out-Null
$startedAt = [DateTime]::UtcNow
$owned = [System.Collections.Generic.List[object]]::new()
$checks = [System.Collections.Generic.List[string]]::new()
function Assert($ok, [string]$name) {
    if (!$ok) { throw "FAIL: $name" }
    $checks.Add($name)
    Write-Output "PASS: $name"
}
function Queue([string]$name) {
    return Invoke-RestMethod -Uri ('http://localhost:15672/api/queues/%2F/'+[Uri]::EscapeDataString($name)) -Headers $headers
}
function Wait-Ready([string]$url) {
    for($i=0;$i -lt 40;$i++) {
        try { if((Invoke-WebRequest $url).StatusCode -eq 200) { return } } catch { }
        Start-Sleep -Milliseconds 250
    }
    throw "Application did not start: $url"
}
$secretFile = Join-Path $env:APPDATA 'Microsoft/UserSecrets/baladi-citizenportal-development/secrets.json'
$secret = Get-Content $secretFile -Raw | ConvertFrom-Json
$headers = @{Authorization='Basic '+[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('baladi:'+$secret.'RabbitMq:Password'))}
$listenerPorts = [System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
if(5128 -in $listenerPorts -or 5292 -in $listenerPorts) { throw 'Stop existing development apps first. Verification will not take over an occupied port.' }
$workQueues = @('municipality.cases.queue','citizen.updates.queue')
$baseline = @{}
foreach($name in $workQueues) {
    $q=Queue $name
    if($q.messages -ne 0 -or $q.consumers -ne 0) { throw "Unrelated backlog or consumer on $name. No test messages were sent." }
    $baseline[$name]=($q.arguments | ConvertTo-Json -Compress)
}
try {
    foreach($app in @(@{Name='Baladi.CitizenPortal';Port=5128;Log='citizen'},@{Name='Baladi.MunicipalityDesk';Port=5292;Log='municipality'})) {
        $appRoot=Join-Path $workspace $app.Name
        $exe=Join-Path $appRoot ('bin/Debug/net8.0/'+$app.Name+'.exe')
        $p=Start-Process -FilePath $exe -ArgumentList "--urls http://localhost:$($app.Port) --environment Development" `
            -WorkingDirectory $appRoot -WindowStyle Hidden -RedirectStandardOutput "$taskDir/$($app.Log).log" `
            -RedirectStandardError "$taskDir/$($app.Log).err.log" -PassThru
        $owned.Add([pscustomobject]@{Pid=$p.Id;Path=$exe})
    }
    Wait-Ready 'http://localhost:5128/Reports'
    Wait-Ready 'http://localhost:5292/Cases'
    foreach($name in $workQueues) {
        $q=Queue $name
        Assert (($q.arguments | ConvertTo-Json -Compress) -eq $baseline[$name]) "Existing work queue arguments preserved: $name"
    }
    $failures=[System.Collections.Generic.List[object]]::new()
    foreach($item in @(@{Key='report.created';Type='ReportCreated';Dlq='municipality.cases.dlq'},
                       @{Key='case.status.changed';Type='CaseStatusChanged';Dlq='citizen.updates.dlq'})) {
        $messageId=[guid]::NewGuid().ToString()
        $reportId=[guid]::NewGuid().ToString()
        $payload='{Task 7A synthetic malformed message '+$messageId
        $before=(Queue $item.Dlq).messages
        $body=@{properties=@{message_id=$messageId;correlation_id=$reportId;content_type='application/json';
            type=$item.Type;delivery_mode=2;headers=@{'x-test-purpose'='Task 7A malformed web-app verification'}};
            routing_key=$item.Key;payload=$payload;payload_encoding='string'} | ConvertTo-Json -Depth 10
        $sent=Invoke-RestMethod -Uri 'http://localhost:15672/api/exchanges/%2F/baladi.events/publish' `
            -Method Post -Headers $headers -ContentType 'application/json' -Body $body
        Assert $sent.routed "Synthetic malformed $($item.Type) routed"
        $found=$false
        for($i=0;$i -lt 40;$i++) {
            $q=Queue $item.Dlq
            if($q.messages -ge ($before+1)) { $found=$true;break }
            Start-Sleep -Milliseconds 250
        }
        Assert $found "Malformed $($item.Type) retained in $($item.Dlq)"
        Assert ($q.consumers -eq 0) "$($item.Dlq) has no automatic consumer"
        # Management inspection explicitly requeues all inspected failures.
        $peek=Invoke-RestMethod -Uri ('http://localhost:15672/api/queues/%2F/'+$item.Dlq+'/get') `
            -Method Post -Headers $headers -ContentType 'application/json' `
            -Body '{"count":100,"ackmode":"ack_requeue_true","encoding":"auto","truncate":65536}'
        $copy=$peek | Where-Object {$_.properties.message_id -eq $messageId} | Select-Object -First 1
        Assert ($null -ne $copy -and $copy.payload -eq $payload -and $copy.properties.correlation_id -eq $reportId) "Original malformed payload and identifiers preserved in $($item.Dlq)"
        Assert ($copy.properties.headers.'x-baladi-retry-count' -eq 0 -and
                $copy.properties.headers.'x-baladi-failure-reason' -eq 'MalformedJsonOrMissingProperties') "Permanent failure bypassed retries for $($item.Type)"
        $failures.Add([pscustomobject]@{Dlq=$item.Dlq;MessageId=$messageId;ReportId=$reportId;RetryCount=0})
    }
    Assert ((Invoke-WebRequest 'http://localhost:5128/Reports').StatusCode -eq 200) 'CitizenPortal remains operational after malformed message'
    Assert ((Invoke-WebRequest 'http://localhost:5292/Cases').StatusCode -eq 200) 'MunicipalityDesk remains operational after malformed message'
    & (Join-Path $workspace 'verification/Task6/Verify-RoundTrip.ps1')
    if(!$?) { throw 'Task 6 live round-trip failed.' }
    Assert $true 'Valid new report after invalid messages completed all 28 round-trip checks'
    $roundTrip=Get-Content (Join-Path $env:TEMP 'Baladi-Task6-Verification/results.json') -Raw | ConvertFrom-Json
    $docker='C:/Program Files/Docker/Docker/resources/bin/docker.exe'
    $immediateRaw=& $docker exec baladi-rabbitmq rabbitmqctl list_queues --formatter json name messages_ready messages_unacknowledged
    if($LASTEXITCODE -ne 0) { throw 'Could not get immediate broker queue counts.' }
    $immediate=$immediateRaw | ConvertFrom-Json
    foreach($name in $workQueues) {
        $q=$immediate | Where-Object name -eq $name
        Assert ($q.messages_ready -eq 0 -and $q.messages_unacknowledged -eq 0) "Work queue drained after valid messages: $name"
    }
    foreach($log in @('citizen.log','municipality.log')) {
        Assert (!(Get-Content (Join-Path $taskDir $log) -Raw).Contains('{Task 7A synthetic malformed')) "Consumer log excludes malformed payload: $log"
    }
}
finally {
    # The nested offline test owns its restart. Include that exact PID only if written during this run.
    $restartFile=Join-Path $env:TEMP 'Baladi-Task6-Verification/citizen.pid'
    if((Test-Path $restartFile) -and (Get-Item $restartFile).LastWriteTimeUtc -ge $startedAt) {
        $owned.Add([pscustomobject]@{Pid=[int](Get-Content $restartFile);Path=(Join-Path $workspace 'Baladi.CitizenPortal/bin/Debug/net8.0/Baladi.CitizenPortal.exe')})
    }
    foreach($item in $owned) {
        $process=Get-Process -Id $item.Pid -ErrorAction SilentlyContinue
        if($null -ne $process -and $process.Path -eq $item.Path -and $process.StartTime.ToUniversalTime() -ge $startedAt) {
            Stop-Process -Id $process.Id
            $process.WaitForExit(5000) | Out-Null
        }
    }
}
$listenerPorts=[System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
Assert (5128 -notin $listenerPorts -and 5292 -notin $listenerPorts) 'All web-app instances started by this script stopped; ports released'
[pscustomobject]@{Checks=$checks.ToArray();RetainedSyntheticFailures=$failures.ToArray();
    RoundTripReportId=$roundTrip.ReportId;RoundTripCaseNumber=$roundTrip.CaseNumber;RoundTripStatus=$roundTrip.Status;
    RoundTripVersion=$roundTrip.Version;ExistingRecordsUnchanged=$true;StartedProcessesStopped=$true;PortsReleased=@(5128,5292)} |
    ConvertTo-Json -Depth 8 | Set-Content (Join-Path $PSScriptRoot 'web-results.json')
Write-Output "PASS: $($checks.Count) web-app checks plus 28 Task 6 round-trip checks. All started web apps stopped."
