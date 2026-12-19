#requires -Version 7.0
param([switch]$OldEpochNegativeControl)
$ErrorActionPreference = 'Stop'

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $repo 'src'))
function Resolve-EtgmSrc([string]$FileName) {
    $hits = @($sourceFiles | Where-Object Name -CEQ $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$floors = Resolve-EtgmSrc 'EtgMultiplayerFloors.cs'
$sources = @($floors; (Join-Path $PSScriptRoot 'Batch1GoopRecoveryTests.cs')
    foreach ($unit in 'Protocol','ReliableStream','Transport','TransportPolicy','WorkScheduler','GoopWire','BaselineTransfer') {
        Resolve-EtgmSrc "EtgMultiplayer$unit.cs"
    }
)
$index = New-TestInputIndex -SourceFiles $sources
$gateMember = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.TimedOutFloorGate'
$gate = $gateMember.Source
if ($OldEpochNegativeControl) {
    # Simulate accepting older epochs, only in this compilation. The unchanged fixture must fail.
    $guard = 'epochDelta > 0'
    if ([regex]::Matches($gate, [regex]::Escape($guard)).Count -ne 1) {
        throw 'Old-epoch negative control anchor missing or ambiguous'
    }
    $gate = $gate.Replace($guard, 'epochDelta != 0')
}

# Compile the real nested gate without loading its Unity-dependent host or any game assembly.
$gateSource = "using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $gate } }"
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    $index.Compilation.SyntaxTrees | Where-Object FilePath -CNE $floors
    $gateTree = $index.Compilation.SyntaxTrees | Where-Object FilePath -CEQ $floors
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($gateSource, $gateTree.Options, $gateTree.FilePath)
)
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Batch1GoopRecovery', $trees, $references, $options)
$image = [IO.MemoryStream]::new()
try {
    $result = $program.Emit($image)
    if (!$result.Success) {
        throw (($result.Diagnostics | Where-Object Severity -EQ Error) -join [Environment]::NewLine)
    }
    $assembly = [Reflection.Assembly]::Load($image.ToArray())
} finally { $image.Dispose() }
$entry = $assembly.GetType('EtgMultiplayerTests.Batch1GoopRecoveryTests', $true).GetMethod('Main')
exit $entry.Invoke($null, $null)
