#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')).TrimEnd('\')
if (-not $Out.StartsWith($build + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
function Assert-NoReparse([string]$Path) {
    $item = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $item) {
        if ($item.Exists -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($item.FullName)"
        }
        $item = $item.Parent
    }
}
Assert-NoReparse $Out
$null = New-Item -ItemType Directory -Path $Out
$mod = Join-Path $project 'src/EtgMultiplayerMod.cs'
$world = Join-Path $project 'src/EtgMultiplayerWorld.cs'
$projectiles = Join-Path $project 'src/EtgMultiplayerProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileEnvelopeTests.cs'
$fullSources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs') |
    ForEach-Object { Join-Path $project "src/$_" }
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll') |
    ForEach-Object { Join-Path $framework $_ }
$parserRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parserRoot $_ }
$paths = @($mod, $world, $projectiles, $fixture, $PSCommandPath, $csc) + $fullSources + $references + $parsers
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';issue=25;expectedFailure=[bool]$ExpectFailure
    checks=0;failures=@();compilerExit=$null;testExit=$null;performance=@()
    powerShell=$PSVersionTable.PSVersion.ToString()
    boundary='Complete product envelope validation and identity-gated dispatch members, actual selected unwrapped shape clauses and full protocol/reliable sources. Unrelated payload whitelist, peer handles, traces and dispatch sinks are fixtures; no Unity, transport, gameplay or native performance acceptance.'
}
$generatedPath = Join-Path $Out 'ProjectileEnvelopeMembers.cs'
$exe = Join-Path $Out 'projectile-envelope.exe'
$spans = [Collections.Generic.List[object]]::new()
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $texts = @{}
    $roots = @{}
    foreach ($path in @($mod, $world, $projectiles)) {
        $texts[$path] = [IO.File]::ReadAllText($path)
        $roots[$path] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($texts[$path]).GetRoot()
    }
    function Get-Member([string]$Path, [string]$Name) {
        $nodes = @($roots[$Path].DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
            }
            return $_.Identifier.ValueText -ceq $Name
        })
        if ($nodes.Count -ne 1) { throw "Expected exactly one member: $Path $Name" }
        return $nodes[0]
    }
    function Get-Source([string]$Path, [string]$Name, [Microsoft.CodeAnalysis.SyntaxNode]$Node) {
        $spans.Add([ordered]@{path=$Path;member=$Name;start=$Node.Span.Start;length=$Node.Span.Length
            line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        return $texts[$Path].Substring($Node.Span.Start, $Node.Span.Length)
    }
    $generated = [Text.StringBuilder]::new("using System;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    $groups = @(
        @{path=$mod; names=@('Magic','MsgPlayerState','MsgEnemyRemove')}
        @{path=$projectiles; names=@('MsgProjectileSnapshot','MsgProjectileRemove','ProjectileRecordSize')}
        @{path=$world; names=@('MsgWorldEnvelope','WorldEnvelopeSize','IsCompleteWorldEnvelope','HandleWorldEnvelope')}
    )
    foreach ($group in $groups) {
        foreach ($name in $group.names) {
            $node = Get-Member $group.path $name
            $null = $generated.Append((Get-Source $group.path $name $node)).Append("`n")
        }
    }
    $complete = Get-Member $mod 'IsCompletePacket'
    $switch = @($complete.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    if ($switch.Count -ne 1 -or $complete.Body.Statements[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) {
        throw 'Unexpected IsCompletePacket structure.'
    }
    $null = $generated.Append("private static bool IsCompletePacket(byte[] data) {`n")
    $null = $generated.Append((Get-Source $mod 'IsCompletePacket.initial-guard' $complete.Body.Statements[0])).Append("`n")
    $null = $generated.Append("switch (").Append($switch[0].Expression.ToString()).Append(") {`n")
    foreach ($name in @('MsgProjectileSnapshot','MsgProjectileRemove')) {
        $sections = @($switch[0].Sections | Where-Object {
            @($_.Labels | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax]
            } | ForEach-Object { $_.Value.ToString() }) -ccontains $name
        })
        if ($sections.Count -ne 1) { throw "Expected exactly one shape clause: $name" }
        $null = $generated.Append((Get-Source $mod "IsCompletePacket.$name" $sections[0])).Append("`n")
    }
    $null = $generated.Append("default: return false; } }`n} }`n")
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $referenceArgs = @($references | ForEach-Object { "/r:$_" })
    & $csc /nologo /noconfig /nostdlib+ /utf8output /warn:0 /langversion:5 /optimize+ "/out:$exe" `
        @referenceArgs $generatedPath $fixture @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Envelope fixture compilation failed.' }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.performance = @($lines | Where-Object { $_ -match '^PERF ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PROJECTILE_ENVELOPE ' })
    foreach ($input in $inputs) {
        if ((Get-Item -LiteralPath $input.path).Length -ne $input.bytes -or
            (Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    if ($result.checks -ne 19 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        (($result.failures.Count -gt 0) -ne [bool]$ExpectFailure)) { throw 'Unexpected envelope fixture outcome.' }
    $result.status = if ($result.testExit -eq 0) { 'PASS_OFFLINE' } else { 'FAIL_PRODUCT_PATH' }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $cleanup = [ordered]@{status='NOT_ATTEMPTED';beforeBytes=0L;afterBytes=0L;removed=@()}
    try {
        Assert-NoReparse $Out
        $cleanup.beforeBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
        $live = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($live.Count) { throw 'Envelope output is still in use.' }
        foreach ($path in @($generatedPath, $exe)) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ine $Out -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unsafe generated output.'
            }
            $row = [ordered]@{path=$path;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
            Remove-Item -LiteralPath $path -ErrorAction Stop
            if (Test-Path -LiteralPath $path) { throw 'Generated output still exists after deletion.' }
            $cleanup.removed += $row
        }
        $cleanup.status = 'CLEANED'
    }
    catch { $cleanup.status='BLOCKED'; $cleanup.error=$_.Exception.Message }
    $cleanup.afterBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
    $cleanup.retained = 'Input identities, extraction spans and bounded compile/test logs; byte totals exclude this result receipt.'
    $result.cleanup = $cleanup
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 7
}
