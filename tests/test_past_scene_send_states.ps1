param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [switch]$NegativeControl
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
New-Item -ItemType Directory -Path $output | Out-Null

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$pastScenePath = Join-Path $source 'EtgMultiplayerPastScene.cs'
$pastSceneText = [IO.File]::ReadAllText($pastScenePath)
if ($NegativeControl) {
    $needle = 'if (!BroadcastWorldPacket(send.Packets[send.Next])) continue;'
    if ([regex]::Matches($pastSceneText, [regex]::Escape($needle)).Count -ne 1) {
        throw 'Negative control mutation target missing'
    }
    $pastSceneText = $pastSceneText.Replace($needle, 'BroadcastWorldPacket(send.Packets[send.Next]);')
}

$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pastSceneText).GetRoot()
$sendClass = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PastSceneSend'
})
if ($sendClass.Count -ne 1) { throw 'Expected one PastSceneSend class' }
$methods = @('PublishPastScene', 'SendPastSceneStates') | ForEach-Object {
    $name = $_
    $found = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($found.Count -ne 1) { throw "Expected one method: $name" }
    $found[0].ToFullString()
}
$methods += @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables.Identifier.ValueText -ccontains 'pastSceneSendIds'
} | ForEach-Object ToFullString)

$productSlice = Join-Path $output 'PastSceneSendSlice.cs'
[IO.File]::WriteAllText($productSlice,
    "using System;`nusing System.Collections.Generic;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $sendClass[0].ToFullString() + "`n" + ($methods -join "`n") + "`n} }`n",
    [Text.UTF8Encoding]::new($false))

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $output 'PastSceneSendStatesTests.exe'
$compileSources = @(
    $productSlice,
    (Join-Path $source 'EtgMultiplayerPastSceneWire.cs'),
    (Join-Path $source 'EtgMultiplayerTransport.cs'),
    (Join-Path $source 'EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $source 'EtgMultiplayerProtocol.cs'),
    (Join-Path $source 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $PSScriptRoot 'PastSceneSendStatesTests.cs')
)

try {
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exe" @compileSources
    if ($LASTEXITCODE -ne 0) { throw 'PastSceneSendStatesTests compilation failed' }
    $runOut = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $runOut | ForEach-Object { Write-Output $_ }
    if ($NegativeControl) {
        if ($exit -eq 0) { throw 'Negative control unexpectedly passed' }
        if (@($runOut | Where-Object { $_ -like 'FAIL failed send*' }).Count -eq 0) {
            throw 'Negative control did not hit expected failure assertion'
        }
        Write-Output 'PAST_SCENE_SEND_STATES_NEGATIVE_CONTROL caught=True'
        exit 0
    }
    if ($exit -ne 0) { throw "PastSceneSendStatesTests failed (exit=$exit)" }
    exit 0
}
finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
}
