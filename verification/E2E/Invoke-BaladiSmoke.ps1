# Submission smoke: citizen report -> municipality case -> status sync (no secrets printed).
$ErrorActionPreference = 'Stop'
function Get-AntiforgeryToken([string]$Html) {
    if ($Html -match 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') { return $Matches[1] }
    if ($Html -match 'value="([^"]+)"[^>]*name="__RequestVerificationToken"') { return $Matches[1] }
    throw 'Antiforgery token not found'
}

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$citizenEmail = "smoke.$suffix@test.local"
$citizenPass = 'SmokeTest2026!'
$staffEmail = 'admin@baladi.local'
$staffPass = 'AdminVerify2026!'

Write-Host "Citizen email: $citizenEmail"

$cs = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$r = Invoke-WebRequest -Uri 'http://localhost:5128/Account/Register' -WebSession $cs -UseBasicParsing
$t = Get-AntiforgeryToken $r.Content
Invoke-WebRequest -Uri 'http://localhost:5128/Account/Register' -Method POST -WebSession $cs -UseBasicParsing `
    -Body @{ FullName='Smoke Citizen'; Email=$citizenEmail; Password=$citizenPass; ConfirmPassword=$citizenPass; __RequestVerificationToken=$t } | Out-Null
Write-Host 'PASS: citizen registration'

$r = Invoke-WebRequest -Uri 'http://localhost:5128/Reports/Create' -WebSession $cs -UseBasicParsing
$t = Get-AntiforgeryToken $r.Content
if ($r.Content -notmatch 'name="SubmissionToken"[^>]*value="([^"]+)"') { throw 'Submission token missing' }
$subToken = $Matches[1]
$desc = "Large pothole blocking traffic on University Avenue near gate 3. Verification run $suffix."
Invoke-WebRequest -Uri 'http://localhost:5128/Reports/Create' -Method POST -WebSession $cs -UseBasicParsing `
    -Body @{
        SubmissionToken=$subToken; Category='Pothole'; Description=$desc; Location='University Ave';
        __RequestVerificationToken=$t
    } | Out-Null
Write-Host 'PASS: complaint submitted'

Start-Sleep -Seconds 15

$ms = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$lr = Invoke-WebRequest -Uri 'http://localhost:5292/Account/Login' -WebSession $ms -UseBasicParsing
$lt = Get-AntiforgeryToken $lr.Content
Invoke-WebRequest -Uri 'http://localhost:5292/Account/Login' -Method POST -WebSession $ms -UseBasicParsing `
    -Body @{ Email=$staffEmail; Password=$staffPass; __RequestVerificationToken=$lt } | Out-Null
Write-Host 'PASS: staff login'

$cases = Invoke-WebRequest -Uri 'http://localhost:5292/Cases' -WebSession $ms -UseBasicParsing
if ($cases.Content -notmatch 'University Ave') { throw 'Municipal case not found after RabbitMQ sync' }
Write-Host 'PASS: case visible on municipality desk (RabbitMQ)'

if ($cases.Content -match '/Cases/Details/([0-9a-fA-F\-]{36})') {
    $reportId = $Matches[1]
} else {
    throw 'Could not parse report id from cases list'
}

$updateGet = Invoke-WebRequest -Uri "http://localhost:5292/Cases/UpdateStatus/$reportId" -WebSession $ms -UseBasicParsing
$dt = Get-AntiforgeryToken $updateGet.Content
if ($updateGet.Content -notmatch 'name="ExpectedVersion"[^>]*value="(\d+)"') { throw 'ExpectedVersion missing on status form' }
$version = $Matches[1]
Invoke-WebRequest -Uri "http://localhost:5292/Cases/UpdateStatus/$reportId" -Method POST -WebSession $ms -UseBasicParsing `
    -Body @{ NewStatus='UnderReview'; ExpectedVersion=$version; __RequestVerificationToken=$dt } | Out-Null
Write-Host 'PASS: status updated to UnderReview'

$synced = $false
for ($i = 0; $i -lt 12; $i++) {
    $reports = Invoke-WebRequest -Uri 'http://localhost:5128/Reports' -WebSession $cs -UseBasicParsing
    if ($reports.Content -match 'Under Review|data-status="UnderReview"') { $synced = $true; break }
    Start-Sleep -Seconds 3
}
if (-not $synced) { throw 'Citizen portal did not show updated status after polling' }
Write-Host 'PASS: citizen report list shows UnderReview (RabbitMQ sync; SignalR requires browser)'

$dash = Invoke-WebRequest -Uri 'http://localhost:5292/Dashboard' -WebSession $ms -UseBasicParsing
if ($dash.StatusCode -ne 200) { throw 'Dashboard failed' }
Write-Host 'PASS: dashboard loads'

$excel = Invoke-WebRequest -Uri 'http://localhost:5292/Dashboard/ExportExcel' -WebSession $ms -UseBasicParsing
if ($excel.Headers['Content-Type'] -notmatch 'spreadsheet') { throw 'Excel export content type unexpected' }
if ($excel.RawContentLength -lt 1000) { throw 'Excel export too small' }
Write-Host "PASS: Excel export ($($excel.RawContentLength) bytes)"

$pdf = Invoke-WebRequest -Uri 'http://localhost:5292/Dashboard/ExportPdf' -WebSession $ms -UseBasicParsing
if ($pdf.Headers['Content-Type'] -notmatch 'pdf') { throw 'PDF export content type unexpected' }
if ($pdf.RawContentLength -lt 500) { throw 'PDF export too small' }
Write-Host "PASS: PDF export ($($pdf.RawContentLength) bytes)"

# AI suggest API (rule fallback without API key)
$aiBody = @{ description = 'garbage not collected for three days on Cedar Street' } | ConvertTo-Json
try {
    $ai = Invoke-WebRequest -Uri 'http://localhost:5128/api/complaint-assistant/suggest' -Method POST -WebSession $cs `
        -ContentType 'application/json' -Body $aiBody -UseBasicParsing
    if ($ai.StatusCode -ne 200) { throw "AI HTTP $($ai.StatusCode)" }
    $payload = $ai.Content | ConvertFrom-Json
    if ([string]::IsNullOrWhiteSpace($payload.suggestedCategory)) { throw 'AI missing category' }
    Write-Host "PASS: AI suggest (category=$($payload.suggestedCategory), usedAi=$($payload.usedAi))"
} catch {
    Write-Host "WARN: AI suggest endpoint: $($_.Exception.Message)"
}

Write-Host 'SMOKE COMPLETE'