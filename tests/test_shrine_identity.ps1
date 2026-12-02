param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
function Identity([string]$Path) { [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash} }
$complete = @('EtgMultiplayerShrines.cs', 'EtgMultiplayerShrineRules.cs', 'EtgMultiplayerShrineMeta.cs',
    'EtgMultiplayerShrineTransactions.cs', 'EtgMultiplayerIdentityAnnouncements.cs')
if ([IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerShrineRules.cs')).Contains('PacketSlice')) {
    $complete += 'EtgMultiplayerPacketSlice.cs'
}
$projected = @('EtgMultiplayerIdentity.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerMod.cs')
$support = @('test_shrine_identity.ps1', 'ShrineTransactionTests.cs', 'ShrineIdentityTests.cs')
$libraries = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$inputs = @(foreach ($name in $complete + $projected) { Join-Path $Source $name })
$inputs += @(foreach ($name in $support) { Join-Path $PSScriptRoot $name })
$inputs += @(foreach ($name in $libraries) { Join-Path $core $name })
$manifest = @(foreach ($path in $inputs) {
    $snapshot = Join-Path $Out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [ordered]@{source=$path;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
})
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    nativeUnityExecution=$false;harmonyExecution=$true;identityExecution='product';codecRevision=241
    boundary='fixture Unity objects, native costs/effects/conversations, clock and transport; no outer envelope dispatch'
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path;windir=$env:WINDIR}
}
try {
    $parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
    $parserInputs = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        $path = Join-Path $parser "$name.dll"
        Add-Type -Path $path
        Identity $path
    })
    $roots = @{}
    foreach ($name in $projected) {
        $roots[$name] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Join-Path $Out $name))).GetRoot()
    }
    $generated = [Text.StringBuilder]::new()
    $spans = [Collections.Generic.List[object]]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`n")
    $null = $generated.Append("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    function Method([string]$File, [string]$Name) {
        $nodes = @($roots[$File].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -eq $Name -and $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        })
        if ($nodes.Count -ne 1) { throw "Non-unique method: $File $Name" }
        $nodes[0]
    }
    function Append-Span([string]$File, $Node, [string]$Name, [string]$Kind = 'member') {
        $path = Join-Path $Out $File
        $text = [IO.File]::ReadAllText($path).Substring($Node.Span.Start, $Node.Span.Length)
        $spans.Add([ordered]@{source=(Identity $path);member=$Name;kind=$Kind
            start=$Node.Span.Start;length=$Node.Span.Length;generatedStart=$generated.Length})
        $null = $generated.Append($text).Append("`n")
    }
    function Append-Field([string]$File, [string]$Name) {
        $nodes = @($roots[$File].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            $_.Declaration.Variables.Identifier.ValueText -contains $Name
        })
        if ($nodes.Count -ne 1) { throw "Non-unique field: $File $Name" }
        Append-Span $File $nodes[0] $Name
    }
    foreach ($name in @('Magic', 'PacketSize', 'MsgIdentity')) { Append-Field 'EtgMultiplayerMod.cs' $name }
    foreach ($name in @('MsgRoster', 'MaxLobbyCharacterIdentity', 'PeerTimeout', 'rosterRevision',
        'lastRosterRevision', 'lastRosterEpoch', 'hasRosterRevision')) { Append-Field 'EtgMultiplayerSession.cs' $name }
    foreach ($name in @('ReadParticipantId', 'BuildIdentityPacket')) {
        Append-Span 'EtgMultiplayerIdentity.cs' (Method 'EtgMultiplayerIdentity.cs' $name) $name
    }
    foreach ($name in @('BroadcastRoster', 'ApplyRoster', 'RemoveRemotePlayer')) {
        Append-Span 'EtgMultiplayerSession.cs' (Method 'EtgMultiplayerSession.cs' $name) $name
    }
    foreach ($name in @('BuildPacket', 'WritePacketHeader')) {
        Append-Span 'EtgMultiplayerMod.cs' (Method 'EtgMultiplayerMod.cs' $name) $name
    }
    $shape = Method 'EtgMultiplayerMod.cs' 'IsCompletePacket'
    $switch = @($shape.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax]
    })
    if ($switch.Count -ne 1) { throw 'Non-unique shape switch.' }
    $null = $generated.Append("private static bool IsCompletePacket(byte[] data) {`n")
    foreach ($statement in $shape.Body.Statements) {
        if ($statement -eq $switch[0]) { break }
        Append-Span 'EtgMultiplayerMod.cs' $statement 'shape-preamble' 'shape-statement'
    }
    $null = $generated.Append("switch (data[4]) {`n")
    foreach ($section in $switch[0].Sections) {
        foreach ($label in $section.Labels) {
            if ($label -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] -or
                $label.Value.ToString() -notin @('MsgIdentity', 'MsgRoster')) { continue }
            Append-Span 'EtgMultiplayerMod.cs' $label $label.Value.ToString() 'shape-label'
            foreach ($statement in $section.Statements) {
                Append-Span 'EtgMultiplayerMod.cs' $statement 'shape-result' 'shape-statement'
            }
        }
    }
    $null = $generated.Append("default: throw new InvalidOperationException(`"Outside shrine identity shape fixture.`"); } }`n} }`n")
    $generatedPath = Join-Path $Out 'ShrineIdentityProductPaths.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    [ordered]@{parser=$parserInputs;generated=(Identity $generatedPath);members=@($spans)} |
        ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'shrine-identity.exe'
    $sources = @(foreach ($name in $complete + @('ShrineTransactionTests.cs', 'ShrineIdentityTests.cs')) {
        Join-Path $Out $name
    }) + @($generatedPath, (Join-Path $Source 'EtgMultiplayerProjectileWire.cs'))
    # Historical slices with the inline reader do not require the protocol source.
    if ($generated.ToString().Contains('EnvelopeCodec.ReadGuid(')) {
        $guidPath = Join-Path $Out 'EnvelopeGuid.cs'
        $codec = & "$PSScriptRoot/extract_envelope_guid.ps1" ([IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerProtocol.cs')))
        [IO.File]::WriteAllText($guidPath, ('using System; namespace EtgMultiplayer {' + $codec + '}'))
        $sources += $guidPath
    }
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/optimize-', '/define:SHRINE_IDENTITY_PROBE',
        "/out:$exe", "/reference:$(Join-Path $Out '0Harmony.dll')") + $sources
    $result.compiler = Identity $csc
    $result.compiledInputs = @(foreach ($path in $sources) { Identity $path })
    $result.compileCommand = @($csc) + $arguments
    $compile = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw "Compilation failed: $Out\compile.log" }
    $result.executable = Identity $exe
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.summary = @($output | Where-Object { $_ -match '^SHRINE-IDENTITY ' })
    foreach ($row in $manifest) {
        if ((Get-FileHash -LiteralPath $row.source).Hash -cne $row.sha256 -or
            (Get-FileHash -LiteralPath $row.snapshot).Hash -cne $row.sha256) { throw "Input changed: $($row.source)" }
    }
    foreach ($row in $result.compiledInputs) {
        if ((Get-FileHash -LiteralPath $row.path).Hash -cne $row.sha256) { throw "Compiled input changed: $($row.path)" }
    }
    if ($result.checks -eq 0 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or ([bool]$ExpectFailure -ne ($result.failures.Count -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = 'PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE'
    Write-Output ("SHRINE_IDENTITY checks={0} failures={1} expectedFailure={2} out={3}" -f
        $result.checks, $result.failures.Count, [bool]$ExpectFailure, $Out)
}
catch { $result.failure = $_.Exception.ToString(); throw }
finally { $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM }
