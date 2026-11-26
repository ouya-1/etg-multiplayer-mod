param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory,
    [ValidateSet('none','hello-compatibility','assignment-compatibility')][string]$NegativeControl='none'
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
$result=[ordered]@{candidate=$root;negativeControl=$NegativeControl;members=@();compileExit=$null;testExit=$null;checks=0;failures=@();status='blocked';error=$null;cleanup='pending';native=$false;limits=@('Hello sender is the actual construction block, without transport/readiness gates.','Host hello is the actual prefix through content admission, not slot-allocation side effects.','Legacy ingress and assignment are actual accepted-source projections, not old plugin runtime.')}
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
    $legacy='1cc2c899fe800574e3e8cfbb1cb5f8d77ef311a5'
    function Old([string]$file){$lines=@(& git -C $root show ($legacy+':src/'+$file));if($LASTEXITCODE -ne 0){throw 'LEGACY_READ_FAILED'};return $lines -join "`n"}
    $oldMod=Old 'EtgMultiplayerMod.cs'
    $oldDescriptor=Old 'EtgMultiplayerProjectileDescriptor.cs'
    $oldTeam=Old 'EtgMultiplayerTeamEntryWire.cs'
    $hello=(Member $identity 'MethodDeclarationSyntax' 'TickParticipantHello').Body.ToString()
    $start=$hello.IndexOf('byte[] packet = new byte[ContentManifest.HelloSize];')
    $end=$hello.IndexOf('SendTo(packet, manualPeer);',$start)
    if($start -lt 0 -or $end -lt 0){throw 'HELLO_CONSTRUCTION_SHAPE'}
    $hello='private void BuildProjectedHello(){uint content = LocalContentFingerprint();'+$hello.Substring($start,$end-$start+'SendTo(packet, manualPeer);'.Length)+'}'
    $hostPrefix=(Member $identity 'MethodDeclarationSyntax' 'HandleParticipantHello').ToString()
    $end=$hostPrefix.IndexOf('contentManifestMatches++;')
    if($end -lt 0){throw 'HOST_PREFIX_SHAPE'}
    $hostPrefix=$hostPrefix.Substring(0,$end+'contentManifestMatches++;'.Length)+'}'
    if($NegativeControl -eq 'hello-compatibility'){
        $needle='\|\| BitConverter\.ToInt32\(packet, ContentManifest\.HelloCompatibilityOffset\)\s*!= WireProtocol\.CompatibilityRevision'
        if(([regex]::Matches($hostPrefix,$needle)).Count -ne 1){throw 'HOST_CONTROL_SHAPE'}
        $hostPrefix=[regex]::Replace($hostPrefix,$needle,'')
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
    $parts=@($hello,$hostPrefix,(Member $identity 'MethodDeclarationSyntax' 'BuildSlotAssignment').ToString(),
        (Member $mod 'MethodDeclarationSyntax' 'BuildPacket').ToString(),(Member $mod 'MethodDeclarationSyntax' 'WritePacketHeader').ToString(),
        (Ingress $mod 'HelloIngress' $false),(Ingress $oldMod 'LegacyHelloIngress' $true),
        'private static bool LegacyAssignmentValid(byte[] data,byte revision){return LegacyTeamEntryWire.Valid(data,revision);}')
    $content=(Member $descriptor 'ClassDeclarationSyntax' 'ContentManifest').ToString()
    $oldContent=(Member $oldDescriptor 'ClassDeclarationSyntax' 'ContentManifest').ToString().Replace('class ContentManifest','class LegacyContentManifest')
    $oldTeam=$oldTeam.Replace('class TeamEntryWire','class LegacyTeamEntryWire')
    $fixture=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AdmissionCompatibilityTests.cs'))
    $text=$fixture+"`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"+($parts -join "`n")+"`n} "+$content+"`n"+$oldContent+"`n}"+"`n"+$team+"`n"+$oldTeam
    [IO.File]::WriteAllText($generated,$text,[Text.UTF8Encoding]::new($false))
    $result.members=@('TickParticipantHello construction','HandleParticipantHello content prefix','BuildSlotAssignment','BuildPacket','WritePacketHeader','IsCompletePacket hello sections','ContentManifest','TeamEntryWire')
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $args=@('-nologo','-noconfig','-langversion:5','-utf8output','-codepage:65001','-r:System.dll','-r:System.Core.dll',('-out:'+$exe),$generated,(Join-Path $root 'src/EtgMultiplayerProtocol.cs'),(Join-Path $root 'src/EtgMultiplayerReliableStream.cs'),(Join-Path $root 'src/EtgMultiplayerProjectileWire.cs'))
    $result.compileCommand=@($compiler)+$args
    $lines=@(& $compiler @args 2>&1);$result.compileExit=$LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output 'compile.log'),($lines -join "`n"))
    if($result.compileExit -ne 0){$result.status='failed';throw 'COMPILE_FAILED_NOT_NEGATIVE_EVIDENCE'}
    $lines=@(& $exe 2>&1);$result.testExit=$LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output 'test.log'),($lines -join "`n"))
    $rows=@($lines|ForEach-Object{if($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$'){[pscustomobject]@{name=$Matches[1];status=$Matches[2]}}})
    $result.checks=$rows.Count;$result.failures=@($rows|Where-Object{$_.status -ceq 'FAIL'}|ForEach-Object{$_.name})
    $protocolTree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProtocol.cs')))
    $compatibility=[int](@($protocolTree.GetRoot().DescendantNodes()|Where-Object{ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -ceq 'CompatibilityRevision' })[0].Initializer.Value.ToString())
    $foreignVersions=@(0,($compatibility-2),($compatibility-1),($compatibility+1))
    $wanted=if($NegativeControl -eq 'none'){@()}elseif($NegativeControl -eq 'hello-compatibility'){@($foreignVersions|ForEach-Object{"foreign compatibility refused $_"})}else{@($foreignVersions|ForEach-Object{"assignment foreign compatibility $_"})}
    $expectedExit=if($wanted.Count){1}else{0}
    $summary='SUMMARY checks=32 failures='+$wanted.Count+' native=false'
    $ok=$rows.Count -eq 32 -and @($rows.name|Select-Object -Unique).Count -eq 32 -and $result.testExit -eq $expectedExit -and ($result.failures -join "`n") -ceq ($wanted -join "`n") -and @($lines|Where-Object{$_.ToString() -ceq $summary}).Count -eq 1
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
