param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$src = [IO.Path]::GetFullPath($SourceDirectory)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $build ('steam-connection-phase-' + [guid]::NewGuid().ToString('N'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
if ([IO.Path]::GetDirectoryName($out) -ne $build -or
    [IO.Path]::GetFileName($out) -notlike 'steam-connection-phase-*') {
    throw 'Output must be a new build/steam-connection-phase-* directory in this worktree.'
}
if (Test-Path -LiteralPath $out) { throw 'Output already exists.' }
Write-Output "STEAM_CONNECTION_PHASE_OUTPUT $out"
$null = New-Item -ItemType Directory -Path $out
$ownedDirectory = Get-Item -LiteralPath $out
$createdAt = $ownedDirectory.CreationTimeUtc
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$compileLog = Join-Path $out 'compile.log'
$testLog = Join-Path $out 'test.log'
$resultPath = Join-Path $out 'result.json'
$result = [ordered]@{
    sourceDirectory = $src
    outputDirectory = $out
    candidate = 'not-run'
    negativeControl = 'not-run'
    cleanup = 'not-run'
    boundary = 'Offline composition only; SDK queries, the no-ICE routing policy and gameplay side effects are stubs.'
}
$failure = $null

function Get-ProductMethod([string]$Body, [string]$Name, [int]$Count = 1) {
    $pattern = '(?ms)^        (?:private|public|internal) [^\r\n]*\b' + [regex]::Escape($Name) + '\([^\r\n]*\).*?^        \}'
    $found = [regex]::Matches($Body, $pattern)
    if ($found.Count -ne $Count) { throw "Method extraction mismatch: $Name ($($found.Count))" }
    return ($found.Value -join "`r`n")
}

try {
    $bridge = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerSteamBridge.cs'))
    $directory = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerSteamDirectory.cs'))
    $lobby = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerSteamLobby.cs'))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add("using System; using System.Collections.Generic; using System.Globalization; using Steamworks;`r`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
    foreach ($name in @('StartSteamClientConnect', 'FailSteamConnectAttempt', 'HandleSteamSocketsEvent',
        'CompleteSteamClientBinding', 'SteamIdText')) {
        $pieces.Add((Get-ProductMethod $bridge $name))
    }
    $pieces.Add((Get-ProductMethod $directory 'IsActualSteamMember' 2))
    $pieces.Add((Get-ProductMethod $directory 'IsExpectedSteamMember'))
    $pieces.Add((Get-ProductMethod $directory 'ExpectedSteamLobbyMember'))
    $pieces.Add((Get-ProductMethod $directory 'RefreshSteamMembership'))
    foreach ($field in @('SteamMembershipRefreshSeconds', 'steamMembershipSnapshot', 'steamMembershipOrder',
        'steamMembershipNames', 'steamMembershipRefreshAt', 'steamMembershipLobby',
        'steamMembershipSession', 'steamMembershipOperation', 'steamMembershipPublishedVersion')) {
        $declaration = [regex]::Matches($directory, '(?m)^        private [^\r\n]*\b' + $field + '\b[^;]*;')
        if ($declaration.Count -ne 1) { throw "Field extraction mismatch: $field" }
        $pieces.Add($declaration[0].Value)
    }
    $pieces.Add('} }')
    $methodsPath = Join-Path $out 'ConnectionProductMethods.cs'
    $generated.Add($methodsPath)
    [IO.File]::WriteAllText($methodsPath, ($pieces -join "`r`n"))

    # 负控只回退内存副本的连接相位许可，不动源文件或 AdmitPeer。
    $expectedPeer = Get-ProductMethod $lobby 'ExpectedLobbyMember'
    $oldExpectedPeer = $expectedPeer
    foreach ($phase in @('OpeningTransport', 'Reconnecting')) {
        $pattern = '\s*&& Phase != SteamLobbyPhase\.' + $phase + '\b'
        if ([regex]::Matches($oldExpectedPeer, $pattern).Count -ne 1) {
            throw "Negative-control phase extraction mismatch: $phase"
        }
        $oldExpectedPeer = [regex]::Replace($oldExpectedPeer, $pattern, '')
    }
    $negativePath = Join-Path $out 'LobbyBeforePhaseFix.cs'
    $generated.Add($negativePath)
    [IO.File]::WriteAllText($negativePath, $lobby.Replace($expectedPeer, $oldExpectedPeer))
    $commonSources = @(
        'EtgMultiplayerTransport.cs', 'EtgMultiplayerSteamSocketsTransport.cs',
        'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerSteamSocketsNative.cs',
        'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerSteamConnectFlow.cs', 'EtgMultiplayerSteamParticipantBindings.cs'
    ) | ForEach-Object { Join-Path $src $_ }
    $commonSources += @(
        (Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'),
        (Join-Path $PSScriptRoot 'SteamConnectionRoomPolicyStub.cs'),
        (Join-Path $PSScriptRoot 'SteamConnectionPhaseTests.cs'), $methodsPath
    )
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($mode in @('candidate', 'negativeControl')) {
        $exe = Join-Path $out ($mode + '.exe')
        $generated.Add($exe)
        $lobbySource = if ($mode -eq 'candidate') { Join-Path $src 'EtgMultiplayerSteamLobby.cs' } else { $negativePath }
        $compile = @(& $compiler -nologo -noconfig -codepage:65001 -langversion:5 -target:exe -r:System.dll -r:System.Core.dll "-out:$exe" @commonSources $lobbySource 2>&1)
        $compileExit = $LASTEXITCODE
        @("[$mode] compile exit=$compileExit") + $compile | Add-Content -LiteralPath $compileLog -Encoding utf8
        $compile | ForEach-Object { Write-Output $_ }
        $result[$mode + 'CompileExit'] = $compileExit
        if ($compileExit -ne 0) { $result[$mode] = 'blocked'; throw "$mode compilation failed." }
        $test = if ($mode -eq 'candidate') { @(& $exe 2>&1) } else { @(& $exe 'phase-only' 2>&1) }
        $testExit = $LASTEXITCODE
        @("[$mode] test exit=$testExit") + $test | Add-Content -LiteralPath $testLog -Encoding utf8
        $test | ForEach-Object { Write-Output $_ }
        $result[$mode + 'TestExit'] = $testExit
        if ($mode -eq 'candidate') {
            $ok = $testExit -eq 0 -and $test -contains 'STEAM_CONNECTION_PHASE_RESULT pass=10 fail=0'
        } else {
            $ok = $testExit -eq 1 -and $test -contains 'STEAM_CONNECTION_PHASE_RESULT pass=0 fail=2' -and
                $test -contains 'FAIL P01 opening-transport-binding' -and
                $test -contains 'FAIL P02 reconnecting-binding'
        }
        $result[$mode] = if ($ok) { 'passed' } else { 'failed' }
    }
    if ($result.candidate -ne 'passed' -or $result.negativeControl -ne 'passed') {
        throw 'Steam connection phase regression failed; see test.log.'
    }
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    # 只清理由本次新目录生成的明确文件；不碰 local 或任何产品输入。
    try {
        $current = Get-Item -LiteralPath $out
        if ($current.FullName -ne $out -or $current.CreationTimeUtc -ne $createdAt) {
            throw 'Output ownership changed.'
        }
        for ($ancestor = $current; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Reparse ancestor: $($ancestor.FullName)"
            }
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output owner changed.' }
        $active = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($active.Count -ne 0) { throw 'A generated executable is still running.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $out -or $item.PSIsContainer -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Generated file ownership not confirmed: $path"
            }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner changed: $path" }
        }
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false }
        }
        $result.cleanup = 'passed'
        $result.retained = @('compile.log', 'test.log', 'result.json')
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupReason = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $resultPath -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'STEAM_CONNECTION_PHASE_CHECK passed (candidate and expected pre-fix failures)'
