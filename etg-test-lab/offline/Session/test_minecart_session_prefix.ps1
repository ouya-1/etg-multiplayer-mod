#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SourceDirectory = (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'),
    [string]$Revision = ''
)

function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = $root
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}
function Resolve-EtgmRevisionPath([string]$repo, [string]$rev, [string]$fileName, [switch]$Optional) {
    $files = @(& git -C $repo ls-tree -r --name-only --end-of-options $rev -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $fileName })
    if ($LASTEXITCODE -ne 0) { throw "Cannot list revision: $rev" }
    if ($Optional -and !$files.Count) { return }
    if ($files.Count -ne 1) { throw "Expected one $fileName at $rev, found $($files.Count)" }
    return $files[0]
}

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$project = (Join-Path $PSScriptRoot '../../..')
if ($Revision) {
    $sourcePath = Resolve-EtgmRevisionPath $project $Revision 'EtgMultiplayerMineCart.cs'
    $lines = & git -C $project show ($Revision + ':' + $sourcePath)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read revision: $Revision" }
    $source = $lines -join "`n"
} else {
    $sourcePath = Resolve-EtgmSrc $SourceDirectory 'EtgMultiplayerMineCart.cs'
    $source = [IO.File]::ReadAllText($sourcePath)
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'Product source has parse errors.' }
$owners = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($owners.Count -ne 1) { throw 'Product class is not unique.' }
$names = @(
    'MineCartLateUpdatePrefix', 'RestateMirroredCartAppearance', 'CartRestateBailReason', 'HasCartRiders',
    'cartRiders', 'cartRestateCalls', 'cartRestateLastFrame', 'cartRestateBails', 'cartPoseStep',
    'cartRestateFrame', 'cartRestateCount', 'cartAppearanceTicks'
)
$parts = [Collections.Generic.List[string]]::new()
foreach ($name in $names) {
    $members = @($owners[0].Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        } else {
            $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name
        }
    })
    if ($members.Count -ne 1) { throw "Product member is missing or ambiguous: $name" }
    $parts.Add($members[0].ToString())
}
$generated = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($parts -join "`n") + '}}'
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MineCartSessionPrefixTests.cs'))
$syntaxTrees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($generated),
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture)
)
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($assemblyPath in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($assemblyPath))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    ('MineCartSessionPrefix_' + [guid]::NewGuid().ToString('N')), $syntaxTrees, $references.ToArray(), $options)
$stream = [IO.MemoryStream]::new()
try {
    $emitted = $compilation.Emit($stream)
    if (-not $emitted.Success) {
        $emitted.Diagnostics | ForEach-Object { Write-Output $_.ToString() }
        throw 'Mine cart prefix regression did not compile.'
    }
    $assembly = [Reflection.Assembly]::Load($stream.ToArray())
} finally {
    $stream.Dispose()
}
$entry = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run')
$writer = [IO.StringWriter]::new()
$original = [Console]::Out
try {
    [Console]::SetOut($writer)
    $exitCode = $entry.Invoke($null, $null)
} finally {
    [Console]::SetOut($original)
    $output = $writer.ToString()
    $writer.Dispose()
}
Write-Output "SOURCE revision=$(if ($Revision) { $Revision } else { 'working-tree' }) path=$sourcePath"
Write-Output 'LIMITS: Actual prefix, restate, bail reason, rider check and diagnostic fields. Unity objects, cart key lookup and wheel animation are doubles. In-memory compilation only; no game, full build, timing measurement or WINDOW.'
Write-Output $output
if ($exitCode -ne 0) { throw 'Mine cart session prefix regression failed.' }
