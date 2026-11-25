#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$Revision
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw 'Use a fresh output directory.' }
$null = New-Item -ItemType Directory -Path $Out
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$sourcePath = Join-Path $SourceRoot 'src/EtgMultiplayerWeapons.cs'
if ($Revision) {
    $source = (& git -C $SourceRoot show "${Revision}:src/EtgMultiplayerWeapons.cs") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the baseline source.' }
} else {
    $source = [IO.File]::ReadAllText($sourcePath)
}
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$owner = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
$pieces = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
foreach ($name in @('RemoteReloadSceneEntry', 'DriveRemoteReloadScenePlaced')) {
    $members = @($owner.Members | Where-Object {
        $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name
    })
    if ($members.Count -ne 1) { throw "Expected one product member: $name" }
    $member = $members[0]
    $pieces.Add($member.ToString())
    $spans.Add([ordered]@{ path = $sourcePath; member = $name; start = $member.SpanStart; length = $member.Span.Length })
}
$product = 'using System; using System.Collections; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}'
$productPath = Join-Path $Out 'Product.cs'
[IO.File]::WriteAllText($productPath, $product, [Text.UTF8Encoding]::new($false))
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($path in @($productPath, (Join-Path $PSScriptRoot 'ReloadSceneIntroTests.cs'))) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $path))
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($file in @('mscorlib.dll', 'System.dll', 'System.Core.dll')) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $file)))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ReloadSceneIntroTests', $trees.ToArray(), $references.ToArray(), $options)
$exe = Join-Path $Out 'ReloadSceneIntroTests.exe'
$stream = [IO.File]::Create($exe)
try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
$emitted.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $Out 'compile.log')
$spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json')
if (-not $emitted.Success) { $emitted.Diagnostics | ForEach-Object ToString; throw 'Intro fixture compilation failed.' }
$process = Start-Process -FilePath $exe -WorkingDirectory $Out -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $Out 'stdout.log') -RedirectStandardError (Join-Path $Out 'stderr.log')
if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit(); throw 'Intro fixture timed out.' }
$process.WaitForExit()
Get-Content -LiteralPath (Join-Path $Out 'stdout.log')
Get-Content -LiteralPath (Join-Path $Out 'stderr.log')
[ordered]@{
    exit = $process.ExitCode; sourceRoot = $SourceRoot; revision = $Revision; nativeUnity = $false; window = 'NOT_USED'
    boundary = 'Complete product placed-reload IEnumerator and entry declaration execute. The animator completion endpoint, Unity object staging and identity/retirement endpoints are CLR models. No native animation frames, real prefabs, actual slot transport, collision, Unity, Steam or full plugin build.'
    cleanup = 'Generated slice and executable retained for independent executor review; not repository inputs.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'result.json')
exit $process.ExitCode
