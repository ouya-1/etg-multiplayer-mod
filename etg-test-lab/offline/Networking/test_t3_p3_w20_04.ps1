#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
. (Join-Path $root 'tools/test_input_index.ps1')
function Read([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $root 'src/Session/EtgMultiplayerIdentity.cs')
    (Join-Path $root 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatCatalogHello.cs')
)
$bits = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.ParticipantIdentityFlow.IdentityWireBits').Source
$layout = (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.CompatPickupWireMap.BindBlankAckLayout').Source
$mix = (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.CompatCatalogHello.Mix(System.UInt64,System.Int32)').Source
$hello = Read 'src/Session/EtgMultiplayerRunIdentityHelloStateCore.cs'
$adm = Read 'src/Session/EtgMultiplayerWireSessionAdmissionIdentityCore.cs'
$source = @"
using System;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
internal static class CompatCatalogHello { $mix }
internal class CompatPickupWireMap { internal ulong LayoutStamp; $layout }
internal class EtgMultiplayerPlugin { internal Guid id; internal Guid GameplayRunId(){return id;} }
public class ProbeW2004 {
$bits
public static void Test() {
foreach(ulong stamp in new ulong[]{0,1,ulong.MaxValue}) {
    var map=new CompatPickupWireMap { LayoutStamp=stamp };
    map.BindBlankAckLayout();
    if(map.LayoutStamp!=CompatCatalogHello.Mix(stamp,0x8401))throw new Exception("Blank ACK layout");
}
byte[] b=new byte[]{9,9,9,9,9,9}; IdentityWireBits.Write(b,1,0x44332211u);
if(BitConverter.ToString(b)!="09-11-22-33-44-09")throw new Exception("wire bytes");
RunIdentityHelloStateCore a=new RunIdentityHelloStateCore(), other=new RunIdentityHelloStateCore();
if(a.TryBeginHello(false,50f)||!a.TryBeginHello(true,0f)||a.TryBeginHello(true,.1f)||!other.TryBeginHello(true,0f))throw new Exception("hello independent timers");
a.DeferForMissingFingerprint(); if(a.TryBeginHello(true,.1f)||!a.TryBeginHello(true,.2f))throw new Exception("fingerprint delay");
EtgMultiplayerPlugin host=new EtgMultiplayerPlugin();host.id=Guid.NewGuid();a.BindGameplayRun(host);
if(a.RunId!=host.id||other.RunId!=Guid.Empty)throw new Exception("run binding");a.LeaveRun();if(a.RunId!=Guid.Empty)throw new Exception("run reset");
WireSessionAdmissionIdentityCore.State st=new WireSessionAdmissionIdentityCore.State();
Guid first=Guid.NewGuid(),second=Guid.NewGuid();st.BeginHost(first);
if(WireSessionAdmissionIdentityCore.CanAcceptClient(st.WireSessionId,first)||WireSessionAdmissionIdentityCore.CanAcceptClient(first,Guid.Empty)||!WireSessionAdmissionIdentityCore.CanAcceptClient(first,second))throw new Exception("admission");
st.AcceptClient(second);if(st.WireSessionId!=second)throw new Exception("rollover");st.Leave();if(st.WireSessionId!=Guid.Empty)throw new Exception("wire reset");
}}}
"@
$source += ($hello -replace 'using System;','') + ($adm -replace 'using System;','')
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
[EtgMultiplayer.ProbeW2004]::Test()
Write-Output 'W20-04 Blank ACK layout, wire bytes, independent hello timers and binding reset: PASS'
