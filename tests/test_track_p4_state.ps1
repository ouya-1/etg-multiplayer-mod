#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$opt=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Parse($s) {
    $tree=[CSharpSyntaxTree]::ParseText($s,$opt)
    foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$d"}}
    $tree.GetRoot().Members[0].Members[0]
}
function Fields($type){
    foreach($field in $type.Members){
        if($field -is [FieldDeclarationSyntax] -and $field.Modifiers.ToString() -notmatch 'static|const'){
            foreach($v in $field.Declaration.Variables){ "$($field.Declaration.Type) $v" }
        }
    }
}
$code="using System.Text; public class P {"
foreach($row in @(
    @('src/Gameplay/Combat/EtgMultiplayerProjectileReflectionNative.cs',36,12,'NativeReflectionMetrics','nativeReflectionMetrics','nativeReflectionApplied nativeReflectionIndeterminate nativeReflectionReentryRejected clientReflectionForwarded clientReflectionRejected clientReflectionApplied clientReflectionIndeterminate clientReflectionReported clientReflectionConfirmed hostReflectionGrantsSent hostReflectionResultsSent clientReflectionResultRejection clientReflectionGrantRejection clientReflectionResultsSeen hostReflectionRequestStale hostReflectionRequestDuplicate hostReflectionRequestForeignOwner hostReflectionReleaseRefused clientReflectionGrantDelivery clientReflectionRequestDelivery clientReflectionGrantLeaseVersion clientReflectionReportSweepAt clientReflectionNextTransaction clientReflectionPostRejectGraceUntil clientReflectionPruned'),
    @('src/World/EtgMultiplayerMapTeleport.cs',17,8,'MapTeleportTailState','mapTeleportTail','mapTeleportArrivalUntil mapTeleportRequestRetries mapTeleportGranted mapTeleportRejected mapTeleportTimeouts mapTeleportExecuted mapTeleportStaleVerdicts mapTeleportBlocked mapTeleportCancelled')
)){
    $path,$before,$after,$holder,$ref,$names=$row
    $base=git --no-optional-locks -C $root show "ac2ac2143113a650751ae152c129841ad94aa7e5:$path"
    if($LASTEXITCODE){throw $path}
    $old=Parse ($base -join [char]10)
    $new=Parse ([IO.File]::ReadAllText((Join-Path $root $path)))
    $nested=$new.Members|Where-Object {$_.Identifier.ValueText -ceq $holder}
    $instance=$new.Members|Where-Object {$_.Declaration.Variables.Identifier.ValueText -ccontains $ref}
    if($nested.Modifiers.ToString() -cne 'private sealed' -or $instance.ToString() -cne "private readonly $holder $ref = new $holder();"){throw $ref}
    $pattern='^(long|float|ulong|string) ('+$names.Replace(' ','|')+')$'
    $prior=@(Fields $old); $actual=@(Fields $new)
    # Keep ordered legacy inventory, undoing only the two later owner moves.
    $actual=@(foreach($v in $actual){
        if($v -cmatch '^ReflectionClientTailSkipLatchCore reflectionClientTailSkipLatch\s*=\s*new ReflectionClientTailSkipLatchCore\(\)$'){
            'bool clientReflectionTailSkipped'
        }elseif($v -ceq 'MapPadLookupMetricsCore mapPadLookupMetrics = new MapPadLookupMetricsCore()'){
            'int mapPadLookups'; 'int mapPadSceneScans'; 'long mapPadLookupTicks'
        }else{$v}
    })
    $moves=@($prior -cmatch $pattern)
    $inner=@(Fields $nested)
    if($prior.Count -ne $before -or $actual.Count -ne $after -or $moves.Count -ne $names.Split(' ').Count -or
       (($inner -cmatch $pattern) -join ';') -cne ($moves -join ';') -or
       (($prior -cnotmatch $pattern -cnotmatch "^$holder ") -join ';') -cne (($actual -cnotmatch "^$holder ") -join ';')){throw $path}
    $code+=$nested.ToString()+$instance.ToString()
    if($after -eq 8){$code+=($new.Members|Where-Object {$_.Identifier.ValueText -ceq 'ResetMapTeleportPending'}).ToString()}
}
$code+=@"
class Request { public void Clear() {} }
Request mapTeleportRequest=new Request();
object mapTeleportPendingRoom, mapTeleportArrival;
public static void Run(){
    P a=new P(), b=new P();
    a.nativeReflectionMetrics.nativeReflectionApplied++;
    a.mapTeleportArrival=new object();
    a.mapTeleportTail.mapTeleportArrivalUntil=4;
    a.ResetMapTeleportPending(); a.ResetMapTeleportPending();
    if(a.mapTeleportTail.mapTeleportArrivalUntil!=0 || a.mapTeleportTail.mapTeleportCancelled!=1 ||
       b.mapTeleportTail.mapTeleportCancelled!=0 || b.nativeReflectionMetrics.nativeReflectionApplied!=0)
        throw new System.Exception("isolation/reset");
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[P]::Run()
'P4 PASS 36->12 17->8 53->20 isolation/reset C#5'
