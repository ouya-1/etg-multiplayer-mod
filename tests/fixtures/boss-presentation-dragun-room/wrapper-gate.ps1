# Offline control for the #92 Dragun wrapper's presentation predicate.
# Extracts `Get-DragunRowBlock` + `Test-DragunFieldObserved` from run.ps1 verbatim and drives them
# with synthetic receipts, so a green run cannot come from a predicate that never rejects anything.
param([string]$Out = '')
$ErrorActionPreference = 'Stop'
# PSScriptRoot = tests/fixtures/boss-presentation-dragun-room -> repo is three levels up
$repo = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$wrapper = Join-Path $PSScriptRoot 'run.ps1'
if (-not $Out) { $Out = Join-Path $repo ('build/dragun-wrapper-gate-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$text = [IO.File]::ReadAllText($wrapper)
$begin = $text.IndexOf('function Get-DragunRowBlock($receipt) {')
$end = $text.IndexOf("try {", $begin)
if ($begin -lt 0 -or $end -le $begin) { throw 'WRAPPER-PREDICATE-MARKERS-MISSING' }
$region = $text.Substring($begin, $end - $begin)
if ($region -notmatch 'function Test-DragunFieldObserved') { throw 'WRAPPER-PREDICATE-MISSING' }
Invoke-Expression $region

$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
function New-Receipt([string]$role, [string]$notes2, [string]$status,
    [string]$n1, [string]$n2, [string]$n3, [string]$n4, [string]$n5) {
    return [pscustomobject]@{
        roomEntry = [pscustomobject]@{
            observation = [pscustomobject]@{
                status = $status; notes2 = $notes2
                N1 = $n1; N2 = $n2; N3 = $n3; N4 = $n4; N5 = $n5
            }
        }
    }
}
$statusOk = 'INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)'
$aVerdict = 'role=A required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=29 concrete=29 phaseAbsent=0 inputMissing=0 n5=observed'
$bVerdict = 'role=B required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=17 concrete=17 phaseAbsent=0 inputMissing=0 n5=observed'
$aN1 = 'introSeen=1 startFrame=10 endFrame=40 hostIntroClip=intro hostIntroDummyId=301 hostBodyOffFrames=30'
$aN2 = 'hostBodyClip=idle hostBodyOnFrames=240 crackMax=0.85 charMax=1.00'
$aN3 = 'nearDeathFrames=40 transitionFrames=12 transitionClip=roar transitionDummyId=302 whiteFlashMin=0.01 ambientFirst=0.45 ambientMax=0.92'
$aN4 = 'hostDead=1 deathClip=death deathDummyId=303 crackMax=0.85 deathFadeMin=0.02 deathView=1 bridgeTerminal=1 hpFirst=1200.0 hpLast=0.0'
$aN5 = 'hostRetired=1 ambientRestoredDelta=0.000 samples=90'
$bN1 = 'clientPhases=3 clientIntroSprites=4 clientIntroFrames=24 clientIntroDummyId=401'
$bN2 = 'clientBodyOnFrames=200 clientBodyOffFrames=20 clientCrackMax=0.80'
$bN3 = 'clientTransitionFrames=10 clientTransitionDummyId=402 clientWhiteFlashMin=0.02 clientAmbientMin=0.45 clientAmbientMax=0.90'
$bN4 = 'clientFadeMin=0.02 clientDeathSeen=1'
$bN5 = 'clientRetired=1 clientAmbientRestoredDelta=0.000 clientSamples=90'

$goodA = New-Receipt 'A' $aVerdict $statusOk $aN1 $aN2 $aN3 $aN4 $aN5
$goodB = New-Receipt 'B' $bVerdict $statusOk $bN1 $bN2 $bN3 $bN4 $bN5

# 1) both ends green
Check 'A full window passes' (Test-DragunFieldObserved $goodA 'A') 'host receipt'
Check 'B full window passes' (Test-DragunFieldObserved $goodB 'B') 'peer receipt'
# 2) the old defect: a peer judged against the authority inventory must NOT be required
Check 'B is not judged by the host inventory' (Test-DragunFieldObserved $goodB 'B') 'a perfect peer line still passes'
# 3) role mismatch: a host receipt cannot be passed off as the peer's
Check 'host receipt rejected as B' (-not (Test-DragunFieldObserved $goodA 'B')) 'role token must match'
Check 'peer receipt rejected as A' (-not (Test-DragunFieldObserved $goodB 'A')) 'role token must match'
# 4) status == PASS must not be the predicate (the observer never emits PASS)
Check 'status PASS alone is not a pass' (-not (Test-DragunFieldObserved (New-Receipt 'A' '' 'PASS' $aN1 $aN2 $aN3 $aN4 $aN5) 'A')) 'verdict line required'
# 5) a non-passing verdict is rejected even with intact N lines
$badVerdict = $aVerdict -replace 'verdict=PASS', 'verdict=INCOMPLETE(phase-absent:4)'
Check 'INCOMPLETE verdict rejected' (-not (Test-DragunFieldObserved (New-Receipt 'A' $badVerdict $statusOk $aN1 $aN2 $aN3 $aN4 $aN5) 'A')) 'verdict= must say PASS'
# 6) input-missing anywhere blocks the pass
Check 'input-missing status rejected' (-not (Test-DragunFieldObserved (New-Receipt 'A' $aVerdict 'INCOMPLETE(input-missing)' $aN1 $aN2 $aN3 $aN4 $aN5) 'A')) 'destroyed input must not pass'
Check 'input-missing cell rejected' (-not (Test-DragunFieldObserved (New-Receipt 'B' $bVerdict $statusOk $bN1 ($bN2 -replace 'clientCrackMax=0.80','clientCrackMax=unobserved(input-missing:crack)') $bN3 $bN4 $bN5) 'B')) 'cell-level input-missing'
# 7) phase-absent N1..N4 rejected, N5 phase-absent allowed
Check 'absent N4 rejected' (-not (Test-DragunFieldObserved (New-Receipt 'B' $bVerdict $statusOk $bN1 $bN2 $bN3 'unobserved(phase-absent)' $bN5) 'B')) 'required phase missing'
Check 'absent N5 allowed' (Test-DragunFieldObserved (New-Receipt 'A' ($aVerdict -replace 'n5=observed','n5=phase-absent:5') $statusOk $aN1 $aN2 $aN3 $aN4 'unobserved(phase-absent)') 'A') 'retire is optional'
Check 'missing n5 token rejected' (-not (Test-DragunFieldObserved (New-Receipt 'A' ($aVerdict -replace ' n5=observed','') $statusOk $aN1 $aN2 $aN3 $aN4 $aN5) 'A')) 'n5 state must be readable'
# 8) denominator must match the role
Check 'host denominator on a peer receipt rejected' (-not (Test-DragunFieldObserved (New-Receipt 'B' ($bVerdict -replace 'fields=17','fields=29') $statusOk $bN1 $bN2 $bN3 $bN4 $bN5) 'B')) 'fields= is role scoped'
# 9) no receipt / no observation
Check 'null receipt rejected' (-not (Test-DragunFieldObserved $null 'A')) 'no receipt'
Check 'receipt without observation rejected' (-not (Test-DragunFieldObserved ([pscustomobject]@{ roomEntry = $null }) 'A')) 'no observation block'

$result = [ordered]@{
    schema = 1
    status = $(if ($failed.Count) { 'FAIL' } else { 'PASS' })
    testId = 'boss-presentation-dragun-room'
    checks = $checks.Count
    failures = @($failed)
    nativeExecution = $false
    rows = $checks
}
$json = $result | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText((Join-Path $Out 'wrapper-gate.json'), $json, [Text.UTF8Encoding]::new($false))
"DRAGUN-WRAPPER-GATE-CHECKS checked=$($checks.Count) failed=$($failed.Count) nativeExecution=False"
if ($failed.Count) { "DRAGUN-WRAPPER-GATE-FAILED " + ($failed -join ',') }
"DRAGUN-WRAPPER-GATE-OUT=$Out"
if ($failed.Count) { exit 1 }
exit 0
