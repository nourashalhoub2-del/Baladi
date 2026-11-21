param([string]$BaseUrl = 'http://localhost:5128')
$ErrorActionPreference = 'Stop'
$taskDir = Join-Path $env:TEMP 'Baladi-Task5-Verification'
New-Item -ItemType Directory -Force -Path $taskDir | Out-Null
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$client = [System.Net.Http.HttpClient]::new($handler)

function Get-Form {
    $html = $client.GetStringAsync("$BaseUrl/Reports/Create").GetAwaiter().GetResult()
    $fields = [System.Collections.Generic.Dictionary[string,string]]::new()
    foreach ($name in @('SubmissionToken', '__RequestVerificationToken')) {
        $match = [regex]::Match($html, 'name="' + $name + '"[^>]*value="([^"]+)"')
        if (!$match.Success) { throw "Missing form field: $name" }
        $fields[$name] = [System.Net.WebUtility]::HtmlDecode($match.Groups[1].Value)
    }
    return ,$fields
}
function Send-Form($fields) {
    $content = [System.Net.Http.FormUrlEncodedContent]::new($fields)
    return ,$client.PostAsync("$BaseUrl/Reports/Create", $content)
}
function Assert-Redirect($response) {
    if ([int]$response.StatusCode -ne 302) { throw "Expected PRG redirect, got $($response.StatusCode)" }
    return $response.Headers.Location.ToString()
}

try {
    $fields = Get-Form
    $fields['Category'] = 'Pothole'
    $fields['Description'] = 'Task 5 verification: concurrent retry and separate identical reports ' + [guid]::NewGuid().ToString('N')
    $fields['Location'] = 'Task 5 verification location'

    # Invalid submissions keep the token and save nothing; the corrected form can be retried.
    $fields['Category'] = 'Invalid category'
    $invalid = (Send-Form $fields).GetAwaiter().GetResult()
    if ([int]$invalid.StatusCode -ne 200) { throw 'Invalid form did not return its validation view.' }
    $invalidHtml = $invalid.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    if (!$invalidHtml.Contains($fields['SubmissionToken'])) { throw 'Validation lost the submission token.' }
    $fields['Category'] = 'Pothole'

    # Send before awaiting either response to exercise the SQL primary-key race.
    $first = Send-Form $fields
    $second = Send-Form $fields
    $firstLocation = Assert-Redirect ($first.GetAwaiter().GetResult())
    $secondLocation = Assert-Redirect ($second.GetAwaiter().GetResult())
    if ($firstLocation -ne $secondLocation) { throw 'Concurrent duplicate POSTs created different reports.' }

    $replayLocation = Assert-Redirect ((Send-Form $fields).GetAwaiter().GetResult())
    if ($firstLocation -ne $replayLocation) { throw 'Sequential replay created a different report.' }
    $details = $client.GetAsync($BaseUrl + $firstLocation).GetAwaiter().GetResult()
    if ([int]$details.StatusCode -ne 200) { throw 'Redirect target did not load.' }

    $separate = Get-Form
    foreach ($name in @('Category','Description','Location')) { $separate[$name] = $fields[$name] }
    $separateLocation = Assert-Redirect ((Send-Form $separate).GetAwaiter().GetResult())
    if ($separateLocation -eq $firstLocation) { throw 'A new form incorrectly suppressed a legitimate identical report.' }

    $savedToken = $fields['SubmissionToken']
    $fields['SubmissionToken'] = 'invalid-protected-token'
    $tampered = (Send-Form $fields).GetAwaiter().GetResult()
    if ([int]$tampered.StatusCode -ne 200 -or
        !$tampered.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains('This report form is invalid')) {
        throw 'Tampered submission token was not rejected.'
    }
    $fields['SubmissionToken'] = $savedToken
    # Store only local verification form state for the restart/replay test.
    [pscustomobject]@{Fields=$fields;Location=$firstLocation;SeparateLocation=$separateLocation} |
        ConvertTo-Json | Set-Content "$taskDir/submission-state.json"
    [pscustomobject]@{
        InvalidForm='PASS'; ConcurrentReplay='PASS'; SequentialReplay='PASS'; PRG='PASS'
        IdenticalSeparateReport='PASS'; TamperedToken='PASS'
        ReportId=$firstLocation.Split('/')[-1]; SeparateReportId=$separateLocation.Split('/')[-1]
        Description=$fields['Description']
    } | ConvertTo-Json
}
finally { $client.Dispose(); $handler.Dispose() }
