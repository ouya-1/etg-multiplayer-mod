param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Label, [switch]$AllCoinPackets)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path ([IO.Path]::GetFullPath($Run)) "coin-grant-wire-$Label"
if (Test-Path -LiteralPath $out) { throw 'Evidence already exists' }
New-Item -ItemType Directory -Path $out | Out-Null
trap {
    if ($out -and (Test-Path -LiteralPath $out) -and -not (Test-Path -LiteralPath (Join-Path $out 'result.json'))) {
        @{passed=$false;error=$_.ToString();nativeUnityExecution=$false} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    }
    throw $_
}
function Identity([string]$path) {
    $file = Get-Item -LiteralPath $path
    @{path=$file.FullName; size=$file.Length; sha256=(Get-FileHash -LiteralPath $path).Hash}
}
$parser = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $PSHOME $_ }
foreach ($path in $parser) { Add-Type -Path $path }
$parser += [System.Collections.Immutable.ImmutableArray].Assembly.Location
$trees = @{}
$sources = @()
$spans = @()
$names = @('EtgMultiplayerCurrency.cs','EtgMultiplayerMod.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerIdentity.cs')
# Accept both the historical flat tree and current thematic source directories.
$paths = @{}
foreach ($file in Get-ChildItem -LiteralPath $Source -Filter '*.cs' -File -Recurse) {
    if ($file.Name -notin ($names + @('EtgMultiplayerCoinNamespace.cs','EtgMultiplayerPacketEconomy.cs','EtgMultiplayerPacketValidation.cs'))) { continue }
    if ($paths.ContainsKey($file.Name)) { throw "Ambiguous source: $($file.Name)" }
    $paths[$file.Name] = $file.FullName
}
$hasNamespace = $paths.ContainsKey('EtgMultiplayerCoinNamespace.cs')
if ($hasNamespace) { $names += 'EtgMultiplayerCoinNamespace.cs' }
foreach ($name in $names) {
    $path = $paths[$name]
    Copy-Item -LiteralPath $path -Destination (Join-Path $out $name)
    $sources += Identity $path
    $text = [IO.File]::ReadAllText((Join-Path $out $name))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Invalid source: $name" }
    $trees[$name] = $tree.GetRoot()
}
function RecordNode($node, [string]$name) {
    $script:spans += @{source=Identity (Join-Path $out $name); start=$node.SpanStart; length=$node.Span.Length; text=$node.ToString()}
    return $node.ToString()
}
function Field([string]$file, [string]$name) {
    $nodes = @($trees[$file].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq $name }).Count -eq 1 })
    if ($nodes.Count -ne 1) { throw "Expected one field: $name" }
    RecordNode $nodes[0] $file
}
$method = @($trees['EtgMultiplayerMod.cs'].DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'IsCompletePacket' })
if ($method.Count -ne 1) { throw 'Expected actual IsCompletePacket' }
$packetNames = if ($AllCoinPackets) {
    @('Spawn','Claim','Grant','Remove','GrantAck','Ledger','Announce','Adopt','Result')
} else { @('Grant','Ledger') }
$sourceFileForSections='EtgMultiplayerMod.cs'
$projectedMethod=$method[0]
$coinRule=''; $portUsing=''; $portClass=''
$domainMode=$projectedMethod.ToString() -cnotmatch '\bcase MsgCoinGrant:'
if ($domainMode) {
    $sourceFileForSections='EtgMultiplayerPacketEconomy.cs'
    $path=$paths[$sourceFileForSections]
    Copy-Item -LiteralPath $path -Destination (Join-Path $out $sourceFileForSections)
    $sources += Identity $path
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $out $sourceFileForSections)))
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw 'Invalid Economy source'}
    $nodes=@($tree.GetRoot().DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'PacketEconomy'})
    $validators=@($nodes | Where-Object {$_.Identifier.ValueText -ceq 'TryValidate' -and $_.ParameterList.Parameters.Count -eq 6})
    $rules=@($nodes | Where-Object {$_.Identifier.ValueText -ceq 'IsCoin' -and $_.ParameterList.Parameters.Count -eq 4})
    if ($validators.Count -ne 1 -or $rules.Count -ne 1) {throw 'Expected Economy validator and actual coin predicate'}
    $projectedMethod=$validators[0]
    $coinRule=RecordNode $rules[0] $sourceFileForSections
    $domain=$projectedMethod.Parent
    if ($domain.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
        $using=@($domain.Parent.Usings | Where-Object { $_.Alias -and $_.Alias.Name.Identifier.ValueText -ceq 'Port' })
        if ($using.Count -ne 1) { throw 'Expected economy adapter alias' }
        $portUsing=RecordNode $using[0] $sourceFileForSections
        $hostFile='EtgMultiplayerPacketValidation.cs'
        $path=$paths[$hostFile]
        Copy-Item -LiteralPath $path -Destination (Join-Path $out $hostFile)
        $sources += Identity $path
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $out $hostFile)))
        if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw 'Invalid adapter source'}
        $owners=@($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EconomyPacketAccess' -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
        if ($owners.Count -ne 1) {throw 'Missing economy adapter'}
        $portMembers=foreach ($key in $packetNames) {
            foreach ($fieldName in "MsgCoin$key","Coin${key}PacketSize") {
                $field=@($owners[0].Members | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $fieldName })
                if ($field.Count -ne 1) {throw "Missing original adapter alias $fieldName"}
                RecordNode $field[0] $hostFile
            }
        }
        $portClass="internal static class EconomyPacketAccess { $($portMembers -join [Environment]::NewLine) }"
    }
}
$sections = foreach ($kind in $packetNames) {
    $name = "MsgCoin$kind"
    $section = @($projectedMethod.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
        @($_.Labels | Where-Object { $_.Value -and ($_.Value.ToString() -ceq $name -or ($portUsing -and $_.Value.ToString() -ceq "Port.$name")) }).Count -eq 1 })
    if ($section.Count -ne 1 -or $section[0].Labels.Count -ne 1) { throw "Expected one owned switch branch: $name" }
    RecordNode $section[0] $sourceFileForSections
}
$shapePrelude=if ($domainMode) {'int offset=0, length=data.Length; bool valid=false;'} else {''}
$shapeReturn=if ($domainMode) {'return valid;'} else {''}
$fields = foreach ($kind in $packetNames) {
    Field 'EtgMultiplayerCurrency.cs' "MsgCoin$kind"
    Field 'EtgMultiplayerCurrency.cs' "Coin${kind}PacketSize"
}
$revision = Field 'EtgMultiplayerProtocol.cs' 'Revision'
$binding = Field 'EtgMultiplayerIdentity.cs' 'ProtocolRevision'
$namespaceHelper = ''
if ($hasNamespace) {
    $helper = @($trees['EtgMultiplayerCoinNamespace.cs'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'IsCompleteCoinPacket' })
    if ($helper.Count -ne 1) { throw 'Expected actual IsCompleteCoinPacket' }
    $namespaceHelper = RecordNode $helper[0] 'EtgMultiplayerCoinNamespace.cs'
}
$types = ($packetNames | ForEach-Object { "MsgCoin$_" }) -join ','
$sizes = ($packetNames | ForEach-Object { "Coin${_}PacketSize" }) -join ','
$namespaceLiteral = $hasNamespace.ToString().ToLowerInvariant()
$allLiteral = $AllCoinPackets.IsPresent.ToString().ToLowerInvariant()
$generated = @"
using System;
$portUsing
internal static class WireProtocol { $revision }
internal static class EtgMultiplayerPlugin {
$portClass
$($fields -join "`n")
$binding
$namespaceHelper
$coinRule
private static bool Shape(byte[] data) { $shapePrelude switch(data[4]) { $($sections -join [Environment]::NewLine) default: return false; } $shapeReturn }
private static int checks, failures;
private static void Check(byte type, int size, byte version, bool expected, string name, bool zero = false) {
    byte[] data = new byte[size]; data[4] = type; data[5] = version;
    if ($namespaceLiteral && !zero) data[data.Length - 8] = 1;
    bool ok = Shape(data) == expected; checks++; if (!ok) failures++;
    Console.WriteLine((ok ? "PASS " : "FAIL ") + type + "-" + name);
}
private static int Main() {
    byte[] types = new byte[] { $types };
    int[] payloadSizes = new int[] { $sizes };
    for (int i = 0; i < types.Length; i++) {
        byte type = types[i];
        int size = payloadSizes[i] + ($namespaceLiteral ? 8 : 0);
        Check(type,size,ProtocolRevision,true,"current");
        Check(type,size,(byte)(ProtocolRevision-1),false,"older-version");
        Check(type,size,unchecked((byte)(ProtocolRevision+1)),false,"newer-version");
        Check(type,size-1,ProtocolRevision,false,"short");
        Check(type,size+1,ProtocolRevision,false,"long");
        int other = $namespaceLiteral ? payloadSizes[i] : payloadSizes[i] + 8;
        if (!$allLiteral && ProtocolRevision <= 124) other = ProtocolRevision == 124 ? 61 : 65;
        Check(type,other,ProtocolRevision,false,"other-format");
        Check(type,other,(byte)(ProtocolRevision == 125 ? 124 : 125),false,"other-peer");
        if ($allLiteral) Check(type,size,ProtocolRevision,!$namespaceLiteral,"zero-namespace",true);
    }
    Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
    return failures == 0 ? 0 : 1;
}}
"@
$sourceFile = Join-Path $out 'GrantWireProbe.cs'
$generated | Set-Content -LiteralPath $sourceFile -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'GrantWireProbe.exe'
$command = @('/noconfig','/nologo','/langversion:5','/target:exe',"/out:$exe",$sourceFile)
$compile = @(& $csc @command 2>&1)
$compileExit = $LASTEXITCODE
($compile -join [Environment]::NewLine) | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$testExit = -1
$output = @()
if ($compileExit -eq 0) { $output = @(& $exe 2>&1); $testExit = $LASTEXITCODE }
($output -join [Environment]::NewLine) | Set-Content -LiteralPath (Join-Path $out 'tests.log') -Encoding utf8
$result = @{passed=($compileExit -eq 0 -and $testExit -eq 0); sources=$sources; spans=$spans;
    parser=@($parser | ForEach-Object { Identity $_ }); runner=Identity $PSCommandPath; compiler=Identity $csc;
    command=@($csc)+$command; compileExit=$compileExit; testCommand=@($exe); testExit=$testExit;
    generated=Identity $sourceFile; compileLog=Identity (Join-Path $out 'compile.log');
    testLog=Identity (Join-Path $out 'tests.log'); nativeUnityExecution=$false;
    allCoinPackets=$AllCoinPackets.IsPresent; namespaceSupported=$hasNamespace;
    scope='Actual selected IsCompletePacket switch sections, namespace validator and constants; envelope dispatch and peer handshake are outside this probe'}
if (Test-Path -LiteralPath $exe) { $result.artifact = Identity $exe }
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$output
if (-not $result.passed) { exit 1 }
