#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current','Baseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$baseline = '94188764b72726a9d4df7cff355286a4b2a16c35'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh TEMP child.' }
function PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse ancestor.' }
        $ancestor = $ancestor.Parent
    }
}
PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{issue=1335;control=$Control;baseline=$baseline;status='INCOMPLETE';nativeUnity=$false;window='NOT_USED';failures=@();errors=@()}
function Source([string]$Path, [bool]$Product = $true) {
    if ($Product -and $Control -eq 'Baseline') {
        $lines = & git -C $project show ($baseline + ':' + $Path)
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline $Path" }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $Path))
}
function Root([string]$Text) { return [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot() }
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path,$Text,[Text.UTF8Encoding]::new($false)); $generated.Add($path); return $path
}
$methods = @('ReflectionHash','ReflectionReferenceHash','ReflectionFloatHash','TryDescribeReflectionActor','TryDescribeReflectionShooter',
    'TryResolveReflectionActor','TryResolveReflectionShooter','ApplyReflectionObservation','CaptureNativeReflectionFrame',
    'BeginNativeReflectionInvocation','ProjectileReflectionPrefix','ProjectileReflectionFinalizer','ProjectileReflectionTailFinalizer',
    'BeforeProjectileReflection','CompleteProjectileReflection','FinishProjectileReflection','ClassifyClientReflectionProjection',
    'RememberClientReflectionProjections','RememberClientReflectionProjection','ReflectionWorldRememberedProjection','ReflectionLeasePeer',
    'ForwardClientReflectionRequest','HandleProjectileReflectionGrant','ExecuteGrantedClientReflection','ReflectionParentMatches',
    'RunGrantedReflectionTail','ApplyGrantedClientReflection','RestoreGrantedClientReflection','CaptureGrantedClientReflection',
    'ClientReflectionGrantedExecution','TryDeferProjectionEntry','ReflectionEntryGuardAllows','ReadReflectionEntryFields','ClientReflectionEntryAbortable',
    'HandleProjectileReflectionResult','RememberClientReflectionResultTrace','RetryClientReflectionReports','RetireClientReflectionExecution',
    'PruneClientReflectionReports','ForgetClientReflectionReport')
$complete = @('EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerTransport.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs','EtgMultiplayerProjectileReflectionObservation.cs','EtgMultiplayerProjectileReflectionState.cs',
    'EtgMultiplayerProjectileReflectionAgunim.cs','EtgMultiplayerProjectileReflectionReplicaState.cs','EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs','EtgMultiplayerProjectileReflectionCallers.cs')
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
    $sources = [Collections.Generic.List[string]]::new()
    foreach ($name in $complete) { $sources.Add((Generated $name (Source ('src/' + $name)))) }
    $text = Source 'src/EtgMultiplayerProjectileReflectionNative.cs'
    $parts = [Collections.Generic.List[string]]::new()
    foreach ($node in (Root $text).DescendantNodes()) {
        if ($node.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { continue }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -or
            ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $methods -ccontains $node.Identifier.ValueText)) {
            $parts.Add($text.Substring($node.Span.Start,$node.Span.Length))
            $spans.Add([ordered]@{file='src/EtgMultiplayerProjectileReflectionNative.cs';member=$node.Identifier.ValueText;line=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1})
        }
    }
    foreach ($selection in @(@('src/EtgMultiplayerProjectileReflectionTransport.cs','QueueProjectileReflectionMessage'),
        @('src/EtgMultiplayerProjectilePooling.cs','RestoreReusedComponentState'),
        @('src/EtgMultiplayerProjectilePooling.cs','RestorePooledCollisionIgnoreDeltas'),
        @('src/EtgMultiplayerProjectilePooling.cs','ForgetReusedProjectileIdentity'),
        @('src/EtgMultiplayerProjectilePooling.cs','ClearPooledProjectileState'),
        @('src/EtgMultiplayerProjectilePooling.cs','ForgetPooledProjectileState'),
        @('src/EtgMultiplayerProjectilePooling.cs','TryReturnProjectileToPool'),
        @('src/EtgMultiplayerProjectiles.cs','DestroyRemoteProjectile'))) {
        $text = Source $selection[0]
        $node = @((Root $text).DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $selection[1]
        })
        if ($node.Count -ne 1) { throw "Missing selected method $($selection[1])" }
        $parts.Add($text.Substring($node[0].Span.Start,$node[0].Span.Length))
        $spans.Add([ordered]@{file=$selection[0];member=$selection[1];line=$node[0].GetLocation().GetLineSpan().StartLinePosition.Line+1})
    }
    $sources.Add((Generated 'native-slice.cs' ('using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '}}')))
    $scalars = [Collections.Generic.List[string]]::new()
    foreach ($name in @('ProjectileReflectionNativeTests.cs','ProjectileReflectionAgunimStateTests.cs','ProjectileReflectionLifetimeTests.cs')) {
        $text = Source ('tests/' + $name) $false
        foreach ($node in (Root $text).Members) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $node.Name.ToString() -ceq 'EtgMultiplayer') { continue }
            if ($node.Identifier.ValueText -in @('ReflectionNativeTestEntry','ProjectileReflectionLifetimeTests')) { continue }
            $scalar = $text.Substring($node.Span.Start,$node.Span.Length)
            if ($name -eq 'ProjectileReflectionLifetimeTests.cs' -and $node.Identifier.ValueText -ceq 'SpawnManager') {
                $scalar = $scalar.Replace('private static readonly LifetimePool pool',
                    'public static bool Despawn(GameObject gameObject) { return ReflectionGrantPoolBoundary.Returned(gameObject); } private static readonly LifetimePool pool')
            }
            if ($name -eq 'ProjectileReflectionLifetimeTests.cs' -and $node.Identifier.ValueText -ceq 'PixelCollider') {
                $scalar = 'public sealed partial class PixelCollider { public int CollisionLayerIgnoreOverride; }'
            }
            if ($name -eq 'ProjectileReflectionLifetimeTests.cs' -and $node.Identifier.ValueText -ceq 'Gun') {
                $scalar = $scalar.Replace('public sealed class Gun', 'public sealed partial class Gun')
            }
            $scalars.Add($scalar)
        }
    }
    $sources.Add((Generated 'scalars.cs' ('using System; using System.Collections.Generic; using System.Linq; using System.Runtime.CompilerServices; using UnityEngine;' + ($scalars -join "`n") +
        'public sealed partial class Projectile { public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; } public void GetComponentsInChildren<T>(bool includeInactive, List<T> output) { output.Clear(); } }')))
    $sources.Add((Join-Path $PSScriptRoot 'ReflectionGrantLifetimeTests.cs'))
    $libraries = foreach ($name in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
        $path = Join-Path $Out $name; Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $path; $generated.Add($path); $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($path in @(@('mscorlib.dll','System.dll','System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),$null,$path)) }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('ReflectionGrantLifetimeEntry')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ReflectionGrantLifetime',$trees.ToArray(),$references.ToArray(),$options)
    $exe = Join-Path $Out 'ReflectionGrantLifetime.exe'; $generated.Add($exe)
    $stream = [IO.File]::Create($exe)
    try { $emit = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'),[string[]]@($emit.Diagnostics | ForEach-Object ToString))
    $result.compileSuccess = $emit.Success
    if (-not $emit.Success) { throw 'Compile failure is not a behavior negative control.' }
    if ($CompileOnly) { $result.status = 'COMPILED_NOT_RUN' } else {
        $start = [Diagnostics.ProcessStartInfo]::new($exe); $start.WorkingDirectory=$Out; $start.UseShellExecute=$false; $start.CreateNoWindow=$true
        $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
        $process = [Diagnostics.Process]::new(); $process.StartInfo=$start
        try {
            if (-not $process.Start()) { throw 'Fixture did not start.' }
            $stdout=$process.StandardOutput.ReadToEndAsync(); $stderr=$process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
            $result.testExit=$process.ExitCode
        } finally {
            [IO.File]::WriteAllText((Join-Path $Out 'test.log'),$stdout.GetAwaiter().GetResult())
            [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'),$stderr.GetAwaiter().GetResult()); $process.Dispose()
        }
        $lines=[IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $names=@('normal-grant','same-id-keeps-pending-request','same-id-next-request-keeps-sequence',
            'restore-rebound-without-retirement','remove-pool-reuse-old-grant','reuse-with-live-old-mapping',
            'new-id-request-and-duplicate','report-survives-retirement','executing-token-retired',
            'execution-retirement-keeps-final-report','scope-clear-releases-pending','failed-materialization-releases-pending')
        $outcomes=@($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $summary=@($lines | Where-Object { $_ -match '^REFLECTION_GRANT_LIFETIME ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^REFLECTION_GRANT_LIFETIME cases=12 failures=(\d+) errors=0$' -or
            $outcomes.Count -ne $names.Count -or @(Compare-Object $names @($outcomes | ForEach-Object { ($_ -split ' ',3)[1] })).Count) { throw 'Incomplete cases or runtime error.' }
        $result.failures=@($outcomes | Where-Object { $_ -match '^FAIL ' }); $result.errors=@($outcomes | Where-Object { $_ -match '^ERROR ' })
        $expected=@('FAIL restore-rebound-without-retirement | Rebound projection restored stale pre-state.',
            'FAIL remove-pool-reuse-old-grant | Old grant mutated reused projectile.',
            'FAIL reuse-with-live-old-mapping | Reborrow did not retire stale grant.',
            'FAIL new-id-request-and-duplicate | New id request remained blocked.',
            'FAIL report-survives-retirement | Report tracker retains execution object.',
            'FAIL executing-token-retired | Retired endpoint granted new incarnation.',
            'FAIL execution-retirement-keeps-final-report | Execution report retains retired object.',
            'FAIL scope-clear-releases-pending | Scope clear retained pending execution.',
            'FAIL failed-materialization-releases-pending | Failed materialization retained execution references.')
        if ($Control -eq 'Baseline') {
            if ($result.testExit -ne 1 -or @(Compare-Object $expected $result.failures).Count) { throw 'Baseline failure set mismatch.' }
            $result.status='EXPECTED_BASELINE_FAILURES'
        } else {
            if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Current behavior failed.' }
            $result.status='PASS_OFFLINE'
        }
    }
} catch { $failed=$true; $result.status='FAIL'; $result.error=$_.Exception.Message } finally {
    try {
        PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Output owner changed.' }
        $live=@(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out+'\',[StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($Out+'\',[StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($live.Count) { throw 'Output has active consumers.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $Out) { throw 'Output escape.' }
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item=Get-Item -LiteralPath $path -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Generated file changed.' }
            Remove-Item -LiteralPath $path
        }
        $result.cleanup='Removed generated source/EXE/DLL; retained logs, spans and result.'
    } catch { $failed=$true; $result.cleanup='BLOCKED: '+$_.Exception.Message }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 5
}
if ($failed) { throw 'ReflectionGrantLifetime fixture failed; inspect retained logs.' }
