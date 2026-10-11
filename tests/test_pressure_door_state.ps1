param(
    [ValidateSet('None', 'ReplayApplied', 'DropMissing', 'BroadcastSealed', 'SnapshotSealed', 'UpstreamCombat', 'DownstreamCombat', 'AuthorityMissing', 'AuthorityEnemies', 'AuthorityDownstream', 'AuthoritySeal', 'AuthorityOrder', 'RefreshMissing', 'RefreshOrder', 'RefreshIdentity', 'IgnoreHold', 'SealObserver', 'SealSubsidiary', 'SealBlocker', 'SealIdentity', 'SealDuplicate', 'SkipOpenCallback', 'ContactEntryOnly', 'ContactCommitLive', 'ContactCommitPlayer', 'ContactFinalizer', 'ContactRestore', 'ContactNested', 'ContactClear', 'ContactDedupe', 'ContactMask', 'ContactStride', 'ContactOrientation', 'ContactDeferredMask', 'ContactCapacity', 'ContactLog', 'ContactOwner', 'ContactWorldClear')]
    [string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\pressure-door-state-' + $Mutation + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$protocolSource = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$revision = [regex]::Match([IO.File]::ReadAllText($protocolSource), 'public const byte Revision = (\d+);')
if (-not $revision.Success -or -not ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PressureDoorStateTests.cs')).Contains('private const byte ProtocolRevision = ' + $revision.Groups[1].Value + ';'))) {
    throw 'Pressure-door state fixture revision differs from current product'
}
$contactMutation = $Mutation.StartsWith('Contact')
$source = Join-Path $project $(if ($contactMutation) { 'src\EtgMultiplayerPressureDoorContact.cs' } else { 'src\EtgMultiplayerPressureDoorState.cs' })
$text = [IO.File]::ReadAllText($source)
$expected = ''
switch ($Mutation) {
    'ContactEntryOnly' {
        $from = 'if (depressors == null || !depressors.Contains(scope.player.gameObject)) return;'
        $to = ''
        $expected = 'FAIL: entry prefix alone does not commit contact'
    }
    'ContactCommitLive' {
        $from = 'if (localDowned || gm == null || scope.player == null || gm.PrimaryPlayer != scope.player'
        $to = 'if (false || gm == null || scope.player == null || gm.PrimaryPlayer != scope.player'
        $expected = 'FAIL: actor invalidated before native door callback rejected 0'
    }
    'ContactCommitPlayer' {
        $from = '|| gm.PrimaryPlayer != scope.player'
        $to = ''
        $expected = 'FAIL: actor invalidated before native door callback rejected 4'
    }
    'ContactFinalizer' {
        $from = 'if (scope != null && scope.owner.activePressureContact == scope)'
        $to = 'if (false)'
        $expected = 'FAIL: finalizer retains original exception and clears scope'
    }
    'ContactRestore' {
        $from = '? scope.previous : null;'
        $to = '? (PressureContactScope)null : null;'
        $expected = 'FAIL: outer contact restored after nested call'
    }
    'ContactNested' {
        $from = 'var scope = new PressureContactScope'
        $to = 'if (plugin.activePressureContact != null) return;
            var scope = new PressureContactScope'
        $expected = 'FAIL: ineligible nested call shadows outer contact'
    }
    'ContactClear' {
        $from = 'pressureDoorContacts.Clear();'
        $to = ''
        $expected = 'FAIL: contact clear discards retained evidence'
    }
    'ContactDedupe' {
        $from = 'if (pressureDoorContacts[i].door.DoorId == value.DoorId) return;'
        $to = 'if (pressureDoorContacts[i].door.DoorId == value.DoorId) break;'
        $expected = 'FAIL: contact duplicate does not append'
    }
    'ContactMask' {
        $from = 'if (collider[x, y])'
        $to = 'if (true)'
        $expected = 'FAIL: capture packs both pixel masks with row stride and trailing bits'
    }
    'ContactStride' {
        $from = 'int bit = y * width + x;'
        $to = 'int bit = y * height + x;'
        $expected = 'FAIL: asymmetric pixel mask preserves row stride and unused tail bits'
    }
    'ContactOrientation' {
        $from = 'collision.MyRigidbody != plateBody || collision.OtherRigidbody != playerBody'
        $to = 'false'
        $expected = 'FAIL: ineligible contact rejected 13'
    }
    'ContactDeferredMask' {
        $from = '|| !candidate.Overlaps(other)'
        $to = ''
        $expected = 'FAIL: deferred bounds overlap without matching pixels rejected'
    }
    'ContactLog' {
        $from = 'try { EnvironmentLogThrottled(key, message); }
            catch (Exception) { }'
        $to = 'EnvironmentLogThrottled(key, message);'
        $expected = 'FAIL: capture and logging failures cannot escape observer prefix'
    }
    'ContactOwner' {
        $from = '&& scope.owner.activePressureContact == scope'
        $to = ''
        $expected = 'FAIL: old inner finalizer cannot erase new world scope'
    }
    'ContactWorldClear' {
        $from = 'activePressureContact = null;'
        $to = ''
        $expected = 'FAIL: fresh contact survives reset plus nested exceptional unwind'
    }
    'ContactCapacity' {
        $from = '|| pressureDoorContacts.Count >= PressureDoorTerminalCapacity'
        $to = ''
        $expected = 'FAIL: contact retention is bounded'
    }
    'SkipOpenCallback' {
        $from = 'AccessTools.Method(typeof(DungeonDoorController), "OnPressurePlateTriggered")
                        .Invoke(door, new object[] { plate });'
        $to = 'if (!PressureDoorNativeOpen(door)) ' + $from
        $expected = 'FAIL: already open replay consumes one native callback subscription'
    }
    'ReplayApplied' {
        $from = 'if (terminal.applied) continue;'
        $to = 'if (false) continue;'
        $expected = 'FAIL: duplicate packet never replays terminal'
    }
    'DropMissing' {
        $from = 'if (!TryFindPressureDoorBinding(terminal.value, out door, out plate)) continue;'
        $to = 'if (!TryFindPressureDoorBinding(terminal.value, out door, out plate)) { terminal.applied = true; continue; }'
        $expected = 'FAIL: missing binding retained'
    }
    'BroadcastSealed' {
        $from = '|| !PressureDoorNativeOpen(__instance)'
        $to = ''
        $expected = 'FAIL: sealed native callback cannot publish success'
    }
    'SnapshotSealed' {
        $from = 'terminal.value.Held = !PressureDoorNativeOpen(door);'
        $to = 'terminal.value.Held = false;'
        $expected = 'FAIL: snapshot revokes a resealed door'
    }
    'UpstreamCombat' {
        $from = 'door.upstreamRoom != null && !door.upstreamRoom.UnsealConditionsMet()'
        $to = 'false'
        $expected = 'FAIL: late first event cannot bypass upstream combat unseal condition'
    }
    'DownstreamCombat' {
        $from = 'door.downstreamRoom != null && !door.downstreamRoom.UnsealConditionsMet()'
        $to = 'false'
        $expected = 'FAIL: downstream combat condition also holds late event'
    }
    'AuthorityMissing' {
        $from = 'return networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state)'
        $to = 'return !networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state) || true'
        $expected = 'FAIL: unknown authoritative room holds first event'
    }
    'AuthorityEnemies' {
        $from = '&& state.enemies == 0'
        $to = '&& true'
        $expected = 'FAIL: authoritative enemies hold event despite empty native list'
    }
    'AuthorityDownstream' {
        $from = '|| !PressureDoorAuthorityClear(door.downstreamRoom, terminal.value.Sequence)'
        $to = ''
        $expected = 'FAIL: unknown downstream authority holds event'
    }
    'AuthoritySeal' {
        $from = '&& (state.flags & 1) == 0'
        $to = ''
        $expected = 'FAIL: authoritative upstream seal holds zero-enemy event'
    }
    'AuthorityOrder' {
        $from = '&& unchecked((int)(state.sequence - minimumSequence)) >= 0'
        $to = ''
        $expected = 'FAIL: older clear snapshot cannot release event'
    }
    'RefreshMissing' {
        $from = 'terminal.value = value;'
        $to = 'terminal.value = previous;'
        $expected = 'FAIL: pending resend advances barrier without resetting backoff'
    }
    'RefreshOrder' {
        $from = '&& unchecked((int)(value.Sequence - previous.Sequence)) > 0'
        $to = ''
        $expected = 'FAIL: late resend cannot regress barrier'
    }
    'RefreshIdentity' {
        $from = '&& previous.PlateX == value.PlateX && previous.PlateY == value.PlateY'
        $to = ''
        $expected = 'FAIL: newer conflicting identity cannot replace admitted binding'
    }
    'IgnoreHold' {
        $from = 'if (terminal.value.Held) continue;'
        $to = ''
        $expected = 'FAIL: newer native seal revokes pending open even with clear room snapshots'
    }
    'SealObserver' {
        $from = 'if (Instance != null) Instance.ObservePressureDoorSeal(__instance);'
        $to = ''
        $expected = 'FAIL: native main seal publishes immediate revoke'
    }
    'SealSubsidiary' {
        $from = '&& source != door.subsidiaryDoor'
        $to = ''
        $expected = 'FAIL: native subsidiary door seal publishes immediate revoke'
    }
    'SealBlocker' {
        $from = '&& source != door.subsidiaryBlocker'
        $to = ''
        $expected = 'FAIL: native subsidiary blocker seal publishes immediate revoke'
    }
    'SealIdentity' {
        $from = '|| (source != door && source != door.subsidiaryDoor && source != door.subsidiaryBlocker)'
        $to = ''
        $expected = 'FAIL: unrelated seal cannot revoke this binding'
    }
    'SealDuplicate' {
        $from = 'if (terminal.value.Held) continue;'
        $to = 'if (terminal.value.Held && IsClient) continue;'
        $expected = 'FAIL: duplicate native seal does not flood'
    }
}
if ($Mutation -ne 'None') {
    if (-not $text.Contains($from)) { throw 'Mutation target missing' }
    $text = $text.Replace($from, $to)
}
$generated = Join-Path $out (Split-Path -Leaf $source)
[IO.File]::WriteAllText($generated, $text)
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerPressureDoorBindings.cs'),
    (Join-Path $project 'src\EtgMultiplayerPressureDoorWire.cs'),
    $(if ($contactMutation) { Join-Path $project 'src\EtgMultiplayerPressureDoorState.cs' } else { Join-Path $project 'src\EtgMultiplayerPressureDoorContact.cs' }),
    $generated,
    (Join-Path $PSScriptRoot 'PressureDoorBindingTests.cs'),
    (Join-Path $PSScriptRoot 'PressureDoorStateTests.cs'),
    (Join-Path $PSScriptRoot 'PressureDoorContactTests.cs')
)
$inputs = @($source, $protocolSource) + $sources + @($PSCommandPath)
$hashes = @($inputs | Sort-Object -Unique | ForEach-Object {
    [pscustomobject]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash }
})
$exe = Join-Path $out 'PressureDoorStateTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 -define:PRESSURE_STATE_TESTS "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Pressure door fixture compilation failed' }
$log = (& $exe 2>&1 | Out-String)
$code = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
foreach ($input in $hashes) {
    if ((Get-FileHash -LiteralPath $input.path).Hash -ne $input.sha256) { throw 'Test input changed' }
}
if ($Mutation -eq 'None') {
    if ($code -ne 0 -or $log -notmatch 'failures=0') { throw $log }
} elseif ($code -eq 0 -or -not $log.Contains($expected)) {
    throw "Mutation did not fail at expected assertion: $expected`n$log"
}
[pscustomobject]@{
    mutation = $Mutation
    exitCode = $code
    expectedFailure = $expected
    nativeUnityExecution = $false
    hostStateAdapter = $true
    clientRequestAdapter = $false
    inputs = $hashes
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "PASS mutation=$Mutation output=$out"
if ($Mutation -eq 'None') { Write-Host $log }
