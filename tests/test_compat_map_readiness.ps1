#requires -Version 7.0
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot; $src=Join-Path $root src
$out=Join-Path $env:TEMP ('etgm-compat-readiness-'+[guid]::NewGuid().ToString('N')); $null=New-Item -ItemType Directory -Path $out; "output=$out"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'); Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerIdentity.cs')))
$member=@($tree.GetRoot().DescendantNodes()|Where-Object{$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'LocalContentFingerprint'})
if($member.Count -ne 1){throw 'Product member not unique'}
$path=Join-Path $out 'Member.cs'; [IO.File]::WriteAllText($path,('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+$member[0].ToString()+'} }'))
$exe=Join-Path $out 'ready.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /target:exe "/out:$exe" $path (Join-Path $src 'EtgMultiplayerCompatCatalogHello.cs') (Join-Path $src 'EtgMultiplayerCompatPickups.cs') (Join-Path $src 'EtgMultiplayerCompatWireMap.cs') (Join-Path $src 'EtgMultiplayerCompatDiscovery.cs') (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs') (Join-Path $PSScriptRoot 'CompatMapReadinessTests.cs'); if($LASTEXITCODE){throw 'Readiness compile failed'}
& $exe; exit $LASTEXITCODE
