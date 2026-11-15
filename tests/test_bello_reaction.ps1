param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceRevision = '',
    [string]$NativeSourceDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$managed = Join-Path $game 'EtG_Data/Managed'
$core = Join-Path $game 'BepInEx/core'
if (-not $NativeSourceDirectory) { $NativeSourceDirectory = Join-Path $game 'multiplayer_mod/decompiled' }
$nativePath = Join-Path (Resolve-Path -LiteralPath $NativeSourceDirectory).Path 'BaseShopController.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'C# 5 compiler required' }
$revision = ''
if ($SourceRevision) {
    $revision = & git -C $project rev-parse --verify ($SourceRevision + '^{commit}')
    if ($LASTEXITCODE -ne 0) { throw "Unknown source revision: $SourceRevision" }
    $revision = [string]$revision
}

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse path: $cursor"
            }
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Source-Text([string]$RelativePath) {
    if (-not $revision) { return Get-Content -LiteralPath (Join-Path $project $RelativePath) -Raw }
    $text = & git -C $project show ('{0}:{1}' -f $revision, $RelativePath)
    if ($LASTEXITCODE -ne 0) { throw "Missing source in revision: $RelativePath" }
    return $text -join "`n"
}
function Native-Member([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Native member must be unique: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 1
    for ($finish = $brace + 1; $finish -lt $Text.Length -and $depth -gt 0; $finish++) {
        if ($Text[$finish] -eq '{') { $depth++ }
        if ($Text[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "Unbalanced native member: $Signature" }
    return $Text.Substring($start, $finish - $start)
}

$output = [IO.Path]::GetFullPath($OutputDirectory)
$temporaryRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd([IO.Path]::DirectorySeparatorChar)
if (-not [IO.Path]::GetDirectoryName($output).Equals($temporaryRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output directory must be a fresh direct child of TEMP'
}
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
Assert-NoReparse $output
$null = New-Item -ItemType Directory -Path $output
$scratch = Join-Path $output 'scratch'
$null = New-Item -ItemType Directory -Path $scratch
$scratchOwner = (Get-Acl -LiteralPath $scratch).Owner
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$result = [ordered]@{
    issue = 1002
    sourceRevision = $(if ($revision) { $revision } else { 'working-tree' })
    sourceDirectory = $project
    gameDirectory = $game
    nativeSource = $nativePath
    outputDirectory = $output
    status = 'NOT_RUN'
    compileExit = $null
    testExit = $null
    apiCompileExit = $null
    cleanup = 'NOT_RUN'
    nativeUnityExecution = $false
    realHarmony = $true
    boundaries = @(
        'Actual Bello product and wire source execute; SourceRevision selects only product sources, keeping the current fixture.'
        'Native state, theft chance/success/failure, Update, PlayerFired, BeginState, EndState, LockItems and OnProjectileCreated are extracted unchanged; real Harmony installs product hooks.'
        'Unity objects, animation completion, assets, FSM events, stock side effects and transport are fixtures; this is not native acceptance.'
        'Future empty-shop initialization uses the real Gone setter with the state selected by native Start; Start/DoSetup and asset spawning are not executed.'
        'API compilation uses explicit installed game references; no full-plugin build, game execution, deployment or save writes.'
    )
}
$failure = $null
try {
    $sources = @()
    foreach ($relative in @('src/EtgMultiplayerBelloReaction.cs', 'src/EtgMultiplayerBelloReactionWire.cs')) {
        $destination = Join-Path $scratch (Split-Path -Leaf $relative)
        Set-Content -LiteralPath $destination -Value (Source-Text $relative) -Encoding utf8NoBOM
        $sources += $destination
    }
    $protocol = [regex]::Match((Source-Text 'src/EtgMultiplayerProtocol.cs'), 'public const byte Revision = (\d+);')
    if (-not $protocol.Success) { throw 'Missing product protocol revision' }
    $protocolSource = Join-Path $scratch 'BelloProtocol.cs'
    Set-Content -LiteralPath $protocolSource -Encoding utf8NoBOM -Value (
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = ' +
        $protocol.Groups[1].Value + '; } }')
    $nativeText = Get-Content -LiteralPath $nativePath -Raw
    $attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
    $nativeMembers = @('private void Update()', 'public void NotifyStealFailed()', 'private void PlayerFired()',
        'private void BeginState(ShopState state)', 'private void EndState(ShopState state)',
        'private void LockItems()', 'private void OnProjectileCreated(Projectile projectile)',
        'public void NotifyStealSucceeded()', 'public bool AttemptToSteal()')
    $nativeProperties = @('private ShopState State', 'public float StealChance', 'public int ItemsStolen')
    $native = [Text.StringBuilder]::new()
    $null = $native.AppendLine('using System; using Dungeonator; using UnityEngine; using HutongGames.PlayMaker.Actions; public sealed partial class BaseShopController {')
    foreach ($signature in $nativeProperties) {
        $property = Native-Member $nativeText $signature
        $property = $property -replace '(\b(?:protected\s+)?(?:get|set))\s*\{', "$attribute `$1 {"
        $null = $native.AppendLine($property)
    }
    foreach ($signature in $nativeMembers) {
        $null = $native.AppendLine($attribute + (Native-Member $nativeText $signature))
    }
    $null = $native.AppendLine('}')
    $nativeSource = Join-Path $scratch 'BelloNativeMethods.cs'
    Set-Content -LiteralPath $nativeSource -Value $native.ToString() -Encoding utf8NoBOM
    $result.nativeMembers = $nativeProperties + $nativeMembers
    $fixtureSource = Join-Path $scratch 'BelloReactionTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BelloReactionTests.cs') -Destination $fixtureSource
    foreach ($library in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $library) -Destination $scratch
    }
    $executable = Join-Path $scratch 'BelloReactionTests.exe'
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        ('/out:"{0}"' -f $executable), ('/r:"{0}"' -f (Join-Path $scratch '0Harmony.dll')))
    $arguments += @($sources + @($protocolSource, $fixtureSource, $nativeSource) | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $scratch -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) {
        $result.status = 'COMPILE_FAILED'
        throw "Bello fixture compilation failed: $output/compile.log"
    }
    $test = Start-Process -FilePath $executable -WorkingDirectory $scratch -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'tests.log') -RedirectStandardError (Join-Path $output 'tests.err.log')
    $processes.Add($test)
    $result.testExit = $test.ExitCode
    Get-Content -LiteralPath (Join-Path $output 'tests.log')
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'PlayMaker.dll') |
        ForEach-Object { '/r:"{0}"' -f (Join-Path $managed $_) }
    $references += '/r:"{0}"' -f (Join-Path $core '0Harmony.dll')
    $apiArguments = @('/noconfig', '/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/nostdlib+',
        '/target:library', ('/out:"{0}"' -f (Join-Path $scratch 'BelloReactionRealApi.dll'))) + $references
    $apiArguments += @($sources + @($protocolSource, (Join-Path $PSScriptRoot 'BelloReactionRealApi.cs')) |
        ForEach-Object { '"{0}"' -f $_ })
    $api = Start-Process -FilePath $compiler -ArgumentList $apiArguments -WorkingDirectory $scratch -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'api-compile.log') -RedirectStandardError (Join-Path $output 'api-compile.err.log')
    $processes.Add($api)
    $result.apiCompileExit = $api.ExitCode
    $result.status = if ($test.ExitCode -eq 0 -and $api.ExitCode -eq 0) { 'PASSED' } else { 'FAILED' }
} catch {
    $failure = $_
    if ($result.status -eq 'NOT_RUN') { $result.status = 'ERROR' }
    $result.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still running: $($process.Id)" }
        }
        $resolvedScratch = [IO.Path]::GetFullPath($scratch)
        if (-not $resolvedScratch.StartsWith($output + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Cleanup target is outside this run: $resolvedScratch"
        }
        Assert-NoReparse $resolvedScratch
        if ((Get-Acl -LiteralPath $resolvedScratch).Owner -ne $scratchOwner) { throw 'Scratch owner changed' }
        foreach ($item in Get-ChildItem -LiteralPath $resolvedScratch -Recurse -Force) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($item.FullName)" }
        }
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output ("BELLO_RESULT={0} status={1} cleanup={2}" -f (Join-Path $output 'result.json'), $result.status, $result.cleanup)
}
if ($null -ne $failure) { throw $failure }
if ($result.status -ne 'PASSED') { exit 1 }
