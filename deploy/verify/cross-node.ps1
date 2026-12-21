# Verifies multi node behaviour against two running API nodes.
#
#   1. the second node sees the state written by the first
#   2. a publish on a node wakes that node's own long poll
#   3. a publish on the other node wakes this node's long poll (Redis event channel)
#
# Usage: powershell -File deploy/verify/cross-node.ps1

$ErrorActionPreference = 'Stop'

$nodeA = 'http://127.0.0.1:5080'
$nodeB = 'http://127.0.0.1:5081'
$appId = 'diag' + (Get-Random -Maximum 100000)
$cluster = 'default'
$namespace = 'application'
$environment = 'DEV'

function Invoke-Api {
    param([string]$Method, [string]$Uri, [object]$Body, [string]$Token)
    $headers = @{}
    if ($Token) { $headers['Authorization'] = "Bearer $Token" }
    $params = @{ Method = $Method; Uri = $Uri; Headers = $headers; UseBasicParsing = $true; TimeoutSec = 60 }
    if ($null -ne $Body) {
        $params['ContentType'] = 'application/json'
        $params['Body'] = ($Body | ConvertTo-Json -Depth 6)
    }
    try { Invoke-WebRequest @params } catch {
        $stream = $_.Exception.Response.GetResponseStream()
        $reader = New-Object System.IO.StreamReader($stream)
        throw "$($_.Exception.Message) :: $($reader.ReadToEnd())"
    }
}

function Poll($node, $appId, $cluster, $namespace, $id, $timeoutSec) {
    $n = '[{"namespaceName":"' + $namespace + '","notificationId":' + $id + '}]'
    $uri = "$node/notifications/v2?appId=$appId&cluster=$cluster&notifications=" + [uri]::EscapeDataString($n)
    return Start-Job -ScriptBlock {
        param($u, $t)
        try {
            $r = Invoke-WebRequest -Uri $u -UseBasicParsing -TimeoutSec $t
            "STATUS=$($r.StatusCode) BODY=$($r.Content)"
        } catch { "ERROR=$($_.Exception.Message)" }
    } -ArgumentList $uri, $timeoutSec
}

try { Invoke-Api -Method POST -Uri "$nodeA/api/v1/auth/bootstrap" -Body @{ username = 'root'; password = 'Root#Password1' } | Out-Null } catch { }
$login = Invoke-Api -Method POST -Uri "$nodeA/api/v1/auth/login" -Body @{ username = 'root'; password = 'Root#Password1' }
$token = ($login.Content | ConvertFrom-Json).accessToken

$scope = Invoke-Api -Method POST -Uri "$nodeA/api/v1/config/scopes/apollo" -Token $token -Body @{
    appId = $appId; environment = $environment; cluster = $cluster; namespace = $namespace; format = 'Properties'
}
$scopeId = ($scope.Content | ConvertFrom-Json).scopeId
Invoke-Api -Method PUT -Uri "$nodeA/api/v1/config/scopes/$scopeId/items/first" -Token $token -Body @{ value = 'true'; type = 'String' } | Out-Null
Invoke-Api -Method POST -Uri "$nodeA/api/v1/config/scopes/$scopeId/publish" -Token $token -Body @{ name = 'v1' } | Out-Null
Write-Host "appId=$appId scope=$scopeId v1 published on node A"

# Stage 1: does node B see the state at all? notificationId=-1 must return immediately.
$job1 = Poll $nodeB $appId $cluster $namespace -1 25
Write-Host "STAGE1 (state visible on B): $(Receive-Job -Job $job1 -Wait -AutoRemoveJob)"

# Stage 2: a publish on node B itself must wake its own long poll.
$job2 = Poll $nodeB $appId $cluster $namespace 1 40
Start-Sleep -Seconds 15
Invoke-Api -Method PUT -Uri "$nodeB/api/v1/config/scopes/$scopeId/items/second" -Token $token -Body @{ value = 'true'; type = 'String' } | Out-Null
Invoke-Api -Method POST -Uri "$nodeB/api/v1/config/scopes/$scopeId/publish" -Token $token -Body @{ name = 'v2-local' } | Out-Null
Write-Host "published v2 on node B"
Write-Host "STAGE2 (local publish on B): $(Receive-Job -Job $job2 -Wait -AutoRemoveJob)"

# Stage 3: a publish on node A must wake node B's long poll.
$job3 = Poll $nodeB $appId $cluster $namespace 2 40
Start-Sleep -Seconds 15
Invoke-Api -Method PUT -Uri "$nodeA/api/v1/config/scopes/$scopeId/items/third" -Token $token -Body @{ value = 'true'; type = 'String' } | Out-Null
Invoke-Api -Method POST -Uri "$nodeA/api/v1/config/scopes/$scopeId/publish" -Token $token -Body @{ name = 'v3-cross' } | Out-Null
Write-Host "published v3 on node A"
Write-Host "STAGE3 (cross node publish): $(Receive-Job -Job $job3 -Wait -AutoRemoveJob)"
