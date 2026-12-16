param([string]$OutputDirectory = '', [string]$CandidateManifest = '')

$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework contract validation.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r3-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# ---- candidate identity: versioned input, not a hard-coded hash -----------
$frozenManifest = Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv'
$frozenHash = '0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$buildHash = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$deployedHash = (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash
$candidateId = $buildHash.Substring(0, 12)
$protocol = 'unknown'; $recovery = 'unknown'; $provenance = ''
if ($CandidateManifest) {
    $profile = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json
    if ($profile.productSha256 -and $profile.productSha256.ToUpper() -ne $buildHash) {
        throw "Candidate profile does not describe the built product: $CandidateManifest"
    }
    $protocol = [string]$profile.protocol
    $recovery = [string]$profile.recovery
    $candidateId = [string]$profile.candidateId
    $provenance = 'profile:' + (Split-Path -Leaf $CandidateManifest)
    foreach ($entry in @($profile.inputs)) {
        $path = [IO.Path]::GetFullPath((Join-Path $game $entry.path))
        if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Profile path escapes workspace: $($entry.path)" }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Profile input missing: $($entry.path)" }
        $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($actual -ne $entry.sha256.ToUpper()) { throw "Profile input differs: $($entry.path)" }
    }
} elseif ($buildHash -eq $frozenHash) {
    # The legacy entry stays strict: the frozen baseline is still verified
    # against the frozen manifest, and nothing else may claim to be it.
    $protocol = '17'; $recovery = '2'; $provenance = 'frozen-baseline'
    if ($deployedHash -ne $frozenHash) { throw 'Frozen baseline build is not deployed; refusing to mix.' }
    $baseline = @(Import-Csv -LiteralPath $frozenManifest)
    foreach ($entry in @($baseline | Where-Object Kind -eq 'product-source')) {
        if ((Get-FileHash -LiteralPath (Join-Path $game $entry.RelativePath)).Hash -ne $entry.SHA256) {
            throw "Protected product source differs from frozen manifest: $($entry.RelativePath)"
        }
    }
} else {
    throw "Unknown candidate ${candidateId}: supply -CandidateManifest for a non-frozen product (the frozen baseline is still verified by its own manifest)."
}

$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerRecoveryReadiness.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerIncome.cs'),
    (Join-Path $PSScriptRoot 'R3LegacyIncomeReference.cs'),
    (Join-Path $PSScriptRoot 'R3ContractTests.cs'),
    (Join-Path $PSScriptRoot 'R3ContractMain.cs')
)
$inputs = @($sources) + @($PSCommandPath)
if ($CandidateManifest) { $inputs += $CandidateManifest }
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }

$dll = Join-Path $out 'R3Contracts.dll'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:library "-out:$dll" @frozenSources 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "R3 contract compile failed: $out`n$compileLog" }
Add-Type -Path $dll
$failures = [R3ContractTests]::Run($out)

# ---- income-layer wiring guard: the product must actually use the layer ----
# The offline suite proves the pure logic; this proves the shipped assembly
# carries the same types and that the frozen income symbols it replaced are
# gone, so "contract green" cannot be true of an abandoned file.
$wiring = @()
try {
    $resolve = {
        param($sender, $eventArgs)
        $name = (New-Object Reflection.AssemblyName($eventArgs.Name)).Name + '.dll'
        foreach ($dir in @((Join-Path $game 'EtG_Data\Managed'), (Join-Path $game 'BepInEx\core'))) {
            $candidate = Join-Path $dir $name
            if (Test-Path -LiteralPath $candidate) { return [Reflection.Assembly]::LoadFrom($candidate) }
        }
        return $null
    }
    [AppDomain]::CurrentDomain.add_AssemblyResolve($resolve)
    $assembly = [Reflection.Assembly]::LoadFrom($product)
    foreach ($name in @('EtgMultiplayer.IncomeLedger', 'EtgMultiplayer.WalletApplication',
            'EtgMultiplayer.IncomeApplicator', 'EtgMultiplayer.CoinTerminalLedger',
            'EtgMultiplayer.CoinClaimRegistry', 'EtgMultiplayer.PendingIncomeDelivery')) {
        if (-not $assembly.GetType($name)) { $wiring += [pscustomobject]@{check='missing-type'; detail=$name} }
    }
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $ledger = $plugin.GetField('incomeLedger', [Reflection.BindingFlags]'NonPublic,Instance')
    if (-not $ledger) { $wiring += [pscustomobject]@{check='missing-field'; detail='incomeLedger'} }
    $wallets = $plugin.GetField('incomeWallets', [Reflection.BindingFlags]'NonPublic,Instance')
    if (-not $wallets) { $wiring += [pscustomobject]@{check='missing-field'; detail='incomeWallets'} }
    foreach ($gone in @('teamCumulativeEarned', 'appliedCoinGrantIds')) {
        if ($plugin.GetField($gone, [Reflection.BindingFlags]'NonPublic,Instance')) {
            $wiring += [pscustomobject]@{check='legacy-field-still-present'; detail=$gone}
        }
    }
} catch {
    $wiring += [pscustomobject]@{check='load-error'; detail=$_.Exception.Message}
} finally {
    if ($resolve) { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolve) }
}
$wiring | Export-Csv -LiteralPath (Join-Path $out 'wiring-guard.csv') -NoTypeInformation -Encoding UTF8

# ---- R3-C08 layer guard: the announce path must be wired in every layer ----
# Plan 6.4 rule 5 asks for builder, validator, world whitelist, dispatch, source
# permission and cleanup to be connected in the same batch.  This guard checks
# the layers that can be proven against the real assembly *offline* (validator,
# whitelist, registry, presence of the handler/state that the other layers act
# on); the dispatch, permission and cleanup layers are covered by the live
# announce permutation run (`currency-announce-*.tsv`), which is named here so a
# reader can see which evidence owns which layer.
$announce = @()
try {
    $resolve = {
        param($sender, $eventArgs)
        $name = (New-Object Reflection.AssemblyName($eventArgs.Name)).Name + '.dll'
        foreach ($dir in @((Join-Path $game 'EtG_Data\Managed'), (Join-Path $game 'BepInEx\core'))) {
            $candidate = Join-Path $dir $name
            if (Test-Path -LiteralPath $candidate) { return [Reflection.Assembly]::LoadFrom($candidate) }
        }
        return $null
    }
    [AppDomain]::CurrentDomain.add_AssemblyResolve($resolve)
    $assembly = [Reflection.Assembly]::LoadFrom($product)
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $protocolType = $assembly.GetType('EtgMultiplayer.WireProtocol')
    $revision = [int]$protocolType.GetField('Revision').GetRawConstantValue()
    $isWorld = $plugin.GetMethod('IsWorldPayload', [Reflection.BindingFlags]'Static,NonPublic')
    $scopeOf = $protocolType.GetMethod('ScopeOf', [Reflection.BindingFlags]'Static,Public')
    $complete = $plugin.GetMethod('IsCompletePacket', [Reflection.BindingFlags]'Static,NonPublic', $null, [type[]]@([byte[]]), $null)

    $announceType = [byte]0x46
    $adoptType = [byte]0x47
    $announce += [pscustomobject]@{layer='whitelist'; check='IsWorldPayload(announce)'; detail=$isWorld.Invoke($null, @($announceType))}
    $announce += [pscustomobject]@{layer='whitelist'; check='IsWorldPayload(adopt)'; detail=$isWorld.Invoke($null, @($adoptType))}
    $announce += [pscustomobject]@{layer='registry'; check='ScopeOf(announce)==floor'; detail=[int]$scopeOf.Invoke($null, @($announceType))}
    $announce += [pscustomobject]@{layer='registry'; check='ScopeOf(adopt)==floor'; detail=[int]$scopeOf.Invoke($null, @($adoptType))}
    # 0x40 is the coin spawn whose scope the R2 registry-drift guard already
    # pins, so it is the reference the two new types are compared against.
    $announce += [pscustomobject]@{layer='registry'; check='ScopeOf(spawn)==floor'; detail=[int]$scopeOf.Invoke($null, @([byte]0x40))}

    # Validator behaviour on a real, correctly shaped announce payload and on a
    # truncated one: a validator that accepts anything is not a wired layer.
    $wellFormed = New-Object byte[] 34
    $wellFormed[0] = 69; $wellFormed[1] = 84; $wellFormed[2] = 71; $wellFormed[3] = 77
    $wellFormed[4] = $announceType; $wellFormed[5] = [byte]$revision
    [BitConverter]::GetBytes([uint32]7).CopyTo($wellFormed, 6)
    [BitConverter]::GetBytes([uint16]38).CopyTo($wellFormed, 10)
    [BitConverter]::GetBytes([uint16]5).CopyTo($wellFormed, 12)
    [BitConverter]::GetBytes([single]1.5).CopyTo($wellFormed, 14)
    [BitConverter]::GetBytes([single]2.5).CopyTo($wellFormed, 18)
    [BitConverter]::GetBytes([uint64]11).CopyTo($wellFormed, 22)
    [BitConverter]::GetBytes([uint32]0).CopyTo($wellFormed, 30)
    $truncated = New-Object byte[] 20
    [Array]::Copy($wellFormed, $truncated, 20)
    # The [byte[]] cast is load-bearing: PowerShell 5.1 hands an array argument
    # to the reflection binder wrapped in a PSObject it then refuses to convert,
    # so an uncast call throws "cannot convert PSObject to System.Byte[]" instead
    # of exercising the validator.
    $announce += [pscustomobject]@{layer='validator'; check='accepts 38B announce'; detail=[bool]$complete.Invoke($null, (, ([byte[]]$wellFormed)))}
    $announce += [pscustomobject]@{layer='validator'; check='rejects 20B announce'; detail=-not [bool]$complete.Invoke($null, (, ([byte[]]$truncated)))}

    # Presence of the state and handlers the dispatch / permission / cleanup
    # layers act on.  A rename that silently drops a layer fails here.
    foreach ($field in @('announcedCoins', 'announceWindows', 'coinAnnounceValueMismatches',
            'coinAnnounceRejects', 'coinAnnounceDuplicates', 'coinAnnounceConflicts', 'coinClaims')) {
        $announce += [pscustomobject]@{layer='state'; check=('field ' + $field); detail=[bool]$plugin.GetField($field, [Reflection.BindingFlags]'NonPublic,Instance')}
    }
    foreach ($method in @('HandleCoinAnnounce', 'HandleCoinAdopt', 'BeginLocalCoinClaim', 'BuildCoinAnnounce', 'GrantTeamIncome')) {
        $announce += [pscustomobject]@{layer='handler'; check=('method ' + $method); detail=[bool]$plugin.GetMethod($method, [Reflection.BindingFlags]'NonPublic,Instance')}
    }
    $announce += [pscustomobject]@{layer='live'; check='dispatch/permission/cleanup'; detail='covered by the currency scenario announce permutation (currency-announce-*.tsv)'}
} catch {
    $announce += [pscustomobject]@{layer='load-error'; check='assembly'; detail=$_.Exception.Message}
} finally {
    if ($resolve) { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolve) }
}
$announce | Export-Csv -LiteralPath (Join-Path $out 'announce-layer.csv') -NoTypeInformation -Encoding UTF8
# Fail-closed: the guard is only allowed to pass when every layer row it is
# supposed to produce is present and true.  A reflection failure that aborts the
# try block leaves rows missing, and a missing row must count as a failure --
# an earlier version counted only rows whose detail was literally false, so an
# aborted guard reported zero failures and looked green.
$announceRequired = @(
    'whitelist|IsWorldPayload(announce)', 'whitelist|IsWorldPayload(adopt)',
    'registry|ScopeOf(announce)==floor', 'registry|ScopeOf(adopt)==floor',
    'registry|ScopeOf(spawn)==floor',
    'validator|accepts 38B announce', 'validator|rejects 20B announce',
    'state|field announcedCoins', 'state|field announceWindows',
    'state|field coinAnnounceValueMismatches', 'state|field coinAnnounceRejects',
    'state|field coinAnnounceDuplicates', 'state|field coinAnnounceConflicts',
    'state|field coinClaims',
    'handler|method HandleCoinAnnounce', 'handler|method HandleCoinAdopt',
    'handler|method BeginLocalCoinClaim', 'handler|method BuildCoinAnnounce',
    'handler|method GrantTeamIncome',
    'live|dispatch/permission/cleanup')
$announceIndex = @{}
foreach ($row in $announce) { $announceIndex[([string]$row.layer + '|' + [string]$row.check)] = $row }
$announceFailures = 0
foreach ($row in @($announce | Where-Object { $_.layer -eq 'load-error' })) {
    Write-Host ('ANNOUNCE-GUARD load-error: ' + $row.detail); $announceFailures++
}
foreach ($key in $announceRequired) {
    $row = $announceIndex[$key]
    if (-not $row) {
        $announce += [pscustomobject]@{layer='missing'; check=$key; detail='required guard row was never produced'}
        Write-Host ('ANNOUNCE-GUARD missing: ' + $key); $announceFailures++
        continue
    }
    if ($key -like 'live|*') { continue }
    if ($key -like 'registry|*') {
        # Consistency, not a magic number: all three coin-family types must
        # report the same scope, and the reference (0x40) is independently
        # pinned by the registry-drift guard below.
        if ([int]$row.detail -ne [int]$announceIndex['registry|ScopeOf(spawn)==floor'].detail) { $announceFailures++ }
        continue
    }
    if (-not ($row.detail -is [bool]) -or -not $row.detail) {
        Write-Host ('ANNOUNCE-GUARD false: ' + $key); $announceFailures++
    }
}
$announce | Export-Csv -LiteralPath (Join-Path $out 'announce-layer.csv') -NoTypeInformation -Encoding UTF8
if ($announceFailures -gt 0) { $failures++ }

# ---- scope-registry drift guard against the actual product ---------------
$drift = @()
try {
    # The product assembly derives from BepInEx/Unity types, so the probe needs
    # a resolver for the game's managed folder before the type can be loaded.
    $resolve = {
        param($sender, $eventArgs)
        $name = (New-Object Reflection.AssemblyName($eventArgs.Name)).Name + '.dll'
        foreach ($dir in @((Join-Path $game 'EtG_Data\Managed'), (Join-Path $game 'BepInEx\core'))) {
            $candidate = Join-Path $dir $name
            if (Test-Path -LiteralPath $candidate) { return [Reflection.Assembly]::LoadFrom($candidate) }
        }
        return $null
    }
    [AppDomain]::CurrentDomain.add_AssemblyResolve($resolve)
    $assembly = [Reflection.Assembly]::LoadFrom($product)
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $isWorld = $plugin.GetMethod('IsWorldPayload', [Reflection.BindingFlags]'Static,NonPublic')
    $isRun = $plugin.GetMethod('IsRunPayload', [Reflection.BindingFlags]'Static,NonPublic')
    $protocolType = $assembly.GetType('EtgMultiplayer.WireProtocol')
    $scopeOf = $protocolType.GetMethod('ScopeOf', [Reflection.BindingFlags]'Static,Public')
    for ($type = 0; $type -le 255; $type++) {
        $b = [byte]$type
        $world = [bool]$isWorld.Invoke($null, @($b))
        $run = [bool]$isRun.Invoke($null, @($b))
        $scope = [byte]$scopeOf.Invoke($null, @($b))
        $expected = if (-not $world) { 255 } elseif ($run) { 1 } else { 2 }
        # P0-2 遗留③（两条真正的不变式，取代原先"两份手写名单互相比对"）：
        #   a) run 作用域的消息**必须**在世界载荷白名单内，否则 `IsCompleteWorldEnvelope` 会
        #      整包丢掉它，而作用域表却以为它是合法通道 —— 静默失踪的那一类缺陷；
        #   b) 世界载荷的作用域只能是 floor 或 run（control/unknown 都会被通道合法性门拒收）。
        $runNeedsWorld = -not ($scope -eq 1 -and -not $world)
        $ok = ($expected -eq 255 -or $expected -eq $scope) -and $runNeedsWorld
        if (-not $ok) { $drift += [pscustomobject]@{messageType=('0x{0:X2}' -f $type); isWorld=$world; isRun=$run; registryScope=$scope} }
    }
} catch {
    $drift += [pscustomobject]@{messageType='load-error'; isWorld=$false; isRun=$false; registryScope=$_.Exception.Message}
} finally {
    if ($resolve) { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolve) }
}
$drift | Export-Csv -LiteralPath (Join-Path $out 'registry-drift.csv') -NoTypeInformation -Encoding UTF8
if ($drift.Count -gt 0) { $failures++ }
if ($wiring.Count -gt 0) { $failures++ }

[pscustomobject]@{schema=1; batch='R3'; candidateId=$candidateId; protocol=$protocol; recovery=$recovery
    productSha256=$buildHash; deployedSha256=$deployedHash; provenance=$provenance
    infraResult=$(if ($failures) {'FAIL'} else {'PASS'}); productResult='NOT_RUN'
    gameLaunched=$false; failures=$failures; registryDrift=$drift.Count; wiringGaps=$wiring.Count
    announceLayerFailures=$announceFailures; output=$out} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8
Get-Content -LiteralPath (Join-Path $out 'contracts.tsv') | Select-Object -Last 3
Write-Output "R3_CONTRACTS $candidateId protocol=$protocol recovery=$recovery failures=$failures $out"
if ($failures) { exit 1 }
