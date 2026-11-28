#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = (Join-Path $project 'build')
if (-not $Out.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output must be a fresh build child: $Out"
}
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite existing output: $Out" }
$ancestorPath = Split-Path $Out -Parent
while ($ancestorPath -and -not (Test-Path -LiteralPath $ancestorPath)) { $ancestorPath = Split-Path $ancestorPath -Parent }
$ancestor = if ($ancestorPath) { Get-Item -LiteralPath $ancestorPath } else { $null }
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$LF = [string][char]10
function Identity([string]$Path) {
    [ordered]@{ path = $Path; sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
}
function Get-StringSha256([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}
$srcRel = @('src/EtgMultiplayerPlayerShots.cs', 'src/EtgMultiplayerPlayerShotLease.cs',
    'src/EtgMultiplayerProjectileWire.cs', 'src/EtgMultiplayerAllocA1Pilot.cs',
    'src/EtgMultiplayerIdentity.cs', 'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerMod.cs')
$fixtureRel = 'tests/AllocA1PilotTests.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$parserDir = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parserNames = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')
$inputs = [Collections.Generic.List[object]]::new()
foreach ($rel in $srcRel) { $inputs.Add((Identity (Join-Path $project $rel))) }
$inputs.Add((Identity $csc))
foreach ($name in $parserNames) { $inputs.Add((Identity (Join-Path $parserDir $name))) }
$inputs.Add((Identity (Join-Path $project $fixtureRel)))
$inputs.Add((Identity $PSCommandPath))
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    schema = 1; status = 'INCOMPLETE'; passed = $false
    nativeUnityExecution = $false; harmonyExecution = $false
    boundary = 'Offline only: product BuildPlayerShotPacket/BuildPlayerShotHeader extracted verbatim; fixture stubs Unity types/lease/projectile only. No Unity, Harmony, network, native or game execution.'
    plan = 'build/lane-alloc-a1/PLAN.md SHA256 aac8f822b7d444884a2640b127c86303910ab902237e87506ee245ff823c0258: S11-W1 old/new bytes + allocation'
    checks = 0; mutations = @(); allocSamples = @(); byteGate = $null
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path }
    powerShell = $PSVersionTable.PSVersion.ToString()
    cleanup = $null; inputChanges = @(); error = $null
}
$exeFiles = [Collections.Generic.List[object]]::new()
try {
    foreach ($name in $parserNames) { Add-Type -Path (Join-Path $parserDir $name) }
    $roots = @{}
    foreach ($rel in @('src/EtgMultiplayerPlayerShots.cs', 'src/EtgMultiplayerPlayerShotLease.cs')) {
        $text = [IO.File]::ReadAllText((Join-Path $project $rel))
        $roots[$rel] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    }
    function Append-Member([string]$file, [string]$name, [Text.StringBuilder]$generated) {
        $nodes = @($roots[$file].DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $file $name (found $($nodes.Count))" }
        $node = $nodes[0]
        $sourceText = [IO.File]::ReadAllText((Join-Path $project $file))
        $null = $generated.Append($sourceText.Substring($node.Span.Start, $node.Span.Length)).Append($LF)
    }
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append('using System;' + $LF + 'using System.Collections.Generic;' + $LF)
    $null = $generated.Append('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $LF)
    $shots = 'src/EtgMultiplayerPlayerShots.cs'
    $lease = 'src/EtgMultiplayerPlayerShotLease.cs'
    foreach ($name in @('MsgPlayerShots', 'MsgPlayerShotEnds', 'PlayerShotRecordSize', 'playerShotSequence')) {
        Append-Member $shots $name $generated
    }
    Append-Member $shots 'BuildPlayerShotPacket' $generated
    foreach ($name in @('PlayerShotHeaderSize', 'PlayerShotSourceOffset')) { Append-Member $lease $name $generated }
    Append-Member $lease 'BuildPlayerShotHeader' $generated
    $modText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
    $magicMatch = [regex]::Match($modText, 'private const uint Magic = (0x[0-9A-Fa-f]+);')
    if (-not $magicMatch.Success) { throw 'Product Magic constant not found.' }
    $protocolText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProtocol.cs'))
    $revisionMatch = [regex]::Match($protocolText, 'public const byte Revision = (\d+);')
    if (-not $revisionMatch.Success) { throw 'Product Protocol revision not found.' }
    $revision = [int]$revisionMatch.Groups[1].Value
    $magic = $magicMatch.Groups[1].Value
    $null = $generated.Append('private const uint Magic = ' + $magic + ';' + $LF)
    $null = $generated.Append('private const byte ProtocolRevision = ' + $revision + ';' + $LF)
    $null = $generated.Append('} }' + $LF)
    $productText = $generated.ToString()
    [IO.File]::WriteAllText((Join-Path $Out 'Product.cs'), $productText, [Text.UTF8Encoding]::new($false))
    $baseline = Join-Path $Out 'baseline'
    $null = New-Item -ItemType Directory -Path $baseline
    Copy-Item -LiteralPath (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs') -Destination (Join-Path $baseline 'ProjectileWire.cs')
    Copy-Item -LiteralPath (Join-Path $project 'src/EtgMultiplayerAllocA1Pilot.cs') -Destination (Join-Path $baseline 'AllocA1Pilot.cs')
    [IO.File]::WriteAllText((Join-Path $baseline 'Product.cs'), $productText, [Text.UTF8Encoding]::new($false))
    function Compile-Case([string]$Name) {
        $dir = Join-Path $Out $Name
        $exe = Join-Path $dir 'AllocA1PilotTests.exe'
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', "/out:$exe",
            ('/r:' + (Join-Path $framework 'System.dll')),
            ('/r:' + (Join-Path $framework 'System.Core.dll')),
            (Join-Path $dir 'Product.cs'), (Join-Path $dir 'ProjectileWire.cs'),
            (Join-Path $dir 'AllocA1Pilot.cs'), (Join-Path $project 'src/EtgMultiplayerCompatShotShellWire.cs'),
            (Join-Path $PSScriptRoot 'AllocA1PilotTests.cs'))
        $compile = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
        $compile | Set-Content -LiteralPath (Join-Path $Out ('compile-' + $Name + '.log')) -Encoding utf8NoBOM
        if ($LASTEXITCODE -ne 0) { throw ('Compilation failed: ' + $Name + $LF + ($compile -join $LF)) }
        $exeFiles.Add($exe)
        return $exe
    }
    function Invoke-Run([string]$Exe, [string]$Mask, [string]$LogName) {
        $previous = $env:ETGM_ALLOC_A1_LEGACY
        try {
            if ($null -eq $Mask) { Remove-Item Env:ETGM_ALLOC_A1_LEGACY -ErrorAction SilentlyContinue }
            else { $env:ETGM_ALLOC_A1_LEGACY = $Mask }
            $output = @(& $Exe 2>&1 | ForEach-Object { "$_" })
            $exit = $LASTEXITCODE
        }
        finally {
            if ($null -eq $previous) { Remove-Item Env:ETGM_ALLOC_A1_LEGACY -ErrorAction SilentlyContinue }
            else { $env:ETGM_ALLOC_A1_LEGACY = $previous }
        }
        $output | Set-Content -LiteralPath (Join-Path $Out $LogName) -Encoding utf8NoBOM
        return [pscustomobject]@{ exit = $exit; output = $output; log = $LogName }
    }
    function Get-BytesMap($RunOutput) {
        $map = @{}
        foreach ($line in $RunOutput) {
            $m = [regex]::Match($line, '^BYTES (?<key>count=[0-9]+|negfloor) hex=(?<hex>[0-9a-f]+)$')
            if (-not $m.Success) { continue }
            $rawKey = $m.Groups['key'].Value
            $key = if ($rawKey.StartsWith('count=')) { $rawKey.Substring(6) } else { $rawKey }
            if ($map.Contains($key)) { throw "Duplicate BYTES key: $key" }
            $map[$key] = $m.Groups['hex'].Value
        }
        Write-Output ([pscustomobject]@{ Map = $map })
    }
    function Get-AllocMap($RunOutput) {
        $map = @{}
        foreach ($line in $RunOutput) {
            $m = [regex]::Match($line, '^ALLOC count=(?<count>\d+) total=(?<total>\d+) packetOnly=(?<packetOnly>\d+) fill=(?<fill>-?\d+)$')
            if (-not $m.Success) { continue }
            $count = [int]$m.Groups['count'].Value
            if ($map.Contains($count)) { throw "Duplicate ALLOC count: $count" }
            $map[$count] = [pscustomobject]@{
                total = [long]$m.Groups['total'].Value
                packetOnly = [long]$m.Groups['packetOnly'].Value
                fill = [long]$m.Groups['fill'].Value
            }
        }
        Write-Output ([pscustomobject]@{ Map = $map })
    }
    $baselineExe = Compile-Case 'baseline'
    $newRun = Invoke-Run $baselineExe $null 'new.log'
    $legacyRun = Invoke-Run $baselineExe '16' 'legacy.log'
    if ($newRun.exit -ne 0) { throw "New-path fixture failed: $Out/new.log" }
    if ($legacyRun.exit -ne 0) { throw "Legacy-path fixture failed: $Out/legacy.log" }
    if (@($newRun.output | Where-Object { $_ -ceq 'MODE new' }).Count -ne 1) { throw 'New run did not report MODE new.' }
    if (@($legacyRun.output | Where-Object { $_ -ceq 'MODE legacy' }).Count -ne 1) { throw 'Legacy run did not report MODE legacy.' }
    $newChecks = @($newRun.output | Where-Object { $_ -match '^PASS ' }).Count
    $legacyChecks = @($legacyRun.output | Where-Object { $_ -match '^PASS ' }).Count
    if ($newChecks -ne 41 -or $legacyChecks -ne 41) { throw "Unexpected PASS count new=$newChecks legacy=$legacyChecks (expected 41/41)." }
    $newSummary = @($newRun.output | Where-Object { $_ -ceq 'ALLOC-A1-PILOT checks=41 failures=0 mode=new' })
    $legacySummary = @($legacyRun.output | Where-Object { $_ -ceq 'ALLOC-A1-PILOT checks=41 failures=0 mode=legacy' })
    if ($newSummary.Count -ne 1) { throw 'New run summary line missing or unexpected.' }
    if ($legacySummary.Count -ne 1) { throw 'Legacy run summary line missing or unexpected.' }
    $newBytes = (Get-BytesMap $newRun.output).Map
    $legacyBytes = (Get-BytesMap $legacyRun.output).Map
    # S11 digest 的 key 顺序必须固定：canonical = 1..20 + negfloor（见 S11-DIGEST-ADDENDUM.md）。
    # Hashtable.Keys 的枚举顺序跨进程不稳定，不能用于摘要。
    $keys = @(1..20 | ForEach-Object { [string]$_ }) + 'negfloor'
    if ($newBytes.Count -ne $keys.Count) { throw "Expected $($keys.Count) BYTES keys, got $($newBytes.Count)." }
    if ($legacyBytes.Count -ne $keys.Count) { throw "Expected $($keys.Count) legacy BYTES keys, got $($legacyBytes.Count)." }
    $mismatch = [Collections.Generic.List[string]]::new()
    foreach ($key in $keys) {
        if (-not $newBytes.Contains($key)) { $mismatch.Add($key); continue }
        if (-not $legacyBytes.Contains($key)) { $mismatch.Add($key); continue }
        if ($newBytes[$key] -cne $legacyBytes[$key]) { $mismatch.Add($key) }
    }
    if ($mismatch.Count -gt 0) { throw ('Old/new bytes differ: ' + ($mismatch -join ',')) }
    $newDigest = Get-StringSha256 ((($keys | ForEach-Object { $_ + '=' + $newBytes[$_] }) -join $LF))
    $legacyDigest = Get-StringSha256 ((($keys | ForEach-Object { $_ + '=' + $legacyBytes[$_] }) -join $LF))
    $newAlloc = (Get-AllocMap $newRun.output).Map
    $legacyAlloc = (Get-AllocMap $legacyRun.output).Map
    $samples = [Collections.Generic.List[object]]::new()
    foreach ($i in 1..20) {
        if (-not $newAlloc.Contains($i) -or -not $legacyAlloc.Contains($i)) { throw "Missing ALLOC count=$i" }
        $n = $newAlloc[$i]
        $l = $legacyAlloc[$i]
        if ($n.fill -ne 0) { throw "New path fill must be 0 B/record at count=$i (got $($n.fill))." }
        if ($l.fill -le 0) { throw "Legacy path fill must be > 0 at count=$i (got $($l.fill))." }
        if ($n.total -ge $l.total) { throw "New total must be < legacy total at count=$i ($($n.total) vs $($l.total))." }
        if ($n.packetOnly -ne $l.packetOnly) { throw "Packet-only baseline differs at count=$i ($($n.packetOnly) vs $($l.packetOnly))." }
        $samples.Add([ordered]@{ count = $i; newTotal = $n.total; newPacketOnly = $n.packetOnly; newFill = $n.fill
            legacyTotal = $l.total; legacyFill = $l.fill })
    }
    $mutations = @(
        [pscustomobject]@{ name = 'endian-uint32-id'; file = 'Product.cs'
            old = 'ProjectileWire.WriteUInt32(packet, o, frame.id);'
            new = 'ProjectileWire.WriteUInt32(packet, o, (frame.id >> 24) | ((frame.id >> 8) & 0x0000FF00u) | ((frame.id << 8) & 0x00FF0000u) | (frame.id << 24));' },
        [pscustomobject]@{ name = 'endian-uint16-template'; file = 'Product.cs'
            old = 'ProjectileWire.WriteUInt16(packet, o + 4, frame.template);'
            new = 'ProjectileWire.WriteUInt16(packet, o + 4, (ushort)((frame.template >> 8) | (frame.template << 8)));' },
        [pscustomobject]@{ name = 'missing-spriteId'; file = 'Product.cs'
            old = 'ProjectileWire.WriteUInt16(packet, o + 10, frame.spriteId);'
            new = '' },
        [pscustomobject]@{ name = 'missing-float-height'; file = 'Product.cs'
            old = 'ProjectileWire.WriteSingle(packet, o + 44, shot.height);'
            new = '' },
        [pscustomobject]@{ name = 'sourceMillis-offset'; file = 'Product.cs'
            old = 'else ProjectileWire.WriteUInt32(packet, PlayerShotSourceOffset, sourceMillis);'
            new = 'else ProjectileWire.WriteUInt32(packet, 16, sourceMillis);' },
        [pscustomobject]@{ name = 'header-count'; file = 'Product.cs'
            old = 'packet[6] = (byte)count; packet[7] = ProtocolRevision;'
            new = 'packet[6] = 0; packet[7] = ProtocolRevision;' }
    )
    foreach ($m in $mutations) {
        $dir = Join-Path $Out ('mut-' + $m.name)
        $null = New-Item -ItemType Directory -Path $dir
        Copy-Item -LiteralPath (Join-Path $baseline 'ProjectileWire.cs') -Destination (Join-Path $dir 'ProjectileWire.cs')
        Copy-Item -LiteralPath (Join-Path $baseline 'AllocA1Pilot.cs') -Destination (Join-Path $dir 'AllocA1Pilot.cs')
        $text = [IO.File]::ReadAllText((Join-Path $baseline 'Product.cs'))
        $hits = ([regex]::Matches($text, [regex]::Escape($m.old))).Count
        if ($hits -ne 1) { throw "Mutation target missing ($($m.name)): found $hits." }
        [IO.File]::WriteAllText((Join-Path $dir 'Product.cs'), $text.Replace($m.old, $m.new), [Text.UTF8Encoding]::new($false))
        $mutantExe = Compile-Case ('mut-' + $m.name)
        $mutantRun = Invoke-Run $mutantExe $null ('mut-' + $m.name + '.log')
        $caught = $mutantRun.exit -ne 0 -and @($mutantRun.output | Where-Object { $_ -match '^FAIL ' }).Count -gt 0
        if (-not $caught) { throw "Mutation not caught: $($m.name)" }
        Write-Host "MUTATION REJECTED $($m.name)"
        $result.mutations += [ordered]@{ name = $m.name; target = $m.file; caught = $true
            exit = $mutantRun.exit; log = $mutantRun.log }
    }
    $result.byteGate = [ordered]@{
        counts = @(1..20); keys = $keys.Count; equal = $true
        digestKeysOrder = '1..20,negfloor'
        newDigest = $newDigest; legacyDigest = $legacyDigest
        negativeFloor = $true; revision = $revision; magic = $magic
    }
    $result.allocSamples = $samples
    $result.checks = $newChecks
    $result.mutationsCaught = $result.mutations.Count
    $result.status = 'PASS_OFFLINE'
    $result.passed = $true
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.ToString()
}
finally {
    $result.inputChanges = @($inputs | Where-Object {
        -not (Test-Path -LiteralPath $_.path) -or
        (Get-FileHash -LiteralPath $_.path -Algorithm SHA256).Hash -cne $_.sha256
    } | ForEach-Object { $_.path })
    if ($result.inputChanges.Count -gt 0) { $result.passed = $false; $result.status = 'INPUT_CHANGED' }
    $removed = [Collections.Generic.List[object]]::new()
    $cleanupError = $null
    try {
        foreach ($path in $exeFiles) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if (-not $file.FullName.StartsWith($Out + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Cleanup target changed.'
            }
            $row = [ordered]@{ path = $file.FullName; bytes = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
            Remove-Item -LiteralPath $file.FullName -Force -ErrorAction Stop
            $removed.Add($row)
        }
    }
    catch { $cleanupError = $_.Exception.Message }
    $result.cleanup = [ordered]@{
        status = $(if ($cleanupError) { 'BLOCKED' } else { 'CLEANED' })
        removed = $removed; error = $cleanupError
        purpose = 'Remove generated test executables; keep input identities, per-run logs, mutated sources and result.json as bounded evidence.'
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
Write-Host ('W1-S11 ' + $result.status + ' checks=' + $result.checks + ' mutations=' + $result.mutations.Count + ' out=' + $Out)
if (-not $result.passed) { exit 1 }
exit 0
