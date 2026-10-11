param([string]$SourceDirectory = '',[string]$Label='current')
$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required.'}
if($Label -notmatch '^[A-Za-z0-9-]+$'){throw 'Simple evidence label required.'}
$project=Split-Path -Parent $PSScriptRoot
if(-not $SourceDirectory){$SourceDirectory=Join-Path $project 'src'}
$SourceDirectory=(Resolve-Path -LiteralPath $SourceDirectory).Path
$out=Join-Path $project ('build/npc-transaction-identity-'+$Label+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null=New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$inputs=[System.Collections.Generic.List[object]]::new()
foreach($name in @('EtgMultiplayerNpcTradeAdmission.cs','EtgMultiplayerNpcTradeNetwork.cs','NpcTradeLedger.cs','EtgMultiplayerIdentity.cs','EtgMultiplayerProtocol.cs')){
    $path=Join-Path $SourceDirectory $name
    if(-not(Test-Path -LiteralPath $path)){
        if($name -notin @('EtgMultiplayerIdentity.cs','EtgMultiplayerProtocol.cs')){throw "MISSING_NPC_SOURCE: $path"}
        $path=Join-Path $project ('src/'+$name)
    }
    $copy=Join-Path $out ('inputs/'+$name);Copy-Item -LiteralPath $path -Destination $copy
    $inputs.Add([pscustomobject]@{kind='product-source';path=$path;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash})
}
foreach($name in @('NpcTransactionServiceIdentityTests.cs','test_npc_transaction_service_identity.ps1')){
    $path=Join-Path $PSScriptRoot $name;$copy=Join-Path $out ('inputs/'+$name);Copy-Item -LiteralPath $path -Destination $copy
    $inputs.Add([pscustomobject]@{kind='fixture-or-runner';path=$path;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash})
}
# Read-only semantic references establish that native interaction uses GameActor.CenterPosition
# and the network's advertised hitboxOffset is native hitbox center minus player transform position.
foreach($relative in @('src/EtgMultiplayerVitals.cs','decompiled/GameActor.cs','decompiled/PlayerController.cs')){
    $path=Join-Path $project $relative
    $inputs.Add([pscustomobject]@{kind='read-only-semantic-reference';path=$path;snapshot=$null;sha256=(Get-FileHash -LiteralPath $path).Hash})
}
function Member([string]$name,[string]$signature){
    $text=Get-Content -LiteralPath (Join-Path $out ('inputs/'+$name)) -Raw
    $start=$text.IndexOf($signature,[StringComparison]::Ordinal)
    if($start -lt 0 -or $text.IndexOf($signature,$start+1,[StringComparison]::Ordinal) -ge 0){throw "MEMBER_NOT_UNIQUE: $signature"}
    $brace=$text.IndexOf('{',$start);$depth=1
    for($end=$brace+1;$end -lt $text.Length -and $depth -gt 0;$end++){
        if($text[$end] -eq '{'){$depth++};if($text[$end] -eq '}'){$depth--}
    }
    if($depth -ne 0){throw "UNBALANCED_MEMBER: $signature"}
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'+$text.Substring($start,$end-$start)
}
$revisions=[regex]::Matches((Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerProtocol.cs') -Raw),'public\s+const\s+byte\s+Revision\s*=\s*(\d+)\s*;')
if($revisions.Count -ne 1){throw 'SOURCE_PROTOCOL_REVISION_NOT_UNIQUE'}
$sourceProtocol=[int]$revisions[0].Groups[1].Value
$members=[ordered]@{
    'EtgMultiplayerNpcTradeAdmission.cs'=@('private Guid NpcServiceIdentity(','private Component ResolveNpcService(')
    'EtgMultiplayerNpcTradeNetwork.cs'=@('private bool NpcRemoteInReach(','private bool ValidateNpcReservationNative(','private static float NpcServiceDistance(')
    'EtgMultiplayerIdentity.cs'=@('internal static Guid DeriveGuid(')
}
$adapter='using System;using System.Text;using System.Globalization;using UnityEngine;using Dungeonator;namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {'
foreach($file in $members.Keys){foreach($signature in $members[$file]){$adapter+=Member $file $signature}}
$adapter+='}}'
$adapterPath=Join-Path $out 'production-members.cs';$adapter | Set-Content -LiteralPath $adapterPath -Encoding utf8NoBOM
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$inputs.Add([pscustomobject]@{kind='compiler';path=$csc;snapshot=$null;sha256=(Get-FileHash -LiteralPath $csc).Hash})
$inputs.ToArray() | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8NoBOM
$exe=Join-Path $out 'identity-tests.exe';$compileExit=-1;$runExit=-1
$args=@('-nologo','-utf8output','-langversion:5','-optimize+','-target:exe',('-out:'+$exe),
    (Join-Path $out 'inputs/NpcTradeLedger.cs'),(Join-Path $out 'inputs/NpcTransactionServiceIdentityTests.cs'),$adapterPath)
[pscustomobject]@{command=$csc;arguments=$args}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $out 'compile-command.json') -Encoding utf8NoBOM
try{
    & $csc @args *> (Join-Path $out 'compile.log');$compileExit=$LASTEXITCODE
    if($compileExit -ne 0){throw "FIXTURE_COMPILE_FAILED (not behavioral evidence): $out/compile.log"}
    & $exe *> (Join-Path $out 'run.log');$runExit=$LASTEXITCODE
}finally{
    [pscustomobject]@{status=$(if($compileExit -eq 0 -and $runExit -eq 0){'PASS'}else{'FAIL'});
        compileExit=$compileExit;runExit=$runExit;executable=$exe;arguments=@();protocol=$sourceProtocol;sharedProtocolExecuted=$false;
        nativeUnityExecution=$false;fixtureGeometry=$true;fixtureEquipmentCodec=$true;sourceMembers=$members;
        semanticLinks=@('src/EtgMultiplayerVitals.cs:263-264 advertises hitbox.UnitCenter - player.transform.position',
            'decompiled/GameActor.cs:148-160 CenterPosition is HitboxPixelCollider.UnitCenter',
            'decompiled/PlayerController.cs:8296,8319 native nearest interaction takes CenterPosition');
        executableSha256=$(if(Test-Path -LiteralPath $exe){(Get-FileHash -LiteralPath $exe).Hash}else{$null});
        logSha256=$(if(Test-Path -LiteralPath (Join-Path $out 'run.log')){(Get-FileHash -LiteralPath (Join-Path $out 'run.log')).Hash}else{$null});
        inputs=$inputs.ToArray()} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TRANSACTION_IDENTITY compile=$compileExit run=$runExit path=$out/result.json"
}
if($compileExit -ne 0 -or $runExit -ne 0){exit 1}
