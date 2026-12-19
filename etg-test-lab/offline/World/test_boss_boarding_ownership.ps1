param([string]$BeforeSource, [switch]$Mutations)
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required'}
$project=(Join-Path $PSScriptRoot '../../..')
$out=Join-Path $env:TEMP ('boss-boarding-ownership-'+[guid]::NewGuid().ToString('N'))
$inputs=Join-Path $out 'inputs'
$null=New-Item -ItemType Directory -Path $inputs -Force
$paths=@((Resolve-EtgmSrc $project 'EtgMultiplayerBossAssembly.cs'),(Resolve-EtgmSrc $project 'EtgMultiplayerActorPacketWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerLifecycle.cs'),(Resolve-EtgmSrc $project 'EtgMultiplayerRooms.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerNetworkRoomApplyLedgerCore.cs'),
    (Join-Path $PSScriptRoot 'BossBoardingOwnershipTests.cs'),(Join-Path $PSScriptRoot '../../contracts/BossAssemblySoftlockTests.cs'),
    (Join-Path $PSScriptRoot 'H1BossTests.cs'),$PSCommandPath)
$manifest=@(foreach($path in $paths){
    $snapshot=Join-Path $inputs (Split-Path $path -Leaf)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{source=$path;snapshot=$snapshot}
})
. (Join-Path $project 'tools/test_input_index.ps1')
$roomIndex = New-TestInputIndex -SourceFiles @(Get-ChildItem $inputs -Filter 'EtgMultiplayer*.cs' | ForEach-Object FullName)
function Extract([string]$text) {
    $parts=@('using System; using EtgMultiplayer; public partial class EtgMultiplayerPlugin {')
    $names=@('ApplyBossBoarding','BossArrivalMatches')
    if($text.Contains('private void TickBossBoardingCommit(')) {
        if ($text.Contains('WriteBossAssemblyWire(')) {
            $assembly = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
            $parts += $assembly.Members.Members.Members | Where-Object {
                $_.Identifier.ValueText -cin 'BossAssemblyWireBits','WriteBossAssemblyWire','CopyBossAssemblyWire'
            } | ForEach-Object ToString
        }
        $names+=@('ReleaseBossBoarding','BossBoardingSlotEligible','TickBossBoardingCommit','CommitBossBoarding',
            'TickBossAssemblies','EvaluateBossAssembly','StartAssembledBossIntro','BuildBossAssemblyPacket',
            'HandleBossAssembly','HandleBossAssemblyAck','ClearBossAssemblies','BossGateDoorSealed',
            'BossAssemblyHasLivingArrival','IsBossIntroPending','BossAssemblyHolding')
        foreach($constant in 'BossBoardingTimeout','BossAssemblyPacketSize','BossAssemblyPositionGrace') {
            $value=[regex]::Match($text,"(?m)^        private const [^=]+\b$constant = [^;]+;")
            if(-not $value.Success){throw "Missing constant: $constant"}
            $parts+=$value.Value
        }
    }
    foreach($name in $names){
        $matches=[regex]::Matches($text,'(?ms)^        private [^\r\n]*\b'+$name+'\([^\r\n]*\).*?^        \}')
        if($matches.Count -ne 1){throw "Extraction mismatch: $name"}
        $parts+=$matches[0].Value
    }
    if(($parts -join "`r`n") -match '\bheliWalkInPending') {
        foreach($field in 'heliWalkInPendingId','heliWalkInPendingFrames') {
            $value=[regex]::Match($text,"(?m)^        private int $field;")
            if(-not $value.Success){throw "Missing field: $field"}
            $parts+=$value.Value
        }
    }
    $gate=[regex]::Match($text,'(?ms)^        private sealed class BossAssembly\s*\{.*?^        \}')
    if(-not $gate.Success){throw 'Missing product BossAssembly'}
    $parts+=$gate.Value
    if($names -contains 'BossAssemblyHasLivingArrival') {
        $life=Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerLifecycle.cs') -Raw
        foreach($name in 'IsCoopDown','CoopSlotConnected','TryCoopPosition') {
            $match=[regex]::Match($life,'(?ms)^        private [^\r\n]*\b'+$name+'\([^\r\n]*\).*?^        \}')
            if(-not $match.Success){throw "Missing lifecycle member: $name"}
            $parts+=$match.Value
        }
        $parts+=[regex]::Match($life,'(?m)^        private const byte LifeReasonMidRunWait = [^;]+;').Value
        $rooms=Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerRooms.cs') -Raw
        $parts += (Get-TestMember -Index $roomIndex -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.networkRoomLedger').Source
        $parts += 'private sealed class NetworkRoomApplyLedgerCore {'
        foreach ($member in 'F:remoteRoomEntryDepth','P:InRemoteEntry','M:EnterRemoteEntry','M:LeaveRemoteEntry') {
            $kind, $identifier = $member.Split(':')
            $parts += (Get-TestMember -Index $roomIndex -Id "${kind}:EtgMultiplayer.NetworkRoomApplyLedgerCore.$identifier").Source
        }
        $parts += '}'
        $parts+=[regex]::Match($rooms,'(?ms)^        private void ActivateRemoteBossZone\([^\r\n]*\).*?^        \}').Value
    }
    $parts+='}'
    return $parts -join "`r`n"
}
$compiler="$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
function Run([string]$name,[string]$text,[string]$failure='') {
    $source=Join-Path $out "$name.cs"
    [IO.File]::WriteAllText($source,$text)
    $exe=Join-Path $out "$name.exe"
    $extra=@()
    if($text.Contains('private void TickBossBoardingCommit(')) {
        $extra=@('-define:BOARDING_DEADLINE',(Join-Path $inputs 'BossAssemblySoftlockTests.cs'),
            (Join-Path $inputs 'H1BossTests.cs'))
    }
    $compile=@(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $source (Join-Path $inputs 'EtgMultiplayerActorPacketWire.cs') (Join-Path $inputs 'BossBoardingOwnershipTests.cs') @extra 2>&1)
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log")
    if($LASTEXITCODE -ne 0){throw "Compile $name failed: $compile"}
    $log=@(& $exe 2>&1)
    $exit=$LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log")
    if($failure){if($exit -eq 0 -or -not ($log -match [regex]::Escape($failure))){throw "Counterexample not detected $name : $log"}}
    elseif($exit -ne 0){throw "Regression failed: $log"}
    return $log
}
$methods=Extract (Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerBossAssembly.cs') -Raw)
$log=Run 'current' $methods
if($BeforeSource){
    $path=(Resolve-Path -LiteralPath $BeforeSource).Path
    $snapshot=Join-Path $inputs 'BeforeBossAssembly.cs'
    Copy-Item -LiteralPath $path -Destination $snapshot
    $manifest += [pscustomobject]@{source=$path;snapshot=$snapshot}
    $null=Run 'before' (Extract (Get-Content -LiteralPath $snapshot -Raw)) 'completed room cannot release pending room lock'
}
$count=0
if($Mutations){
    $cases=@(
        @('Owner','if (localBossBoardingKey == gate.key)','if (true)'),
        @('Release','ClearInputOverride("etgm-boss-assembly")','ClearInputOverride("wrong")'),
        @('Reset','localBossBoardingKey = 0;','localBossBoardingKey = -1;'),
        @('Token','gate.token == 0 || ',''),
        @('Identity','gate.identities[slot] != participantId','false'),
        @('Membership','(gate.mask & (1 << slot)) == 0','false'),
        @('LocalToken','if (gate.localToken != gate.token)','if (true)'),
        @('NoDeadline','Time.unscaledTime >= gate.boardingDeadline','false'),
        @('Recovery','!peer.recoveryRequired && !peer.hostResumeRequired','true'),
        @('LateRelease','if (gate.phase == 2) ReleaseBossBoarding(gate);','if (gate.phase == 2 && !localDowned) ReleaseBossBoarding(gate);'),
        @('PhaseZero','!CoopSlotConnected(slot) || IsCoopDown(slot)','!CoopSlotConnected(slot)',
            'H1 BUG19 downed peer is outside gather denominator'),
        @('MidRunWait','life.deaths > 0 || life.reason == LifeReasonMidRunWait','life.deaths > 0',
            'H1 BUG19 zero-death midrun wait cannot block gathering'),
        @('NoPositionGrace','now + BossAssemblyPositionGrace','now',
            'H1 BUG19 missing living position gets grace'),
        @('NoPositionExpiry','if (now >= deadline) continue;','',
            'H1 BUG19 missing living peer expires only after full grace'),
        @('NoPositionReset','if (hasPosition) gate.SetPositionDeadline(slot, 0f);','if (hasPosition) {}',
            'H1 BUG19 a fresh loss receives a fresh grace deadline'),
        @('HostOnlyIntro','if (gate.phase == 1 ? !BossBoardingSlotEligible(gate, slot) : IsCoopDown(slot)) continue;',
            'if (slot != 0 || !BossBoardingSlotEligible(gate, slot)) continue;',
            'H1 BUG21 living remote launches intro without host in room'),
        @('TerminalRosterOnly','if (gate.phase == 1 ? !BossBoardingSlotEligible(gate, slot) : IsCoopDown(slot)) continue;',
            'if (!BossBoardingSlotEligible(gate, slot)) continue;',
            'H1 BUG21 fresh remote outside original mask resumes'),
        @('MissingPrimary','!gm.IsPaused && gm.PrimaryPlayer != null && BossAssemblyHasLivingArrival(gate)',
            '!gm.IsPaused && BossAssemblyHasLivingArrival(gate)', 'FAIL: null primary intro player'),
        @('WalkIn','zoneIntro.SkipWalkIn();','', 'H1 BUG21 Generic intro skips WalkIn'),
        @('RemotePending','|| IsBossIntroPending(room)','', 'H1 BUG21 pending intro prevents remote trigger pollution'),
        @('StaleSequence','unchecked((int)(sequence - gate.sequence)) <= 0','false')
    )
    foreach($case in $cases){
        if(-not $methods.Contains($case[1])){throw "Mutation target absent: $($case[0])"}
        $failure=if($case.Count -gt 3){$case[3]}else{'FAIL:'}
        $mutationLog=Run $case[0] ($methods.Replace($case[1],$case[2])) $failure
        "MUTATION-REJECTED $($case[0]): $mutationLog"
        $count++
    }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json')
[ordered]@{status='PASS';mutantsRejected=$count;counterexample=[bool]$BeforeSource;nativeUnityExecution=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
$log
"BOSS-BOARDING $out mutants=$count"
