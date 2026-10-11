#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('GET', 'POST', 'PATCH')]
    [string]$Method = 'GET',
    [Parameter(Mandatory)]
    [string]$ApiPath,
    [hashtable]$Body,
    [string]$UploadFile
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$prefix = 'repos/admin/etg-multiplayer-mod'
if ($ApiPath -notmatch ('^' + [regex]::Escape($prefix) + '(?:$|[/?])') -or
    $ApiPath -match '\\|://|\.\.|%|#') {
    throw '只允许访问本项目的 Gitea API 路径，不接受外部地址或路径跳转。'
}
$attachment = $null
if ($UploadFile) {
    if ($Method -ne 'POST' -or $null -ne $Body -or
        $ApiPath -notmatch ('^' + [regex]::Escape($prefix) + '/releases/[1-9][0-9]*/assets$')) {
        throw '文件上传只允许本项目 Release 附件端点，不能同时指定 JSON 正文。'
    }
    $attachment = Get-Item -LiteralPath $UploadFile -ErrorAction Stop
    $root = [IO.Path]::GetFullPath($projectRoot).TrimEnd('\') + '\'
    if ($attachment.PSIsContainer -or
        -not $attachment.FullName.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) -or
        $attachment.Extension -notin @('.zip', '.sha256') -or
        ($attachment.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw '只上传项目内已审核的 ZIP 或 SHA256 文件，不接受目录、链接或外部路径。'
    }
    $parent = $attachment.Directory
    while ($null -ne $parent -and
        ($parent.FullName + '\').StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw '附件的父目录包含链接，必须先人工核对实际来源。'
        }
        $parent = $parent.Parent
    }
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
    if ($null -ne $attachment) {
        $parameters.Form = @{ attachment = $attachment }
    } elseif ($null -ne $Body) {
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
