# Narrow, self-cleaning review runner for the AuthoredAudio chain (issue #13 / H).
# It owns exactly one fresh GUID fixture under %TEMP%, delegates compilation and extraction to
# tests/test_authored_audio_capture.ps1 (same fixtures, no duplicated build logic), records the
# identity of every real input before and after the synchronous child run, verifies that the child
# really compiled the caller's sources, and always removes the fixture. The stages are fenced
# independently: a failure in one stage still runs the others, every failure is recorded, and any
# of them makes the run non-zero. The result file is created with CreateNew, never overwritten.
# It never scans old %TEMP%, local/ or build/ content and never copies a product DLL into local/.
param(
    [string]$SourceDirectory = '',
    [string]$Label = 'review',
    [string]$ResultPath = '',
    [int]$ChildTimeoutSeconds = 300,
    [ValidateSet('', 'drift', 'binding', 'cleanup')][string]$SelfTestFault = '',
    # Whitelisted second mode: 'route' drives the thin AuthoredAudio world route sub-runner
    # (tests/test_authored_audio_world_route.ps1) against a frozen candidate receipt instead of the
    # capture/transport/playback child. The default ('' = capture review) is unchanged.
    [ValidateSet('', 'route')][string]$Mode = '',
    [string]$Candidate = '',
    [string]$Receipt = '',
    # Default OFF: a SUT source whose bytes differ from the frozen receipt is refused. When switched on
    # it admits exactly one case for EtgMultiplayerProtocol.cs - a leading UTF-8 BOM (EF BB BF) with the
    # byte count raised by exactly three and the remaining bytes hashing to the one frozen row. No
    # whitespace, newline or encoding normalisation is ever accepted.
    [switch]$AllowBomOnlyProtocol
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$pwsh = (Get-Process -Id $PID).Path

$guid = [guid]::NewGuid().ToString('N')
if (!$ResultPath) {
    $defaultName = if ($Mode -eq 'route') { "route-$guid.json" } else { "review-$guid.json" }
    $ResultPath = Join-Path $project "local/issue13-audio-20261013/$defaultName"
}
# The receipt path is approved before anything touches the disk: it must live under the approved
# local evidence root, must be absolute and must have no reparse point anywhere in its ancestry.
# A rejected path is recorded and the receipt is then never written at all.
$approvedRoot = Join-Path $project 'local/issue13-audio-20261013'
$resultPathApproved = $false
# Child identity is always defined, never implicit: childStarted is the start FACT (set the moment a
# process object is obtained), while childStart only carries the timestamp or the literal UNKNOWN.
# A boolean timestamp can never stand in for the fact that the child was started.
$script:childStarted = $false
$script:childStart = 'UNKNOWN'
$script:childPid = $null
$resultPathReject = ''
try {
    if (![IO.Path]::IsPathRooted($ResultPath)) { throw 'result path is not absolute' }
    $probe = New-Object IO.DirectoryInfo([IO.Path]::GetDirectoryName($ResultPath))
    while ($null -ne $probe) {
        if (($probe.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "reparse point in result path ancestry: $($probe.FullName)"
        }
        if ($null -eq $probe.Parent) { break }
        $probe = $probe.Parent
    }
    if (!(Test-Path -LiteralPath $approvedRoot)) { throw "approved evidence root is missing: $approvedRoot" }
    $rootTrim = (Resolve-Path -LiteralPath $approvedRoot).Path.TrimEnd('\')
    $fullResult = [IO.Path]::GetFullPath($ResultPath)
    if (!(($fullResult -eq $rootTrim) -or $fullResult.StartsWith($rootTrim + '\', [StringComparison]::OrdinalIgnoreCase))) {
        throw "result path is outside the approved evidence root: $ResultPath"
    }
    $resultPathApproved = $true
} catch {
    $resultPathReject = $_.Exception.Message
}
$ResultPath = [IO.Path]::GetFullPath($ResultPath)

$problems = New-Object 'System.Collections.Generic.List[string]'
function Add-Problem { param([string]$Text) $script:problems.Add($Text) }

# Absolute path under TEMP with every ancestor up to the volume root free of reparse points.
function Assert-SafePath {
    param([string]$Path, [switch]$MustExist)
    $full = [IO.Path]::GetFullPath($Path)
    if (![IO.Path]::IsPathRooted($full)) { throw "not an absolute path: $Path" }
    if (!$full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "path must live under TEMP: $full"
    }
    if ($MustExist -and !(Test-Path -LiteralPath $full)) { throw "path is missing: $full" }
    $probe = New-Object IO.DirectoryInfo($full)
    if (!$MustExist) { $probe = $probe.Parent }
    while ($null -ne $probe) {
        if (($probe.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "reparse point in path ancestry: $($probe.FullName)"
        }
        if ($null -eq $probe.Parent) { break }
        $probe = $probe.Parent
    }
    return $full
}

# Root containment with a directory-separator boundary: "C:\x\ab" must never count as inside
# "C:\x\a". A plain string prefix is not a path check.
function Test-UnderRoot {
    param([string]$Path, [string]$Root)
    if ([string]::IsNullOrEmpty($Path) -or [string]::IsNullOrEmpty($Root)) { return $false }
    $r = $Root.TrimEnd('\')
    return ($Path -eq $r) -or $Path.StartsWith($r + '\', [StringComparison]::OrdinalIgnoreCase)
}

# Hashing must never be able to skip the receipt: every identity read is total and returns a
# placeholder instead of throwing.
function Get-FileShaSafe {
    param([string]$Path)
    try {
        if ([string]::IsNullOrEmpty($Path) -or !(Test-Path -LiteralPath $Path -PathType Leaf)) { return 'MISSING' }
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    } catch { return "UNREADABLE: $($_.Exception.Message)" }
}

function Get-Identity {
    param([string[]]$Paths)
    $list = @()
    foreach ($path in $Paths) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            $list += @{ path = $path; bytes = $null; sha256 = 'MISSING' }
            continue
        }
        try {
            $item = Get-Item -LiteralPath $path
            $list += @{ path = $item.FullName; bytes = $item.Length
                sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash }
        } catch {
            $list += @{ path = $path; bytes = $null; sha256 = "UNREADABLE: $($_.Exception.Message)" }
        }
    }
    return ,$list
}

function Compare-Identity {
    param($Before, $After)
    $changed = @()
    foreach ($entry in $Before) {
        $now = @($After | Where-Object { $_.path -eq $entry.path })[0]
        if ($null -eq $now) { $changed += "$($entry.path) vanished"; continue }
        if ($now.sha256 -ne $entry.sha256) { $changed += "$($entry.path) $($entry.sha256) -> $($now.sha256)" }
    }
    # A joined string, so an empty result can never come back as a phantom array element.
    return (@($changed) -join '; ')
}

# Real dependency check: no process image inside the fixture and no process whose command line
# still references it. It never allow-lists a process by name. Both enumerations are strict: a
# scan error must never be mistaken for "nobody is using the fixture", so it propagates and the
# caller records a blocked cleanup. Per-process image paths that cannot be read are counted
# separately and reported, never silently dropped. Returns a hashtable, not a bare string.
function Get-FixtureDependents {
    param([string]$Root)
    $found = @()
    $unreadable = 0
    foreach ($proc in @(Get-Process -ErrorAction Stop)) {
        try {
            if (Test-UnderRoot -Path $proc.Path -Root $Root) {
                $found += "image $($proc.ProcessName):$($proc.Id)"
            }
        } catch { $unreadable++ }
    }
    foreach ($cim in @(Get-CimInstance Win32_Process -ErrorAction Stop)) {
        $line = [string]$cim.CommandLine
        # A command line is not a path: require the separator-bounded root token to appear.
        if ($line -and ($line.IndexOf($Root.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
            $line.IndexOf('"' + $Root.TrimEnd('\') + '"', [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
            $found += "commandline $($cim.Name):$($cim.ProcessId)"
        }
    }
    return [ordered]@{
        dependents = (@($found) -join '; ')
        unreadableImagePaths = $unreadable
        scanned = $true
    }
}

$productNames = @(
    'EtgMultiplayerAuthoredAudioCapture.cs', 'EtgMultiplayerAuthoredAudioEmitterLease.cs',
    'EtgMultiplayerAuthoredAudioJournal.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs',
    'EtgMultiplayerAuthoredAudioTransport.cs', 'EtgMultiplayerAuthoredAudioPlayback.cs',
    'EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerSteamBridge.cs'
)
$sourceFiles = @($productNames | ForEach-Object { Join-Path $SourceDirectory $_ })
$bepInEx = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = Split-Path -Parent $compiler
$references = @(
    (Join-Path $bepInEx '0Harmony.dll'), (Join-Path $bepInEx 'Mono.Cecil.dll'),
    (Join-Path $bepInEx 'MonoMod.Utils.dll'), (Join-Path $bepInEx 'MonoMod.RuntimeDetour.dll'),
    (Join-Path $framework 'System.dll')
)
$fixtureFiles = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'AuthoredAudio*.cs' -File |
    ForEach-Object { $_.FullName })
$fixtureFiles += (Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1')
$fixtureFiles += $PSCommandPath
$watched = @($sourceFiles + $references + @($compiler,
    (Join-Path $project 'tools/extract_product_members.ps1')) + $fixtureFiles)

# --- whitelisted route mode: the frozen candidate receipt owns the SUT source fence -------------
# The SUT is exactly the set of declaring types the route test exercises:
#   WireProtocol + EnvelopeCodec          -> EtgMultiplayerProtocol.cs
#   AuthoredAudioDeliveryWire (+ Frame)   -> EtgMultiplayerAuthoredAudioDelivery.cs
#   EtgMultiplayerPlugin                  -> EtgMultiplayerMod.cs
#   EtgMultiplayerTransportPolicy         -> EtgMultiplayerTransportPolicy.cs
# Every one of those files, the candidate, the receipt, the references, the compiler, the
# extractor, the fixtures and this shell are watched before and after the child run. The old
# playback file is deliberately out of scope and is only reported as an explicit divergence.
$gameRoot = Split-Path -Parent $project
# Real declaring types, located with CodeGraph instead of guessed from an entry-point name:
# IsWorldPayload and IsCompleteWorldEnvelope are partial EtgMultiplayerPlugin members that live in
# src/EtgMultiplayerWorld.cs (lines 313 / 443); IsCompletePacket(byte[]) lives in
# src/EtgMultiplayerMod.cs (line 5364). The member-to-source table is reported verbatim.
$routeSutNames = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs',
    'EtgMultiplayerMod.cs', 'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs',
    'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileDescriptor.cs')
$routeSutMembers = @(
    @{ member = 'WireProtocol.Revision'; file = 'EtgMultiplayerProtocol.cs'; line = 30 }
    @{ member = 'WireProtocol.ScopeOf|IsRunScopedType|IsPayloadLegalInScope|IsKnownScope'; file = 'EtgMultiplayerProtocol.cs'; line = 30 }
    @{ member = 'EnvelopeCodec.Write'; file = 'EtgMultiplayerProtocol.cs'; line = 828 }
    @{ member = 'AuthoredAudioDeliveryWire.Encode|Validate (+Frame)'; file = 'EtgMultiplayerAuthoredAudioDelivery.cs'; line = 7 }
    @{ member = 'EtgMultiplayerPlugin.IsCompletePacket(byte[])'; file = 'EtgMultiplayerMod.cs'; line = 5364 }
    @{ member = 'EtgMultiplayerPlugin.IsWorldPayload(byte)'; file = 'EtgMultiplayerWorld.cs'; line = 313 }
    @{ member = 'EtgMultiplayerPlugin.IsCompleteWorldEnvelope(byte[])'; file = 'EtgMultiplayerWorld.cs'; line = 443 }
    @{ member = 'EtgMultiplayerTransportPolicy.TryGet|IsLossTolerant|LiveChannelFor'; file = 'EtgMultiplayerTransportPolicy.cs'; line = 52 }
)
$routeOutOfScope = @('EtgMultiplayerAuthoredAudioPlayback.cs')
$routeSutFiles = @($routeSutNames | ForEach-Object { Join-Path $SourceDirectory $_ })
$routeTestSource = Join-Path $PSScriptRoot 'AuthoredAudioWorldRouteTests.cs'
$routeChild = Join-Path $PSScriptRoot 'test_authored_audio_world_route.ps1'
$routeCandidate = $null; $routeReceipt = $null; $routeBindings = @(); $routeDiverged = ''
$script:childRecordSnapshot = [ordered]@{ directory = ''; children = @(); result = $null; problems = @() }
$script:adapterSpanSnapshot = @()
$script:adapterSpansValidatedCount = 0
# Counting is per real entry name: an entry can never be counted twice, and only a fully verified
# entry (unique real method, positive span, frozen source slice, real generated fragment) counts.
$script:adapterValidatedNames = @()

function Get-RouteFrozenMethodSpan {
    # Real parser identity, no guessing: the frozen method is located with the already-fenced Roslyn
    # metadata assemblies (never Emit), and the recorded span is that method declaration's own
    # FullSpan/ToFullString. Comments and string literals can therefore never fake a match, and a
    # signature-only, truncated or wrong-method range cannot pass as the complete body.
    param([string]$SourceText, [string]$MemberName, [int]$ParameterCount = -1)
    if ($null -eq $script:RouteRoslynReady) { $script:RouteRoslynReady = $false }
    if (!$script:RouteRoslynReady) {
        foreach ($roslynAssembly in @((Join-Path $project 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll'), (Join-Path $project 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.CSharp.dll'))) {
            if (!(Test-Path -LiteralPath $roslynAssembly)) { throw "roslyn metadata assembly missing: $roslynAssembly" }
            Add-Type -Path $roslynAssembly
        }
        $script:RouteRoslynReady = $true
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($SourceText)
    $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -eq $MemberName -and
        ($ParameterCount -lt 0 -or $_.ParameterList.Parameters.Count -eq $ParameterCount) })
    $single = ($found.Count -eq 1)
    return [ordered]@{
        count = $found.Count; name = $MemberName
        text = if ($single) { [string]$found[0].ToFullString() } else { '' }
        fullSpanStart = if ($single) { [int]$found[0].FullSpan.Start } else { -1 }
        fullSpanLength = if ($single) { [int]$found[0].FullSpan.Length } else { -1 }
        declarationSpanStart = if ($single) { [int]$found[0].Span.Start } else { -1 }
        declarationSpanLength = if ($single) { [int]$found[0].Span.Length } else { -1 }
    }
}

function Test-RouteSutBomOnlyEquivalence {
    # Byte-level decision only: an exact leading UTF-8 BOM, a length raised by exactly three, and the
    # remaining bytes hashing to the frozen row. Everything else - body edits, missing BOM, wrong
    # length, wrong hash, whitespace or newline differences - is refused.
    param([byte[]]$Bytes, [string]$ExpectedSha256, [int]$ExpectedBytes)
    $result = [ordered]@{ accepted = $false; reason = ''; fullCurrent = ''; fullExpected = $ExpectedSha256; withoutBom = ''; bytes = 0 }
    if ($null -eq $Bytes) { $result.reason = 'unreadable'; return $result }
    $result.bytes = $Bytes.Length
    $result.fullCurrent = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($Bytes)).Replace('-', '')
    if ($result.fullCurrent -ceq $ExpectedSha256) { $result.accepted = $true; $result.reason = 'exact'; return $result }
    if ($Bytes.Length -ne ($ExpectedBytes + 3)) { $result.reason = 'length'; return $result }
    if (!($Bytes[0] -eq 0xEF -and $Bytes[1] -eq 0xBB -and $Bytes[2] -eq 0xBF)) { $result.reason = 'not-bom'; return $result }
    $rest = New-Object byte[] ($Bytes.Length - 3)
    [Array]::Copy($Bytes, 3, $rest, 0, $rest.Length)
    $result.withoutBom = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($rest)).Replace('-', '')
    if ($result.withoutBom -cne $ExpectedSha256) { $result.reason = 'body'; return $result }
    $result.accepted = $true; $result.reason = 'bom-only'
    return $result
}
$loadedAssemblies = @(); $loadedUnexpected = ''
if ($Mode -eq 'route') {
  try {
    if (!$Receipt) { throw 'route mode requires -Receipt (the frozen candidate build receipt)' }
    $routeReceipt = (Resolve-Path -LiteralPath $Receipt).Path
    $receiptJson = Get-Content -LiteralPath $routeReceipt -Raw | ConvertFrom-Json
    if ($receiptJson.ok -ne $true) { throw 'route mode requires a successful candidate build receipt' }
    if (!$Candidate) { $Candidate = $receiptJson.retained.path }
    $routeCandidate = (Resolve-Path -LiteralPath $Candidate).Path
    # The child compiles against exactly three framework metadata references; those files are real
    # inputs of the run and therefore belong in this fence.
    $routeFrameworkRefs = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319') $_ })
    $watched = @($routeSutFiles + @($routeCandidate, $routeReceipt) + $references + $routeFrameworkRefs + @($compiler,
        (Join-Path $project 'tools/extract_product_members.ps1'),
        (Join-Path $project 'tests/extract_authored_audio_route.ps1'),
        (Join-Path $project 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll'),
        (Join-Path $project 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.CSharp.dll'),
        (Join-Path $SourceDirectory 'EtgMultiplayerTransport.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerIdentity.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerWorld.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerProjectileDescriptor.cs')) +
        # The generator enumerates the declarations of every source file it is given, and the child
        # reads exactly -SourceDirectory, so the fence has to cover that same set -- never a second
        # root such as project/src, which would leave the real input set unfenced.
        @(Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File | ForEach-Object { $_.FullName }) +
        @($routeTestSource, $routeChild, $PSCommandPath, $pwsh))
    $fenceRows = @($receiptJson.identityFence.sources.rows)
    # Every SUT source must carry exactly one frozen row; a missing or duplicated row is refused.
    foreach ($sutLeaf in $routeSutNames) {
        $sutRowCount = @($fenceRows | Where-Object { $_.name -eq $sutLeaf }).Count
        if ($sutRowCount -eq 0) { Add-Problem "route SUT fence row missing: $sutLeaf" }
        elseif ($sutRowCount -gt 1) { Add-Problem "route SUT fence row duplicated: $sutLeaf" }
    }
    # The BOM-only switch (default off) can relax exactly one row, byte-exactly, and it records the
    # decision. Everything else stays refused, and the child plus every fence still bind current bytes.
    $routeBomOnly = $null
    $routeBomApproved = @{}
    if ($AllowBomOnlyProtocol) {
        $protocolLeaf = 'EtgMultiplayerProtocol.cs'
        $protocolRows = @($fenceRows | Where-Object { $_.name -eq $protocolLeaf })
        if ($protocolRows.Count -eq 1) {
            $protocolFrozenSha = [string]$protocolRows[0].sha256
            $protocolFrozenBytes = [int]$protocolRows[0].bytes
            $protocolCurrent = [IO.File]::ReadAllBytes((Join-Path $SourceDirectory $protocolLeaf))
            $decision = Test-RouteSutBomOnlyEquivalence -Bytes $protocolCurrent -ExpectedSha256 $protocolFrozenSha -ExpectedBytes $protocolFrozenBytes
            if ($decision.accepted) {
                # Separate approved mapping: the frozen fence row objects are never touched, and the
                # matching loop keeps reading their original values.
                $routeBomApproved[$protocolLeaf] = [ordered]@{
                    file = $protocolLeaf; bound = $true; reason = $decision.reason
                    frozenSha256 = $protocolFrozenSha; currentSha256 = $decision.fullCurrent
                    withoutBomSha256 = $decision.withoutBom
                    expectedBytes = $protocolFrozenBytes; currentBytes = $decision.bytes
                }
                $routeBomOnly = [ordered]@{
                    switchOn = $true; file = $protocolLeaf; reason = $decision.reason
                    frozenSha256 = $protocolFrozenSha; currentSha256 = $decision.fullCurrent
                    withoutBomSha256 = $decision.withoutBom
                    expectedBytes = $protocolFrozenBytes; currentBytes = $decision.bytes
                }
            } else {
                Add-Problem "route SUT BOM-only reconciliation refused for ${protocolLeaf}: reason=$($decision.reason)"
            }
        }
    }
    foreach ($file in $routeSutFiles) {
        $leaf = Split-Path -Leaf $file
        $row = @($fenceRows | Where-Object { $_.name -eq $leaf } | Select-Object -Last 1)
        if ($row.Count -eq 0) {
            $routeBindings += @{ file = $leaf; bound = $false; detail = 'not present in the frozen fence' }
            Add-Problem "route SUT source is missing from the frozen fence: $leaf"
            continue
        }
        $now = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        # Exact identity wins first, so an approved BOM leaf can never be mislabelled: the approved
        # current hash is only accepted after re-reading the live bytes, and a row whose current bytes
        # equal the frozen row stays reason=exact.
        if ($row[0].sha256 -ceq $now) { $routeBindings += @{ file = $leaf; bound = $true; reason = 'exact'; sha256 = $now } }
        elseif ($routeBomApproved.ContainsKey($leaf) -and $now -ceq [string]$routeBomApproved[$leaf].currentSha256) {
            $approvedRow = $routeBomApproved[$leaf]
            $routeBindings += @{ file = $leaf; bound = $true; reason = 'bom-only'; frozen = $approvedRow.frozenSha256; current = $approvedRow.currentSha256; approvedCurrent = $now; withoutBom = $approvedRow.withoutBomSha256; expectedBytes = $approvedRow.expectedBytes; currentBytes = $approvedRow.currentBytes }
        }
        elseif ($routeBomApproved.ContainsKey($leaf)) { $routeBindings += @{ file = $leaf; bound = $false; frozen = $row[0].sha256; current = $now; detail = 'approved BOM row drifted from its approved current bytes' }; Add-Problem "route SUT approved BOM row drifted from its approved current bytes: $leaf" }
        else {
            $routeBindings += @{ file = $leaf; bound = $false; frozen = $row[0].sha256; current = $now }
            Add-Problem "route SUT source differs from the frozen candidate: $leaf"
        }
    }
    foreach ($leaf in $routeOutOfScope) {
        $row = @($fenceRows | Where-Object { $_.name -eq $leaf } | Select-Object -Last 1)
        if ($row.Count -eq 0) { continue }
        $now = (Get-FileHash -LiteralPath (Join-Path $SourceDirectory $leaf) -Algorithm SHA256).Hash
        if ($row[0].sha256 -cne $now) { $routeDiverged = "$leaf frozen=$($row[0].sha256) current=$now" }
    }
    $receiptDrift = Compare-Identity -Before @($receiptJson.retained) -After (Get-Identity -Paths @($routeCandidate))
    if ($receiptDrift) { Add-Problem "candidate differs from the frozen receipt: $receiptDrift" }
  } catch {
    Add-Problem "route setup failed: $($_.Exception.Message)"
  }
}

$fixture = Join-Path $tempRoot "i13-review-$guid"

$started = Get-Date
$before = @(); $after = @(); $changed = @(); $identityError = $null
$childPid = $null; $childStart = $null; $childExit = $null; $childTimedOut = $false
$childTerminal = $null
$childSeconds = $null; $childError = $null; $childOut = ''; $childResult = $null
$summary = ''; $failures = @(); $observations = @(); $compileErrors = @(); $bindings = @()
$sourceBound = $null; $cleanupBlocked = @(); $fixtureRemoved = $false; $fixtureBytes = 0
$resultPathWritten = $false; $resultError = $null

# --- stage 1: input identity before the run ------------------------------------------------
try {
    $before = Get-Identity -Paths $watched
    foreach ($entry in $before) {
        if ($entry.sha256 -eq 'MISSING') { Add-Problem "input missing before run: $($entry.path)" }
        elseif ($entry.sha256 -like 'UNREADABLE*') { Add-Problem "input unreadable before run: $($entry.path)" }
    }
    if ($SelfTestFault -eq 'drift') {
        $driftTarget = if ($Mode -eq 'route') { Join-Path $SourceDirectory 'EtgMultiplayerTransportPolicy.cs' }
            else { Join-Path $SourceDirectory 'EtgMultiplayerAuthoredAudioPlayback.cs' }
        if (!$driftTarget.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
            Add-Problem 'selftest drift refused: source directory is not under TEMP'
        } else {
            Add-Content -LiteralPath $driftTarget -Value '// selftest drift' -Encoding utf8
        }
    }
} catch {
    $identityError = $_.Exception.Message
    Add-Problem "identity stage (before) failed: $identityError"
}

$cleanupDone = $false; $resultDone = $false; $processScan = $null

# Cleanup and the result are functions so one outer try/finally can guarantee both. Each stays
# independently fenced: an internal throw becomes a recorded problem, never an escape.
function Invoke-ReviewCleanup {
    $script:cleanupDone = $true
    try {
        $script:fixture = Assert-SafePath -Path $script:fixture -MustExist
        if ($script:SelfTestFault -eq 'cleanup') {
            $null = New-Item -ItemType Junction -Path (Join-Path $script:fixture 'selftest-link') -Target $script:fixture
        }
        $reparse = @(Get-ChildItem -LiteralPath $script:fixture -Recurse -Force -ErrorAction Stop |
            Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
        if ($reparse.Count -gt 0) { $script:cleanupBlocked += "reparse point inside fixture: $($reparse[0].FullName)" }
        # Ownership: only a fixture carrying this run's exclusive token may ever be removed.
        $ownerPath = Join-Path $script:fixture '.i13-review-owner.json'
        $ownerOk = $false
        if (Test-Path -LiteralPath $ownerPath) {
            try {
                $owner = Get-Content -LiteralPath $ownerPath -Raw | ConvertFrom-Json
                $ownerOk = ([string]$owner.guid -ceq $script:guid)
            } catch { $ownerOk = $false }
        }
        if (!$ownerOk) { $script:cleanupBlocked += 'fixture ownership token missing or foreign; nothing removed' }
        # Bounded grace window: a grandchild that has just exited (csc, the compiled test exe) can
        # still be observable for a moment. A real consumer survives the window and still blocks.
        $scan = Get-FixtureDependents -Root $script:fixture
        $grace = 0
        while ($scan.dependents -and $grace -lt 5000) {
            Start-Sleep -Milliseconds 250
            $grace += 250
            $scan = Get-FixtureDependents -Root $script:fixture
        }
        $script:processScan = $scan
        if ($scan.dependents) { $script:cleanupBlocked += "active dependent: $($scan.dependents)" }
        if ($scan.unreadableImagePaths -gt 0) {
            $script:cleanupBlocked += "process image paths unreadable ($($scan.unreadableImagePaths)); no-dependents unproven"
        }
        if ($null -ne $script:childPid) {
            # Terminal state is confirmed here, timeout or not: nothing is removed while a child
            # process might still hold the fixture. Only "process not found" counts as gone; any
            # other scan error propagates and blocks the cleanup instead of pretending it is free.
            $still = $null
            try { $still = Get-Process -Id $script:childPid -ErrorAction Stop }
            catch {
                # Only the exact "no such process" error id counts as gone; every other probe error
                # (access denied, unreadable state, unrelated cmdlet failure) leaves the child state
                # unproven and blocks the cleanup.
                if ($_.FullyQualifiedErrorId -eq 'NoProcessFoundForGivenId,Microsoft.PowerShell.Commands.GetProcessCommand') { $still = $null }
                else { $script:cleanupBlocked += "child $($script:childPid) probe unreadable: $($_.FullyQualifiedErrorId)" }
            }
            if ($null -ne $still) { $script:cleanupBlocked += "child process $($script:childPid) is still alive (terminal state unconfirmed)" }
        }
        $script:fixtureBytes = [int64](Get-ChildItem -LiteralPath $script:fixture -Recurse -File -ErrorAction Stop |
            Measure-Object -Property Length -Sum).Sum
        if ($script:cleanupBlocked.Count -eq 0) {
            Remove-Item -LiteralPath $script:fixture -Recurse -Force -ErrorAction Stop
        }
        if (Test-Path -LiteralPath $script:fixture) { $script:cleanupBlocked += 'fixture residue remains' }
        else { $script:fixtureRemoved = $true }
    } catch {
        $script:cleanupBlocked += "cleanup stage failed: $($_.Exception.Message)"
        if (Test-Path -LiteralPath $script:fixture) { $script:cleanupBlocked += 'fixture residue remains' }
    }
    foreach ($entry in $script:cleanupBlocked) { Add-Problem "cleanup blocked: $entry" }
}

function Write-ReviewResult {
    $script:resultDone = $true
    if (!$script:resultPathApproved) {
        Add-Problem "result path rejected, receipt not written: $($script:resultPathReject)"
        return
    }
    try {
        $result = [ordered]@{
            schema = 'issue13-dsh-audio-review-run-v2'
            label = $script:Label
            guid = $script:guid
            started = $script:started.ToString('o')
            finished = (Get-Date).ToString('o')
            sourceDirectory = $script:SourceDirectory
            fixture = $script:fixture
            fixtureRemoved = $script:fixtureRemoved
            fixtureBytes = $script:fixtureBytes
            childCommand = $script:childLine
            childPid = $script:childPid
            childStarted = $script:childStart
            childExit = $script:childExit
            childSeconds = $script:childSeconds
            childTimedOut = $script:childTimedOut
            childTerminal = $script:childTerminal
            childOutput = $script:childOut
            childError = $script:childError
            compileErrors = @($script:compileErrors | Select-Object -First 5)
            childResult = if ($null -eq $script:childResult) { $null } else { [ordered]@{
                compileExit = $script:childResult.compileExit; testExit = $script:childResult.testExit
                source = $script:childResult.source; nativeUnityExecution = $script:childResult.nativeUnityExecution } }
            childLog = 'review-runner.log'
            summary = $script:summary
            failures = $script:failures
            observations = $script:observations
            sourceBound = $script:sourceBound
            # The collected child evidence is serialized inside the receipt itself, so a missing
            # announcement can never cost the real result/children/compile/run records. When the
            # collector never ran, the stub says so explicitly instead of pretending to have data,
            # and validated stays false.
            routeEvidence = if ($null -eq $script:routeEvidence) {
                [ordered]@{ schema = 'issue13-dsh-audio-route-evidence-v1'; collected = $false; status = 'NOT_COLLECTED'
                    childStarted = [bool]$script:childStarted; childPid = $script:childPid; records = @(); result = $null; children = $null
                    artifacts = [ordered]@{ result = 0; children = 0; compile = 0; run = 0; adapter = 0 }; problems = @(); validated = $false }
            } else { $script:routeEvidence }
            bindings = $script:bindings
            selfTestFault = $script:SelfTestFault
            inputs = [ordered]@{ before = $script:before; after = $script:after; changed = $script:changed
                stable = [string]::IsNullOrEmpty($script:changed); error = $script:identityError }
            cleanup = [ordered]@{ verified = ($script:cleanupBlocked.Count -eq 0); removed = $script:fixtureRemoved
                bytes = $script:fixtureBytes; blocked = @($script:cleanupBlocked); processScan = $script:processScan }
            problems = @($script:problems)
            passed = ($script:problems.Count -eq 0)
            mode = $script:Mode
            route = [ordered]@{
                sutNames = @($script:routeSutNames)
                bindings = @($script:routeBindings)
                # The BOM switch state travels with its complete decision; with the switch off this is
                # null and every divergent byte stays refused.
                bomOnly = $script:routeBomOnly
                # Retained independently of the announce branch and of the fixture lifetime: the child
                # records actually read (exception paths included) and the validated adapter spans.
                childRecords = @($script:childRecordSnapshot.children)
                childRecordProblems = @($script:childRecordSnapshot.problems)
                adapterSpans = @($script:adapterSpanSnapshot)
                adapterSpansValidatedCount = [int]$script:adapterSpansValidatedCount
                # Exactly the three real, uniquely named methods, all verified: an undefined
                # expectedEntryNames list can never turn this into a 0 == 0 pass.
                adapterSpansValidated = ([int]$expectedEntryNames.Count -eq 3 -and [int]$script:adapterSpansValidatedCount -eq 3)
                outOfScope = @($script:routeOutOfScope)
                outOfScopeDiverged = $script:routeDiverged
                candidate = $(if ($null -eq $script:routeCandidate) { $null } else { @{ path = $script:routeCandidate; sha256 = (Get-FileShaSafe -Path $script:routeCandidate) } })
                receipt = $(if ($null -eq $script:routeReceipt) { $null } else { @{ path = $script:routeReceipt; sha256 = (Get-FileShaSafe -Path $script:routeReceipt) } })
                sutMembers = @($script:routeSutMembers)
                frozenVsCurrent = 'SUT rows carry frozen (receipt fence) and current (working tree) hashes; all seven SUT sources are compared, the rest of the WIP tree is out of scope. A binding row is exact unless the explicit -AllowBomOnlyProtocol mapping approved exactly one leading UTF-8 BOM for EtgMultiplayerProtocol.cs, in which case that row reports reason=bom-only with frozenSha256, currentSha256, withoutBomSha256, expectedBytes and currentBytes, and no frozen fence row is modified.'
                loadedAssemblies = @($script:loadedAssemblies)
                loadedUnexpected = $script:loadedUnexpected
                compileRecord = $script:childCompileRecord
                runRecord = $script:childRunRecord
            }
            entryPoint = 'tests/test_authored_audio_review.ps1'
            scope = 'Offline CLR only: actual product sources compiled with .NET Framework csc and run in process. No Unity/Wwise native execution, no game start, no deployment, no DLL copy into local/. Old TEMP/local/build content is never scanned.'
        }
        $json = $result | ConvertTo-Json -Depth 8
        $stream = [IO.File]::Open($script:ResultPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($json)
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush($true)
        } finally { $stream.Dispose() }
        # Read-back: the receipt must exist, parse and carry its schema before it counts as written.
        $readBack = Get-Content -LiteralPath $script:ResultPath -Raw | ConvertFrom-Json
        if ([string]::IsNullOrEmpty([string]$readBack.schema)) { throw 'receipt read-back failed: schema missing' }
        $script:resultPathWritten = $true
    } catch {
        $script:resultError = $_.Exception.Message
        Add-Problem "result stage failed: $script:resultError"
    }
}

# --- stages 2-6: one outer try/finally guarantees cleanup and the result --------------------
try {
# --- stage 2a: the route pre-check state gate, before any fixture is created ------------------
# Fail-closed: every route pre-check state refuses the child, and the rule is the state itself,
# never a string whitelist. Any problem recorded so far - input missing or unreadable, identity
# fence failure, missing or duplicated fence row, BOM refusal, rejected result path, candidate or
# receipt drift - suppresses the child start. A binding row that is not bound is a refusal even if
# no problem text was written for it. A refused pre-check must not create one fixture byte, so this
# gate is placed strictly before the fixture's Assert-SafePath/New-Item and before the owner token.
$setupFailed = $false
if ($Mode -eq 'route') {
    $unboundRows = @($routeBindings | Where-Object { $_.bound -ne $true })
    if ($unboundRows.Count -gt 0) { Add-Problem "route SUT binding is not bound: $($unboundRows[0].file)" }
    # The rejected result path is a pre-check state, not a late incident: waiting until the receipt
    # writer to notice it would let this gate pass and create a fixture for nothing.
    if (!$resultPathApproved) { Add-Problem 'result path was not approved: the opening state gate refuses before any fixture or child' }
    if ($problems.Count -gt 0) { $setupFailed = $true; Add-Problem 'route pre-check failed closed: child start suppressed by recorded pre-check state' }
}
# --- stage 2b: fixture setup inside the same try/finally -------------------------------------
# A setup failure must not skip the cleanup or the receipt, and must not start the child at all.
if (!$setupFailed) {
    try {
        $null = Assert-SafePath -Path $fixture
        if (Test-Path -LiteralPath $fixture) { throw "fixture directory already exists (not ours): $fixture" }
        $null = New-Item -ItemType Directory -Path $fixture
        $fixture = Assert-SafePath -Path $fixture -MustExist
        # Exclusive ownership token: the fixture is only ever removed when this exact token is present.
        $ownerToken = [ordered]@{ guid = $guid; pid = $PID; started = (Get-Date).ToString('o'); runner = $PSCommandPath }
        $ownerPath = Join-Path $fixture '.i13-review-owner.json'
        $ownerStream = [IO.File]::Open($ownerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $ownerBytes = (New-Object Text.UTF8Encoding($false)).GetBytes(($ownerToken | ConvertTo-Json -Depth 4))
            $ownerStream.Write($ownerBytes, 0, $ownerBytes.Length)
            $ownerStream.Flush($true)
        } finally { $ownerStream.Dispose() }
        $readOwner = Get-Content -LiteralPath $ownerPath -Raw | ConvertFrom-Json
        if ([string]$readOwner.guid -cne $guid) { throw "fixture ownership token mismatch: $ownerPath" }
    } catch {
        $setupFailed = $true
        Add-Problem "fixture setup failed: $($_.Exception.Message)"
    }
} else {
    # Refused pre-check: nothing was created, and that is recorded as such instead of as a residue.
    $fixtureCreated = $false
    Add-Problem 'fixture not created: route pre-check refused before fixture creation'
}
if ($setupFailed) { Add-Problem 'child start suppressed: setup or candidate binding failed' }
# --- stage 2b: the child run, real pid, bounded terminal state -------------------------------
# The child's output directory is fixed before it starts, so the parent never depends on an
# end-of-process announcement to find the child's records or to know which subtree it owns.
# Collects the child runner's own process records from its pre-assigned output directory. This is
# deliberately independent of the announce branch: a missing ROUTE_OUTPUT line or a thrown stage
# must not lose the child's identities, terminal states or the per-child BLOCKED gates.
function Complete-RouteEvidenceFailure {
    # One unified exception finishing path. Any collector boundary throw becomes persisted real
    # evidence - UNREADABLE, validated false, zero artifacts, empty records - its problem text is
    # recorded, and the cleanup gate is set so removal never happens. The single receipt write still
    # happens afterwards, driven by the caller.
    param([string]$Boundary, [string]$Message)
    $evidence = [ordered]@{
        schema = 'issue13-dsh-audio-route-evidence-v1'
        collected = $false; collectedAt = (Get-Date).ToString('o')
        outputDirectory = [string]$script:childOutExpected
        childStarted = [bool]$script:childStarted
        childPid = $script:childPid
        status = 'UNREADABLE'; records = @(); result = $null; children = $null
        artifacts = [ordered]@{ result = 0; children = 0; compile = 0; run = 0; adapter = 0 }
        problems = @("$Boundary failed: $Message"); validated = $false
    }
    $script:routeEvidence = $evidence
    $script:routeEvidenceCollected = $true
    Add-Problem "$Boundary failed: $Message"
    $script:cleanupBlocked += "$Boundary blocked cleanup: $Message"
    return $evidence
}

function Collect-RouteEvidence {
    # The single, once-only collection step. Every cleanup path is downstream of it: the normal tail
    # calls it, and the outer finally calls it again through the same flag, so a thrown stage cannot
    # skip it and a second cleanup entry cannot duplicate it. Records that were never produced are
    # reported as NOT_STARTED / NOT_CREATED with zero artifacts, never dressed up as missing records;
    # nothing here ever sets validated, and it never reads a file it has already proven absent.
    if ($script:routeEvidenceCollected) { return $script:routeEvidence }
    $script:routeEvidenceCollected = $true
    $evidence = [ordered]@{
        schema = 'issue13-dsh-audio-route-evidence-v1'
        collected = $true; collectedAt = (Get-Date).ToString('o')
        outputDirectory = [string]$script:childOutExpected
        childStarted = [bool]$script:childStarted
        childPid = $script:childPid
        status = 'NOT_STARTED'; records = @(); problems = @()
        result = $null; children = $null
        artifacts = [ordered]@{ result = 0; children = 0; compile = 0; run = 0; adapter = 0 }
        validated = $false
    }
    if (!$evidence.childStarted) {
        $script:routeEvidence = $evidence
        return $evidence
    }
    # Every probe, read and enumeration lives inside this function's own try/catch: a throwing
    # existence probe (as an in-memory stand-in can produce) must end as a serializable UNREADABLE
    # record that blocks cleanup, never as an exception escaping with no evidence and a poisoned
    # once-flag.
    $probeFailure = $null
    $outputExists = $false
    try { $outputExists = !([string]::IsNullOrEmpty([string]$evidence.outputDirectory)) -and (Test-Path -LiteralPath $evidence.outputDirectory) }
    catch { $probeFailure = $_.Exception.Message }
    if ($null -ne $probeFailure) {
        $evidence.status = 'UNREADABLE'
        $evidence.problems += "in-memory existence-probe failure: $probeFailure"
        $script:cleanupBlocked += "child evidence: in-memory existence-probe failure: $probeFailure"
        $script:routeEvidence = $evidence
        return $evidence
    }
    if (!$outputExists) {
        # The child was started but never created its pre-assigned directory: that is NOT_CREATED,
        # with zero artifacts, and we do not attempt to read records that do not exist.
        $evidence.status = 'NOT_CREATED'
        $script:routeEvidence = $evidence
        return $evidence
    }
    $evidence.status = 'COLLECTED'
    try {
        $records = Read-ChildRecords -Directory $evidence.outputDirectory
        $script:childRecordSnapshot = $records
        $evidence.records = @($records.children)
        $evidence.problems = @($records.problems)
        $evidence.result = $records.result
        foreach ($file in @(Get-ChildItem -LiteralPath $evidence.outputDirectory -File -ErrorAction Stop)) {
            $slot = switch -Regex ($file.Name) {
                '^result(\.json)?$' { 'result'; break }
                '^children(\.json)?$' { 'children'; break }
                '^compile' { 'compile'; break }
                '^run' { 'run'; break }
                default { $null }
            }
            if ($slot) { $evidence.artifacts[$slot] = [int]$file.Length }
        }
        $resultHasAdapter = $false
        if ($null -ne $records.result) {
            if ($records.result -is [System.Collections.IDictionary]) { $resultHasAdapter = [bool]$records.result.Contains('adapter') }
            elseif ($null -ne $records.result.PSObject.Properties['adapter']) { $resultHasAdapter = $true }
        }
        if ($resultHasAdapter) { $evidence.artifacts.adapter = 1 }
    } catch {
        $evidence.status = 'UNREADABLE'
        $evidence.problems += "child evidence collection failed: $($_.Exception.Message)"
    }
    # Unified final gate inside the collector itself: any read error or unexplained child state
    # blocks every cleanup that runs after this point, and the receipt is still written afterwards.
    if ($evidence.problems.Count -gt 0) {
        foreach ($evidenceProblem in @($evidence.problems)) { $script:cleanupBlocked += "child evidence: $evidenceProblem" }
    }
    $script:routeEvidence = $evidence
    return $evidence
}

function Read-ChildRecords {
    param([string]$Directory)
    $records = [ordered]@{ directory = $Directory; children = @(); result = $null; problems = @() }
    if ([string]::IsNullOrEmpty($Directory) -or !(Test-Path -LiteralPath $Directory)) {
        $records.problems += "child output directory missing: $Directory"
        return $records
    }
    $childrenPath = Join-Path $Directory 'children.json'
    if (Test-Path -LiteralPath $childrenPath) {
        try { $records.children = @(Get-Content -LiteralPath $childrenPath -Raw | ConvertFrom-Json) }
        catch { $records.problems += "children.json unreadable: $($_.Exception.Message)" }
    } else { $records.problems += 'children.json missing' }
    $childResultPath = Join-Path $Directory 'result.json'
    if (Test-Path -LiteralPath $childResultPath) {
        try { $records.result = Get-Content -LiteralPath $childResultPath -Raw | ConvertFrom-Json }
        catch { $records.problems += "child result.json unreadable: $($_.Exception.Message)" }
    } else { $records.problems += 'child result.json missing' }
    foreach ($child in @($records.children)) {
        if ($null -eq $child) { continue }
        $tag = [string]$child.tag
        if (!$child.terminal) { $records.problems += "child-$tag-not-terminal" }
        if ($child.timedOut) { $records.problems += "child-$tag-timed-out" }
        if (!$child.drained) { $records.problems += "child-$tag-drain-unproven" }
        if (!$child.confirmed) { $records.problems += "child-$tag-gone-unconfirmed" }
        if ($null -ne $child.probeError) { $records.problems += "child-$tag-probe-$($child.probeError)" }
        if ($child.started -is [string] -and $child.started.StartsWith('UNREADABLE')) { $records.problems += "child-$tag-start-unreadable" }
    }
    return $records
}

$childOutExpected = if ($Mode -eq 'route') { Join-Path $fixture "route-child-$guid" } else { '' }
$child = if ($Mode -eq 'route') { $routeChild } else { Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1' }
$childArgs = if ($Mode -eq 'route') {
    @('-NoProfile', '-File', $child, '-Candidate', $routeCandidate, '-SourceDirectory', $SourceDirectory,
        '-OutputRoot', $fixture, '-OutputDirectory', $childOutExpected, '-Label', $Label,
        '-CompileTimeoutSeconds', [math]::Max(30, $ChildTimeoutSeconds - 30), '-RunTimeoutSeconds', [math]::Max(30, $ChildTimeoutSeconds - 30))
} else {
    @('-NoProfile', '-File', $child, '-SourceDirectory', $SourceDirectory,
        '-Label', $Label, '-OutputRoot', $fixture, '-Journal', '-Transport', '-Playback')
}
$childLine = (@($pwsh) + $childArgs) -join ' '
try {
    if ($setupFailed) { throw 'child start suppressed: setup or candidate binding failed' }
    $stdout = Join-Path $fixture 'review-child.out.log'
    $stderr = Join-Path $fixture 'review-child.err.log'
    $quoted = @($childArgs | ForEach-Object { '"' + $_ + '"' })
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process -FilePath $pwsh -ArgumentList $quoted -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    if ($null -ne $proc) { $script:childStarted = $true; $script:childStart = 'UNKNOWN'; $script:childPid = $proc.Id }
    $childPid = $proc.Id
    $childStart = $proc.StartTime.ToString('o')
    $exited = $proc.WaitForExit($ChildTimeoutSeconds * 1000)
    if (!$exited) {
        $childTimedOut = $true
        Add-Problem "child $childPid exceeded $ChildTimeoutSeconds s and was killed"
        try { $proc.Kill($true) } catch { }
        # A timeout is not a terminal state on its own: confirm it before anything is removed.
        $exited = $proc.WaitForExit(10000)
        if (!$exited) { Add-Problem "child $childPid still alive after kill: terminal state unconfirmed" }
    }
    $childTerminal = [bool]$exited
    $childExit = $proc.ExitCode
    $watch.Stop()
    $childSeconds = [math]::Round($watch.Elapsed.TotalSeconds, 3)
    # Reading a redirected file can succeed while the writer is still alive: only an exclusive
    # open proves end of stream. Read errors are problems, never silently swallowed.
    $raw = @()
    $eof = $true
    foreach ($path in @($stdout, $stderr)) {
        $deadline = (Get-Date).AddSeconds(10)
        $handle = $null
        while ((Get-Date) -lt $deadline) {
            try { $handle = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None); break }
            catch { Start-Sleep -Milliseconds 100 }
        }
        if ($null -eq $handle) { $eof = $false; continue }
        try {
            $reader = New-Object IO.StreamReader($handle)
            try { $raw += @($reader.ReadToEnd() -split "`r?`n") } finally { $reader.Dispose() }
        } catch {
            Add-Problem "child stream read failed ($path): $($_.Exception.Message)"
        } finally { if ($null -ne $handle) { $handle.Dispose() } }
    }
    if (!$eof) { Add-Problem 'child redirected streams were never released (no end-of-stream proof)' }
    $raw | Set-Content -LiteralPath (Join-Path $fixture 'review-runner.log') -Encoding utf8
    if ($childExit -ne 0) { Add-Problem "child exit code $childExit" }
    if (!$childTerminal) { Add-Problem 'child did not reach a terminal state inside the timeout' }
    $announce = if ($Mode -eq 'route') { '^ROUTE_OUTPUT ' } else { '^AUDIO_OUTPUT ' }
    $announced = @($raw | Select-String -Pattern $announce | Select-Object -Last 1)
    if ($announced.Count -eq 0) { Add-Problem "child announced no output directory ($announce)" }
    else {
        $announcedDir = ($announced[0].Line -replace $announce, '').Trim()
        if ($Mode -eq 'route' -and $announcedDir -cne $childOutExpected) {
            Add-Problem "child announced '$announcedDir' instead of the pre-assigned '$childOutExpected'"
        }
        $childOut = if ($Mode -eq 'route') { $childOutExpected } else { $announcedDir }
        if (!(Test-Path -LiteralPath $childOut)) { Add-Problem "child output missing: $childOut" }
        else {
            foreach ($name in @('compile.log', 'run.log', 'result.json')) {
                if (!(Test-Path -LiteralPath (Join-Path $childOut $name))) {
                    Add-Problem "child produced no $name"
                }
            }
            $compilePath = Join-Path $childOut 'compile.log'
            if (Test-Path -LiteralPath $compilePath) {
                $compileErrors = @(Get-Content -LiteralPath $compilePath |
                    Select-String -Pattern 'error [A-Z]{2}[0-9]{4}' | ForEach-Object { $_.Line })
                if ($compileErrors.Count -gt 0) { Add-Problem "child compile reported $($compileErrors.Count) errors" }
            }
            $runPath = Join-Path $childOut 'run.log'
            if (Test-Path -LiteralPath $runPath) {
                $runLines = Get-Content -LiteralPath $runPath
                $summary = @($runLines | Select-String -Pattern '^SUMMARY' | Select-Object -Last 1).Line
                $failures = @($runLines | Select-String -Pattern '^FAIL' | ForEach-Object { $_.Line })
                $observations = @($runLines | Select-String -Pattern '^WIRE_STATE' | ForEach-Object { $_.Line })
            }
            if ($Mode -eq 'route') {
                # Adapter contract: the fixture never loads the candidate or the game plugin, so the
                # loaded-assembly evidence must NOT contain the candidate. The SUT is the freshly
                # compiled adapter inside this round's own test assembly.
                foreach ($line in @($runLines)) {
                    if ($line -match '^ASSEMBLY ([A-F0-9]{64}) (.+)$') {
                        $loadedAssemblies += @{ sha256 = $Matches[1]; path = $Matches[2] }
                    }
                }
                $candidateSha = Get-FileShaSafe -Path $routeCandidate
                if (@($loadedAssemblies | Where-Object { $_.sha256 -ceq $candidateSha }).Count -gt 0) {
                    Add-Problem 'route run loaded the frozen candidate; the adapter contract forbids loading the game plugin'
                }
                # The candidate must really come from the frozen address named by the receipt,
                # not merely from some file that happens to hash the same.
                if ($null -ne $receiptJson -and [string]$receiptJson.retained.path -cne $routeCandidate) {
                    Add-Problem "candidate path is not the frozen address: $routeCandidate vs $($receiptJson.retained.path)"
                }
                # Exact registrations only: the framework files the CLR must load (mscorlib/System)
                # and this round's own compiled test assembly. The game's Managed folder and
                # BepInEx/core are no longer allowed at all - nothing from the game install is part
                # of this SUT, and no root is relaxed to make a run look healthy.
                $allowedExact = @((Join-Path $childOut 'AuthoredAudioWorldRouteTests.exe'),
                    (Join-Path $framework 'mscorlib.dll'), (Join-Path $framework 'System.dll'),
                    (Join-Path $framework 'System.Core.dll'))
                $outside = @($loadedAssemblies | Where-Object {
                    $loadedPath = $_.path
                    (@($allowedExact | Where-Object { $loadedPath -eq $_ }).Count -eq 0)
                })
                if ($outside.Count -gt 0) {
                    $loadedUnexpected = (@($outside | ForEach-Object { $_.path }) -join '; ')
                    Add-Problem "route run loaded assemblies outside the exact allow-list: $loadedUnexpected"
                }
            }
            $childResultFile = Join-Path $childOut 'result.json'
            if (Test-Path -LiteralPath $childResultFile) {
                $childResult = Get-Content -LiteralPath $childResultFile -Raw | ConvertFrom-Json
                if ($childResult.compileExit -ne 0) { Add-Problem "child result compileExit $($childResult.compileExit)" }
                if ($childResult.testExit -ne 0) { Add-Problem "child result testExit $($childResult.testExit)" }
            }
            if ($Mode -eq 'route') {
                # The child receipt must name the frozen candidate as an identity record only, must
                # carry the generated adapter manifest, and must show a run with no game arguments.
                if ($null -eq $childResult) {
                    Add-Problem 'child receipt is missing; adapter and argument binding cannot be verified'
                } else {
                    $boundSha = [string]$childResult.candidate.sha256
                    if ($boundSha -cne $candidateSha) {
                        Add-Problem "child receipt candidate sha '$boundSha' is not the frozen candidate"
                    }
                    $runArgsBound = @($childResult.run.arguments)
                    if ($runArgsBound.Count -ne 0) {
                        Add-Problem "child receipt ran with $($runArgsBound.Count) argument(s); the adapter contract requires none"
                    }
                    $adapter = $childResult.adapter
                    if ($null -eq $adapter -or !$adapter.generated) {
                        Add-Problem 'child receipt has no generated route adapter'
                    } else {
                        $adapterEntries = @($adapter.entries)
                        $expectedEntryNames = @('IsCompletePacket', 'IsWorldPayload', 'IsCompleteWorldEnvelope')
                        if ($adapterEntries.Count -ne $expectedEntryNames.Count) {
                            Add-Problem "child adapter reports $($adapterEntries.Count) real entry span(s); exactly $($expectedEntryNames.Count) are required"
                        } else {
                            foreach ($expectedName in $expectedEntryNames) {
                                $entryRow = @($adapterEntries | Where-Object { $_.name -eq $expectedName })
                                if ($entryRow.Count -ne 1) {
                                    Add-Problem "child adapter has no single real span for entry $expectedName"
                                } elseif ([string]::IsNullOrEmpty([string]$entryRow[0].signatureSha256)) {
                                    Add-Problem "child adapter entry $expectedName has no signature hash"
                                } elseif ([string]::IsNullOrEmpty([string]$entryRow[0].sourceSliceSha256)) {
                                    Add-Problem "child adapter entry $expectedName has no span hash"
                                }
                            }
                        }
                        if ([string]::IsNullOrEmpty([string]$adapter.manifestSha256)) { Add-Problem 'child adapter manifest hash missing' }
                        # Lightweight adapter span persist: the names and offsets that were actually
                        # validated, so the final receipt still records them without the fixture.
                        $script:adapterSpanSnapshot = @(foreach ($snapshotEntry in $adapterEntries) {
                            $snapshotSpan = @($adapter.memberSpans | Where-Object { (Split-Path -Leaf ([string]$_.file)) -eq (Split-Path -Leaf ([string]$snapshotEntry.source)) -and [string]$_.member -eq [string]$snapshotEntry.name }) | Select-Object -First 1
                            [ordered]@{ name = [string]$snapshotEntry.name; source = [string]$snapshotEntry.source
                                signatureSha256 = [string]$snapshotEntry.signatureSha256; sourceSliceSha256 = [string]$snapshotEntry.sourceSliceSha256
                                generatedFragmentSha256 = [string]$snapshotEntry.generatedFragmentSha256
                                memberSpanCount = @($adapter.memberSpans | Where-Object { (Split-Path -Leaf ([string]$_.file)) -eq (Split-Path -Leaf ([string]$snapshotEntry.source)) -and [string]$_.member -eq [string]$snapshotEntry.name }).Count
                                sourceStartOffset = if ($snapshotSpan) { [int]$snapshotSpan.sourceStartOffset } else { -1 }
                                sourceLength = if ($snapshotSpan) { [int]$snapshotSpan.sourceLength } else { -1 }
                                generatedOffset = if ($snapshotSpan) { [int]$snapshotSpan.generatedOffset } else { -1 }
                                generatedLength = if ($snapshotSpan) { [int]$snapshotSpan.generatedLength } else { -1 }
                                manifestSha256 = [string]$adapter.manifestSha256
                                validated = $false } })
                        # The child's frozen set is bound item by item against the parent's own
                        # before-fence, keyed by full source path: a missing, duplicated, extra or
                        # drifted entry is refused, and the file set itself may not grow or shrink.
                        $frozenSources = @($adapter.frozenSources)
                        if ($frozenSources.Count -eq 0) {
                            Add-Problem 'child receipt has no frozen source set'
                        } else {
                            $frozenPaths = @($frozenSources | ForEach-Object { [string]$_.source })
                            if (@($frozenPaths | Sort-Object -Unique).Count -ne $frozenPaths.Count) {
                                Add-Problem 'child frozen source set contains duplicate source paths'
                            }
                            $expectedSourcePaths = @(Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File | ForEach-Object { $_.FullName })
                            $missingSources = @($expectedSourcePaths | Where-Object { $frozenPaths -notcontains $_ })
                            $extraSources = @($frozenPaths | Where-Object { $expectedSourcePaths -notcontains $_ })
                            if ($missingSources.Count -gt 0) { Add-Problem "child frozen set is missing $($missingSources.Count) source(s); first: $($missingSources[0])" }
                            if ($extraSources.Count -gt 0) { Add-Problem "child frozen set has $($extraSources.Count) unexpected source(s); first: $($extraSources[0])" }
                            $beforeByPath = @{}
                            foreach ($row in @($before)) { $beforeByPath[[string]$row.path] = [string]$row.sha256 }
                            $frozenDrift = @()
                            foreach ($entry in $frozenSources) {
                                $entryPath = [string]$entry.source
                                if (!$beforeByPath.ContainsKey($entryPath)) { $frozenDrift += "$entryPath absent from the parent before-fence"; continue }
                                if ([string]$entry.sha256 -cne $beforeByPath[$entryPath]) { $frozenDrift += "$entryPath source=$($entry.sha256) parentBefore=$($beforeByPath[$entryPath])" }
                                if ([string]$entry.copySha256 -cne [string]$entry.sha256) { $frozenDrift += "$entryPath copy=$($entry.copySha256) != source=$($entry.sha256)" }
                                if ([int]$entry.copyBytes -ne [int]$entry.sourceBytes) { $frozenDrift += "$entryPath copyBytes=$($entry.copyBytes) != sourceBytes=$($entry.sourceBytes)" }
                            }
                            if ($frozenDrift.Count -gt 0) { Add-Problem "child frozen source binding failed: $($frozenDrift[0])" }
                        }
                        # The three real entry spans are recomputed from the frozen source slice and
                        # the generated fragment instead of trusting non-empty receipt fields.
                        foreach ($entryRow in $adapterEntries) {
                            # Per-entry problem-count invariance: this entry's count can only happen at
                            # the very end of the loop body, and only if this entry added no problem.
                            $entryProblemsBefore = $problems.Count
                            $entryVerified = $false
                            $frozenEntry = Join-Path (Join-Path $childOutExpected 'frozen\src') (Split-Path -Leaf ([string]$entryRow.source))
                            if (!(Test-Path -LiteralPath $frozenEntry)) { Add-Problem "frozen entry source missing: $($entryRow.source)"; continue }
                            $frozenEntryText = [IO.File]::ReadAllText($frozenEntry)
                            $recomputedSignature = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes([string]$entryRow.signature))).Replace('-', '')
                            if ($recomputedSignature -cne [string]$entryRow.signatureSha256) { Add-Problem "entry signature hash mismatch: $($entryRow.name)" }
                            # The signature must sit inside the member's own source span (that span came out of
                            # the AST), never merely occur somewhere in the file.
                            $spanMatches = @($adapter.memberSpans | Where-Object { (Split-Path -Leaf ([string]$_.file)) -eq (Split-Path -Leaf ([string]$entryRow.source)) -and [string]$_.member -eq [string]$entryRow.name })
                            $spanRow = if ($spanMatches.Count -eq 1) { $spanMatches[0] } else { $null }
                            if ($spanMatches.Count -eq 0) { Add-Problem "entry $($entryRow.name) has no member span in the child manifest" }
                            elseif ($spanMatches.Count -gt 1) { Add-Problem "entry $($entryRow.name) maps to $($spanMatches.Count) member spans; exactly one is required" }
                            elseif ([int]$spanRow.sourceLength -le 0) { Add-Problem "entry $($entryRow.name) member span is empty" }
                            elseif ([int]$spanRow.sourceStartOffset -lt 0 -or ([int]$spanRow.sourceStartOffset + [int]$spanRow.sourceLength) -gt $frozenEntryText.Length) { Add-Problem "entry $($entryRow.name) span lies outside the frozen source" }
                            else {
                                # Full source slice against the real generated slice, both re-hashed; a bare
                                # signature containment check never stands in for source equivalence.
                                $spanSlice = $frozenEntryText.Substring([int]$spanRow.sourceStartOffset, [int]$spanRow.sourceLength)
                                $spanSliceSha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($spanSlice))).Replace('-', '')
                                if ($spanSliceSha -cne [string]$entryRow.sourceSliceSha256) { Add-Problem "entry frozen source slice hash mismatch: $($entryRow.name)" }
                                # Roslyn parser identity in the frozen source: exactly one method with
                                # this name, and the recorded slice must be that declaration's complete
                                # ToFullString, byte for byte. Brace counting never stands in for this.
                                $frozenMethod = Get-RouteFrozenMethodSpan -SourceText $frozenEntryText -MemberName ([string]$entryRow.name)
                                if ([int]$frozenMethod.count -ne 1) { Add-Problem "entry $($entryRow.name) is not a unique method declaration in the frozen source (matches=$($frozenMethod.count))" }
                                elseif ([string]$frozenMethod.text -cne $spanSlice) { Add-Problem "entry $($entryRow.name) member span is not the complete frozen method declaration (FullSpan/ToFullString mismatch)" }
                                elseif ($spanSliceSha -cne [string]$entryRow.sourceSliceSha256) { Add-Problem "entry frozen source slice hash mismatch: $($entryRow.name)" }
                                else { $entryVerified = $true }
                                $generatedFile = @(Get-ChildItem -LiteralPath $childOutExpected -Recurse -Filter 'RouteAdapter.generated.cs' -File -ErrorAction SilentlyContinue) | Select-Object -First 1
                                if (!$generatedFile) { Add-Problem 'generated adapter file is missing from the child output' }
                                else {
                                    $generatedText = [IO.File]::ReadAllText($generatedFile.FullName)
                                    if ([int]$spanRow.generatedOffset -lt 0 -or ([int]$spanRow.generatedOffset + [int]$spanRow.generatedLength) -gt $generatedText.Length) { Add-Problem "entry $($entryRow.name) generated span lies outside the generated adapter" }
                                    else {
                                        $generatedSlice = $generatedText.Substring([int]$spanRow.generatedOffset, [int]$spanRow.generatedLength)
                                        $generatedSliceSha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($generatedSlice))).Replace('-', '')
                                        if ($generatedSliceSha -cne $spanSliceSha) { Add-Problem "entry generated slice differs from the frozen source slice: $($entryRow.name)" }
                                    }
                                }
                            }
                            # Recompute the generated fragment from the text the child actually wrote and
                            # require it to occur verbatim in the generated adapter file.
                            $fragmentText = [string]$entryRow.generatedFragment
                            if ([string]::IsNullOrEmpty($fragmentText)) { Add-Problem "entry $($entryRow.name) carried no generated fragment" }
                            else {
                                $fragmentSha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($fragmentText))).Replace('-', '')
                                if ($fragmentSha -cne [string]$entryRow.generatedFragmentSha256) { Add-Problem "entry generated fragment hash mismatch: $($entryRow.name)" }
                                $generatedFile = @(Get-ChildItem -LiteralPath $childOutExpected -Recurse -Filter 'RouteAdapter.generated.cs' -File -ErrorAction SilentlyContinue) | Select-Object -First 1
                                if (!$generatedFile) { Add-Problem 'generated adapter file is missing from the child output' }
                                elseif (!([IO.File]::ReadAllText($generatedFile.FullName)).Contains($fragmentText)) { Add-Problem "entry fragment is absent from the generated adapter: $($entryRow.name)" }
                            }
                            # The single count, strictly after every check this entry performs: signature
                            # hash, unique real method, positive in-range span, complete ToFullString slice,
                            # real generated fragment, and the generated file really containing it. The
                            # condition is problem-count invariance for this entry - one problem added by
                            # this entry leaves the count where it was - plus a unique entry name. No part
                            # of this depends on text order, line numbers, comments or a boolean shortcut.
                            if ($problems.Count -eq $entryProblemsBefore) {
                                if ($script:adapterValidatedNames -contains [string]$entryRow.name) {
                                    Add-Problem "entry $($entryRow.name) was counted twice; duplicate accumulation refused"
                                } else {
                                    $script:adapterValidatedNames += [string]$entryRow.name
                                    $script:adapterSpansValidatedCount = [int]$script:adapterSpansValidatedCount + 1
                                }
                            }
                        }
                    }
                    $revisionRecord = $childResult.revision
                    if ($null -eq $revisionRecord -or !$revisionRecord.generated) {
                        Add-Problem 'child receipt has no generated route revision'
                    }
                }
                # The receipt is also where the compile/run terminal records are preserved.
                $childCompileRecord = $childResult.compile
                $childRunRecord = $childResult.run
                # The receipt existing is not evidence: the parent consumes the child's own
                # terminal and drained records for both stages and keeps the fixture when either is
                # unconfirmed.
                $unconfirmed = @()
                foreach ($stage in @('compile', 'run')) {
                    $record = $childResult.$stage
                    if ($null -eq $record) { Add-Problem "child result has no $stage record"; $unconfirmed += $stage; continue }
                    if (!$record.terminal) { Add-Problem "child $stage did not reach a terminal state"; $unconfirmed += $stage }
                    if (!$record.drained) { Add-Problem "child $stage output streams were not drained"; $unconfirmed += $stage }
                    if ($record.exit -ne 0) { Add-Problem "child $stage exit $($record.exit)" }
                }
                if ($unconfirmed.Count -gt 0) {
                    $cleanupBlocked += "child terminal/drain unconfirmed: $($unconfirmed -join ',')"
                }
                # Grandchildren registered by the child are the exact subtree we may kill.
                $childrenFile = Join-Path $childOut 'children.json'
                if (Test-Path -LiteralPath $childrenFile) {
                    $grandchildren = @(Get-Content -LiteralPath $childrenFile -Raw | ConvertFrom-Json)
                    foreach ($gc in $grandchildren) {
                        if (!$gc.pid) { continue }
                        try {
                            $alive = Get-Process -Id $gc.pid -ErrorAction Stop
                        } catch {
                            if ($_.FullyQualifiedErrorId -eq 'NoProcessFoundForGivenId,Microsoft.PowerShell.Commands.GetProcessCommand') { $alive = $null }
                            else {
                                $cleanupBlocked += "grandchild $($gc.tag) pid $($gc.pid) probe unreadable: $($_.FullyQualifiedErrorId)"
                                $alive = $null
                            }
                        }
                        if ($null -ne $alive -and !$gc.terminal) {
                            if ($alive.StartTime.ToString('o') -eq [string]$gc.started) {
                                try { $alive.Kill($true) } catch { }
                                Add-Problem "grandchild $($gc.tag) pid $($gc.pid) was still alive and was killed"
                                $killDeadline = (Get-Date).AddSeconds(10)
                                $killed = $false
                                while ((Get-Date) -lt $killDeadline) {
                                    try { $null = Get-Process -Id $gc.pid -ErrorAction Stop }
                                    catch {
                                        if ($_.FullyQualifiedErrorId -eq 'NoProcessFoundForGivenId,Microsoft.PowerShell.Commands.GetProcessCommand') { $killed = $true }
                                        else {
                                            $cleanupBlocked += "grandchild $($gc.tag) pid $($gc.pid) probe unreadable: $($_.FullyQualifiedErrorId)"
                                            break
                                        }
                                    }
                                    if ($killed) { break }
                                    Start-Sleep -Milliseconds 100
                                }
                                if (!$killed) { $cleanupBlocked += "grandchild $($gc.tag) pid $($gc.pid) kill unconfirmed" }
                            } else {
                                Add-Problem "grandchild $($gc.tag) pid $($gc.pid) was reused; not killed"
                            }
                        }
                    }
                } else {
                    Add-Problem 'child produced no children.json process record'
                }
            }
            # --- stage 3: the child must really have compiled the caller's sources -------------
            # Route mode binds test artefacts against tests/ and the product sources against src/;
            # the default mode binds the product sources against src/.
            $bindingNames = if ($Mode -eq 'route') {
                @(@{ name = 'AuthoredAudioWorldRouteTests.cs'; root = $PSScriptRoot },
                  @{ name = 'test_authored_audio_world_route.ps1'; root = $PSScriptRoot })
            } else { @($productNames | ForEach-Object { @{ name = $_; root = $SourceDirectory } }) }
            foreach ($binding in $bindingNames) {
                $name = $binding.name
                $copiedPath = Join-Path $childOut "inputs/$name"
                $originalPath = Join-Path $binding.root $name
                if (!(Test-Path -LiteralPath $copiedPath) -or !(Test-Path -LiteralPath $originalPath)) {
                    $bindings += @{ file = $name; bound = $false; detail = 'missing copy or source' }
                    continue
                }
                $copiedHash = (Get-FileHash -LiteralPath $copiedPath -Algorithm SHA256).Hash
                $originalHash = (Get-FileHash -LiteralPath $originalPath -Algorithm SHA256).Hash
                $bound = ($copiedHash -eq $originalHash)
                $bindings += @{ file = $name; bound = $bound; copied = $copiedHash; source = $originalHash }
            }
            $sourceBound = (@($bindings | Where-Object { !$_.bound }).Count -eq 0)
            if (!$sourceBound) { Add-Problem 'child inputs are not bound to the source directory' }
            if ($SelfTestFault -eq 'binding') {
                $sourceBound = $false
                Add-Problem 'selftest binding fault'
            }
        }
    }
    if ($summary -notmatch 'failures=0') { Add-Problem "suite reported failures: $summary" }
} catch {
    $childError = $_.Exception.Message
    Add-Problem "child stage failed: $childError"
}

# --- stage 4: identity after the run, drift is fatal ---------------------------------------
try {
    $after = Get-Identity -Paths $watched
    $changed = Compare-Identity -Before $before -After $after
    if ($changed) { Add-Problem "input drifted during the run: $changed" }
} catch {
    Add-Problem "identity stage (after) failed: $($_.Exception.Message)"
}

    # Independent collection of the child's own records, attempted before the fixture is removed:
    # it must not depend on the child having announced its output directory successfully.
    try {
        if ($Mode -eq 'route') {
            # A throw while reading the child records must block the cleanup exactly like a returned
            # Single independent collection entry point. This call is the normal path, the outer
            # finally below is the guarantee, and the once-only flag makes both the same execution.
            $collected = Collect-RouteEvidence
            foreach ($childProblem in @($collected.problems)) {
                Add-Problem "child record: $childProblem"
                $cleanupBlocked += "child record: $childProblem"
            }
            if (!$collected.childStarted) {
                Add-Problem "route child $($collected.status): no child process was ever started; artifacts recorded as zero"
            } elseif ($collected.status -eq 'NOT_CREATED') {
                Add-Problem 'route child NOT_CREATED: the pre-assigned output directory was never created; artifacts recorded as zero'
            } elseif ($collected.status -eq 'UNREADABLE') {
                $script:cleanupBlocked += 'child evidence unreadable; cleanup blocked'
            }
        }
    } catch {
        # A throw from the collector boundary is not merely an added problem: it must persist real
        # UNREADABLE evidence and set the cleanup gate, exactly like a returned read error does.
        $null = Complete-RouteEvidenceFailure -Boundary 'child record stage' -Message $_.Exception.Message
    }

    Invoke-ReviewCleanup

    Write-ReviewResult
} catch {
    Add-Problem "unhandled stage error: $($_.Exception.Message)"
} finally {
    # The finally never retries an unprotected call: the collector is invoked inside its own
    # try/catch, and any boundary throw is converted into persisted UNREADABLE evidence with the
    # cleanup gate set, after which the single receipt write still happens. When the normal path
    # already completed, the one existing collection is reused so no problem is recorded twice.
    try {
        if ($cleanupDone -and $resultDone) {
            $collectedFinal = $script:routeEvidence
        } else {
            $collectedFinal = Collect-RouteEvidence
            foreach ($finalProblem in @($collectedFinal.problems)) { Add-Problem "child record: $finalProblem" }
            if ($collectedFinal.status -eq 'UNREADABLE') { $cleanupBlocked += 'child evidence unreadable; cleanup blocked' }
        }
    } catch {
        $collectedFinal = Complete-RouteEvidenceFailure -Boundary 'independent collector boundary' -Message $_.Exception.Message
    }
    if (!$cleanupDone) { Invoke-ReviewCleanup }
    if (!$resultDone) { Write-ReviewResult }
}

if ($resultPathWritten) { Write-Output "REVIEW_RESULT $ResultPath" }
$problems | ForEach-Object { Write-Output "PROBLEM $_" }
if ($problems.Count -gt 0) {
    Write-Error "review failed: $($problems.Count) problem(s); first=$($problems[0])"
    exit 1
}
if (!$resultPathWritten) {
    Write-Error "review failed: result not written ($resultError)"
    exit 1
}
exit 0
