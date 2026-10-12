#requires -Version 7.0
<#
维护者取回入口。默认不触网；真实请求需显式 -AllowNetwork，并先获相应授权。
候选 etgm-diagnostic/1 合同及边界见 docs/current/issue19-fetch-offline-20261012.md。
不带真实凭据参数，不读游戏日志。独立机器只需 PS7、Git Credential Manager 与用户级安全凭据。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Id,
    [string]$OutDir,
    [string]$OutputRoot=(Join-Path (Get-Location).Path 'local'),
    [switch]$Keep,
    [switch]$AllowNetwork,
    [scriptblock]$Transport,
    [Threading.CancellationToken]$CancellationToken=[Threading.CancellationToken]::None
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'diagnostic_log_core.ps1')
if ($Transport -and $AllowNetwork) { throw 'DIAG_CHOOSE_OFFLINE_OR_NETWORK' }
if (!$Transport -and !$AllowNetwork) { throw 'DIAG_NETWORK_NOT_AUTHORIZED_USE_EXPLICIT_ALLOWNETWORK' }
$owned=$false
try {
    if (!$Transport) {
        . (Join-Path $PSScriptRoot 'diagnostic_log_transport.ps1')
        $Transport=New-DiagnosticFeishuTransport; $owned=$true
    }
    $result=Invoke-DiagnosticFetch -Id $Id -OutputRoot $OutputRoot -OutDir $OutDir -Keep:$Keep -Transport $Transport -CancellationToken $CancellationToken
    # 只输出脱敏回执，不输出原始日志、远端名字、认证响应或 token。
    $result
} finally {
    if ($owned) { & $Transport 'Dispose' @{} ([Threading.CancellationToken]::None) }
}
