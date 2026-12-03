#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [ValidateSet('none','missing-destroy')][string]$NegativeControl = 'none',
    [switch]$CompileOnly,
    [string]$ParserDirectory = $PSHOME,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$baseline = '94188764b72726a9d4df7cff355286a4b2a16c35'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[object]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('queue-full-tick-recovery', 'duplicate-full-request', 'duplicate-recovery-no-promote',
    'reliable-grant-retry', 'ordinary-one-round', 'retired-no-old-grant', 'floor-change-no-old-grant',
    'clear-no-old-grant', 'new-channel-no-old-grant')
if ($Control -eq 'Current') { $cases += 'H3-retirement-preserves-pooled-stable' }
$expectedFailures = @(
    'FAIL queue-full-tick-recovery | grant missing after capacity recovery',
    'FAIL duplicate-full-request | in-flight request was not recognized before stale lease check',
    'FAIL duplicate-recovery-no-promote | grant missing after capacity recovery',
    'FAIL reliable-grant-retry | recovered grant was never sent'
)
$result = [ordered]@{
    issue = 1336; status = 'INCOMPLETE'; sourceHead = $null; control = $Control; baseline = $baseline
    compileSuccess = $false; testExit = $null; outputDirectory = $Out; native = $false; window = 'NOT_USED'
    boundary = 'Complete actual transport tick/receive/dispatch, message codec, reliable delivery, handoff and endpoint; verbatim host Request/Suspend/capture/Grant/Applied/reproduction/Result/retirement methods. Actual 16-item reliable outbox fills and real storage ACKs drain it. Connection handshake/admission, world registration, Unity scalars and physical SendResult sink are explicit models; client native body is an endpoint delegate that constructs reported post-state. ReadHostProjectile and snapshot/lease-query maintenance are excluded sinks, not acceptance evidence. No Unity/Harmony native hook, Steam, full plugin build or complete reflection claim.'
    baselineMode = 'TRUE_94188764_GIT_SHOW_SAME_FIXTURE'; cases = $cases; expectedFailures = $expectedFailures
    failures = @(); errors = @(); error = $null; cleanup = 'NOT_ATTEMPTED'
}
function Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $text = & git -C $project show "${baseline}:src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline product: $Name" }
    return $text -join "`n"
}
function Generated([string]$Name, [string]$Text, [string]$Origin) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    $owned.Add([ordered]@{path=$path;origin=$Origin;
        owner=(Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
    return $path
}
function Root([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'C# source parse failed.' }
    return $tree.GetRoot()
}
function Members([string]$Text, [string]$Path, [string[]]$Names) {
    $classes = @((Root $Text).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($classes.Count -ne 1) { throw "Expected one plugin class: $Path" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0) { throw "Missing product member: $Path/$name" }
        foreach ($node in $nodes) {
            if (-not $seen.Add($node.Span.Start)) { continue }
            $spans.Add([ordered]@{file=$Path;member=$name;start=$node.Span.Start;length=$node.Span.Length;
                line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            $Text.Substring($node.Span.Start, $node.Span.Length)
        }
    }
}
$nativeMembers = @('NativeReflectionSnapshot', 'HostProjectileReflection', 'AdoptedReflectionResult',
    'NativeReflectionCall', 'NativeReflectionQuarantine', 'hostProjectileReflections', 'nativeReflectionQuarantines',
    'projectileReflectionLifetime', 'hostReflectionGrantsSent', 'hostReflectionResultsSent', 'hostReflectionRequestStale',
    'hostReflectionRequestDuplicate', 'hostReflectionRequestForeignOwner', 'hostReflectionReleaseRefused', 'clientReflectionApplied',
    'BindProjectileReflectionInboundHandlers', 'HostReflectionCurrent', 'HostReflectionObjectCurrent',
    'ReflectionHash', 'ReflectionReferenceHash', 'ReflectionFloatHash', 'TryDescribeReflectionActor', 'TryDescribeReflectionShooter',
    'ApplyReflectionObservation', 'CaptureNativeReflection', 'CaptureNativeReflectionFrame', 'SuspendNativeReflection',
    'ResumeNativeReflection', 'FindNativeReflectionQuarantine', 'StopNativeReflectionObject', 'NativeReflectionQuarantined',
    'QuarantineNativeReflection', 'QuarantineUnsettledNativeReflection', 'EnsureHostProjectileReflection',
    'HandleInboundProjectileReflectionAuthority', 'HandleProjectileReflectionRequest', 'HandleProjectileReflectionReleased',
    'ReflectionProjectileOf', 'SendProjectileReflectionGrant', 'HandleProjectileReflectionApplied',
    'FindAdoptedReflectionResult', 'SendProjectileReflectionResult', 'ReproduceGrantedClientReflection',
    'RetireHostProjectileReflection', 'ClearHostProjectileReflections')
if ($Control -eq 'Current') {
    $nativeMembers += @('TrySendPendingProjectileReflectionGrant', 'RetryHostProjectileReflectionGrants')
}
$complete = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionTransport.cs',
    'EtgMultiplayerProjectileReflectionTransportWire.cs')
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $sources = @()
    foreach ($name in $complete) { $sources += Generated $name (Product $name) 'Complete actual product file' }
    $nativeText = Product 'EtgMultiplayerProjectileReflectionNative.cs'
    if ($NegativeControl -eq 'missing-destroy') {
        $anchor = 'if (destroy) DestroyUnsettledHostReflection(p);'
        if (-not $nativeText.Contains($anchor)) { throw 'Missing retirement mutation anchor.' }
        $nativeText = $nativeText.Replace($anchor, '')
    }
    $parts = Members $nativeText 'src/EtgMultiplayerProjectileReflectionNative.cs' $nativeMembers
    $sources += Generated 'HostReflection.cs' ('using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '} }') 'Verbatim host product members'
    foreach ($name in @('ProjectileReflectionGrantQueueStubs.cs', 'ProjectileReflectionGrantQueueTests.cs')) {
        $sources += Generated $name ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))) 'Explicit dedicated fixture'
    }
    $libraries = foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $path
        $owned.Add([ordered]@{path=$path;origin=(Join-Path $CoreDirectory $name);
            owner=(Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
        $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    if ($Control -eq 'Current') { $options = $options.WithPreprocessorSymbols([string[]]@('H3_COMBAT')) }
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ReflectionGrantQueueFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Generated 'ReflectionGrantQueueFixture.exe' '' 'Roslyn output'
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral negative control.' }
    if ($CompileOnly) { $result.status = 'COMPILED_BEHAVIOR_NOT_RUN' }
    else {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
        $stdout = $stderr = $null
        try {
            if (-not $process.Start()) { throw 'Fixture process did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
            $result.testExit = $process.ExitCode
        } finally {
            if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
            if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
            $process.Dispose()
        }
        $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $summary = @($lines | Where-Object { $_ -match '^REFLECTION_GRANT_QUEUE ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^REFLECTION_GRANT_QUEUE cases=(\d+) failures=(\d+) errors=(\d+) native=false$') {
            throw 'Missing complete fixture summary.'
        }
        $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
        $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
        $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
        if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
            @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object) -CaseSensitive).Count -ne 0 -or
            @($actualCases | Sort-Object -Unique).Count -ne $cases.Count -or
            $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or $counts[2] -ne 0) {
            throw 'Incomplete cases or unexpected runtime error; not a negative control.'
        }
        if ($NegativeControl -eq 'missing-destroy') {
            if ($result.testExit -ne 1 -or $result.failures.Count -ne 1 -or
                $result.failures[0] -ne 'FAIL retired-no-old-grant | H3 unsettled reflection survived retirement') {
                throw 'Retirement mutation did not reach its intended assertion.'
            }
            $result.status = 'EXPECTED_PRODUCT_REGRESSION'
        } elseif ($Control -eq 'Baseline') {
            if ($result.testExit -ne 1 -or @(Compare-Object ($expectedFailures | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count -ne 0) {
                throw 'Baseline did not produce exact expected failures and passing controls.'
            }
            $result.status = 'EXPECTED_PRODUCT_REGRESSION'
        } else {
            if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Current fixture failed.' }
            $result.status = 'PASS_OFFLINE_NOT_NATIVE'
        }
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    $canWrite = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escaped TEMP child.' }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Output owner changed.' }
        $canWrite = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $processInfo = $_
            $uses = $processInfo.ExecutablePath -and $processInfo.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $uses -and $processInfo.CommandLine) {
                foreach ($generated in $owned) {
                    if ($processInfo.CommandLine.IndexOf($generated.path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break }
                }
            }
            $processInfo.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        $remove = [Collections.Generic.List[string]]::new()
        foreach ($generated in $owned) {
            $absolute = [IO.Path]::GetFullPath($generated.path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $generated.owner) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_PROVENANCE_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $owned | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'generated-sources.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    [ordered]@{status=$result.status;control=$Control;compileSuccess=$result.compileSuccess;testExit=$result.testExit;
        failures=$result.failures;errors=$result.errors;error=$result.error;cleanup=$result.cleanup;out=$Out} | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Reflection grant queue execution or cleanup failed; inspect retained result/logs.' }
