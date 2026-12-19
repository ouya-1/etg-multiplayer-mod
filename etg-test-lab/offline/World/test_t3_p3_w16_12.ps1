#requires -Version 7.0
# Real C#5 observer and plugin adapters. Run each startup-switch setting in a fresh process.
# Only Unity/game inputs, the profiler clock and the controllable net-used probe are doubled.
param([ValidateSet('Both','On','Off')][string]$Mode = 'Both')
$ErrorActionPreference = 'Stop'
if ($Mode -eq 'Both') {
    foreach ($case in 'Off','On') {
        & (Join-Path $PSHOME 'pwsh.exe') -NoLogo -NoProfile -NonInteractive -File $PSCommandPath -Mode $case
        if ($LASTEXITCODE -ne 0) { throw "W16-12 $case exit $LASTEXITCODE" }
    }
    return
}
$src = Join-Path $PSScriptRoot '../../../src'
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$parse = $parse.WithPreprocessorSymbols("ETGM_DIFFICULTY_OFFLINE_TEST")
function Root([string]$leaf) {
    $file = Join-Path $src $leaf
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file), $parse, $file)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}
$target = (Root 'Diagnostics/EtgMultiplayerTickSections.cs').Members[0]
if ($target.Name.ToString() -cne 'EtgMultiplayer' -or $target.Members.Count -ne 1 -or
    $target.Members[0].Identifier.ValueText -cne 'TickSectionObserver' -or
    $target.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'TickSectionObserver ownership' }
$plugin = (Root 'Diagnostics/EtgMultiplayerPerfSwitches.cs').Members[0].Members[0]
# Keep the actual class base list and every new member; omit the unrelated PerfP2 renderer/installer.
$anchor = @($plugin.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'TickSlotNativeSessionExit' })
if ($anchor.Count -ne 1) { throw 'Expected production tick slot declarations on plugin' }
$members = ($plugin.Members | Where-Object { $_.SpanStart -ge $anchor[0].SpanStart } | ForEach-Object ToString) -join [Environment]::NewLine
$floor = (Root 'World/EtgMultiplayerFloorTransitionTrace.cs').Members[0]
$key = @((Root 'Networking/EtgMultiplayerProtocol.cs').Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'WireSessionKey' })
if ($key.Count -ne 1) { throw 'Missing production wire session key for floor trace adapter' }

$fixture = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
namespace UnityEngine
{
    internal static class Time
    {
        internal static int Frame = 7, FrameReads, RealtimeReads;
        internal static int frameCount { get { FrameReads++; return Frame; } }
        internal static float realtimeSinceStartup { get { RealtimeReads++; return 2.5f; } }
    }
}
namespace EtgMultiplayer
{
    __WIRE_KEY__
    internal static class GC
    {
        internal static long Used;
        internal static int Reads;
        internal static bool Native;
        internal static long GetTotalMemory(bool collect)
        {
            if (collect) throw new Exception("unexpected forceCollection");
            Reads++;
            return Native ? System.GC.GetTotalMemory(false) : Used;
        }
    }
    public partial class EtgMultiplayerPlugin __BASES__
    {
        __ADAPTERS__
        private sealed class SampleClock
        {
            internal readonly Stopwatch Watch = Stopwatch.StartNew();
            internal long Now;
            internal int Reads;
            internal long ElapsedTicks { get { Reads++; return GC.Native ? Watch.ElapsedTicks : Now++; } }
        }
        private readonly SampleClock profileClock = new SampleClock();
        private double ProfileSeconds(long ticks) { return (double)ticks / (GC.Native ? Stopwatch.Frequency : 1000L); }
        private bool profileEnabled;
        private bool IsClient = true, sessionStarted = true;
        private int profileFrames = 12;
        private readonly Dictionary<string,double> profileTotals = new Dictionary<string,double>();
        private readonly List<string> lines = new List<string>();
        private void LogBoth(string line) { lines.Add(line); }

        private sealed class FloorDescriptor { internal uint epoch; internal int generation; internal string scene; }
        private readonly Guid wireSessionId = Guid.Empty;
        private int clientGenAuthFloor, clientGenAuthReceived, lastFollowedFloor;
        private uint clientGenAuthEpoch;
        private bool[] clientGenAuthChunks;
        private bool clientGenAuthComplete, pendingStartSeen;
        private FloorDescriptor currentFloorDescriptor, clientLoadingFloor;
        private float followLoadTimer;
        private bool ClientGenAuthorityReadyForFloor(int f) { return false; }
        private string NativeFloorReadyBreakdown(FloorDescriptor d) { return "native"; }
        private string NativeGenerationTraceSummary() { return "generation"; }

        private static int checks;
        private static void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }

        private void ReflectionPaths()
        {
            Type plugin = typeof(EtgMultiplayerPlugin);
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            const BindingFlags stat = BindingFlags.Static | BindingFlags.NonPublic;
            FieldInfo holder = plugin.GetField("tickTail", inst);
            Check(holder.IsInitOnly && holder.FieldType == plugin.GetNestedType("TickSectionsTailState", BindingFlags.NonPublic)
                && holder.GetValue(this) == tickTail, "legacy instance holder");
            foreach (string f in ("floorTrace tickSectionSamples tickSectionTicks tickSectionMaxTicks tickSectionHistogram " +
                "tickSectionHeapPositive tickSectionHeapSigned tickSectionHeapNegativeCalls tickSectionHeapStart tickSectionHeapProbeTicks " +
                "tickSectionHeapReads tickSectionHeapFirstFrame tickSectionHeapLastFrame tickSectionHeapFrames tickSectionDetailLines " +
                "tickSectionLine worldTickSamples worldTickTicks worldTickMaxTicks worldTickHistogram worldTickDetailLines worldTickLine").Split(' '))
                Check(holder.FieldType.GetField(f,inst) != null, "tickTail." + f);
            string[][] expected = {
                ("NativeSessionExit NativeSessionExitTeardown PeerMaintenance RecoveryBarrier ParticipantHello ClientRecovery HostCheckpoints " +
                 "NetworkEmulation Send Session SteamBridge GroundLootSweep FoyerLobby FoyerGate PlayerName PauseMenuLabel ReopenNetworkMenu " +
                 "FoyerRestart NativeKeyRebind ExitGate MasteryAndHiddenFloor SharedPickups Currency Goop GoopResend GoopRequest GoopRepair " +
                 "GoopBaselineOutbox ServiceCatalogBroadcast GoopBaselineInstall PickupSharingInput DropInfoText PickupHighlight Settlement FlipMonitor ProcessTransportRecovery").Split(' '),
                "Window KeyConflictNotice GodMode SteamSocketsFlow RecoveryBeforeReceive PumpReceive RecoveryAfterReceive CheckpointLayoutHash".Split(' '),
                ("BossAssemblies RoomPresentation Environment Shrines HeartStorage MineCart DoorLock ChestCarry MapTeleport DeferredBlanks " +
                 "ActiveItemRequests ActiveItemShield DamageCredit Prune SummonedEntities FlushSlowHandler BlankRelay SpectrePhase").Split(' ')
            };
            string[] group = { "TickSlot", "TickAllocSlot", "WorldTickSlot" };
            for (int i=0; i<group.Length; i++) for (int j=0; j<expected[i].Length; j++) {
                FieldInfo f = plugin.GetField(group[i] + expected[i][j],stat);
                Check(f != null && f.IsLiteral && (int)f.GetRawConstantValue() == (i==1 ? 36+j : j), "slot " + group[i] + expected[i][j]);
            }
            Check(plugin.GetField("tickSectionNames",stat).GetValue(null)==TickSectionObserver.tickSectionNames &&
                plugin.GetField("preTickSectionNames",stat).GetValue(null)==TickSectionObserver.preTickSectionNames &&
                plugin.GetField("worldSlotNames",stat).GetValue(null)==TickSectionObserver.worldSlotNames, "original reflected label tables");
            Check(tickSectionNames.Length==36 && preTickSectionNames.Length==7 && worldSlotNames.Length==18, "label counts");
            for (int i=0; i<tickSectionNames.Length; i++) {
                string prefix = i<14 ? "sess:" : "tail:";
                Check(tickSectionNames[i]==prefix+(i==28 || i==35 ? "" : "Tick")+expected[0][i], "tick label " + i);
            }
            string[] pre = "EnforceWindowArrangement TickKeyConflictNotice TickGodMode TickSteamSocketsFlow ProcessTransportRecoveryBeforeReceive PumpReceive ProcessTransportRecoveryAfterReceive".Split(' ');
            for (int i=0; i<pre.Length; i++) Check(preTickSectionNames[i]=="pre:"+pre[i], "pre label " + i);
            string[] world = ("TickBossAssemblies TickRoomPresentation TickEnvironment TickShrines TickHeartStorage TickMineCart " +
                "TickDoorLock TickChestCarry TickMapTeleport TickDeferredBlanks TickActiveItemRequests TickActiveItemShieldBlock " +
                "TickDamageCreditLedger Prune TickSummonedEntities FlushSlowHandlerSamples TickBlankRelay TickSpectrePhase").Split(' ');
            for (int i=0; i<world.Length; i++) Check(worldSlotNames[i]=="world:"+world[i], "world label " + i);
            Check(plugin.GetMethod("WorldTickSectionBegin",inst,null,Type.EmptyTypes,null)!=null &&
                plugin.GetMethod("WorldTickSectionEnd",inst,null,new Type[]{typeof(int),typeof(long)},null)!=null &&
                plugin.GetMethod("TickSectionBegin",inst,null,new Type[]{typeof(long).MakeByRefType()},null)!=null &&
                plugin.GetMethod("TickSectionEnd",inst,null,new Type[]{typeof(int),typeof(long),typeof(long)},null)!=null, "span hook ABIs");
        }

        private void Disabled()
        {
            long heap;
            Check(TickSectionBegin()==0 && TickSectionBegin(out heap)==0 && heap==0 && WorldTickSectionBegin()==0, "disabled begins");
            TickSectionEnd(0,123); TickSectionEnd(43,123,456); WorldTickSectionEnd(0,123);
            ReportTickSections(10); ReportWorldTickSection(10);
            Check(profileClock.Reads==0 && GC.Reads==0 && Time.FrameReads==0 && Time.RealtimeReads==0 &&
                lines.Count==0 && tickTail.tickSectionSamples[0]==0 && tickTail.worldTickSamples[0]==0, "disabled did not sample or report");
        }

        private void On()
        {
            var s=tickTail;
            profileClock.Now=10; GC.Used=1000;
            long outer=TickSectionBegin();
            profileClock.Now=20; GC.Used=3000;
            long innerHeap; long inner=TickSectionBegin(out innerHeap);
            Check(outer==11 && inner==21 && s.tickSectionHeapStart==1000 && innerHeap==3000, "nested start did not clobber outer");
            GC.Used=11192; profileClock.Now=50; TickSectionEnd(43,inner,innerHeap);
            GC.Used=488; profileClock.Now=75; TickSectionEnd(9,outer);
            Check(s.tickSectionTicks[9]==64 && s.tickSectionHeapSigned[9]==-512 && s.tickSectionHeapPositive[9]==0 &&
                s.tickSectionHeapNegativeCalls[9]==1 && s.tickSectionHeapPositive[43]==8192, "negative outer and overlapping nested heap");
            GC.Used=1000; profileClock.Now=80; long pre=TickSectionBegin();
            GC.Used=3048; profileClock.Now=85; TickSectionEnd(36,pre);
            Check(s.tickSectionHeapReads==6 && s.tickSectionHeapProbeTicks==6 && GC.Reads==6 && profileClock.Reads==12 &&
                s.tickSectionHeapFirstFrame==7 && s.tickSectionHeapLastFrame==7 && s.tickSectionHeapFrames==1, "probe accounting");
            Check(s.tickSectionMaxTicks[43]==29 && s.tickSectionHistogram[43*96+95]==1 &&
                TickSectionQuantile(43,0.95)==23.75 && TickSectionQuantile(0,0.5)==0, "saturated/nonempty and empty quantiles");
            profileClock.Now=100; long w=WorldTickSectionBegin(); profileClock.Now=150; WorldTickSectionEnd(17,w);
            WorldTickSectionEnd(1,9999);
            Check(s.worldTickMaxTicks[17]==50 && WorldTickQuantile(17,0.5)==23.75 && s.worldTickHistogram[17*96+95]==1 &&
                s.worldTickHistogram[96]==1 && s.worldTickTicks[1]==0, "world saturation and reversed clock");
            profileTotals["session"]=0.080; profileTotals["tail"]=0.003; profileTotals["world"]=0.100;
            ReportTickSections(10);
            Check(lines.Count==45 && s.tickSectionDetailLines==45, "exactly one 45-line window including heap rows");
            Check(lines[0]=="TICKS window=10.0s role=client frames=12 detail=on sessTick=64.0ms tailTick=0.0ms sessPhase=80.0ms tailPhase=3.0ms residual=19.0ms active=1/36 worst=sess:TickSession avg=64.000ms share=100.0% heap=net-used t=2.500 firstFrame=7 frame=7 preTick=4.0ms netPosKB/f=2.000 netKB/f=1.500 negCalls=1 heapFrames=1 heapCalls=2 nestedCalls=1 heapReads=6 heapProbeMs=6.000 netWorst=pre:EnforceWindowArrangement", "summary excludes pre timing and nested timing/heap: " + lines[0]);
            Check(lines[10].EndsWith("netPosKB/call=0.000 netPosKB/f=0.000 netKB/f=-0.500 negCalls=1") &&
                lines[37].StartsWith("TICKS   pre:EnforceWindowArrangement n=1") &&
                lines[44]=="TICKS   nested:CheckpointLayoutHash n=1 p50=23.75ms p95=23.75ms max=29.00ms avg=29.000ms scope=nested parent=sess:TickSession netPosKB/call=8.000 netPosKB/f=8.000 netKB/f=8.000 negCalls=0", "signed, pre and nested detail");
            // All 21 complete world windows fit independently; the next must contain just its summary.
            for (int i=0; i<21; i++) ReportWorldTickSection(10);
            Check(lines[45]=="TICKSW window=10.0s role=client frames=12 detail=on worldTick=50.0ms worldPhase=100.0ms residualW=50.0ms active=2/18 worstW=world:TickSpectrePhase avg=50.000ms share=100.0%", "world summary");
            int before=lines.Count;
            ReportWorldTickSection(10); ReportTickSections(10);
            Check(s.worldTickDetailLines==399 && s.tickSectionDetailLines==45 && before==444 && lines.Count==446 &&
                lines[444].Contains("detail=off") && lines[445].Contains("detail=off"), "independent hard budgets");
            Time.Frame++; GC.Used=5; profileClock.Now=5; outer=TickSectionBegin();
            profileClock.Now=1; TickSectionEnd(0,outer);
            Check(s.tickSectionHeapFrames==2 && s.tickSectionHeapLastFrame==8 && s.tickSectionHistogram[0]==1, "next frame plus negative clock delta");
            int reads=profileClock.Reads, heapReads=GC.Reads;
            TickSectionEnd(-1,0); TickSectionEnd(44,0); WorldTickSectionEnd(18,0);
            Check(profileClock.Reads==reads+3 && GC.Reads==heapReads, "invalid slot reads the clock, not heap");
        }

        private void Off()
        {
            profileClock.Now=9; long heap, start=TickSectionBegin(out heap);
            Check(start==9 && heap==0, "clock only begin");
            TickSectionEnd(36,start); TickSectionEnd(43,start,heap);
            Check(profileClock.Reads==1, "pre/nested skipped before clock without allocation switch");
            TickSectionEnd(9,start); Check(tickTail.tickSectionTicks[9]==1, "regular timing still enabled");
            Check(WorldTickSectionBegin()==0, "world switch off"); WorldTickSectionEnd(0,0); ReportWorldTickSection(10);
            Check(lines.Count==0 && profileClock.Reads==2 && GC.Reads==0 && Time.FrameReads==0, "world and heap switches stay cold");
            IsClient=false; ReportTickSections(10);
            Check(lines.Count==37 && !lines[0].Contains("heap=") && lines[0].Contains("role=host") && lines[0].Contains("sessPhase=0.0ms"), "timing-only report");
        }

        private void Hot(int count)
        {
            for (int i=0; i<count; i++)
            {
                long t=TickSectionBegin(); TickSectionEnd(0,t);
                t=WorldTickSectionBegin(); WorldTickSectionEnd(1,t);
            }
        }
        public static string Run(bool enabled)
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
            var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin();
            p.ReflectionPaths(); p.Disabled(); p.profileEnabled=q.profileEnabled=true;
            Check(tickSectionAllocEnabled==enabled && worldTickSectionEnabled==enabled &&
                tickSectionDetailLineBudget==(enabled ? 45 : 400),"read startup switches and budget fallback");
            if(enabled) p.On(); else p.Off();
            q.Hot(1);
            var s=p.tickTail;
            long[] hist=s.tickSectionHistogram, world=s.worldTickHistogram;
            StringBuilder line=s.tickSectionLine, worldLine=s.worldTickLine;
            var f=s.floorTrace;
            p.IsClient=true;
            p.currentFloorDescriptor=new FloorDescriptor {generation=3, epoch=11, scene="forge"};
            p.BeginFloorTransitionTrace(p.currentFloorDescriptor);
            p.TraceFloorTransitionPacket(42,FloorPacketTraceGate.Dispatch);
            Check(f.Active && f.Dispatch[42]==1 && !q.tickTail.floorTrace.Active, "existing floor trace entry is per-instance");
            long mainBudget=s.tickSectionDetailLines, worldBudget=s.worldTickDetailLines, lastStart=s.tickSectionHeapStart;
            p.ResetTickSectionWindow(); p.ResetTickSectionWindow();
            foreach (long[] a in new long[][] { hist,world,s.tickSectionSamples,s.tickSectionTicks,s.tickSectionMaxTicks,
                s.tickSectionHeapPositive,s.tickSectionHeapSigned,s.tickSectionHeapNegativeCalls,s.worldTickSamples,s.worldTickTicks,s.worldTickMaxTicks })
                Check(Array.TrueForAll(a, delegate(long x){return x==0;}), "clear recorded values");
            Check(s.tickSectionHeapFirstFrame==-1 && s.tickSectionHeapLastFrame==-1 && s.tickSectionHeapFrames==0 &&
                s.tickSectionHeapReads==0 && s.tickSectionHeapProbeTicks==0 && s.tickSectionHeapStart==lastStart, "window reset sentinels");
            Check(line==s.tickSectionLine && worldLine==s.worldTickLine && hist==s.tickSectionHistogram && world==s.worldTickHistogram &&
                s.tickSectionDetailLines==mainBudget && s.worldTickDetailLines==worldBudget, "reuse buffers and lifetime budgets");
            Check(p.tickTail!=q.tickTail && f==s.floorTrace && f!=q.tickTail.floorTrace && q.tickTail.tickSectionSamples[0]==1 &&
                q.tickTail.worldTickSamples[1]==(enabled ? 1 : 0),"reset isolates plugin and floor trace instances");
            Check(f.Active && f.Dispatch[42]==1, "timing reset must leave the floor transition in progress");
            p.TraceFloorTransition("done",true);
            Check(!f.Active && p.lines[p.lines.Count-1].Contains("stage=done terminal=True") &&
                p.lines[p.lines.Count-1].Contains("dispatchTypes=[2A:1]"), "floor transition output retains its plugin adapter");
            GC.Native=true; p.Hot(8192);
            long before=System.GC.GetAllocatedBytesForCurrentThread(); p.Hot(65536);
            long bytes=System.GC.GetAllocatedBytesForCurrentThread()-before;
            Check(bytes==0 && s.tickSectionSamples[0]==73728 && s.worldTickSamples[1]==(enabled ? 73728 : 0) &&
                s.tickSectionHeapReads==(enabled ? 147456 : 0),"warmed real GC/Stopwatch observer pairs: " + bytes + " B");
            return "W16-12 " + (enabled ? "On" : "Off") + " PASS C#5 in-memory checks=" + checks +
                " warmed=65536 tick+world pairs allocated=" + bytes + "B";
        }
    }
}
'@
$oldCulture = [Globalization.CultureInfo]::CurrentCulture
$oldWorld,$oldAlloc,$oldBudget = $env:ETGM_TICK_WORLD,$env:ETGM_TICK_ALLOC,$env:ETGM_TICK_DETAIL_LINES
try {
    $enabled = $Mode -eq 'On'
    $env:ETGM_TICK_WORLD = $env:ETGM_TICK_ALLOC = $(if ($enabled) { '1' } else { '0' })
    $env:ETGM_TICK_DETAIL_LINES = $(if ($enabled) { '45' } else { '4001' })
    $code = $fixture.Replace('__BASES__',$plugin.BaseList.ToString()).Replace('__ADAPTERS__',$members).
        Replace('__WIRE_KEY__',$key[0].ToString()) + [Environment]::NewLine + $target.ToString() + [Environment]::NewLine + $floor.ToString()
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
    [EtgMultiplayer.EtgMultiplayerPlugin]::Run($enabled)
} finally {
    [Globalization.CultureInfo]::CurrentCulture = $oldCulture
    $env:ETGM_TICK_WORLD,$env:ETGM_TICK_ALLOC,$env:ETGM_TICK_DETAIL_LINES = $oldWorld,$oldAlloc,$oldBudget
}
