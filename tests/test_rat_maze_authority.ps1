param(
    [string]$SourceRoot = '',
    [Parameter(Mandatory)][string]$NativeRoot,
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$Out,
    [switch]$IncludeMutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if (-not $SourceRoot) { $SourceRoot = Split-Path -Parent $PSScriptRoot }
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$NativeRoot = (Resolve-Path -LiteralPath $NativeRoot).Path
$Game = (Resolve-Path -LiteralPath $Game).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a new directory under TEMP.'
}
$ancestor = Get-Item -LiteralPath (Split-Path -Parent $Out)
while ($null -ne $ancestor) {
    if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}
$scratch = [Collections.Generic.List[string]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'; sourceRoot = $SourceRoot; sourceHead = (git -C $SourceRoot rev-parse HEAD)
    fixtureRoot = $PSScriptRoot; nativeRoot = $NativeRoot; output = $Out; nativeUnity = $false; realHarmony = $true
    boundaries = 'Actual complete native SystemController and native answer, partner warp and journal cache methods; verbatim ResetCurrentClientForReconnect, ClientRecoveryBlocked, AcceptWireSession and SlotAssign branch from SourceRoot. Geometry, physics, transport, dispatcher admission/lastRx, recovery dependencies and personal restore are modeled. No Unity, Steam, UDP, pixel or full-product compile acceptance.'
    cases = [Collections.Generic.List[object]]::new(); cleanup = 'NOT_RUN'; error = $null
}
function Read-Source([string]$Root, [string]$Relative) {
    return [IO.File]::ReadAllText((Join-Path $Root $Relative))
}
function Extract-Methods([string]$Text, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $result = [Collections.Generic.List[string]]::new()
    foreach ($name in $Names) {
        $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq $name
        })
        if ($found.Count -ne 1) { throw "Method not unique: $name" }
        $result.Add($found[0].ToString())
    }
    return $result -join "`n"
}
function Native-NoInline([string]$Text) {
    return [regex]::Replace($Text, '(?m)^(\s*)(public|private|protected)(\s+(?:override\s+|virtual\s+|static\s+)?)([^\r\n]+\([^;\r\n]*\))\s*$',
        '$1[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + "`n" + '$1$2$3$4')
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
}
function Run-Child([string]$Program, [string[]]$Arguments, [string]$Log) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Program; $info.WorkingDirectory = $Out; $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $info
    $null = $process.Start()
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $deadline = [DateTime]::UtcNow.AddSeconds(120)
    while (-not $process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -ge $deadline) { $process.Kill($true); $process.WaitForExit(); throw "Timeout: $Program" }
    }
    $text = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText((Join-Path $Out $Log), $text, [Text.UTF8Encoding]::new($false))
    $code = $process.ExitCode; $process.Dispose()
    return $code
}
$exitCode = 1
try {
    $product = Read-Source $SourceRoot 'src/EtgMultiplayerRatMaze.cs'
    $inputProduct = Read-Source $SourceRoot 'src/EtgMultiplayerRatMazeInput.cs'
    $floorText = Read-Source $SourceRoot 'src/EtgMultiplayerFloors.cs'
    $floor = Extract-Methods $floorText @('ResourcefulRatSolutionPrefix', 'IsFloorDescriptorPacket', 'LoadCustomLevelHook')
    $reconnectText = Read-Source $SourceRoot 'src/EtgMultiplayerReconnect.cs'
    $reconnect = Extract-Methods $reconnectText @('ResetCurrentClientForReconnect')
    $reconnectTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($reconnectText)
    $recoveryBlocked = @($reconnectTree.GetRoot().DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'PropertyDeclarationSyntax' -and $_.Identifier.ValueText -eq 'ClientRecoveryBlocked'
    })
    if ($recoveryBlocked.Count -ne 1) { throw 'ClientRecoveryBlocked property not unique.' }
    $acceptWire = Extract-Methods (Read-Source $SourceRoot 'src/EtgMultiplayerIdentity.cs') @('AcceptWireSession')
    $packetHandler = Extract-Methods (Read-Source $SourceRoot 'src/EtgMultiplayerSession.cs') @('HandlePacket')
    $sessionTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Projection {`n" + $packetHandler + "`n}")
    $slotBranches = @($sessionTree.GetRoot().DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'IfStatementSyntax' -and $_.Condition.ToString() -ceq 'type == MsgSlotAssign'
    })
    if ($slotBranches.Count -ne 1) { throw 'SlotAssign branch not unique.' }
    $slotBranch = $slotBranches[0].ToString()
    $resetBaseline = Extract-Methods $product @('ResetRatMazeRecoveryBaseline')
    $native = Native-NoInline (Read-Source $NativeRoot 'ResourcefulRatMazeSystemController.cs')
    $gameMembers = Native-NoInline (Extract-Methods (Read-Source $NativeRoot 'GameManager.cs') @('GetResourcefulRatSolution'))
    $gameTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $NativeRoot 'GameManager.cs'))
    $bestPlayer = @($gameTree.GetRoot().DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'PropertyDeclarationSyntax' -and $_.Identifier.ValueText -eq 'BestActivePlayer'
    })
    if ($bestPlayer.Count -ne 1) { throw 'Native BestActivePlayer property not unique.' }
    $gameMembers += "`n" + $bestPlayer[0].ToString()
    $playerMembers = Native-NoInline (Extract-Methods (Read-Source $NativeRoot 'PlayerController.cs') @('WarpToPointAndBringCoopPartner'))
    $journalMembers = Native-NoInline (Extract-Methods (Read-Source $NativeRoot 'JournalEntry.cs') @(
        'CheckSemaphore', 'GetAmmonomiconFullEntry', 'HandleLongDescSuffix', 'ClearCache'))
    Write-Scratch 'Native.cs' ($native + "`npublic partial class GameManager { $gameMembers }`n" +
        "public partial class PlayerController { $playerMembers }`npublic partial class JournalEntry { $journalMembers }")
    Write-Scratch 'Fixture.cs' (Read-Source $PSScriptRoot 'RatMazeAuthorityFixture.cs')
    Write-Scratch 'Tests.cs' (Read-Source $PSScriptRoot 'RatMazeAuthorityTests.cs')
    Write-Scratch 'InputTests.cs' (Read-Source $PSScriptRoot 'RatMazeInputTests.cs')
    Write-Scratch 'ReconnectFixture.cs' (Read-Source $PSScriptRoot 'RatMazeReconnectFixture.cs')
    Write-Scratch 'ReconnectTests.cs' (Read-Source $PSScriptRoot 'RatMazeReconnectTests.cs')
    Write-Scratch 'RecoveryDependencies.cs' ('using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' +
        $recoveryBlocked[0].ToString() + "`n" + $acceptWire + ' } }')
    Write-Scratch 'Wire.cs' (Read-Source $SourceRoot 'src/EtgMultiplayerRatMazeWire.cs')
    Write-Scratch 'InputWire.cs' (Read-Source $SourceRoot 'src/EtgMultiplayerRatMazeInputWire.cs')
    foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')) {
        $target = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $Game "BepInEx/core/$name") -Destination $target
        $scratch.Add($target)
    }
    $variants = @([pscustomobject]@{ name = 'positive'; code = $product; floor = $floor; case = 'all'; negative = $false })
    if ($IncludeMutations) {
        $variants += [pscustomobject]@{ name = 'negative-client-authority';
            code = $product.Replace('!plugin.IsClient && plugin.SelectRatMazeInput(__instance)', 'plugin.IsClient || plugin.SelectRatMazeInput(__instance)');
            floor = $floor; case = 'Authority'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-repeated-warp';
            code = $product.Replace('if (ratMazeAppliedSequence == frame.Sequence) return true;', ''); floor = $floor; case = 'Replay'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-terminal-republish';
            code = $product.Replace('else if (ratMazeFrame.HasValue)', 'else if (ratMazeFrame.HasValue && ratMazeFrame.Value.Active)');
            floor = $floor; case = 'Authority'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-progress';
            code = $product.Replace('RatMazeEntered.SetValue(ratMazeController, frame.Entered);', ''); floor = $floor; case = 'Replay'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-note-cache';
            code = $product.Replace('__instance.ClearCache();', ''); floor = $floor; case = 'Notes'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-resume-answer'; code = $product;
            floor = $floor.Replace('plugin.hostContinuationPending', 'false'); case = 'Resume'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-scene-length'; code = $product;
            floor = $floor.Replace('|| data.Length < 28 + data[6]', ''); case = 'Shape'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-ghost-host'; code = $product; floor = $floor;
            input = $inputProduct.Replace('RemoteRatMazeDecision != null ? manager.PrimaryPlayer : manager.BestActivePlayer', 'manager.BestActivePlayer');
            case = 'GhostHost'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-stale-input'; code = $product; floor = $floor;
            input = $inputProduct.Replace('input.Frame.Sequence == ratMazeFrame.Value.Sequence', 'true');
            case = 'GhostHost'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-initial-pullback';
            code = $product.Replace('if (frame.Move) MoveRatMazePlayer(frame, target);', 'MoveRatMazePlayer(frame, target);');
            floor = $floor; case = 'EntryOrder'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-recovery-watermark';
            code = $product.Replace('ratMazeAppliedSequence = 0;', '');
            floor = $floor; case = 'SameProcessRecovery'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-inferred-occlusion';
            code = $product.Replace('if (frame.Occlusion)', 'if (frame.Entered && (frame.Active || frame.Errors == 2))');
            floor = $floor; case = 'Occlusion'; negative = $true }
        $variants += [pscustomobject]@{ name = 'negative-native-occlusion-capture';
            code = $product.Replace('plugin.ratMazeNativeOcclusion = true;', 'plugin.ratMazeNativeOcclusion = false;');
            floor = $floor; case = 'Occlusion'; negative = $true }
        $variants += [pscustomobject]@{ name = 'miss-clear-frame';
            code = $product.Replace($resetBaseline, $resetBaseline.Replace('ratMazeFrame = null;', ''));
            floor = $floor; case = 'ShortReconnect'; negative = $true }
        $variants += [pscustomobject]@{ name = 'miss-connection-reset'; code = $product; floor = $floor;
            reconnect = $reconnect.Replace('ResetRatMazeRecoveryBaseline();', '');
            case = 'ShortReconnect'; negative = $true }
        $variants += [pscustomobject]@{ name = 'miss-slot-reset'; code = $product; floor = $floor;
            slot = $slotBranch.Replace('ResetRatMazeRecoveryBaseline();', ';');
            case = 'ShortReconnect'; negative = $true }
    }
    foreach ($variant in $variants) {
        Write-Scratch 'Product.cs' $variant.code
        $inputVariant = if ($variant.PSObject.Properties.Name -contains 'input') { $variant.input } else { $inputProduct }
        Write-Scratch 'InputProduct.cs' $inputVariant
        $reconnectVariant = if ($variant.PSObject.Properties.Name -contains 'reconnect') { $variant.reconnect } else { $reconnect }
        $slotVariant = if ($variant.PSObject.Properties.Name -contains 'slot') { $variant.slot } else { $slotBranch }
        Write-Scratch 'ReconnectProduct.cs' ('using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' +
            $reconnectVariant + "`nprivate void AcceptMazeSlotAssignment(byte[] data) { byte type = data[4]; Peer connection; if (!peers.TryGetValue(manualPeer, out connection)) peers[manualPeer] = connection = new Peer();`n" + $slotVariant + "`n} } }")
        Write-Scratch 'Floor.cs' ("using System; using System.Text; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { " + $variant.floor + ' } }')
        $executable = Join-Path $Out ($variant.name + '.exe'); $scratch.Add($executable)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/r:System.dll', '/r:System.Core.dll', ('/r:' + (Join-Path $Out '0Harmony.dll')), ('/out:' + $executable))
        foreach ($file in @('Native.cs', 'Fixture.cs', 'Tests.cs', 'InputTests.cs', 'Wire.cs', 'InputWire.cs', 'Product.cs', 'InputProduct.cs', 'Floor.cs',
            'ReconnectFixture.cs', 'ReconnectTests.cs', 'RecoveryDependencies.cs', 'ReconnectProduct.cs')) { $arguments += Join-Path $Out $file }
        $entry = [ordered]@{ name = $variant.name; negative = $variant.negative; compileExit = $null; testExit = $null }
        $report.cases.Add($entry)
        $entry.compileExit = Run-Child (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') $arguments ($variant.name + '-compile.txt')
        if ($entry.compileExit -ne 0) { throw "Compile failed: $($variant.name)" }
        $entry.testExit = Run-Child $executable @($variant.case) ($variant.name + '-test.txt')
        if (($variant.negative -and $entry.testExit -eq 0) -or (-not $variant.negative -and $entry.testExit -ne 0)) {
            throw "Unexpected test result: $($variant.name)"
        }
    }
    $report.status = 'PASS'; $exitCode = 0
} catch {
    $report.status = 'FAIL'; $report.error = $_.ToString()
} finally {
    try {
        $directory = Get-Item -LiteralPath $Out
        $ancestor = $directory
        while ($null -ne $ancestor) {
            if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output ownership changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $running = $_
            ($running.ExecutablePath -and $running.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($running.CommandLine -and @($scratch | Where-Object {
                $running.CommandLine.Contains($_, [StringComparison]::OrdinalIgnoreCase)
            }).Count -gt 0)
        })
        if ($consumers.Count) { throw 'Active output consumer.' }
        foreach ($path in $scratch) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $directory.FullName -or (Get-Acl -LiteralPath $path).Owner -ne $owner -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Unowned generated file: $path" }
            Remove-Item -LiteralPath $path -Force
        }
        $report.cleanup = 'Generated native projection, binaries and dependencies removed; text results retained.'
    } catch { $report.cleanup = 'BLOCKED: ' + $_.ToString() }
    $json = $report | ConvertTo-Json -Depth 7
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), $json, [Text.UTF8Encoding]::new($false))
    Write-Output $json
}
exit $exitCode
