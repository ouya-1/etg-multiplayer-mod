param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][ValidateSet('Fireplace', 'Kickable', 'Torch', 'Water')][string]$Suite,
    [string]$ManagedDirectory = '',
    [string]$BepInExCore = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$sourceRootFull = (Resolve-Path -LiteralPath $SourceRoot).Path
$SourceDirectory = (Resolve-Path -LiteralPath (Join-Path $sourceRootFull 'src')).Path
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne $temp -or (Test-Path -LiteralPath $outputRoot)) {
    throw 'Output must be a fresh direct TEMP child'
}
if ($Suite -in @('Torch', 'Water')) {
    if (-not $ManagedDirectory -or -not $BepInExCore) { throw 'Torch/Water require explicit ManagedDirectory and BepInExCore' }
    $ManagedDirectory = (Resolve-Path -LiteralPath $ManagedDirectory).Path
    $BepInExCore = (Resolve-Path -LiteralPath $BepInExCore).Path
    if (-not (Test-Path -LiteralPath (Join-Path $ManagedDirectory 'Assembly-CSharp.dll') -PathType Leaf)) {
        throw 'Explicit game Assembly-CSharp.dll missing'
    }
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = $Path
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $ancestor"
        }
        $parent = [IO.Path]::GetDirectoryName($ancestor)
        if ($parent -eq $ancestor) { break }
        $ancestor = $parent
    }
}
Assert-PlainAncestors $outputRoot
Write-Output ("OUTPUT suite=$Suite directory=$outputRoot NORMAL_ONLY native=false")
$null = New-Item -ItemType Directory -Path $outputRoot
$owner = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$utf8 = [Text.UTF8Encoding]::new($false)
$scratch = Join-Path $outputRoot 'compile'
$inputs = $scratch
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$commands = [Collections.Generic.List[object]]::new()
$literalBlocks = [Collections.Generic.List[object]]::new()
$cleanupRemoved = [Collections.Generic.List[string]]::new()
$cleanupBlocked = [Collections.Generic.List[string]]::new()
$compileExit = $null; $compileTimedOut = $null
$runExit = $null; $runTimedOut = $null
$checks = $null; $failures = $null; $unexpected = $null
$status = 'blocked'; $runnerError = $null
$runnerName = switch ($Suite) {
    Fireplace { 'test_fireplace.ps1' }
    Kickable { 'test_kickable.ps1' }
    Torch { 'test_torch_state.ps1' }
    Water { 'test_demon_face_water.ps1' }
}
$fixtureName = switch ($Suite) {
    Fireplace { 'FireplaceTests.cs' }
    Kickable { 'KickableTests.cs' }
    Torch { 'TorchStateTests.cs' }
    Water { 'DemonFaceWaterTests.cs' }
}
$legacyPath = Join-Path $sourceRootFull ('tests/' + $runnerName)
function Literal-Block([string]$Text, [string]$FirstPrefix, [string]$LastPrefix) {
    $first = [regex]::Matches($Text, '(?m)^' + [regex]::Escape($FirstPrefix) + '[^\r\n]*')
    $last = [regex]::Matches($Text, '(?m)^' + [regex]::Escape($LastPrefix) + '[^\r\n]*')
    if ($first.Count -ne 1 -or $last.Count -ne 1 -or $last[0].Index -lt $first[0].Index) {
        throw "Original normal block anchors not unique/ordered: $FirstPrefix .. $LastPrefix"
    }
    $literalBlocks.Add([ordered]@{ runner = $legacyPath; firstLine = $first[0].Value; lastLine = $last[0].Value })
    return $Text.Substring($first[0].Index, $last[0].Index + $last[0].Length - $first[0].Index)
}
function Write-Owned([string]$Name, [string]$Text) {
    $path = Join-Path $scratch $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, $utf8)
    return $path
}
function Copy-Owned([string]$Path) {
    $destination = Join-Path $scratch ([IO.Path]::GetFileName($Path))
    $generated.Add($destination)
    Copy-Item -LiteralPath $Path -Destination $destination
    return $destination
}
function Child([string]$Name, [string]$Executable, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $scratch
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = $start.StandardErrorEncoding = $utf8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $null = $process.Start(); $children.Add($process)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit(30000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $stdoutPath = Join-Path $outputRoot ($Name + '.stdout.log')
    $stderrPath = Join-Path $outputRoot ($Name + '.stderr.log')
    [IO.File]::WriteAllText($stdoutPath, $stdout, $utf8)
    [IO.File]::WriteAllText($stderrPath, $stderr, $utf8)
    $commands.Add([ordered]@{ name = $Name; executable = $Executable; arguments = $Arguments;
        timeoutMs = 30000; exitCode = $process.ExitCode; timedOut = $timedOut;
        stdoutLog = $stdoutPath; stderrLog = $stderrPath })
    return [pscustomobject]@{ exitCode = $process.ExitCode; timedOut = $timedOut; stdout = $stdout }
}
try {
    if ((Get-Acl -LiteralPath $outputRoot).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) {
        throw 'Output ownership mismatch'
    }
    $null = New-Item -ItemType Directory -Path $scratch
    $legacy = [IO.File]::ReadAllText($legacyPath)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $scratch ($Suite.ToLowerInvariant() + '.exe')
    $generated.Add($exe)
    $runArgs = @()
    if ($Suite -in @('Fireplace', 'Kickable')) {
        # Supply original normal input names without evaluating the old copying,
        # hash/manifest, integration-statistic or mutation blocks.
        $copyNames = if ($Suite -eq 'Fireplace') {
            @('EtgMultiplayerFireplace.cs', 'EtgMultiplayerFireplaceWire.cs')
        } else { @('EtgMultiplayerKickable.cs', 'EtgMultiplayerKickableWire.cs', 'EtgMultiplayerFireplace.cs') }
        $copyNames += @('EtgMultiplayerEnvironment.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerTransactionLedger.cs')
        foreach ($name in $copyNames) { $null = Copy-Owned (Join-Path $SourceDirectory $name) }
        $null = Copy-Owned (Join-Path $sourceRootFull ('tests/' + $fixtureName))
        if ($Suite -eq 'Fireplace') {
            . ([scriptblock]::Create((Literal-Block $legacy '$source = ' '$queueSource = ')))
            . ([scriptblock]::Create((Literal-Block $legacy '$fixture = $fixture.Replace(' '$fixture = $fixture.Replace(')))
        } else {
            . ([scriptblock]::Create((Literal-Block $legacy '$source=' '$minorSource=')))
            . ([scriptblock]::Create((Literal-Block $legacy '$fixture=$fixture.Replace(' '$fixture=$fixture.Replace(')))
        }
        $productPath = Write-Owned ($Suite + '.cs') $source
        $wirePath = Write-Owned ($Suite + 'Wire.cs') $wire
        $fixturePath = Write-Owned ('Normal' + $fixtureName) $fixture
        # Preserve the original normal arguments and append the actual wire
        # dependencies used by the current complete Environment queue slice.
        # Keep the complete real WireProtocol class, not its unrelated siblings.
        Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
        Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
        $protocolTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocol)
        $wireProtocolClass = @($protocolTree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'WireProtocol' -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
            $_.Parent.Name.ToString() -ceq 'EtgMultiplayer'
        })
        if ($wireProtocolClass.Count -ne 1) { throw 'Expected one actual EtgMultiplayer.WireProtocol class' }
        $protocolPath = Write-Owned 'WireProtocol.cs' ('using System; using System.Collections.Generic; using System.Text; namespace EtgMultiplayer {' + $wireProtocolClass[0].ToString() + '}')
        $boundaryDeclarations = @(
            [regex]::Matches($envSource, '(?m)^        private const byte EnvironmentMajor = [^;\r\n]+;'),
            [regex]::Matches($envSource, '(?m)^        private const byte EnvironmentChest = [^;\r\n]+;'),
            [regex]::Matches($envSource, '(?m)^        private const float EnvironmentRequestTotalTimeout = [^;\r\n]+;'),
            [regex]::Matches([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerCursePots.cs')),
                '(?m)^        private const byte EnvironmentCursePot = [^;\r\n]+;')
        )
        $boundary = 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
        foreach ($declaration in $boundaryDeclarations) {
            if ($declaration.Count -ne 1) { throw 'Expected one actual unrelated-kind boundary constant' }
            $boundary += $declaration[0].Value + "`n"
        }
        if ($Suite -eq 'Fireplace') {
            $boundary += 'private void HandleCursePotRequest(byte[] packet, Peer connection) { throw new NotSupportedException("Unrelated CursePot NOTRUN"); }'
            $boundary += 'private byte ApplyTorchRequest(TorchEvent value) { throw new NotSupportedException("Unrelated Torch NOTRUN"); }'
        }
        $boundary += 'private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw new NotSupportedException("Unrelated Water NOTRUN"); }'
        $boundaryPath = Write-Owned 'Boundary.cs' ($boundary + '} }')
        $compileArgs = @('/nologo', '/utf8output', '/langversion:5', ('/out:' + $exe),
            $productPath, $wirePath, $fixturePath, (Join-Path $inputs 'EtgMultiplayerTransactionLedger.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerTorchWire.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerDemonFaceWaterWire.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs'), $protocolPath, $boundaryPath)
    } else {
        # Explicit caller-selected real Harmony dependencies; no game-path
        # derivation from an isolated worktree. They are scratch copies only.
        foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
            $null = Copy-Owned (Join-Path $BepInExCore $name)
        }
        Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
        Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
        . ([scriptblock]::Create((Literal-Block $legacy '$environment = ' '$product = ')))
        $productPath = Write-Owned 'product.cs' $product
        $queuePath = Write-Owned 'queue.cs' $queue
        $wireNames = if ($Suite -eq 'Torch') {
            @('EtgMultiplayerTorchWire.cs', 'EtgMultiplayerDemonFaceWaterWire.cs')
        } else { @('EtgMultiplayerDemonFaceWaterWire.cs', 'EtgMultiplayerTorchWire.cs') }
        $compileArgs = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-optimize-',
            ('-out:' + $exe), ('-r:' + (Join-Path $scratch '0Harmony.dll')), ('-r:' + (Join-Path $scratch 'Mono.Cecil.dll')),
            ('-r:' + (Join-Path $framework 'System.dll')), ('-r:' + (Join-Path $framework 'System.Core.dll')),
            $productPath, $queuePath)
        foreach ($name in ($wireNames + 'EtgMultiplayerPacketSlice.cs')) { $compileArgs += Join-Path $SourceDirectory $name }
        $compileArgs += @((Join-Path $SourceDirectory 'EtgMultiplayerTransactionLedger.cs'),
            (Join-Path $sourceRootFull ('tests/' + $fixtureName)))
        $runArgs = @((Join-Path $ManagedDirectory 'Assembly-CSharp.dll'), $SourceDirectory)
    }
    $compiled = Child 'compile' $compiler $compileArgs
    $compileExit = $compiled.exitCode; $compileTimedOut = $compiled.timedOut
    $status = 'failed'
    if (-not $compileTimedOut -and $compileExit -eq 0) {
        $run = Child 'run' $exe $runArgs
        $runExit = $run.exitCode; $runTimedOut = $run.timedOut
        if ($Suite -in @('Fireplace', 'Kickable')) {
            $summary = [regex]::Match($run.stdout, '(?m)^PASS ' + $Suite.ToLowerInvariant() + ' checks=(\d+)')
            if ($summary.Success) { $checks = [int]$summary.Groups[1].Value }
            # Old fixtures expose no failure-count summary. Do not fabricate it.
            if (-not $runTimedOut -and $runExit -eq 0 -and $summary.Success -and $checks -gt 0) { $status = 'passed' }
        } else {
            $summary = [regex]::Match($run.stdout, '(?m)^SUMMARY checks=(\d+) failures=(\d+) unexpected=(\d+)')
            if ($summary.Success) {
                $checks = [int]$summary.Groups[1].Value
                $failures = [int]$summary.Groups[2].Value
                $unexpected = [int]$summary.Groups[3].Value
            }
            if (-not $runTimedOut -and $runExit -eq 0 -and $summary.Success -and $checks -gt 0 -and $failures -eq 0 -and $unexpected -eq 0) { $status = 'passed' }
        }
    }
} catch { $runnerError = $_.Exception.Message; $status = 'blocked' }
finally {
    try {
        Assert-PlainAncestors $outputRoot
        if ((Get-Acl -LiteralPath $outputRoot).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) {
            throw 'Cleanup output ownership changed'
        }
        foreach ($child in $children) { if (-not $child.HasExited) { throw "Owned child still active: $($child.Id)" } }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($outputRoot + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($outputRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count -gt 0) { throw 'Live consumer references owned output' }
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ne $scratch) { throw 'Cleanup escapes owned scratch' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            Assert-PlainAncestors $resolved
            if ((Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) {
                throw "Generated input ownership changed: $resolved"
            }
            Remove-Item -LiteralPath $resolved -Force -Confirm:$false
            $cleanupRemoved.Add($resolved)
        }
        if (Test-Path -LiteralPath $scratch) {
            Assert-PlainAncestors $scratch
            if ((Get-Acl -LiteralPath $scratch).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) {
                throw 'Scratch ownership changed'
            }
            if (@(Get-ChildItem -LiteralPath $scratch -Force).Count -gt 0) { throw 'Unowned/unlisted scratch contents remain' }
            Remove-Item -LiteralPath $scratch -Confirm:$false
            $cleanupRemoved.Add($scratch)
        }
    } catch { $cleanupBlocked.Add($_.Exception.Message); $status = 'blocked' }
    foreach ($child in $children) { $child.Dispose() }
    $limits = switch ($Suite) {
        Fireplace { 'Full actual Fireplace/Wire/Ledger and complete existing fixture with original normal Environment queue slice. Native world/transport boundaries are fixture models; no Unity/native/full build. Old integration-statistic/mutation/hash wrapper gates NOT_RUN. Additional non-axis CursePot/Torch/Water adapters throw NotSupportedException and remain NOT_RUN, not passed coverage. Failure-count summary unavailable in original raw format.' }
        Kickable { 'Full actual Kickable/Wire/Ledger and complete existing fixture with original queue and minor replay body slices. Native world/physics/transport boundaries are fixture models; no Unity/native/full build. Old integration-statistic/mutation wrapper gates NOT_RUN. Additional non-axis Water adapter throws NotSupportedException and remains NOT_RUN, not passed coverage. Failure-count summary unavailable in original raw format.' }
        Torch { 'Full actual Torch product, Torch/Water wires, Ledger and complete TorchStateTests; unchanged original Roslyn Environment members. Real Harmony on hand-written native fakes; real Assembly-CSharp read-only Cecil. No Unity/transport/native animation or particle lifetime/full build. Only none variant; old mutations/wrapper aggregate NOT_RUN.' }
        Water { 'Full actual Water product, Water/Torch wires, Ledger and complete DemonFaceWaterTests; unchanged original Roslyn Environment members and local Mod Environment shape contract, not full dispatcher. Real Harmony on native fakes, real game IL read-only Cecil; fake reward delay. No Unity/transport/loot/persistence/native lifecycle/full build. Only none variant; old mutations/wrapper aggregate NOT_RUN.' }
    }
    [ordered]@{
        suite = $Suite; mode = 'NORMAL_ONLY'; result = $status;
        sourceRoot = $sourceRootFull; sourceDirectory = $SourceDirectory; outputDirectory = $outputRoot;
        managedDirectory = $ManagedDirectory; bepInExCore = $BepInExCore;
        originalRunner = $legacyPath; fixture = Join-Path $sourceRootFull ('tests/' + $fixtureName);
        compileExit = $compileExit; compileTimedOut = $compileTimedOut;
        runExit = $runExit; runTimedOut = $runTimedOut;
        checks = $checks; failures = $failures; unexpected = $unexpected;
        commands = @($commands.ToArray()); literalBlocks = @($literalBlocks.ToArray());
        native = $false; deployment = 'NOT_RUN'; windowPairing = 'NOT_USED';
        oldWholeWrapper = 'NOT_RUN'; oldStaticStatisticHashMutationGates = 'NOT_RUN'; limits = $limits;
        runnerError = $runnerError; cleanupRemoved = @($cleanupRemoved.ToArray()); cleanupBlocked = @($cleanupBlocked.ToArray());
        retained = 'RAW_COMPILE_RUN_STDOUT_STDERR_AND_LIGHTWEIGHT_RESULT_ONLY; owned generated sources/executable/Harmony DLL scratch removed'
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8NoBOM
}
Write-Output ("ENVIRONMENT_RELATED suite=$Suite result=$status resultFile=" + (Join-Path $outputRoot 'result.json'))
if ($status -ne 'passed') { exit 1 }
