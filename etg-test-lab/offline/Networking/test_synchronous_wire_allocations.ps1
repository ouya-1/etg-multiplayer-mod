#requires -Version 7.2
param([string]$Baseline)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$inputs = @(Get-EtgmSourceFile (Join-Path $repo 'src'))
if ($Baseline) {
    $revision = git -C $repo rev-parse --verify --end-of-options "$Baseline^{commit}"
    if ($LASTEXITCODE) { throw "Unknown baseline: $Baseline" }
}
function Read-WireInput([string]$name) {
    $file = $inputs.Where({ $_.Name -ceq "$name.cs" })
    if ($file.Count -ne 1) { throw "Expected one source: $name" }
    if (!$Baseline) { return [IO.File]::ReadAllText($file[0].FullName) }
    $relative = [IO.Path]::GetRelativePath($repo, $file[0].FullName).Replace('\','/')
    $lines = git -C $repo show "${revision}:$relative"
    if ($LASTEXITCODE) { throw "Missing baseline source: $relative" }
    $lines -join "`n"
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$protocol = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-WireInput EtgMultiplayerProtocol),$parse)
$types = $protocol.GetRoot().Members.Members.Where({
    $_.Identifier.ValueText -in 'WireProtocol','WireEnvelope','ShotRecordLayout','EnvelopeCodec'
})
$relay = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-WireInput EtgMultiplayerCompatBeamRelay),$parse)
$shape = $relay.GetRoot().Members.Members.Where({ $_.Identifier.ValueText -eq 'CompatBeamMeshWire' })
$members = $shape.Members.Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
    $_.Identifier.ValueText -eq 'IsCompleteShape' })
$sources = @(
    "using System; using System.Collections.Generic; using System.Text; namespace EtgMultiplayer { $($types -join "`n") }"
    foreach ($name in 'ProjectileWire','GoopWire','PacketSlice','PacketInput') {
        Read-WireInput "EtgMultiplayer$name"
    }
    Read-WireInput PoseBufferSlot
    "using System; namespace EtgMultiplayer { static class CompatBeamMeshWire { $($members -join "`n") } }"
    [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $PSScriptRoot 'SynchronousWireAllocations.cs')).FullName)
)
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@($sources | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($_,$parse)
})
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$PSHOME/ref/*.dll" | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
    WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SynchronousWireTest',$trees,$refs,$options)
$output = [IO.MemoryStream]::new()
$result = $compilation.Emit($output)
if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
$type = [Reflection.Assembly]::Load($output.ToArray()).GetType('EtgMultiplayer.SynchronousWireAllocations',$true)
$output.Dispose()
"source=$(if($Baseline){$revision}else{'candidate'}) pid=$PID CLR=$([Environment]::Version) DOTNET_TieredCompilation=$env:DOTNET_TieredCompilation"
$type::Run()
