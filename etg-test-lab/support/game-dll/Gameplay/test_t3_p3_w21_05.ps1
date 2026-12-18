$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..')))
foreach ($name in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$rsp = Get-Content -LiteralPath 'build/product-compile.rsp'
$references = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
# Compile this write set on the branch baseline so independent worktree edits cannot mask regressions.
$owned = 'src/Session/EtgMultiplayerHostCheckpointState.cs', 'src/Session/EtgMultiplayerDifficultyScaling.cs'
$otherEdits = @(& git -c core.quotePath=false diff --name-only HEAD -- src | Where-Object { $_ -notin $owned })
foreach ($line in $rsp) {
    $entry = $line.Trim('"')
    if ($entry.StartsWith('-r:')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($entry.Substring(3)))
    } elseif ($entry.EndsWith('.cs') -and ($entry -notlike '-*')) {
        $relative = [IO.Path]::GetRelativePath((Get-Location).Path, $entry).Replace('\','/')
        if ($relative -in $otherEdits) {
            $source = (& git show "HEAD:$relative") -join [Environment]::NewLine
            if ($LASTEXITCODE -ne 0) { throw "Cannot isolate parallel edits in $relative." }
        } else {
            $source = [IO.File]::ReadAllText($entry)
        }
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse, $entry, [Text.Encoding]::UTF8))
    }
}
if ($trees.Count -lt 2) { throw 'Missing production source list.' }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('CheckpointGate', $trees, $references, $options)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
$path = 'src/Session/EtgMultiplayerHostCheckpointState.cs'
$flowText = Get-Content -Raw -LiteralPath $path
$baselineText = (& git show "HEAD:$path") -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) { throw 'Missing historical checkpoint source.' }
function Read-MethodBodies($source, $names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse).GetRoot()
    foreach ($name in $names) {
        $matches = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name })
        if ($matches.Count -ne 1) { throw "Expected one $name method." }
        $matches[0].Body.ToString()
    }
}
$names = 'WriteCheckpointStats', 'ReadCheckpointStats', 'WriteCheckpointString', 'ReadCheckpointString', 'ReadCheckpointBool', 'ReadCheckpointBytes', 'WriteSharedKeyCheckpoint', 'ReadSharedKeyCheckpoint'
$baseline = @(Read-MethodBodies $baselineText $names)
$actual = @(Read-MethodBodies $flowText $names)
for ($i = 0; $i -lt $names.Count; $i++) {
    if (($baseline[$i] -replace '\s','') -cne ($actual[$i] -replace '\s','')) {
        throw "Historical code changed in $($names[$i])."
    }
}
$type = $compilation.GetTypeByMetadataName('EtgMultiplayer.HostCheckpointCodecAndState')
if ($null -eq $type -or !$type.IsSealed -or $type.DeclaredAccessibility.ToString() -ne 'Internal') {
    throw 'The codec and state must be an internal sealed namespace-level class.'
}
$exitTree = @($trees | Where-Object FilePath -like '*EtgMultiplayerHostCheckpointState.cs')
if ($exitTree.Count -ne 1 -or $flowText -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'Plugin partial remains in the exit file.' }
# Exercise the existing selection core and the extracted service methods in isolation
# without loading Unity. Project compilation above covers the actual host ports.
$root = $exitTree[0].GetRoot()
$class = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'HostCheckpointCodecAndState' })[0]
$serviceNames = 'LockRun','ClearPendingFloor','RestoreContinuation','ResetRun','TrySelectFloor','FreezeFloor','ApplyAuthoritativeFloor','RunFloorDifficulty','runFloorDifficulty','ReadCheckpointBool','ReadCheckpointBytes','ReadCheckpointString','WriteCheckpointString'
$selectionPorts = foreach ($member in $class.Members) {
    if ($member.Identifier.ValueText -in $serviceNames -or ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $member.Declaration.Variables[0].Identifier.ValueText -eq 'runFloorDifficulty')) { $member.ToFullString() }
}
$diff = Get-Content -Raw -LiteralPath 'src/Session/EtgMultiplayerDifficultyRun.cs'
$coreStart = $diff.IndexOf('    internal static class RunFloorDifficultySelection')
if ($coreStart -lt 0) { throw 'Selection core not found.' }
$core = $diff.Substring($coreStart)
$harnessHead = @'
using System;
using System.IO;
using System.Text;
namespace EtgMultiplayer {
    internal struct RunDifficultyRules {
        internal byte ActiveFloorPlayerCount;
        internal int Marker;
    }
    internal sealed class FloorDescriptor {
        internal uint epoch;
        internal int generation;
    }
    internal sealed class Harness {
        private const int MaxRecoveryBytes = 1024 * 1024;
        private static void RequireRecovery(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
'@
$harnessCheck = @'
        internal static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }
        internal static void CheckInvalid(Action action) {
            try { action(); } catch (InvalidDataException) { return; }
            throw new Exception("Invalid record accepted.");
        }
        public static void Check() {
            var a = new Harness(); var b = new Harness();
            a.LockRun(3, new RunDifficultyRules { Marker = 17 });
            b.LockRun(2, new RunDifficultyRules { Marker = 29 });
            RunDifficultyRules result;
            Assert(a.TrySelectFloor(1, 1, out result) && result.ActiveFloorPlayerCount == 3, "initial snapshot changed");
            a.ApplyAuthoritativeFloor(result, new FloorDescriptor { epoch = 1, generation = 1 });
            Assert(!a.TrySelectFloor(1, 2, out result), "new floor skipped roster");
            a.FreezeFloor(1, 2, 4);
            a.ClearPendingFloor();
            Assert(a.RunFloorDifficulty.LockedRun.Marker == 17, "floor reset changed locked run");
            Assert(b.RunFloorDifficulty.LockedRun.Marker == 29 && !b.RunFloorDifficulty.HasLockedFloor, "instances share selection state");
            a.ResetRun();
            Assert(b.RunFloorDifficulty.LockedRun.ActiveFloorPlayerCount == 2, "run reset affected second instance");
            byte[] wire;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream)) { WriteCheckpointString(writer, "rat", 96); wire = stream.ToArray(); }
            Assert(Convert.ToBase64String(wire) == "AwByYXQ=", "historical string encoding changed");
            using (var reader = new BinaryReader(new MemoryStream(wire))) Assert(ReadCheckpointString(reader, 96) == "rat", "string round-trip failed");
            CheckInvalid(delegate { ReadCheckpointBool(new BinaryReader(new MemoryStream(new byte[] {2}))); });
            CheckInvalid(delegate { ReadCheckpointString(new BinaryReader(new MemoryStream(new byte[] {3,0,65})), 96); });
            CheckInvalid(delegate { ReadCheckpointBytes(new BinaryReader(new MemoryStream(new byte[0])), 1024*1024+1); });
        }
    }
'@
$harness = $harnessHead + [Environment]::NewLine + ($selectionPorts -join [Environment]::NewLine) + [Environment]::NewLine + $harnessCheck + [Environment]::NewLine + $core
$testTypes = @(Add-Type -TypeDefinition $harness -CompilerOptions '/langversion:5' -PassThru)
($testTypes | Where-Object FullName -eq 'EtgMultiplayer.Harness').GetMethod('Check').Invoke($null, @())
Write-Output 'Checkpoint C# 5 project compilation and offline compatibility checks passed.'
