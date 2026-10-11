#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('GET', 'POST', 'PATCH')]
    [string]$Method = 'GET',
    [Parameter(Mandatory)]
    [string]$ApiPath,
    [hashtable]$Body
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$prefix = 'repos/admin/etg-multiplayer-mod'
if ($ApiPath -notmatch ('^' + [regex]::Escape($prefix) + '(?:$|[/?])') -or
    $ApiPath -match '\\|://|\.\.|%|#') {
    throw '只允许访问本项目的 Gitea API 路径，不接受外部地址或路径跳转。'
}
$request = "protocol=http`nhost=192.168.5.4:51873`npath=admin/etg-multiplayer-mod.git`nusername=admin`n`n"
$oldPrompt = $env:GIT_TERMINAL_PROMPT
$oldInteractive = $env:GCM_INTERACTIVE
try {
    $env:GIT_TERMINAL_PROMPT = '0'
    $env:GCM_INTERACTIVE = 'never'
    $credentialLines = $request | git -C $projectRoot credential fill
    if ($LASTEXITCODE -ne 0) { throw '无法读取本项目凭据；请先配置 Windows Credential Manager。' }
    $credential = @{}
    foreach ($line in $credentialLines) {
        $pair = $line -split '=', 2
        if ($pair.Count -eq 2) { $credential[$pair[0]] = $pair[1] }
    }
    if (-not $credential.password) { throw '凭据中没有可用令牌。' }
    $parameters = @{
        Uri = "http://192.168.5.4:51873/api/v1/$ApiPath"
        Method = $Method
        Headers = @{ Authorization = "token $($credential.password)" }
        TimeoutSec = 60
        MaximumRedirection = 0
    }
    if ($null -ne $Body) {
        $parameters.Body = $Body | ConvertTo-Json -Depth 20 -Compress
        $parameters.ContentType = 'application/json; charset=utf-8'
    }
    Invoke-RestMethod @parameters
} finally {
    $credentialLines = $null
    $credential = $null
    $env:GIT_TERMINAL_PROMPT = $oldPrompt
    $env:GCM_INTERACTIVE = $oldInteractive
}
