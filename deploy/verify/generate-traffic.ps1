# Generates representative platform traffic so that logs, metrics and traces
# contain more than health probes. Used to refresh the acceptance evidence.
#
# Usage: powershell -File deploy/verify/generate-traffic.ps1

$ErrorActionPreference = 'Stop'

$base = if ($env:SINAN_API) { $env:SINAN_API } else { 'http://127.0.0.1:5080' }
$suffix = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()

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

try { Invoke-Api -Method POST -Uri "$base/api/v1/auth/bootstrap" -Body @{ username = 'root'; password = 'Root#Password1' } | Out-Null } catch { }
$login = Invoke-Api -Method POST -Uri "$base/api/v1/auth/login" -Body @{ username = 'root'; password = 'Root#Password1' }
$token = ($login.Content | ConvertFrom-Json).accessToken
Write-Host "authenticated"

# Configuration: scope, item, draft content, publish and rollback.
$apollo = Invoke-Api -Method POST -Uri "$base/api/v1/config/scopes/apollo" -Token $token -Body @{
    appId = "traffic-$suffix"; environment = 'DEV'; cluster = 'default'; namespace = 'application'; format = 'Properties'
}
$apolloScope = ($apollo.Content | ConvertFrom-Json).scopeId

Invoke-Api -Method PUT -Uri "$base/api/v1/config/scopes/$apolloScope/items/timeout" -Token $token -Body @{ value = '1000'; type = 'String' } | Out-Null
Invoke-Api -Method PUT -Uri "$base/api/v1/config/scopes/$apolloScope/items/retries" -Token $token -Body @{ value = '3'; type = 'Number' } | Out-Null
$publish = Invoke-Api -Method POST -Uri "$base/api/v1/config/scopes/$apolloScope/publish" -Token $token -Body @{ name = 'traffic v1'; comment = 'generated' }
Write-Host "apollo scope $apolloScope published v1"

Invoke-Api -Method PUT -Uri "$base/api/v1/config/scopes/$apolloScope/items/timeout" -Token $token -Body @{ value = '2000'; type = 'String' } | Out-Null
Invoke-Api -Method POST -Uri "$base/api/v1/config/scopes/$apolloScope/publish" -Token $token -Body @{ name = 'traffic v2'; comment = 'generated' } | Out-Null
Invoke-Api -Method POST -Uri "$base/api/v1/config/scopes/$apolloScope/rollback" -Token $token -Body @{ targetVersion = 1; comment = 'generated rollback' } | Out-Null
Write-Host "published v2 and rolled back to v1"

$nacos = Invoke-Api -Method POST -Uri "$base/api/v1/config/scopes/nacos" -Token $token -Body @{
    namespaceId = 'public'; group = 'DEFAULT_GROUP'; dataId = "traffic-$suffix.yaml"; format = 'Yaml'
}
$nacosScope = ($nacos.Content | ConvertFrom-Json).scopeId
Invoke-Api -Method PUT -Uri "$base/api/v1/config/scopes/$nacosScope/content" -Token $token -Body @{ content = "server:`n  port: 8080`n" } | Out-Null
Invoke-Api -Method POST -Uri "$base/api/v1/config/scopes/$nacosScope/publish" -Token $token -Body @{ name = 'nacos v1' } | Out-Null
Write-Host "nacos scope $nacosScope published"

# Registry: service, instance, heartbeat and discovery.
$service = Invoke-Api -Method POST -Uri "$base/api/v1/registry/services" -Token $token -Body @{
    namespaceId = 'public'; groupName = 'DEFAULT_GROUP'; serviceName = "traffic-$suffix"; isEphemeral = $true
}
$serviceId = ($service.Content | ConvertFrom-Json).id
Invoke-Api -Method POST -Uri "$base/api/v1/registry/services/$serviceId/instances" -Token $token -Body @{
    ip = '127.0.0.1'; port = 18080; weight = 1.0; enabled = $true; ephemeral = $true; clusterName = 'DEFAULT'
} | Out-Null
Invoke-Api -Method POST -Uri "$base/api/v1/registry/services/$serviceId/instances/heartbeat?ip=127.0.0.1&port=18080&cluster=DEFAULT" -Token $token | Out-Null
Invoke-Api -Method GET -Uri "$base/api/v1/registry/services/$serviceId/discovery" -Token $token | Out-Null
Write-Host "service $serviceId registered, heartbeat sent, discovery queried"

# Approval: request and approve a publish.
$approval = Invoke-Api -Method POST -Uri "$base/api/v1/approvals" -Token $token -Body @{
    operation = 'PublishConfig'
    resourceType = 'App'
    resourceId = "traffic-$suffix"
    payloadJson = "{`"scopeId`":`"$apolloScope`",`"name`":`"approved release`",`"comment`":`"generated`"}"
    reason = 'traffic generation'
}
$approvalId = ($approval.Content | ConvertFrom-Json).approvalId
Write-Host "approval $approvalId created (pending)"

# Analysis and assistant.
Invoke-Api -Method GET -Uri "$base/api/v1/analysis/configuration" -Token $token | Out-Null
Invoke-Api -Method GET -Uri "$base/api/v1/analysis/services" -Token $token | Out-Null
Invoke-Api -Method GET -Uri "$base/api/v1/analysis/risks" -Token $token | Out-Null
Invoke-Api -Method POST -Uri "$base/api/v1/assistant/ask" -Token $token -Body @{ question = 'which scopes were never published?' } | Out-Null
Write-Host "analysis and assistant queried"

Write-Host "traffic generated; open OpenObserve traces to inspect the span tree"
