param(
    [string]$BaseUrl = "http://localhost:5000",
    [string]$TestEmail = "openjibo-smoke@example.com",
    [string]$TestPassword = "OpenJiboSmokePass!42",
    [string]$TestFirstName = "Open",
    [string]$TestLastName = "Jibo",
    [string]$TestRobotId = "",
    [string]$TargetMode = "open-jibo",
    [string]$TargetHost = "",
    [string]$ReportedConnectionHost = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($TestRobotId)) {
    $TestRobotId = "open-jibo-smoke-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())-$PID"
}
$baseHost = ([System.Uri]::new($BaseUrl)).Authority
if ([string]::IsNullOrWhiteSpace($TargetHost)) {
    if ($TargetMode -eq "open-jibo-self-hosted") {
        $TargetHost = $baseHost
    } else {
        $TargetHost = "api.openjibo.com"
    }
}
if ([string]::IsNullOrWhiteSpace($ReportedConnectionHost)) {
    $ReportedConnectionHost = $TargetHost
}

function Invoke-JsonRequest {
    param(
        [string]$Name,
        [string]$Method,
        [string]$Url,
        [hashtable]$Headers,
        [string]$Body
    )

    if (-not $Headers.ContainsKey("X-OpenJibo-Registration-Source")) {
        $Headers["X-OpenJibo-Registration-Source"] = "deployment-smoke"
    }

    $request = @{
        Uri = $Url
        Method = $Method
        Headers = $Headers
        ErrorAction = "Stop"
    }

    if (-not [string]::IsNullOrWhiteSpace($Body)) {
        $request.Body = $Body
        $request.ContentType = "application/json"
    }

    try {
        $response = Invoke-WebRequest @request
        $responseBody = $response.Content
        # PowerShell treats the legacy application/x-amz-json-1.1 response as binary.
        if ($responseBody -is [byte[]]) {
            $responseBody = [System.Text.Encoding]::UTF8.GetString($responseBody)
        }
        $parsedBody = $null
        if (-not [string]::IsNullOrWhiteSpace($responseBody)) {
            try {
                if ($responseBody.TrimStart().StartsWith("[")) {
                    $parsedBody = @(ConvertFrom-Json -InputObject $responseBody -ErrorAction Stop)
                } else {
                    $parsedBody = ConvertFrom-Json -InputObject $responseBody -ErrorAction Stop
                }
            } catch {
                $parsedBody = $responseBody
            }
        }

        return [pscustomobject]@{
            Name = $Name
            Success = $true
            StatusCode = $response.StatusCode
            Body = $parsedBody
            BodyText = $responseBody
        }
    } catch {
        $statusCode = $null
        $bodyText = $_.ErrorDetails.Message

        if ($_.Exception.Response) {
            if ($_.Exception.Response.StatusCode) {
                $statusCode = [int]$_.Exception.Response.StatusCode
            }

            if ([string]::IsNullOrWhiteSpace($bodyText)) {
                try {
                    $stream = $_.Exception.Response.GetResponseStream()
                    if ($stream) {
                        $reader = [System.IO.StreamReader]::new($stream)
                        $bodyText = $reader.ReadToEnd()
                        $reader.Dispose()
                    }
                } catch {
                    $bodyText = $null
                }
            }
        }

        return [pscustomobject]@{
            Name = $Name
            Success = $false
            StatusCode = $statusCode
            Body = $bodyText
            BodyText = $bodyText
            Error = $_.Exception.Message
        }
    }
}

function Invoke-JsonRequestWithRetry {
    param(
        [string]$Name,
        [string]$Method,
        [string]$Url,
        [hashtable]$Headers,
        [string]$Body,
        [int]$Attempts = 4,
        [int[]]$RetryStatusCodes = @(500, 502, 503, 504)
    )

    for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
        $result = Invoke-JsonRequest -Name $Name -Method $Method -Url $Url -Headers $Headers -Body $Body
        if ($result.Success -or ($RetryStatusCodes -notcontains $result.StatusCode) -or ($attempt -eq $Attempts)) {
            return $result
        }

        Write-Warning "$Name attempt $attempt failed with $($result.StatusCode); retrying after a short delay."
        Start-Sleep -Seconds ([Math]::Min(5, $attempt * 2))
    }
}

$results = New-Object System.Collections.Generic.List[object]

function Add-Result {
    param([object]$Result)
    $results.Add($Result) | Out-Null
    $Result
}

Add-Result (Invoke-JsonRequest -Name "Health" -Method "GET" -Url "$BaseUrl/health" -Headers @{})

$createBody = @{ email = $TestEmail; password = $TestPassword; firstName = $TestFirstName; lastName = $TestLastName } | ConvertTo-Json
$account = Invoke-JsonRequestWithRetry -Name "AccountCreate" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "Account_20151111.Create"
    Host = $baseHost
} -Body $createBody
Add-Result $account

if (-not $account.Success -and $account.StatusCode -ne 409) {
    $accountBody = if ($null -ne $account.BodyText) { $account.BodyText } else { $account.Body }
    throw "Account create failed with status code $($account.StatusCode): $($account.Error). Body: $accountBody"
}

if (-not $account.Success) {
    $login = Invoke-JsonRequest -Name "AccountLogin" -Method "POST" -Url "$BaseUrl/" -Headers @{
        "X-Amz-Target" = "Account_20151111.Login"
        Host = $baseHost
    } -Body (@{ email = $TestEmail; password = $TestPassword } | ConvertTo-Json)
    Add-Result $login
    if (-not $login.Success) {
        $loginBody = if ($null -ne $login.BodyText) { $login.BodyText } else { $login.Body }
        throw "Account login failed with status code $($login.StatusCode): $($login.Error). Body: $loginBody"
    }
    $account = $login
}

$accountId = $null
if ($account.Body -and $account.Body.PSObject.Properties.Name -contains "id") {
    $accountId = [string]$account.Body.id
}

$loops = Invoke-JsonRequest -Name "LoopList" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "Loop_20160324.ListLoops"
    Host = $baseHost
} -Body "{}"
Add-Result $loops

if (-not $loops.Success) {
    throw "Loop list failed with status code $($loops.StatusCode): $($loops.Error)"
}

$loopId = "openjibo-default-loop"
if ($loops.Body -is [System.Array] -and $loops.Body.Count -gt 0 -and $loops.Body[0].PSObject.Properties.Name -contains "id") {
    $loopId = [string]$loops.Body[0].id
}

$members = Invoke-JsonRequest -Name "LoopListMembers" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "Loop_20160324.ListMembers"
    Host = $baseHost
} -Body (@{ loopId = $loopId } | ConvertTo-Json)
Add-Result $members

if (-not $members.Success) {
    throw "Loop members failed with status code $($members.StatusCode): $($members.Error)"
}

$prepareBody = @{ loopId = $loopId; rollbackSnapshotId = "smoke-rollback-$TestRobotId"; targetMode = $TargetMode; targetHost = $TargetHost }
if ($accountId) {
    $prepareBody.accountId = $accountId
}

$planConversion = Invoke-JsonRequest -Name "PlanConversion" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "OOBE_20161026.PlanConversion"
    Host = $baseHost
} -Body ($prepareBody | ConvertTo-Json)
Add-Result $planConversion

if (-not $planConversion.Success) {
    throw "PlanConversion failed with status code $($planConversion.StatusCode): $($planConversion.Error)"
}

if ($planConversion.Body.willWriteRobot) {
    throw "PlanConversion unexpectedly reported that it would write the robot."
}

if (-not $planConversion.Body.canPrepareRobot -or -not $planConversion.Body.conversionReadiness.canWriteRobot) {
    throw "PlanConversion did not report a write-safe prepared conversion path."
}

if ($planConversion.Body.targetMode -ne $TargetMode) {
    throw "PlanConversion returned an unexpected Open Jibo target mode."
}

if ($planConversion.Body.targetHost -ne $TargetHost) {
    throw "PlanConversion returned an unexpected Open Jibo target host."
}

$prepare = Invoke-JsonRequest -Name "PrepareRobot" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "OOBE_20161026.PrepareRobot"
    Host = $baseHost
} -Body ($prepareBody | ConvertTo-Json)
Add-Result $prepare

if (-not $prepare.Success) {
    throw "PrepareRobot failed with status code $($prepare.StatusCode): $($prepare.Error)"
}

$token = $null
if ($prepare.Body -and $prepare.Body.PSObject.Properties.Name -contains "token") {
    $token = [string]$prepare.Body.token
}

if ([string]::IsNullOrWhiteSpace($token)) {
    throw "PrepareRobot did not return a token."
}

$statusBefore = Invoke-JsonRequest -Name "GetStatusBeforeSetup" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "OOBE_20161026.GetStatus"
    Host = $baseHost
} -Body (@{ token = $token } | ConvertTo-Json)
Add-Result $statusBefore

if (-not $statusBefore.Success) {
    throw "GetStatus before setup failed with status code $($statusBefore.StatusCode): $($statusBefore.Error)"
}

$setupBody = @{ token = $token; id = $TestRobotId } | ConvertTo-Json
$setup = Invoke-JsonRequest -Name "SetupRobot" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "OOBE_20161026.SetupRobot"
    Host = $baseHost
} -Body $setupBody
Add-Result $setup

if (-not $setup.Success) {
    if ($setup.StatusCode -eq 403 -and $setup.BodyText -like "*Deployment smoke identities cannot be created through OOBE.*") {
        Write-Warning "SetupRobot rejected the deployment smoke identity as expected. Connection proof requires a real registration."
        $results
        return
    }
    throw "SetupRobot failed with status code $($setup.StatusCode): $($setup.Error)"
}

$statusAfter = Invoke-JsonRequest -Name "GetStatusAfterSetup" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "OOBE_20161026.GetStatus"
    Host = $baseHost
} -Body (@{ token = $token } | ConvertTo-Json)
Add-Result $statusAfter

if (-not $statusAfter.Success) {
    throw "GetStatus after setup failed with status code $($statusAfter.StatusCode): $($statusAfter.Error)"
}

$reportedHostMappings = @{
    "api.jibo.com" = $TargetHost
    "api-socket.jibo.com" = $TargetHost
    "open-jibo-socket.openjibo.com" = $TargetHost
    "neo-hub.jibo.com" = $TargetHost
    "neohub.openjibo.com" = $TargetHost
}

$connectionProof = Invoke-JsonRequest -Name "VerifyConnection" -Method "POST" -Url "$BaseUrl/" -Headers @{
    "X-Amz-Target" = "OOBE_20161026.VerifyConnection"
    Host = $baseHost
} -Body (@{
    token = $token
    reportedConnectionHost = $ReportedConnectionHost
    reportedHostMappings = $reportedHostMappings
} | ConvertTo-Json)
Add-Result $connectionProof

if (-not $connectionProof.Success) {
    throw "VerifyConnection failed with status code $($connectionProof.StatusCode): $($connectionProof.Error)"
}

if (-not $connectionProof.Body.connected) {
    throw "VerifyConnection did not report the prepared robot as connected."
}

if (-not $connectionProof.Body.complete) {
    throw "VerifyConnection did not report the prepared robot setup as complete."
}

if ($connectionProof.Body.robotId -ne "robot-$TestRobotId" -or $connectionProof.Body.deviceId -ne $TestRobotId) {
    throw "VerifyConnection returned an unexpected robot identity (expected robotId 'robot-$TestRobotId' and deviceId '$TestRobotId', got robotId '$($connectionProof.Body.robotId)' and deviceId '$($connectionProof.Body.deviceId)')."
}

if ($connectionProof.Body.targetMode -ne $TargetMode) {
    throw "VerifyConnection returned an unexpected Open Jibo target mode."
}

if ($connectionProof.Body.targetHost -ne $TargetHost) {
    throw "VerifyConnection returned an unexpected Open Jibo target host."
}
if ($connectionProof.Body.reportedConnectionHost -ne $ReportedConnectionHost) {
    throw "VerifyConnection did not echo the normalized reported connection host."
}
if (-not $connectionProof.Body.reportedConnectionHostMatches) {
    throw "VerifyConnection did not confirm the reported connection host matched the target host."
}
if (-not $connectionProof.Body.reportedHostMappingsMatch) {
    throw "VerifyConnection did not confirm the robot-reported legacy host mappings matched the target host."
}

foreach ($legacyHost in @("api.jibo.com", "api-socket.jibo.com", "open-jibo-socket.openjibo.com", "neo-hub.jibo.com", "neohub.openjibo.com")) {
    if ($connectionProof.Body.reportedHostMappings.$legacyHost -ne $TargetHost) {
        throw "VerifyConnection did not echo the robot-reported $legacyHost mapping to $TargetHost."
    }
}

foreach ($legacyHost in @("api.jibo.com", "api-socket.jibo.com", "open-jibo-socket.openjibo.com", "neo-hub.jibo.com", "neohub.openjibo.com")) {
    if ($connectionProof.Body.hostMappings.$legacyHost -ne $TargetHost) {
        throw "VerifyConnection did not map $legacyHost to $TargetHost."
    }
}

if (-not $connectionProof.Body.conversionReadiness.canWriteRobot) {
    throw "VerifyConnection readiness is not write-safe after setup."
}

$results
