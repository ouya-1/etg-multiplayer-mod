param([string]$BeforeSource, [switch]$Mutations)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required'}
$project=Split-Path -Parent $PSScriptRoot
$out=Join-Path $project ('build/boss-boarding-ownership-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs=Join-Path $out 'inputs'
$null=New-Item -ItemType Directory -Path $inputs -Force
$paths=@((Join-Path $project 'src/EtgMultiplayerBossAssembly.cs'),(Join-Path $PSScriptRoot 'BossBoardingOwnershipTests.cs'),$PSCommandPath)
$manifest=@(foreach($path in $paths){
    $snapshot=Join-Path $inputs (Split-Path $path -Leaf)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{source=$path;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
})
function Extract([string]$text) {
    $parts=@('using System; public partial class EtgMultiplayerPlugin {')
    $names=@('ApplyBossBoarding','BossArrivalMatches')
    if($text.Contains('private void TickBossBoardingCommit(')) {
        $names+=@('ReleaseBossBoarding','BossBoardingSlotEligible','TickBossBoardingCommit','CommitBossBoarding',
            'TickBossAssemblies','EvaluateBossAssembly','StartAssembledBossIntro','BuildBossAssemblyPacket',
            'HandleBossAssembly','HandleBossAssemblyAck','ClearBossAssemblies','BossGateDoorSealed')
        foreach($constant in 'BossBoardingTimeout','BossAssemblyPacketSize') {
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
    $gate=[regex]::Match($text,'(?ms)^        private sealed class BossAssembly\s*\{.*?^        \}')
    if(-not $gate.Success){throw 'Missing product BossAssembly'}
    $parts+=$gate.Value,'}'
    return $parts -join "`r`n"
}
$compiler="$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
function Run([string]$name,[string]$text,[string]$failure='') {
    $source=Join-Path $out "$name.cs"
    [IO.File]::WriteAllText($source,$text)
    $exe=Join-Path $out "$name.exe"
    $extra=@()
    if($text.Contains('private void TickBossBoardingCommit(')) {
        $extra=@('-define:BOARDING_DEADLINE',(Join-Path $PSScriptRoot 'BossAssemblySoftlockTests.cs'))
    }
    $compile=@(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $source (Join-Path $inputs 'BossBoardingOwnershipTests.cs') @extra 2>&1)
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
    $manifest += [pscustomobject]@{source=$path;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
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
        @('PhaseZero','!IsCoopDown(slot) && TryCoopPosition(slot, out point)','TryCoopPosition(slot, out point)'),
        @('StaleSequence','unchecked((int)(sequence - gate.sequence)) <= 0','false')
    )
    foreach($case in $cases){
        if(-not $methods.Contains($case[1])){throw "Mutation target absent: $($case[0])"}
        $null=Run $case[0] ($methods.Replace($case[1],$case[2])) 'FAIL:'
        $count++
    }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json')
[ordered]@{status='PASS';mutantsRejected=$count;counterexample=[bool]$BeforeSource;nativeUnityExecution=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
$log
"BOSS-BOARDING $out mutants=$count"
