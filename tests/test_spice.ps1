param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$Out = '',
    [Parameter(Mandatory = $true)][string]$ParserDirectory,
    [Parameter(Mandatory = $true)][string]$HarmonyDirectory,
    [Parameter(Mandatory = $true)][string]$GameAssembly,
    [switch]$WithoutLootRules,
    [switch]$WithoutPoolFilter
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = [IO.Path]::GetFullPath($Root)
$roslyn = [IO.Path]::GetFullPath($ParserDirectory)
$runtime = [IO.Path]::GetFullPath($HarmonyDirectory)
$gameAssemblyPath = [IO.Path]::GetFullPath($GameAssembly)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = if ($Out) { [IO.Path]::GetFullPath($Out) } else {
    Join-Path $tempRoot ('etgm529-clr-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($root) -ine $tempRoot -or
    -not [IO.Path]::GetFileName($root).StartsWith('etgm529-clr-', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OUTPUT_MUST_BE_FRESH_TEMP_CHILD'
}
if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
$null = New-Item -ItemType Directory -Path $root
Write-Output "OUTPUT=$root"
$methods = @('RollPersonalRewardState', 'RollPersonalRewardIdForTest', 'RolledForAnySlot', 'RollRewardPickupId')
$result = [ordered]@{ status = 'INCOMPLETE'; root = $project; revision = $null; compatibilityRevision = $null;
    parserDirectory = $roslyn; harmonyDirectory = $runtime; gameAssembly = $gameAssemblyPath;
    withoutLootRules = $WithoutLootRules.IsPresent; withoutPoolFilter = $WithoutPoolFilter.IsPresent;
    expectedFailure = ($WithoutLootRules.IsPresent -or $WithoutPoolFilter.IsPresent);
    mutationScope = 'isolated WorldLoot projection only; candidate sources are read-only';
    methods = $methods; resetProjection = 'four actual statements, not the entire combat reset'; nativeSites = @();
    nativeGameExecution = $false; fakeEngineHarmony = $true; compileExit = $null; testExit = $null; summary = $null;
    error = $null; cleanup = 'NOT_ATTEMPTED' }
$generated = @()
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $roslyn $name)
    }
    Add-Type -Path (Join-Path $runtime 'Mono.Cecil.dll')
    $loot = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerWorldLoot.cs'))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($loot)
    $projection = [Text.StringBuilder]::new("using System; using System.Collections.Generic; using System.Globalization; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    foreach ($name in $methods) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected unique $name" }
        $text = $nodes[0].ToFullString()
        # Negative controls change only this disposable slice, never the source worktree.
        if ($WithoutLootRules) {
            $text = $text.Replace('if (original.pickupId == GlobalItemIds.Spice) return original;', '')
        }
        if ($WithoutPoolFilter) {
            $text = $text.Replace('if (candidate is SpiceItem) continue;', '')
        }
        $null = $projection.AppendLine($text)
    }
    $modTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerMod.cs')))
    $shape = @($modTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and $_.Labels.ToString() -match '\bMsgSpiceState\b'
    })
    if ($shape.Count -ne 1) { throw 'SPICE_SHAPE_MISSING' }
    $null = $projection.AppendLine('private static bool SpiceShapeForTest(byte[] data) {')
    $null = $projection.AppendLine($shape[0].Statements.ToString()).AppendLine('}')
    $combatTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerCombat.cs')))
    $reset = @($combatTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ResetCombatSession'
    })
    if ($reset.Count -ne 1) { throw 'RESET_METHOD_MISSING' }
    $statements = @($reset[0].Body.Statements | Where-Object { $_.ToString() -match '\bspice(Stage|ReportSequence|StateSequence|SendTimer)\b' })
    if ($statements.Count -ne 4) { throw 'SPICE_RESET_STATEMENTS_MISSING' }
    $null = $projection.AppendLine('private void ResetSpiceForTest() {')
    foreach ($statement in $statements) { $null = $projection.AppendLine($statement.ToFullString()) }
    $null = $projection.AppendLine('}')
    $identityTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerIdentity.cs')))
    $release = @($identityTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReleasePeerOrigin'
    })
    if ($release.Count -ne 1) { throw 'RELEASE_METHOD_MISSING' }
    $null = $projection.AppendLine($release[0].ToFullString())
    foreach ($entry in @(@('EtgMultiplayerLayoutBarrier.cs', 'OpenGenerationDiag'),
        @('EtgMultiplayerGenerationAuthority.cs', 'FreezeGenerationAssemblyReads'),
        @('EtgMultiplayerGenerationAuthority.cs', 'CaptureHostGenAuthoritySnapshot'),
        @('EtgMultiplayerGenerationAuthority.cs', 'ApplyHostGenAuthoritySnapshot'),
        @('EtgMultiplayerGenerationAuthority.cs', 'EncodeGenAuthoritySnapshot'),
        @('EtgMultiplayerGenerationAuthority.cs', 'DecodeGenAuthoritySnapshot'))) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project ('src\' + $entry[0]))))
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry[1]
        })
        if ($nodes.Count -ne 1) { throw "Expected unique $($entry[1])" }
        $null = $projection.AppendLine($nodes[0].ToFullString())
    }
    $protocol = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerProtocol.cs'))
    $revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
    $compatibility = [regex]::Match($protocol, 'public const int CompatibilityRevision = (\d+);').Groups[1].Value
    if (-not $revision -or -not $compatibility) { throw 'PROTOCOL_CONSTANT_MISSING' }
    $result.revision = [int]$revision
    $result.compatibilityRevision = [int]$compatibility
    $null = $projection.AppendLine("private const byte ProtocolRevision = $revision; } }")
    $nativeSites = @()
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($gameAssemblyPath)
    try {
        foreach ($entry in @(@('GenericLootTable', 'GetCompiledCollection', 2), @('LootData', 'GetItemForPlayer', 1),
            @('RewardManager', 'GetItemForPlayer', 1), @('UINotificationController', 'SetupTexts', 2))) {
            $type = @($assembly.MainModule.Types | Where-Object Name -CEQ $entry[0])[0]
            $method = @($type.Methods | Where-Object Name -CEQ $entry[1])
            if ($method.Count -ne 1) { throw 'NATIVE_METHOD_AMBIGUOUS' }
            $sites = @($method[0].Body.Instructions | Where-Object {
                $_.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Ldfld -and $_.Operand -is [Mono.Cecil.FieldReference] -and
                    $_.Operand.FullName -ceq 'System.Int32 PlayerController::spiceCount'
            })
            if ($sites.Count -ne $entry[2]) { throw "NATIVE_COUNT_SITES_CHANGED $($entry[0])" }
            $nativeSites += [ordered]@{ method = $method[0].FullName; reads = $sites.Count; offsets = @($sites | ForEach-Object Offset) }
        }
    } finally { $assembly.Dispose() }
    $result.nativeSites = $nativeSites
    $file = Join-Path $root 'projection.cs'
    $generated += $file
    [IO.File]::WriteAllText($file, $projection.ToString(), [Text.UTF8Encoding]::new($false))
    foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
        $target = Join-Path $root $name
        $generated += $target
        Copy-Item -LiteralPath (Join-Path $runtime $name) -Destination $target
    }
    $exe = Join-Path $root 'SpiceTests.exe'
    $generated += $exe
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe', "/out:$exe",
        '/reference:System.Core.dll', "/reference:$(Join-Path $root '0Harmony.dll')", $file,
        (Join-Path $project 'tests\SpiceTests.cs'), (Join-Path $project 'src\EtgMultiplayerSpice.cs'))
    $output = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { $output; throw 'FIXTURE_COMPILE_FAILED' }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
    $output
    $result.summary = $output | Where-Object { $_ -match '^SUMMARY ' } | Select-Object -Last 1
    $result.status = if ($result.testExit -eq 0) { 'PASS' } else { 'FAILED' }
} catch {
    $result.status = 'FAILED'
    $result.error = $_.Exception.Message
    Write-Output $result.error
}
finally {
    try {
        $fullRoot = [IO.Path]::GetFullPath($root)
        if (-not $fullRoot.StartsWith($tempRoot + '\etgm529-clr-', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_OUTSIDE_TEMP' }
        $cursor = $fullRoot
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $sid = [Security.Principal.NTAccount]::new((Get-Acl -LiteralPath $fullRoot).Owner).Translate([Security.Principal.SecurityIdentifier]).Value
        if ($sid -ne [Security.Principal.WindowsIdentity]::GetCurrent().User.Value) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($child in Get-ChildItem -LiteralPath $fullRoot -Recurse -Force) {
            if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_CHILD' }
        }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (
                ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($fullRoot, [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($fullRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            $full = [IO.Path]::GetFullPath($path)
            if (-not $full.StartsWith($fullRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'GENERATED_PATH_ESCAPES' }
            if (Test-Path -LiteralPath $full) {
                $leaf = Get-Item -LiteralPath $full -Force
                if ($leaf.PSIsContainer -or ($leaf.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'GENERATED_LEAF_CHANGED' }
                $owner = [Security.Principal.NTAccount]::new((Get-Acl -LiteralPath $full).Owner).Translate([Security.Principal.SecurityIdentifier]).Value
                if ($owner -ne $sid) { throw 'GENERATED_OWNER_CHANGED' }
            }
        }
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $result.cleanup = 'REMOVED_GENERATED_ONLY'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Write-Output "RESULT=$root\result.json cleanup=$($result.cleanup)"
}
# Expected negative controls remain real failures; callers inspect compileExit=0/testExit=1 and the assertion.
if ($result.status -ne 'PASS') { exit 1 }
