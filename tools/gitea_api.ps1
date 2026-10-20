#requires -Version 7.0

<#
.SYNOPSIS
    本项目 Gitea API 的安全调用助手：只允许本项目路径，令牌只从 Windows 凭据管理器读取。

.DESCRIPTION
    通用用法与原行为一致：
        -ApiPath <路径> [-Method GET|POST|PATCH|PUT|DELETE] [-Body <hashtable>] [-UploadFile <文件>]
    -Method 原来只允许 GET/POST/PATCH，本版本增加 PUT / DELETE，供需要 PUT/DELETE 的端点使用。

    标签封装（新增，与通用用法互斥，不需要 -ApiPath）：
        -Issue <编号> -RemoveLabel <名字[,名字...]>
            先 GET .../issues/<编号>/labels 取每个名字对应的标签 id，再逐个
            DELETE .../issues/<编号>/labels/<id>；任一名字当前不存在时，在删除任何标签前报错。
        -Issue <编号> -ReplaceLabels <名字[,名字...]>
            PUT .../issues/<编号>/labels，正文为 {"labels":["名字",...]}，按 Gitea 语义整体替换该票标签。

    标签名可写成 PowerShell 数组（-RemoveLabel 'a','b'），也可写成逗号分隔的单字符串（-RemoveLabel 'a,b'）。

    凭据仍通过 git credential fill 从 Windows 凭据管理器读取；脚本不打印、不落盘令牌。
    响应仍是 Invoke-RestMethod 解析后的对象。

.PARAMETER Method
    HTTP 方法，默认 GET；有效值 GET/POST/PATCH/PUT/DELETE。标签封装模式由脚本决定方法。

.PARAMETER ApiPath
    以 repos/admin/etg-multiplayer-mod 开头的 API 路径（可带查询串）。通用模式必填。

.PARAMETER Body
    通用模式的 JSON 正文（hashtable）。标签封装模式不接受。

.PARAMETER UploadFile
    通用模式且仅 Release 附件端点使用的上传文件。标签封装模式不接受。

.PARAMETER Issue
    标签封装模式的目标 Issue 编号（正整数）。

.PARAMETER RemoveLabel
    要移除的标签名（数组或逗号分隔字符串）。

.PARAMETER ReplaceLabels
    替换后的完整标签名列表（数组或逗号分隔字符串）。

.EXAMPLE
    ./tools/gitea_api.ps1 -ApiPath 'repos/admin/etg-multiplayer-mod/issues/19/labels'

.EXAMPLE
    ./tools/gitea_api.ps1 -Issue 19 -RemoveLabel 'lane-active'

.EXAMPLE
    ./tools/gitea_api.ps1 -Issue 19 -ReplaceLabels '完整目标','卡住了'

.EXAMPLE
    ./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/issues/19/comments' -Body @{ body = '正文' }
#>
[CmdletBinding(DefaultParameterSetName = 'Raw')]
param(
    [ValidateSet('GET', 'POST', 'PATCH', 'PUT', 'DELETE')]
    [string]$Method = 'GET',
    [Parameter(Mandatory = $true, ParameterSetName = 'Raw')]
    [string]$ApiPath,
    [hashtable]$Body,
    [string]$UploadFile,
    [Parameter(Mandatory = $true, ParameterSetName = 'RemoveLabel')]
    [Parameter(Mandatory = $true, ParameterSetName = 'ReplaceLabels')]
    [ValidateRange(1, 2147483647)]
    [int]$Issue,
    [Parameter(Mandatory = $true, ParameterSetName = 'RemoveLabel')]
    [string[]]$RemoveLabel,
    [Parameter(Mandatory = $true, ParameterSetName = 'ReplaceLabels')]
    [string[]]$ReplaceLabels
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$prefix = 'repos/admin/etg-multiplayer-mod'

function ConvertTo-LabelNameList {
    param([string[]]$Values)
    $names = [Collections.Generic.List[string]]::new()
    foreach ($value in $Values) {
        if ([string]::IsNullOrWhiteSpace($value)) { continue }
        foreach ($part in ($value -split ',')) {
            $name = $part.Trim()
            if ($name -and -not $names.Contains($name)) { [void]$names.Add($name) }
        }
    }
    return ,$names.ToArray()
}

$labelMode = $PSCmdlet.ParameterSetName
$labelNames = @()
if ($labelMode -ne 'Raw') {
    if ($PSBoundParameters.ContainsKey('Method')) {
        throw '标签封装模式由脚本决定 HTTP 方法，不要再显式传 -Method。'
    }
    if ($PSBoundParameters.ContainsKey('Body')) {
        throw '标签封装模式不接受 -Body；请用 -ReplaceLabels 传标签名。'
    }
    if ($PSBoundParameters.ContainsKey('UploadFile')) {
        throw '标签封装模式不接受 -UploadFile。'
    }
    if ($labelMode -eq 'RemoveLabel') {
        $labelNames = ConvertTo-LabelNameList -Values $RemoveLabel
        if ($labelNames.Count -eq 0) { throw '-RemoveLabel 至少需要一个非空标签名。' }
    } else {
        $labelNames = ConvertTo-LabelNameList -Values $ReplaceLabels
        if ($labelNames.Count -eq 0) { throw '-ReplaceLabels 至少需要一个非空标签名。' }
        $Body = @{ labels = $labelNames }
        $Method = 'PUT'
    }
    # 构造出的路径仍走下面的白名单校验。
    $ApiPath = "$prefix/issues/$Issue/labels"
}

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

function Invoke-GiteaApi {
    param(
        [Parameter(Mandatory = $true)][string]$RequestMethod,
        [Parameter(Mandatory = $true)][string]$RequestPath,
        [hashtable]$RequestBody,
        [IO.FileInfo]$Attachment,
        [Parameter(Mandatory = $true)][string]$Token
    )
    $parameters = @{
        Uri = "http://192.168.5.4:51873/api/v1/$RequestPath"
        Method = $RequestMethod
        Headers = @{ Authorization = "token $Token" }
        TimeoutSec = 60
        MaximumRedirection = 0
    }
    if ($null -ne $Attachment) {
        $parameters.Form = @{ attachment = $Attachment }
    } elseif ($null -ne $RequestBody) {
        $parameters.Body = $RequestBody | ConvertTo-Json -Depth 20 -Compress
        $parameters.ContentType = 'application/json; charset=utf-8'
    }
    Invoke-RestMethod @parameters
}

$request = "protocol=http`nhost=192.168.5.4:51873`npath=admin/etg-multiplayer-mod.git`nusername=admin`n`n"
$oldPrompt = $env:GIT_TERMINAL_PROMPT
$oldInteractive = $env:GCM_INTERACTIVE
$credentialLines = $null
$credential = $null
$token = $null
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
    $token = [string]$credential.password

    if ($labelMode -eq 'RemoveLabel') {
        $current = @(Invoke-GiteaApi -RequestMethod 'GET' -RequestPath $ApiPath -Token $token | ForEach-Object { $_ })
        $idByName = @{}
        foreach ($label in $current) {
            if ($null -ne $label -and $label.name) {
                $idByName[[string]$label.name] = [long]$label.id
            }
        }
        $missing = @($labelNames | Where-Object { -not $idByName.ContainsKey($_) })
        if ($missing.Count -gt 0) {
            $available = (@($idByName.Keys) | Sort-Object) -join '、'
            throw "Issue #$Issue 当前标签中没有：$($missing -join '、')；未删除任何标签。当前标签：$available"
        }
        foreach ($name in $labelNames) {
            $labelId = [long]$idByName[$name]
            $null = Invoke-GiteaApi -RequestMethod 'DELETE' -RequestPath "$prefix/issues/$Issue/labels/$labelId" -Token $token
            [pscustomobject]@{ action = 'removed'; issue = $Issue; label = $name; labelId = $labelId }
        }
    } else {
        Invoke-GiteaApi -RequestMethod $Method -RequestPath $ApiPath -RequestBody $Body -Attachment $attachment -Token $token
    }
} finally {
    $credentialLines = $null
    $credential = $null
    $token = $null
    $env:GIT_TERMINAL_PROMPT = $oldPrompt
    $env:GCM_INTERACTIVE = $oldInteractive
}
