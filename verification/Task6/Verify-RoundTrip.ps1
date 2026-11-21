# Creates one labelled development report. Retains it and all messages/records; never purges a queue.
# Requires running apps, local SQL integrated access, Docker, and existing development User Secrets.
param(
    [string]$CitizenUrl = 'http://localhost:5128',
    [string]$MunicipalityUrl = 'http://localhost:5292',
    [string]$SqlCmd = 'C:/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/SQLCMD.EXE',
    [string]$Docker = 'C:/Program Files/Docker/Docker/resources/bin/docker.exe'
)
$ErrorActionPreference = 'Stop'
$workspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$taskDir = Join-Path $env:TEMP 'Baladi-Task6-Verification'
New-Item -ItemType Directory -Force -Path $taskDir | Out-Null
$checks = [System.Collections.Generic.List[string]]::new()
function Assert($ok, [string]$name) {
    if (!$ok) { throw "FAIL: $name" }
    $checks.Add($name)
    Write-Output "PASS: $name"
}
function Query([string]$sql) {
    $output = & $SqlCmd -S localhost -E -C -b -y 0 -w 65535 -Q ('SET NOCOUNT ON; ' + $sql)
    if ($LASTEXITCODE -ne 0) { throw 'SQL verification query failed.' }
    return ($output -join '').Trim()
}
function Get-Row([string]$side, [guid]$id) {
    $table = if ($side -eq 'citizen') { 'BaladiCitizenDB.dbo.Reports' } else { 'BaladiMunicipalityDB.dbo.Cases' }
    $json = Query "SELECT * FROM $table WHERE ReportId='$id' FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;"
    if (!$json) { return $null }
    return $json | ConvertFrom-Json
}
function New-Client {
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    return [System.Net.Http.HttpClient]::new($handler)
}
function Get-Form($client, [string]$url, [string[]]$names) {
    $html = $client.GetStringAsync($url).GetAwaiter().GetResult()
    $fields = [System.Collections.Generic.Dictionary[string,string]]::new()
    foreach ($name in $names) {
        $match = [regex]::Match($html, 'name="' + $name + '"[^>]*value="([^"]+)"')
        if (!$match.Success) { throw "Missing $name on $url" }
        $fields[$name] = [System.Net.WebUtility]::HtmlDecode($match.Groups[1].Value)
    }
    return ,$fields
}
function Post-Form($client, [string]$url, $fields) {
    return ,$client.PostAsync($url, [System.Net.Http.FormUrlEncodedContent]::new($fields))
}
function Wait-Version([string]$side, [guid]$id, [long]$version) {
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        $row = Get-Row $side $id
        if ($null -ne $row -and $row.Version -eq $version) { return $row }
        Start-Sleep -Milliseconds 200
    }
    throw "Timed out waiting for $side version $version"
}
function Rabbit-Headers {
    $secretFile = Join-Path $env:APPDATA 'Microsoft/UserSecrets/baladi-municipalitydesk-development/secrets.json'
    $secret = Get-Content $secretFile -Raw | ConvertFrom-Json
    return @{Authorization='Basic '+[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('baladi:'+$secret.'RabbitMq:Password'))}
}
function Queue-State {
    # CLI values are immediate; management statistics may lag after process shutdown.
    $raw = & $Docker exec baladi-rabbitmq rabbitmqctl list_queues --formatter json name consumers messages_ready messages_unacknowledged
    if ($LASTEXITCODE -ne 0) { throw 'Could not inspect RabbitMQ queues.' }
    return @($raw | ConvertFrom-Json) | Where-Object name -eq 'citizen.updates.queue'
}
function Start-Citizen {
    $appRoot = Join-Path $workspace 'Baladi.CitizenPortal'
    $p = Start-Process -FilePath (Join-Path $appRoot 'bin/Debug/net8.0/Baladi.CitizenPortal.exe') `
        -ArgumentList "--urls $CitizenUrl --environment Development" -WorkingDirectory $appRoot -WindowStyle Hidden `
        -RedirectStandardOutput "$taskDir/citizen-restart.log" -RedirectStandardError "$taskDir/citizen-restart.err.log" -PassThru
    $p.Id | Set-Content "$taskDir/citizen.pid"
    for ($i=0; $i -lt 40; $i++) {
        try { if ((Invoke-WebRequest "$CitizenUrl/Reports").StatusCode -eq 200) { return } } catch { }
        Start-Sleep -Milliseconds 250
    }
    throw 'CitizenPortal did not restart.'
}
$citizen = New-Client
$municipality = New-Client
$stoppedCitizen = $false
try {
    $beforeCitizen = Query 'SELECT * FROM BaladiCitizenDB.dbo.Reports ORDER BY ReportId FOR JSON PATH;'
    $beforeMunicipality = Query 'SELECT * FROM BaladiMunicipalityDB.dbo.Cases ORDER BY ReportId FOR JSON PATH;'
    $fields = Get-Form $citizen "$CitizenUrl/Reports/Create" @('SubmissionToken','__RequestVerificationToken')
    $fields['Category']='Other'
    $fields['Description']='Task 6 round-trip verification '+[guid]::NewGuid().ToString('N')
    $fields['Location']='Task 6 development verification location'
    $created=(Post-Form $citizen "$CitizenUrl/Reports/Create" $fields).GetAwaiter().GetResult()
    Assert ([int]$created.StatusCode -eq 302) 'Report creation uses PRG'
    $id=[guid]$created.Headers.Location.ToString().Split('/')[-1]
    $id.ToString() | Set-Content "$taskDir/report-id.txt"
    $original=Wait-Version 'municipality' $id 0
    Assert ($null -ne $original) 'ReportCreated reached MunicipalityDesk'
    $editUrl="$MunicipalityUrl/Cases/UpdateStatus/$id"

    # Invalid, undefined, no-op, and absent selections must not change SQL.
    foreach($invalidStatus in @('4','999','0','')) {
        $form=Get-Form $municipality $editUrl @('ExpectedVersion','__RequestVerificationToken')
        $form['NewStatus']=$invalidStatus
        $response=(Post-Form $municipality $editUrl $form).GetAwaiter().GetResult()
        Assert ([int]$response.StatusCode -eq 200 -and (Get-Row 'municipality' $id).Version -eq 0) "Rejected status '$invalidStatus' without saving"
    }
    $form=Get-Form $municipality $editUrl @('ExpectedVersion','__RequestVerificationToken')
    $form['NewStatus']='1'
    # These fields must be ignored; the route and existing SQL row are authoritative.
    $form['ReportId']=[guid]::NewGuid().ToString(); $form['id']=[guid]::NewGuid().ToString()
    $form['CaseNumber']='TAMPERED'; $form['Category']='TAMPERED'; $form['Version']='999'
    $changed=(Post-Form $municipality $editUrl $form).GetAwaiter().GetResult()
    Assert ([int]$changed.StatusCode -eq 302) 'UnderReview saved using PRG; overposted identity/version ignored'
    $row=Wait-Version 'citizen' $id 1
    $local=Get-Row 'municipality' $id
    Assert ($row.Status -eq 1 -and $local.CaseNumber -eq $original.CaseNumber -and $local.Category -eq $original.Category) 'UnderReview synchronized and original complaint protected'
    Assert ($row.ReportId -eq $local.ReportId -and $row.CaseNumber -eq $local.CaseNumber -and $row.Status -eq $local.Status -and $row.Version -eq $local.Version -and $row.UpdatedAtUtc -eq $local.UpdatedAtUtc) 'All five synchronization fields match'

    $stale=(Post-Form $municipality $editUrl $form).GetAwaiter().GetResult()
    Assert ([int]$stale.StatusCode -eq 200 -and $stale.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains('Another employee changed')) 'Stale employee form rejected with concurrency explanation'
    $a=Get-Form $municipality $editUrl @('ExpectedVersion','__RequestVerificationToken')
    $b=Get-Form $municipality $editUrl @('ExpectedVersion','__RequestVerificationToken')
    $a['NewStatus']='2'; $b['NewStatus']='2'
    $first=Post-Form $municipality $editUrl $a
    $second=Post-Form $municipality $editUrl $b
    $responses=@($first.GetAwaiter().GetResult(),$second.GetAwaiter().GetResult())
    Assert (@($responses | Where-Object {[int]$_.StatusCode -eq 302}).Count -eq 1 -and @($responses | Where-Object {[int]$_.StatusCode -eq 200}).Count -eq 1) 'Concurrent edits: exactly one save and one conflict'
    $null=Wait-Version 'citizen' $id 2

    $citizenProcess=Get-Process -Name 'Baladi.CitizenPortal'
    $expected=Join-Path $workspace 'Baladi.CitizenPortal/bin/Debug/net8.0/Baladi.CitizenPortal.exe'
    if (@($citizenProcess).Count -ne 1 -or $citizenProcess.Path -ne $expected) { throw 'Unexpected CitizenPortal process; refusing to stop.' }
    Stop-Process -Id $citizenProcess.Id
    $stoppedCitizen=$true
    $queue=Queue-State
    Assert ($queue.consumers -eq 0) 'CitizenPortal stopped; citizen.updates.queue has zero consumers'
    foreach($next in @('3','4','5')) {
        $form=Get-Form $municipality $editUrl @('ExpectedVersion','__RequestVerificationToken')
        $form['NewStatus']=$next
        $saved=(Post-Form $municipality $editUrl $form).GetAwaiter().GetResult()
        Assert ([int]$saved.StatusCode -eq 302) "Offline status $next saved and published"
    }
    $queue=Queue-State
    Assert ($queue.consumers -eq 0 -and $queue.messages_ready -eq 3 -and $queue.messages_unacknowledged -eq 0) 'Three persistent status messages wait while citizen is offline'
    Assert ((Get-Row 'citizen' $id).Version -eq 2 -and (Get-Row 'municipality' $id).Version -eq 5) 'Independent databases differ until messages are consumed'
    # Requeue-mode inspection retains every message; never delete or purge.
    $headers=Rabbit-Headers
    $waiting=Invoke-RestMethod -Uri 'http://localhost:15672/api/queues/%2F/citizen.updates.queue/get' -Method Post -Headers $headers -ContentType 'application/json' -Body '{"count":20,"ackmode":"ack_requeue_true","encoding":"auto","truncate":65536}'
    $testEvents=@($waiting | Where-Object { ($_.payload | ConvertFrom-Json).ReportId -eq $id.ToString() })
    Assert ($testEvents.Count -eq 3) 'CaseStatusChanged payloads verified in citizen queue'
    $testEvents | ConvertTo-Json -Depth 20 | Set-Content "$taskDir/status-messages.json"
    Start-Citizen
    $stoppedCitizen=$false
    $final=Wait-Version 'citizen' $id 5
    $municipal=Get-Row 'municipality' $id
    Assert ($final.Status -eq 5 -and $final.UpdatedAtUtc -eq $municipal.UpdatedAtUtc) 'Restart consumed backlog and synchronized Closed version 5'
    # Deliver v5 twice and stale v3 after v5, using the exact captured bodies and AMQP properties.
    $latest=$testEvents | Where-Object { ($_.payload | ConvertFrom-Json).Version -eq 5 } | Select-Object -First 1
    $oldest=$testEvents | Where-Object { ($_.payload | ConvertFrom-Json).Version -eq 3 } | Select-Object -First 1
    foreach($event in @($latest,$latest,$oldest)) {
        $body=@{properties=$event.properties;routing_key=$event.routing_key;payload=$event.payload;payload_encoding='string'} | ConvertTo-Json -Depth 20
        $routed=Invoke-RestMethod -Uri 'http://localhost:15672/api/exchanges/%2F/baladi.events/publish' -Method Post -Headers $headers -ContentType 'application/json' -Body $body
        if (!$routed.routed) { throw 'Duplicate/stale verification message did not route.' }
    }
    for($attempt=0;$attempt -lt 20;$attempt++) {
        $queue=Queue-State
        if($queue.messages_ready -eq 0 -and $queue.messages_unacknowledged -eq 0) { break }
        Start-Sleep -Milliseconds 200
    }
    $after=Get-Row 'citizen' $id
    Assert (($after | ConvertTo-Json -Compress) -eq ($final | ConvertTo-Json -Compress)) 'Duplicate and outdated messages changed no citizen fields'
    Assert ($queue.consumers -eq 1 -and $queue.messages_ready -eq 0 -and $queue.messages_unacknowledged -eq 0) 'Citizen acknowledged valid duplicate/outdated events; queue empty'
    $terminal=$municipality.GetStringAsync($editUrl).GetAwaiter().GetResult()
    Assert (!$terminal.Contains('name="NewStatus"') -and $terminal.Contains('terminal status')) 'Closed case displays no editable form'
    $citizenHtml=$citizen.GetStringAsync("$CitizenUrl/Reports/Details/$id").GetAwaiter().GetResult()
    Assert ($citizenHtml.Contains('badge bg-dark') -and !$citizenHtml.Contains('name="NewStatus"')) 'Citizen details show Closed badge with no status editor'
    foreach($name in @('Category','Description','Location','CreatedAtUtc')) {
        Assert ($after.$name -eq $original.$name) "Original $name unchanged"
    }
    $afterCitizen=Query "SELECT * FROM BaladiCitizenDB.dbo.Reports WHERE ReportId<>'$id' ORDER BY ReportId FOR JSON PATH;"
    $afterMunicipality=Query "SELECT * FROM BaladiMunicipalityDB.dbo.Cases WHERE ReportId<>'$id' ORDER BY ReportId FOR JSON PATH;"
    Assert ($beforeCitizen -eq $afterCitizen -and $beforeMunicipality -eq $afterMunicipality) 'All pre-existing database records remain unchanged'
    [pscustomobject]@{ReportId=$id; CaseNumber=$after.CaseNumber; Status=$after.Status; Version=$after.Version;
        UpdatedAtUtc=$after.UpdatedAtUtc; Checks=$checks.ToArray()} | ConvertTo-Json -Depth 5 | Set-Content "$taskDir/results.json"
    Write-Output "PASS: $($checks.Count) live checks. Report $id / $($after.CaseNumber). Results: $taskDir/results.json"
}
finally {
    if($stoppedCitizen) { Start-Citizen }
    $citizen.Dispose(); $municipality.Dispose()
}
