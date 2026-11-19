param([switch]$Mutations, [switch]$ExpectScopeRegression, [switch]$ExpectInventoryRegression)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\crest-state-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$files = @('src/EtgMultiplayerCrestState.cs','src/EtgMultiplayerCrestWire.cs','src/EtgMultiplayerEnvironment.cs',
    'src/EtgMultiplayerCrestConversation.cs','src/EtgMultiplayerVitals.cs',
    'src/EtgMultiplayerProtocol.cs','tests/CrestStateTests.cs','tests/test_crest_state.ps1')
$manifest = foreach ($relative in $files) {
    $dest = Join-Path $inputs ([IO.Path]::GetFileName($relative))
    Copy-Item -LiteralPath (Join-Path $project $relative) -Destination $dest
    [ordered]@{path=$relative; sha256=(Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash}
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCrestState.cs'))
$wire = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCrestWire.cs'))
$envSource = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnvironment.cs'))
$protocol = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'Missing protocol revision' }
$fixture = [IO.File]::ReadAllText((Join-Path $inputs 'CrestStateTests.cs')).Replace('/*REVISION*/101',$revision)
$regionStart = $envSource.IndexOf('        private void HandleEnvironmentAck(byte[] packet)')
$regionEnd = $envSource.IndexOf('        private void ClearPendingEnvironmentRequestsForObject', $regionStart)
if ($regionStart -lt 0 -or $regionEnd -le $regionStart) { throw 'Missing environment ACK member' }
$fixture = $fixture.Replace('/*ENVIRONMENT_ACK*/', $envSource.Substring($regionStart, $regionEnd - $regionStart))
$regionStart = $envSource.IndexOf('        private void TickEnvironmentRequests(byte onlyKind = 0)')
$regionEnd = $envSource.IndexOf('        public static void MajorDamagePostfix', $regionStart)
if ($regionStart -lt 0 -or $regionEnd -le $regionStart) { throw 'Missing environment request tick' }
$fixture = $fixture.Replace('/*ENVIRONMENT_TICK*/', $envSource.Substring($regionStart, $regionEnd - $regionStart))
$conversation = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCrestConversation.cs'))
$helper = [regex]::Match($conversation, '(?s)        private static bool CrestConversationOfferingCurrent\(.*?\n        \}')
if (!$helper.Success) { throw 'Missing exact conversation offering predicate' }
$fixture = $fixture.Replace('/*CONVERSATION_OFFERING*/', $helper.Value)
foreach ($contract in @('InstallCrestStateHooks(harmony);','TickCrestDoorStates(dt);','ClearCrestDoorStates();','HandleCrestDoorState(packet);')) {
    if (-not $envSource.Contains($contract)) { throw "Missing environment integration: $contract" }
}
$cases = @(@{name='baseline'; from=''; to=''; expected=$(if ($ExpectScopeRegression) { 'FAIL: stale open cannot publish after epoch' } elseif ($ExpectInventoryRegression) { 'FAIL: delayed replay cannot consume replacement crest' } else { '' })})
if ($Mutations) {
    $cases += @(
        @{name='Start'; from='while (native.MoveNext()) yield return native.Current;'; to='yield return native.Current;'; expected='FAIL: start completion registers once'},
        @{name='Completion'; from='if (native.MoveNext()) return true;'; to='if (native.MoveNext()) { binding.completed = true; return true; }'; expected='FAIL: early open bit is not completion'},
        @{name='Duplicate'; from='binding.started || binding.failed'; to='binding.failed'; expected='FAIL: native duplicate never consumes twice'},
        @{name='CurrentFault'; from='binding.completed = !binding.failed &&'; to='binding.completed ='; expected='FAIL: current failure cannot commit'},
        @{name='Cancelled'; from='if (admitted && !ended) binding.failed = true;'; to=''; expected='FAIL: cancelled open never completes'},
        @{name='NativeFinished'; from='binding.door.SarcoRigidbody.Velocity == Vector2.zero'; to='true'; expected='FAIL: moving sarcophagus cannot complete'},
        @{name='Queued'; from='|| binding.queued'; to=''; expected='FAIL: queued replay not scheduled twice'},
        @{name='World'; from='GameManager.Instance.Dungeon == binding.dungeon'; to='true'; expected='FAIL: old binding cannot replay in new dungeon'},
        @{name='Budget'; from='Math.Min(8, crestDoorTerminals.Count)'; to='crestDoorTerminals.Count'; expected='FAIL: per tick replay bound'},
        @{name='Sequence'; from='unchecked((int)(next.Sequence - previous.Sequence)) > 0'; to='next.Sequence != previous.Sequence'; expected='FAIL: old and duplicate sequence rejected'},
        @{name='Reserved'; from='for (int i = 27; i < Size; i++) if (packet[i] != 0) return false;'; to=''; expected='FAIL: invalid wire field 27'},
        @{name='Pacing'; from='crestDoorClock < crestDoorPublishAt'; to='false'; expected='FAIL: host publication paced'},
        @{name='Epoch'; from='owner.sessionEpoch == epoch'; to='true'; expected='FAIL: stale open cannot publish after epoch'},
        @{name='Floor'; from='(owner.IsClient ? owner.myFloor : owner.hostFloorCounter) == floor'; to='true'; expected='FAIL: stale open cannot publish after floor'},
        @{name='Reset'; from='owner.crestDoorResetSerial == resetSerial'; to='true'; expected='FAIL: stale open cannot publish after reset'},
        @{name='Session'; from='owner.sessionStarted && owner.sessionEpoch'; to='owner.sessionEpoch'; expected='FAIL: stale open cannot publish after offline'},
        @{name='InventoryScope'; from='crestDoorOfferingScope = offering;'; to='crestDoorOfferingScope = null;'; expected='FAIL: delayed replay cannot consume replacement crest'},
        @{name='InventoryIdentity'; from='ReferenceEquals(offering.item, target)'; to='true'; expected='FAIL: delayed replay cannot consume replacement crest'},
        @{name='InventoryPlayer'; from='ReferenceEquals(offering.player, __instance)'; to='true'; expected='FAIL: captured crest cannot be consumed from a replacement player'},
        @{name='InventoryOnce'; from='!offering.consumed &&'; to=''; expected='FAIL: captured inventory permission is single use'},
        @{name='InventoryRestore'; from='finally { crestDoorOfferingScope = previous; }'; to='finally { }'; expected='FAIL: replay protection does not affect later ordinary removal'},
        @{name='InventoryNested'; from='finally { crestDoorOfferingScope = previous; }'; to='finally { crestDoorOfferingScope = null; }'; expected='FAIL: nested replay restores previous inventory scope'},
        @{name='InventoryRecapture'; from='if (CrestDoorWire.Supersedes(terminal.value, value)) terminal.value = value;'; to='if (CrestDoorWire.Supersedes(terminal.value, value)) { terminal.value = value; terminal.offering = CaptureCrestDoorOffering(); }'; expected='FAIL: duplicate and newer terminal preserve first admitted inventory False'},
        @{name='ConfirmedScope'; from='observer.RequireOffering(offering, required);'; to=''; expected='FAIL: replacement after scheduling cannot open or pay False'},
        @{name='ConfirmedDeferred'; from='if (requiredOffering != null && !CrestConversationOfferingCurrent('; to='if (false && !CrestConversationOfferingCurrent('; expected='FAIL: replacement after scheduling cannot open or pay False'},
        @{name='ConfirmedPlayer'; from='GameManager.Instance.PrimaryPlayer == player'; to='true'; expected='FAIL: replacement primary player cannot inherit confirmation False'},
        @{name='ConfirmedIdentity'; from='candidate.PickupObjectId == item.PickupObjectId), item);'; to='candidate.PickupObjectId == item.PickupObjectId), player.passiveItems[0]);'; expected='FAIL: replacement after scheduling cannot open or pay False'},
        @{name='ConfirmedFlag'; from='&& player.healthHaver.HasCrest && player.passiveItems != null'; to='&& player.passiveItems != null'; expected='FAIL: confirmation requires current crest flag False'},
        @{name='ConfirmedDispose'; from='catch { observer.Dispose(); throw; }'; to='catch { throw; }'; expected='FAIL: scheduling failure disposes without consuming or poisoning False'},
        @{name='RequestClaim'; from='binding.queued || binding.requestPending
                || !CrestConversationOfferingCurrent'; to='binding.queued
                || !CrestConversationOfferingCurrent'; expected='FAIL: a claimed door is not requested twice'},
        @{name='RequestExactCapture'; from='offering = new List<CrestDoorOffering> { binding.requestedOffering };'; to='offering = null;'; expected='FAIL: pending request replays without consuming a replacement crest'},
        @{name='RequestRetryRelease'; from='if (!binding.requestPending || binding.requestTxn != txn
                    || EnvironmentId(CrestDoorWire.EnvironmentKind, binding.door) != id) continue;
                binding.requestPending = false;'; to=''; expected='FAIL: failed request releases the door for a fresh transaction'},
        @{name='RequestHolder'; from='|| !ReportedCrestHolder(slot)'; to=''; expected='FAIL: host rejects a request when the reported inventory lacks a crest'}
    )
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$results = foreach ($case in $cases) {
    $cs = $source; $ws = $wire; $fs = $fixture
    if ($case.from) {
        if ($cs.Contains($case.from)) { $cs = $cs.Replace($case.from,$case.to) }
        elseif ($ws.Contains($case.from)) { $ws = $ws.Replace($case.from,$case.to) }
        elseif ($fs.Contains($case.from)) { $fs = $fs.Replace($case.from,$case.to) }
        else { throw "Mutation anchor missing: $($case.name)" }
    }
    $dir = Join-Path $out $case.name
    $null = New-Item -ItemType Directory -Path $dir
    [IO.File]::WriteAllText((Join-Path $dir 'State.cs'),$cs)
    [IO.File]::WriteAllText((Join-Path $dir 'Wire.cs'),$ws)
    [IO.File]::WriteAllText((Join-Path $dir 'Tests.cs'),$fs)
    $exe = Join-Path $dir 'test.exe'
    $compile = & $csc /nologo /utf8output /langversion:5 "/out:$exe" (Join-Path $dir 'State.cs') (Join-Path $dir 'Wire.cs') (Join-Path $dir 'Tests.cs') 2>&1
    $compile | Set-Content -LiteralPath (Join-Path $dir 'compile.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw "Compile failed: $dir" }
    $lines = & $exe 2>&1
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $dir 'result.log') -Encoding utf8
    $pass = if ($case.expected) { $exit -ne 0 -and ($lines -join "`n").Contains($case.expected) } else { $exit -eq 0 }
    if (-not $pass) { $lines | Write-Output; throw "Crest test failed: $dir expected=$($case.expected)" }
    if (-not $case.expected) { $lines | Write-Host }
    [ordered]@{name=$case.name; passed=$pass; exitCode=$exit; expected=$case.expected}
}
[ordered]@{passed=$true; nativeUnityExecution=$false; revision=[int]$revision; results=@($results)} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PASS crest-state mutations=$($cases.Count-1) evidence=$out"
