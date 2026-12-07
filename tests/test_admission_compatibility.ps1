param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory,
    [ValidateSet('none','hello-compatibility','assignment-compatibility','ignore-offer','ignore-catalog-layout')][string]$NegativeControl='none'
)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'POWERSHELL_7_REQUIRED'}
$root=(Resolve-Path -LiteralPath $SourceRoot).Path
$output=[IO.Path]::GetFullPath($Out).TrimEnd('\')
$temp=[IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if(-not [IO.Path]::IsPathFullyQualified($Out) -or [IO.Path]::GetDirectoryName($output) -ine $temp -or (Test-Path -LiteralPath $output)){throw 'FRESH_TEMP_CHILD_REQUIRED'}
for($a=$output;$a;$a=Split-Path -Parent $a){if((Test-Path -LiteralPath $a) -and ((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'REPARSE_ANCESTOR'}}
$null=New-Item -ItemType Directory -Path $output
$owner=(Get-Acl -LiteralPath $output).Owner
$generated=Join-Path $output 'ProductMembers.cs'
$exe=Join-Path $output 'AdmissionCompatibilityTests.exe'
$result=[ordered]@{candidate=$root;negativeControl=$NegativeControl;members=@();compileExit=$null;testExit=$null;checks=0;failures=@();status='blocked';error=$null;cleanup='pending';native=$false;limits=@('Candidate TickParticipantHello, LocalContentFingerprint, discovery/map/shadow policy, host admission, binding allocation and the client source/assignment branches are product code.','Native tables and per-install registration stores, transport, clocks and unrelated game effects are offline boundaries. No Unity, network or deployment.','The 380, short/extended 383 and unrelated short 384 peers use historical sources; each 383/384 peer uses its own manifest, Hello, admission, assignment and receipt reader.')}
try{
    if(-not $ParserDirectory){$ParserDirectory=$PSHOME}
    Add-Type -Path (Join-Path $ParserDirectory 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $ParserDirectory 'Microsoft.CodeAnalysis.CSharp.dll')
    function Member([string]$source,[string]$kind,[string]$name){
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        $found=@($tree.GetRoot().DescendantNodes()|Where-Object{$_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name})
        if($found.Count -ne 1){throw ('MEMBER_NOT_UNIQUE_'+$name)}
        return $found[0]
    }
    $identity=[IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerIdentity.cs'))
    $mod=[IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs'))
    $descriptor=[IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProjectileDescriptor.cs'))
    $team=[IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerTeamEntryWire.cs'))
    $session=[IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerSession.cs'))
    function Old([string]$file,[string]$revision='1cc2c899fe800574e3e8cfbb1cb5f8d77ef311a5'){$lines=@(& git -C $root show ($revision+':src/'+$file));if($LASTEXITCODE -ne 0){throw 'LEGACY_READ_FAILED'};return $lines -join "`n"}
    $oldMod=Old 'EtgMultiplayerMod.cs'
    $oldDescriptor=Old 'EtgMultiplayerProjectileDescriptor.cs'
    $oldTeam=Old 'EtgMultiplayerTeamEntryWire.cs'
    $preCapability='b026502d832a489ba25dd805fcff64d0c1e5c4f3'
    $rawIdentity=Old 'EtgMultiplayerIdentity.cs' $preCapability
    $rawSession=Old 'EtgMultiplayerSession.cs' $preCapability
    $rawTeam=(Old 'EtgMultiplayerTeamEntryWire.cs' $preCapability).Replace('class TeamEntryWire','class Raw380TeamEntryWire')
    $rawMod=Old 'EtgMultiplayerMod.cs' $preCapability
    $rawProtocol=Member (Old 'EtgMultiplayerProtocol.cs' $preCapability) 'ClassDeclarationSyntax' 'WireProtocol'
    $rawFields=@($rawProtocol.Members | Where-Object { $_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -cin @('Revision','CompatibilityRevision') } | ForEach-Object { $_.ToString() })
    if($rawFields.Count -ne 2){throw 'RAW380_PROTOCOL_FIELDS'}
    $rawDescriptor=Member (Old 'EtgMultiplayerProjectileDescriptor.cs' $preCapability) 'ClassDeclarationSyntax' 'ContentManifest'
    function Raw380([string]$text){
        $text.Replace('WireProtocol.','Raw380Protocol.').Replace('ProtocolRevision','Raw380Protocol.Revision').Replace('ContentManifest.','Raw380ContentManifest.').Replace('TeamEntryWire.','Raw380TeamEntryWire.').Replace('WritePacketHeader(','Write380Header(').Replace('BuildPacket(','Build380Packet(')
    }
    $rawTeam=Raw380 $rawTeam
    function HelloWriter([string]$source,[string]$name){
        $hello=(Member $source 'MethodDeclarationSyntax' 'TickParticipantHello').Body.ToString()
        $start=$hello.IndexOf('byte[] packet = new byte[ContentManifest.HelloSize')
        $end=$hello.IndexOf('SendTo(packet, manualPeer);',$start)
        if($start -lt 0 -or $end -lt 0){throw 'HELLO_CONSTRUCTION_SHAPE'}
        return 'private void '+$name+'(){uint content = LocalContentFingerprint();'+$hello.Substring($start,$end-$start+'SendTo(packet, manualPeer);'.Length)+'}'
    }
    function InstallBoundary([string]$body){
        # Route just process-scoped inputs/registries to the active fixture endpoint. Never rewrite ID/manifest decisions.
        $body.Replace('EnemyDatabase.Instance','this.enemyDb').Replace('PickupObjectDatabase.Instance','this.pickupDb').Replace('CompatApi.Pickups','registrations').Replace('CompatApi.ShadowSafeGunIds','shadowDeclarations').Replace('CompatApi.InstalledPickups','installedPickups')
    }
    function AssignmentReader([string]$source,[string]$name,[string]$wire){
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        $hp=@($tree.GetRoot().DescendantNodes()|Where-Object{$_.GetType().Name -ceq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -cin @('HandlePacket','HandlePacketRange') -and $_.Body -and @($_.Body.Statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq 'IsClient' }).Count -eq 1})
        if($hp.Count -ne 1){throw 'MEMBER_NOT_UNIQUE_HandlePacket'}
        $client=$hp[0].Body.Statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq 'IsClient' }
        $wireGate = @($client.Statement.Statements | Where-Object { $_.Condition -and $_.Condition.ToString().StartsWith('type == MsgSlotAssign && (LocalContentFingerprint()') })
        if ($name -ceq 'ReceiveAssignment' -and $wireGate.Count -ne 1) {throw 'MISSING_CATALOG_RECEIPT_GATE'}
        $steps=@($client.Statement.Statements | Where-Object {
            ($_.Condition -and ($_.Condition.ToString().StartsWith('type == MsgSlotAssign && (LocalContentFingerprint()') -or $_.Condition.ToString() -cin @('!manualPeer.Equals(from)','!peers.TryGetValue(from, out connection)','type == MsgSlotAssign'))) -or $_.ToString() -ceq 'Peer connection;'
        })
        if($steps.Count -ne 4+$wireGate.Count){throw 'CLIENT_ASSIGNMENT_BOUNDARY_SHAPE'}
        return 'private void '+$name+'(byte[] data, PeerHandle from){if(!'+$wire+'.Valid(data, ProtocolRevision))return; byte type=data[4];'+(($steps | ForEach-Object { $_.ToString() }) -join "`n")+'}'
    }
    $hostHello=(Member $identity 'MethodDeclarationSyntax' 'HandleParticipantHello').ToString()
    if($NegativeControl -eq 'hello-compatibility'){
        $needle='\|\| BitConverter\.ToInt32\(packet, ContentManifest\.HelloCompatibilityOffset\)\s*!= WireProtocol\.CompatibilityRevision'
        if(([regex]::Matches($hostHello,$needle)).Count -ne 1){throw 'HOST_CONTROL_SHAPE'}
        $hostHello=[regex]::Replace($hostHello,$needle,'')
    }
    if($NegativeControl -eq 'ignore-offer'){
        $needle='(packet[7] & 1) != 0'
        if(!$hostHello.Contains($needle)){throw 'HOST_SELECTION_CONTROL_SHAPE'}
        $hostHello=$hostHello.Replace($needle,'true')
    }
    if($NegativeControl -eq 'assignment-compatibility'){
        $needle='&& System.BitConverter.ToInt32(packet, CompatibilityOffset) == WireProtocol.CompatibilityRevision'
        if(([regex]::Matches($team,[regex]::Escape($needle))).Count -ne 1){throw 'ASSIGNMENT_CONTROL_SHAPE'}
        $team=$team.Replace($needle,'')
    }
    function Ingress([string]$source,[string]$name,[bool]$old){
        $node=Member $source 'MethodDeclarationSyntax' 'IsCompletePacket'
        $section=@($node.DescendantNodes()|Where-Object{$_.GetType().Name -ceq 'SwitchSectionSyntax' -and @($_.Labels|Where-Object{$_.ToString() -ceq 'case MsgHello:'}).Count -eq 1})
        if($section.Count -ne 1){throw 'HELLO_INGRESS_SHAPE'}
        $body=($section[0].Statements|ForEach-Object{$_.ToFullString()}) -join "`n"
        if($old){$body=$body.Replace('ContentManifest.','LegacyContentManifest.')}
        return 'private static bool '+$name+'(byte[] data){if(data==null || data.Length<8 || BitConverter.ToUInt32(data,0)!=Magic)return false;'+$body+'}'
    }
    $rawHost=(Member $rawIdentity 'MethodDeclarationSyntax' 'HandleParticipantHello').ToString().Replace('HandleParticipantHello(', 'Handle380Hello(').Replace('BuildSlotAssignment(', 'Build380Assignment(')
    $rawAssignment=(Member $rawIdentity 'MethodDeclarationSyntax' 'BuildSlotAssignment').ToString().Replace('BuildSlotAssignment(', 'Build380Assignment(')
    $parts=@((Member $identity 'MethodDeclarationSyntax' 'TickParticipantHello').ToString(),(Raw380 (HelloWriter $rawIdentity 'Build380Hello')),
        (InstallBoundary (Member $identity 'MethodDeclarationSyntax' 'LocalContentFingerprint').ToString()),
        (Member $identity 'MethodDeclarationSyntax' 'AcceptWireSession').ToString(),(Member $identity 'MethodDeclarationSyntax' 'BindPeerOrigin').ToString(),
        $hostHello,(Raw380 $rawHost),
        (Member $identity 'MethodDeclarationSyntax' 'BuildSlotAssignment').ToString(),(Raw380 $rawAssignment),
        (Member $identity 'MethodDeclarationSyntax' 'ReadParticipantId').ToString(),(Member $identity 'MethodDeclarationSyntax' 'ParticipantSlotReserved').ToString(),
        (Member $mod 'MethodDeclarationSyntax' 'NextFreeSlot').ToString(),
        (AssignmentReader $session 'ReceiveAssignment' 'TeamEntryWire'),(Raw380 (AssignmentReader $rawSession 'Receive380Assignment' 'TeamEntryWire')),
        (Member $mod 'MethodDeclarationSyntax' 'BuildPacket').ToString(),(Member $mod 'MethodDeclarationSyntax' 'WritePacketHeader').ToString(),
        (Raw380 (Member $rawMod 'MethodDeclarationSyntax' 'BuildPacket').ToString()),(Raw380 (Member $rawMod 'MethodDeclarationSyntax' 'WritePacketHeader').ToString()),
        (Ingress $mod 'HelloIngress' $false),(Ingress $oldMod 'LegacyHelloIngress' $true),(Raw380 (Ingress $rawMod 'Raw380HelloIngress' $false)),
        'private static bool LegacyAssignmentValid(byte[] data,byte revision){return LegacyTeamEntryWire.Valid(data,revision);}')
    # Execute historical envelopes with their own constants and fingerprint algorithm. Sharing current
    # ContentManifest or TeamEntryWire here can turn the other 384 into the candidate by accident.
    $historyTypes=@()
    foreach($version in @(@('73f585e08a5126cb34cc797681f24ee2757ce2af','Pre383'),@('fcfd6d6c','Fork384'),@('e1dee0ab','Pr09'))){
        $rev,$tag=$version
        $hid=Old 'EtgMultiplayerIdentity.cs' $rev; $hmod=Old 'EtgMultiplayerMod.cs' $rev
        $hsess=Old 'EtgMultiplayerSession.cs' $rev; $hteam=Old 'EtgMultiplayerTeamEntryWire.cs' $rev
        $manifest=(Member (Old 'EtgMultiplayerProjectileDescriptor.cs' $rev) 'ClassDeclarationSyntax' 'ContentManifest').ToString()
        $protocol=Member (Old 'EtgMultiplayerProtocol.cs' $rev) 'ClassDeclarationSyntax' 'WireProtocol'
        $fields=$protocol.Members | Where-Object { $_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -cin @('Revision','CompatibilityRevision') } | ForEach-Object { $_.ToString() }
        $historyTypes+='public static class '+$tag+'Protocol {'+($fields -join "`n")+'}'+$manifest.Replace('class ContentManifest',('class '+$tag+'Manifest'))
        $historyTypes+=(Member $hteam 'ClassDeclarationSyntax' 'TeamEntryWire').ToString().Replace('class TeamEntryWire',('class '+$tag+'Team')).Replace('WireProtocol.CompatibilityRevision',($tag+'Protocol.CompatibilityRevision'))
        $hist=@((Member $hid 'MethodDeclarationSyntax' 'TickParticipantHello').ToString(),(Member $hid 'MethodDeclarationSyntax' 'HandleParticipantHello').ToString(),
            (Member $hid 'MethodDeclarationSyntax' 'BuildSlotAssignment').ToString(),(InstallBoundary (Member $hid 'MethodDeclarationSyntax' 'LocalContentFingerprint').ToString()),
            (AssignmentReader $hsess ('Receive'+$tag) 'TeamEntryWire'),(Ingress $hmod ($tag+'Ingress') $false)) -join "`n"
        # The PR09 extended peer also needs its own C383 catalog, shadow policy and raw gun-ID map.
        if($tag -eq 'Pr09'){
            $historyTypes+=(Member (Old 'EtgMultiplayerCompatCatalogHello.cs' $rev) 'ClassDeclarationSyntax' 'CompatCatalogHello').ToString().Replace('CompatCatalogHello','Pr09Hello')
            foreach($file in 'EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatShadowGuns.cs') {
                $historyTypes+=(Member (Old $file $rev) 'ClassDeclarationSyntax' 'CompatPickupWireMap').ToString().Replace('CompatPickupWireMap','Pr09Map').Replace('CompatCatalogHello','Pr09Hello')
            }
            $parts+='private Pr09Map pr09Map;'
            $hist=$hist.Replace('CompatPickupWireMap','Pr09Map').Replace('pickupWireMap','pr09Map').Replace('CompatCatalogHello','Pr09Hello')
        }
        $parts+=$hist.Replace('TickParticipantHello',('Tick'+$tag)).Replace('HandleParticipantHello',('Handle'+$tag)).Replace('BuildSlotAssignment',('Assign'+$tag)).Replace('LocalContentFingerprint',('Fingerprint'+$tag)).Replace('WireProtocol.',($tag+'Protocol.')).Replace('ProtocolRevision',($tag+'Protocol.Revision')).Replace('ContentManifest.',($tag+'Manifest.')).Replace('TeamEntryWire.',($tag+'Team.'))
    }
    $maintenance=(Member $session 'MethodDeclarationSyntax' 'TickPeerMaintenance').Body.Statements
    $resend=@($maintenance|Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Expression.ToString() -ceq 'peers' -and $_.ToString().Contains('BuildSlotAssignment(') })
    if ($resend.Count -ne 1) {throw 'MAINTENANCE_ASSIGNMENT_SHAPE'}
    $parts+='private void RepeatAssignments(){'+$resend[0].ToString()+'}'
    $shadow=(Member ([IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerCompatShadowGuns.cs'))) 'ClassDeclarationSyntax' 'CompatPickupWireMap').ToString()
    $content=(Member $descriptor 'ClassDeclarationSyntax' 'ContentManifest').ToString()
    $oldContent=(Member $oldDescriptor 'ClassDeclarationSyntax' 'ContentManifest').ToString().Replace('class ContentManifest','class LegacyContentManifest')
    $oldTeam=$oldTeam.Replace('class TeamEntryWire','class LegacyTeamEntryWire')
    $fixture=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AdmissionCompatibilityTests.cs'))
    $rawTypes='public static class Raw380Protocol {'+($rawFields -join "`n")+'}'+$rawDescriptor.ToString().Replace('class ContentManifest','class Raw380ContentManifest')
    $text=$fixture+"`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"+($parts -join "`n")+"`n} "+$content+"`n"+$oldContent+"`n"+$rawTypes+"`n}"+"`n"+$team+"`n"+$oldTeam+"`n"+$rawTeam
    $catalogSource = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerCompatCatalogHello.cs'))
    if($NegativeControl -eq 'ignore-catalog-layout') {
        $needle = ' && BitConverter.ToUInt64(packet, offset+8) == layout'
        if(!$catalogSource.Contains($needle)){throw 'CATALOG_LAYOUT_CONTROL_SHAPE'}
        $catalogSource=$catalogSource.Replace($needle,'')
    }
    $text += "`nnamespace EtgMultiplayer {`n"+($historyTypes -join "`n")+"`n"+$shadow+"`n}`n"+$catalogSource.Replace('using System;','').Replace('BitConverter.','System.BitConverter.')
    [IO.File]::WriteAllText($generated,$text,[Text.UTF8Encoding]::new($false))
    $result.members=@('TickParticipantHello','LocalContentFingerprint','CompatPickupDiscovery','CompatPickupWireMap','BindShadowGuns','HandleParticipantHello','BuildSlotAssignment','BindPeerOrigin','AcceptWireSession','HandlePacket client source, connection and MsgSlotAssign','BuildPacket','WritePacketHeader','IsCompletePacket hello sections','ContentManifest','TeamEntryWire')
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $args=@('-nologo','-noconfig','-langversion:5','-utf8output','-codepage:65001','-r:System.dll','-r:System.Core.dll',('-out:'+$exe),$generated,(Join-Path $root 'src/EtgMultiplayerProtocol.cs'),(Join-Path $root 'src/EtgMultiplayerReliableStream.cs'),(Join-Path $root 'src/EtgMultiplayerProjectileWire.cs'))
    $args+=@('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatDiscovery.cs') | ForEach-Object { Join-Path $root ('src/'+$_) }
    $result.compileCommand=@($compiler)+$args
    $lines=@(& $compiler @args 2>&1);$result.compileExit=$LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output 'compile.log'),($lines -join "`n"))
    if($result.compileExit -ne 0){$result.status='failed';throw 'COMPILE_FAILED_NOT_NEGATIVE_EVIDENCE'}
    $survey=[IO.File]::ReadAllText((Join-Path $root 'docs/current/gun-sync-discovery-20261017/resource-verification.json')) | ConvertFrom-Json
    $slots=($survey.database.entries | Sort-Object index | ForEach-Object { if (!$_.class -or $_.class -eq 'null') {'-'} elseif ($_.class -eq 'Gun') {'G'} else {'I'} }) -join ''
    $lines=@(& $exe $slots 2>&1);$result.testExit=$LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output 'test.log'),($lines -join "`n"))
    $rows=@($lines|ForEach-Object{if($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$'){[pscustomobject]@{name=$Matches[1];status=$Matches[2]}}})
    $result.checks=$rows.Count;$result.failures=@($rows|Where-Object{$_.status -ceq 'FAIL'}|ForEach-Object{$_.name})
    $protocolTree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProtocol.cs')))
    $compatibility=[int](@($protocolTree.GetRoot().DescendantNodes()|Where-Object{ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq 'CompatibilityRevision' })[0].Initializer.Value.ToString())
    $foreignVersions=@(0,($compatibility-2),($compatibility-1),($compatibility+1))
    $wanted=switch($NegativeControl){
        'ignore-catalog-layout' { 'active refused before seating'; 'shadow refused before seating'; 'same-key health vs ammo refused before seating'; 'stock active vs passive refused before seating'; 'wrong offer before seat 72'; 'wrong receipt before binding 60' }
        'hello-compatibility' { $foreignVersions|ForEach-Object{"foreign compatibility refused $_"}; 'PR09 extended 383 refused by candidate host before seating' }
        'assignment-compatibility' { $foreignVersions|ForEach-Object{"assignment foreign compatibility $_"}; 'foreign assignment compatibility preserves selection' }
        'ignore-offer' { 'one host keeps capable and raw-only seats independent'; 'retained seat drops old transfer and echoes raw for unknown-only offer'; 'return to deflate discards raw sender' }
    }
    $expectedExit=if($wanted.Count){1}else{0}
    $checkCount=116
    $summary='SUMMARY checks='+$checkCount+' failures='+$wanted.Count+' native=false'
    $ok=$rows.Count -eq $checkCount -and @($rows.name|Select-Object -Unique).Count -eq $checkCount -and $result.testExit -eq $expectedExit -and ($result.failures -join "`n") -ceq ($wanted -join "`n") -and @($lines|Where-Object{$_.ToString() -ceq $summary}).Count -eq 1
    $result.status=if($ok){'passed'}else{'failed'}
}catch{$result.error=$_.Exception.Message}
finally{
    try{
        for($a=$output;$a;$a=Split-Path -Parent $a){if((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'REPARSE_ANCESTOR'}}
        if((Get-Acl -LiteralPath $output).Owner -ne $owner){throw 'OWNER_CHANGED'}
        $scratch=@($generated,$exe)
        foreach($p in $scratch){if((Test-Path -LiteralPath $p) -and (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-Acl -LiteralPath $p).Owner -ne $owner)){throw 'SCRATCH_CHANGED'}}
        $consumers=@(Get-CimInstance Win32_Process -ErrorAction Stop|Where-Object{$_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0))})
        if($consumers.Count){throw 'OUTPUT_HAS_LIVE_CONSUMER'}
        foreach($p in $scratch){if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p -Force -Confirm:$false}}
        $result.cleanup='completed'
    }catch{$result.cleanup='blocked';$result.error=$_.Exception.Message;$result.status='blocked'}
    [IO.File]::WriteAllText((Join-Path $output 'result.json'),($result|ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
}
Write-Output ('ADMISSION_COMPATIBILITY '+$result.status+' checks='+$result.checks+' output='+$output)
if($result.status -ne 'passed'){exit 1}
exit 0
