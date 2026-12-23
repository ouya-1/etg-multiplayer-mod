#requires -Version 7.0
# Actual compiled C#5 destination flag routing and frozen per-owner draw ledger.
# Exercises negotiated sender/receiver production methods and actual envelope bytes at the send boundary.
# Unity renderers are offline doubles; no live game result is asserted.
param([string]$Product=(Join-Path $PSScriptRoot '../../../build/EtgMultiplayerMod.dll'),[string]$GameRoot=(Join-Path ${env:ProgramFiles(x86)} 'Steam/steamapps/common/Enter the Gungeon'))
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path $Product).Path)
$book=$a.GetType('EtgMultiplayer.RemoteTrailBindingBook',$true)
$flags=$a.GetType('EtgMultiplayer.CompatShotShell',$true).GetMethod('ForTrailTarget',[Reflection.BindingFlags]'NonPublic,Static')
$checks=0
function Check($actual,$why){if(!$actual){throw $why};$script:checks++}
function Flags([byte]$f,[bool]$eligible,[bool]$n){$flags.Invoke($null,@($f,$eligible,$n))}
function Call($b,$name,[object[]]$v){$book.GetMethod($name,[Reflection.BindingFlags]'NonPublic,Instance').Invoke($b,$v)}
foreach($eligible in $false,$true){foreach($dst in $false,$true){
 Check ((Flags 0 $eligible $dst) -eq (129*[int]($eligible -and $dst))) "local fallback route $eligible/$dst"
 Check ((Flags 9 $false $dst) -eq 9) 'independent visible retains orientation and bit0'
 Check ((Flags 8 $false $dst) -eq 8) 'hidden art never promoted'
 Check ((Flags 16 $true $dst) -eq 16) 'terminal not promoted'
}}
& {
 $b=[Activator]::CreateInstance($book,$true);$id=[uint32]13;$mesh=[uint32]41;$lease=[uint64]7001
 Check (!(Call $b IsSuppressed @($id))) '77 visible before association'
 [void](Call $b Remember @($mesh,$id,$lease))
 Check (!(Call $b IsSuppressed @($id))) 'incomplete/not drawable leaves fallback'
 Check (!(Call $b Allows @($mesh,$id,[uint64]7002))) 'conflicting source lease blocked'
 Check (!(Call $b Allows @([uint32]42,[uint32]20,$lease))) 'same lease cannot identify a second shot'
 [void](Call $b Remember @([uint32]42,[uint32]20,$lease))
 Check (Call $b Allows @([uint32]42,[uint32]20,[uint64]7002)) 'conflict did not reserve mesh or shot'
 Check (Call $b Allows @($mesh,$id,$lease)) 'original association preserved'
 Check (Call $b SetDrawable @($mesh,$true,$false,[uint32]0)) 'complete mesh'
 Check (Call $b IsSuppressed @($id)) 'known identity suppressed after draw'
 Check (!(Call $b IsSuppressed @([uint32]14))) 'independent body unaffected'
 [void](Call $b SetDrawable @($mesh,$false,$true,[uint32]0));[void](Call $b SetDrawable @($mesh,$true,$false,[uint32]0))
 Check (Call $b IsSuppressed @($id)) 'terminal can never resurrect old fallback'
 $new=[Activator]::CreateInstance($book,$true);Check (!(Call $new IsSuppressed @($id))) 'new owner does not inherit retired slot'
}
# Do not initialize the game plugin outside Unity. Use the real routed receive,
# mesh upload and 77 draw transitions in the repository's isolated engine projection.
Write-Output "Compiled wire/ledger checks=$checks"
$readyField=$a.GetType('EtgMultiplayer.TeamEntryWire',$true).GetField('AssociationTransportReady',[Reflection.BindingFlags]'NonPublic,Static')
$shipped=[bool]$readyField.GetValue($null)
$savedCandidate=$env:ETGM_ASSOC_CANDIDATE_READY
$savedGame=$env:ETGM_ASSOC_GAMEROOT;$savedProduct=$env:ETGM_ASSOC_PRODUCT
try {
 if ($shipped) {$env:ETGM_ASSOC_CANDIDATE_READY=$null;Write-Output 'HANDOFF mode=product-on'}
 else {$env:ETGM_ASSOC_CANDIDATE_READY='1';Write-Output 'HANDOFF mode=candidate-projection; product advertisement remains OFF'}
 $savedP10=$env:ETGM_ASSOC_P10_ONLY
 try {
  $env:ETGM_ASSOC_P10_ONLY='1'
  & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot '../Networking/test_t3_p3_w20_12.ps1')
  if($LASTEXITCODE -ne 0){throw "real 77 relay test exit=$LASTEXITCODE"}
 }finally{$env:ETGM_ASSOC_P10_ONLY=$savedP10}
 $env:ETGM_ASSOC_GAMEROOT=(Resolve-Path $GameRoot).Path
 $env:ETGM_ASSOC_PRODUCT=(Resolve-Path $Product).Path
 & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot '../Networking/test_compat_beam_relay.ps1') -AssocHandoff
 $result=$LASTEXITCODE
} finally {$env:ETGM_ASSOC_CANDIDATE_READY=$savedCandidate;$env:ETGM_ASSOC_GAMEROOT=$savedGame;$env:ETGM_ASSOC_PRODUCT=$savedProduct}
exit $result
