#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory = $PSHOME,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [switch]$CompileOnly,
    [switch]$InstallOnly,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
if ($CompileOnly -and $InstallOnly) { throw 'CompileOnly and InstallOnly are separate modes.' }
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$baseline = '1096cf83793d6df10c166e3690106857c580abe6'
$result = [ordered]@{
    issue = 1325; status = 'INCOMPLETE'; source = $project; baseline = $baseline
    compileOnly = [bool]$CompileOnly; installOnly = [bool]$InstallOnly; native = $false; window = 'NOT_USED'
    compilerOptimization = 'Release /optimize+'
    boundary = 'Actual complete Callers, extracted Native members including Before/Forward/Grant/Execute/Apply/report tracking, complete codecs/handoff/delivery and actual Queue. Unity scalars and native reflection/parent bodies are explicit models. Peer admission and world registration are fixture boundaries; host-only product branches throw if reached. No game, network, full-plugin or native sword-body claim.'
    suites = @(); staticReview = @(); cleanup = 'NOT_ATTEMPTED'
}
$cases = @('completed-sword-releases-parent', 'report-tracker-releases-invocation-context',
    'duplicate-request-skips-encoding', 'failed-enqueue-releases-parent',
    'sword-siblings-finish-in-reverse-order', 'whole-passive-replays-once-with-recorded-guard',
    'agunim-parent-and-scalars-survive-retirement', 'range-siblings-preserve-postprocess',
    'report-retry-and-next-request-keep-sequence', 'failed-body-reports-without-retaining-parent')
$baselineFailures = [ordered]@{
    'completed-sword-releases-parent' = 'Completed sword parent remains rooted.'
    'report-tracker-releases-invocation-context' = 'Report tracker retains invocation context.'
    'duplicate-request-skips-encoding' = 'In-flight request was encoded again.'
    'failed-enqueue-releases-parent' = 'Failed enqueue retains a sword parent.'
    'failed-body-reports-without-retaining-parent' = 'Failed report retains invocation context.'
}
$complete = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionCallers.cs')
$nativeMethods = @('ReflectionHash', 'ReflectionReferenceHash', 'ReflectionFloatHash',
    'TryDescribeReflectionActor', 'TryDescribeReflectionShooter', 'TryResolveReflectionActor',
    'TryResolveReflectionShooter', 'ApplyReflectionObservation', 'CaptureNativeReflectionFrame',
    'BeginNativeReflectionInvocation', 'ProjectileReflectionPrefix', 'ProjectileReflectionFinalizer',
    'ProjectileReflectionTailFinalizer', 'BeforeProjectileReflection', 'CompleteProjectileReflection',
    'FinishProjectileReflection', 'ClassifyClientReflectionProjection', 'RememberClientReflectionProjections',
    'ReflectionWorldRememberedProjection', 'ReflectionLeasePeer', 'ForwardClientReflectionRequest',
    'HandleProjectileReflectionGrant', 'ExecuteGrantedClientReflection', 'ReflectionParentMatches',
    'RunGrantedReflectionTail', 'ApplyGrantedClientReflection', 'RestoreGrantedClientReflection',
    'CaptureGrantedClientReflection', 'ClientReflectionGrantedExecution', 'TryDeferProjectionEntry',
    'ReflectionEntryGuardAllows', 'ReadReflectionEntryFields', 'ClientReflectionEntryAbortable',
    'HandleProjectileReflectionResult', 'RememberClientReflectionResultTrace', 'RetryClientReflectionReports')
$optionalNativeMethods = @('PruneClientReflectionReports', 'ForgetClientReflectionReport')

function Read-Source([string]$Relative, [string]$Revision) {
    if ($Revision) {
        $text = & git -C $project show ($Revision + ':' + $Relative)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $Relative at $Revision." }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $Relative))
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Parse-Source([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'C# source parse failed.' }
    return $tree.GetRoot()
}
function Write-ProductSlice([string]$Control, [string]$Revision) {
    $text = Read-Source 'src/EtgMultiplayerProjectileReflectionNative.cs' $Revision
    $root = Parse-Source $text
    $parts = [Collections.Generic.List[string]]::new()
    $parts.Add('using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $parts.Add('private void NoteProjectileReflectionLeaseDemand(uint id, Projectile projectile) { }')
    $found = [Collections.Generic.HashSet[string]]::new()
    foreach ($node in $root.DescendantNodes()) {
        if ($node.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { continue }
        $include = $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax]
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            ($nativeMethods -ccontains $node.Identifier.ValueText -or $optionalNativeMethods -ccontains $node.Identifier.ValueText)) {
            $include = $true
            $null = $found.Add($node.Identifier.ValueText)
        }
        if (-not $include) { continue }
        $parts.Add($text.Substring($node.Span.Start, $node.Span.Length))
        $spans.Add([ordered]@{control=$Control;file='src/EtgMultiplayerProjectileReflectionNative.cs'
            member=$node.Identifier.ValueText;line=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1
            start=$node.Span.Start;length=$node.Span.Length})
    }
    foreach ($name in $nativeMethods) { if (-not $found.Contains($name)) { throw "Missing native member: $name" } }
    $transport = Read-Source 'src/EtgMultiplayerProjectileReflectionTransport.cs' $Revision
    $queue = @((Parse-Source $transport).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'QueueProjectileReflectionMessage'
    })
    if ($queue.Count -ne 1) { throw 'Expected the actual queue member.' }
    $parts.Add($transport.Substring($queue[0].Span.Start, $queue[0].Span.Length))
    $parts.Add('} }')
    Write-Generated "$Control-native.cs" ($parts -join "`n")
}
function Write-ScalarStubs {
    $parts = [Collections.Generic.List[string]]::new()
    $parts.Add('using System; using System.Collections.Generic; using System.Runtime.CompilerServices; using UnityEngine;')
    foreach ($name in @('ProjectileReflectionNativeTests.cs', 'ProjectileReflectionAgunimStateTests.cs')) {
        $text = Read-Source ('tests/' + $name) ''
        foreach ($node in (Parse-Source $text).Members) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
                $node.Name.ToString() -ceq 'EtgMultiplayer') { continue }
            if ($node.Identifier.ValueText -ceq 'ReflectionNativeTestEntry') { continue }
            $parts.Add($text.Substring($node.Span.Start, $node.Span.Length))
        }
    }
    Write-Generated 'scalar-boundaries.cs' ($parts -join "`n")
}
function Write-RangeIl([string]$AssemblyPath, [string]$Control) {
    $options = [Mono.Cecil.ReaderParameters]::new()
    $options.InMemory = $true
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($AssemblyPath, $options)
    try {
        $type = $module.Types | Where-Object Name -CEQ 'PassiveReflectItem'
        $method = $type.Methods | Where-Object Name -CEQ 'ReflectBulletsInRange'
        $lines = @($method.Body.Variables | ForEach-Object {
            'LOCAL {0} {1}' -f $_.Index, $_.VariableType.FullName
        }) + @($method.Body.Instructions | ForEach-Object ToString)
        [IO.File]::WriteAllLines((Join-Path $Out "$Control-range-il.txt"), [string[]]$lines)
    } finally { $module.Dispose() }
}
function Invoke-Owned([string]$File, [string[]]$Arguments, [string]$Prefix) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $File
    $start.WorkingDirectory = $Out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $null = $process.Start()
    $processes.Add($process)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.File]::WriteAllText((Join-Path $Out "$Prefix.stdout.txt"), $stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $Out "$Prefix.stderr.txt"), $stderr.GetAwaiter().GetResult())
    if ($timedOut) { throw "Process timed out: $Prefix" }
    return $process.ExitCode
}

$exitCode = 1
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    Add-Type -Path (Join-Path $CoreDirectory 'Mono.Cecil.dll')
    foreach ($control in @('current', 'baseline')) {
        $revision = if ($control -ceq 'baseline') { $baseline } else { '' }
        $callerRoot = Parse-Source (Read-Source 'src/EtgMultiplayerProjectileReflectionCallers.cs' $revision)
        $obsolete = @($callerRoot.DescendantNodes() | Where-Object {
            $_.Identifier.ValueText -ceq 'ReplayDeferredClientReflection' -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains 'clientReflectionDeferredCalls')
        })
        $result.staticReview += [ordered]@{control=$control;obsoleteDeclarations=$obsolete.Count}
        $expected = if ($control -ceq 'baseline') { 2 } else { 0 }
        if ($obsolete.Count -ne $expected) { throw "Unexpected obsolete declaration count: $control" }
    }
    $libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        $target = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $target
        $generated.Add($target)
        $target
    })
    $scalar = Write-ScalarStubs
    $fixture = Join-Path $PSScriptRoot 'ProjectileReflectionLifetimeTests.cs'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($control in @('current', 'baseline')) {
        $revision = if ($control -ceq 'baseline') { $baseline } else { '' }
        $sources = @(foreach ($name in $complete) {
            Write-Generated "$control-$name" (Read-Source ('src/' + $name) $revision)
        })
        $sources += Write-ProductSlice $control $revision
        $sources += @($scalar, $fixture)
        $exe = Join-Path $Out "$control.exe"
        $generated.Add($exe)
        $arguments = @('/nologo', '/langversion:5', '/target:exe', '/optimize+',
            '/main:ProjectileReflectionLifetimeTests', "/out:$exe") +
            @($libraries | ForEach-Object { "/r:$_" }) + $sources
        $suite = [ordered]@{control=$control;compileExit=$null;testExit=$null;cases=@();status='INCOMPLETE'}
        $result.suites += $suite
        $suite.compileExit = Invoke-Owned $compiler $arguments "$control-compile"
        if ($suite.compileExit -ne 0) { throw "Compile failed: $control" }
        Write-RangeIl $exe $control
        if ($CompileOnly) { $suite.status = 'COMPILED_NOT_EXECUTED'; continue }
        $testArguments = if ($InstallOnly) { @('install-only') } else { @() }
        $suite.testExit = Invoke-Owned $exe $testArguments "$control-test"
        $lines = [IO.File]::ReadAllLines((Join-Path $Out "$control-test.stdout.txt"))
        if ($InstallOnly) {
            if ($suite.testExit -ne 0 -or
                @($lines | Where-Object { $_ -ceq 'REFLECTION_LIFETIME_INSTALL=PASS' }).Count -ne 1 -or
                @($lines | Where-Object { $_ -ceq 'REFLECTION_LIFETIME_UNPATCH=PASS' }).Count -ne 1 -or
                @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) |^REFLECTION_LIFETIME cases=' }).Count -ne 0) {
                throw "Install/unpatch smoke failed: $control"
            }
            $suite.status = 'INSTALLED_NOT_BEHAVIOR_EXECUTED'
            continue
        }
        $suite.cases = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $summary = @($lines | Where-Object { $_ -match '^REFLECTION_LIFETIME cases=10 failures=\d+ errors=0 native=false$' })
        if ($summary.Count -ne 1 -or $suite.cases.Count -ne $cases.Count) { throw "Missing complete case output: $control" }
        for ($index = 0; $index -lt $cases.Count; $index++) {
            $name = $cases[$index]
            $expected = if ($control -ceq 'baseline' -and $baselineFailures.Contains($name)) {
                "FAIL $name | $($baselineFailures[$name])"
            } else { "PASS $name" }
            if ($suite.cases[$index] -cne $expected) { throw "Unexpected case: $control/$name -> $($suite.cases[$index])" }
        }
        $expectedExit = if ($control -ceq 'baseline') { 1 } else { 0 }
        $expectedFailures = if ($control -ceq 'baseline') { $baselineFailures.Count } else { 0 }
        if ($suite.testExit -ne $expectedExit -or $summary[0] -cne
            "REFLECTION_LIFETIME cases=10 failures=$expectedFailures errors=0 native=false") {
            throw "Unexpected test exit/summary: $control"
        }
        $suite.status = if ($control -ceq 'baseline') { 'EXPECTED_BEHAVIOR_FAILURES' } else { 'PASS' }
    }
    $result.status = if ($CompileOnly) { 'COMPILED_NOT_EXECUTED' }
        elseif ($InstallOnly) { 'INSTALLED_NOT_BEHAVIOR_EXECUTED' }
        else { 'PASS_WITH_BASELINE_NEGATIVE_CONTROL' }
    $exitCode = 0
} catch {
    $result.status = 'FAIL'
    $result.error = $_.Exception.Message
    Write-Warning $result.error
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }
        }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'Output owner changed.'
        }
        foreach ($path in $generated) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Generated path escaped output.' }
            if (Test-Path -LiteralPath $absolute) {
                $item = Get-Item -LiteralPath $absolute -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw 'Generated artifact is not a plain file.'
                }
                Remove-Item -LiteralPath $absolute -Force
            }
        }
        $result.cleanup = 'GENERATED_FILES_REMOVED_LOGS_AND_SPANS_RETAINED'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $exitCode = 1
    }
    foreach ($process in $processes) { $process.Dispose() }
    $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
Write-Output "$($result.status): $Out"
exit $exitCode
