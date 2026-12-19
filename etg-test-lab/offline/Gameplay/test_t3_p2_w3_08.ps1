#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$weapons = Join-Path $src 'Gameplay/ItemsAndOther/Weapons'
$owner = Join-Path $weapons 'EtgMultiplayerWeaponOperationReplayCore.cs'
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$keys = 'gunVfxOverrideAddress|localOperationId|localSecondaryOperationId|reloadScenePendingBits|reloadScenePendingGun|remoteGunOperationResets|remoteGunVfxReplay|remoteReloadCancelSkips|weaponFailureLogAt' -split '\|'
$pattern = '\b(' + ($keys -join '|') + ')\b|\\[uU]'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
$projection = @{}
function Audit([string]$source,[string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($source,$opts,$path)
    $name = [IO.Path]::GetFileNameWithoutExtension($path)
    if ($name -in 'EtgMultiplayerWeaponsState','EtgMultiplayerWeapons','EtgMultiplayerWeaponReloadScene',
        'EtgMultiplayerWeaponRemoteOperation','EtgMultiplayerWeaponNativeVfx','EtgMultiplayerWeaponRemoteVisual',
        'EtgMultiplayerWeaponDescriptorWire','EtgMultiplayerPlayerMeshes','EtgMultiplayerMod','EtgMultiplayerWeaponOperationReplayCore') {
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
        $projection[$name] = $tree.GetRoot().Members[0].Members[0]
    }
    if ($source -cnotmatch $pattern) { return }
    $root = $tree.GetRoot()
    $core = $null
    if ($path -eq $owner) {
        $core = $root.Members[0].Members[0]
        if ($core.Identifier.ValueText -cne 'WeaponOperationReplayCore' -or $core.Modifiers.ToString() -ne 'internal sealed') {
            throw 'Wrong owner'
        }
        $actual = foreach ($m in $core.Members) {
            if ($m -is [FieldDeclarationSyntax]) {
                if ($m.Modifiers.ToString() -cne 'private' -or
                    $m.Declaration.Type.ToString() -cnotin 'ushort','uint','Gun','byte','long','Action<int>','float') {
                    throw "Exposed/shared/unexpected field: $m"
                }
                foreach ($v in $m.Declaration.Variables) {
                    if ($null -ne $v.Initializer) { throw "Unexpected initial value: $v" }
                    $v.Identifier.ValueText
                }
            } elseif ($m -is [MethodDeclarationSyntax]) {
                if ($m.ReturnType.ToString() -cnotin 'byte','void','bool' -or $m.ParameterList.ToString() -match '\b(ref|out)\b') {
                    throw "Unexpected command: $m"
                }
            } elseif ($m -isnot [PropertyDeclarationSyntax] -or $m.Type.ToString() -cnotin 'ushort','uint','byte','long','float' -or
                      $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.ValueText -ne 'get') {
                throw "Mutable surface: $m"
            }
        }
        if ($actual.Count -ne 9 -or (Compare-Object $keys $actual -CaseSensitive)) { throw 'Wrong private field set' }
    }
    # No external reader needs a facade: reject even reads and redeclarations.
    foreach ($token in $root.DescendantTokens()) {
        if ($token.ValueText -cnotin $keys) { continue }
        if ($null -eq $core -or !$core.Span.Contains($token.Span)) { throw "External access: $path $token" }
        foreach ($n in $token.Parent.Ancestors()) {
            if ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -in 'ref','out') { throw "Field escape: $token" }
        }
    }
    foreach ($trivia in $root.DescendantTrivia()) {
        if ($trivia.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $trivia.ToString() -cmatch $pattern) {
            throw "Review excluded branch: $path"
        }
    }
}
foreach ($file in $files) { Audit ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
$negative = 's.localOperationId++;','F(ref s.localSecondaryOperationId);','F(out s.reloadScenePendingGun);',
    's.reloadScenePendingBits |= 1;','s.\u0077eaponFailureLogAt = 4;','s.remoteGunVfxReplay = null;'
foreach ($bad in $negative) {
    try { Audit "class Outside { void Bad() { $bad } }" 'negative.cs' }
    catch { if ($_.Exception.Message -like 'External access:*') { continue }; throw }
    throw "Missed negative: $bad"
}
function Part($unit,$id,$nested) {
    $type = $projection["EtgMultiplayer$unit"]
    if ($nested) {
        $owners = @($type.Members | Where-Object { $_ -is [TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $nested })
        if ($owners.Count -ne 1) { throw "Expected exactly one $unit.$nested, got $($owners.Count)" }
        $type = $owners[0]
    }
    $hits = @(foreach ($member in $type.Members) {
        if ($member -is [FieldDeclarationSyntax]) {
            foreach ($v in $member.Declaration.Variables) { if ($v.Identifier.ValueText -ceq $id) { $member.ToString() } }
        } elseif ($member.Identifier.ValueText -ceq $id) { $member.ToString() }
    })
    if ($hits.Count -ne 1) { throw "Expected exactly one $unit.$id, got $($hits.Count)" }
    $hits[0]
}
function Ordered($text,[string[]]$fragments) {
    $at = 0
    foreach ($fragment in $fragments) {
        $at = $text.IndexOf($fragment,$at,[StringComparison]::Ordinal)
        if ($at -lt 0) { throw "Missing or misordered: $fragment" }
        $at += $fragment.Length
    }
}
$count = 0
foreach ($m in $projection.EtgMultiplayerWeaponsState.Members) {
    if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(static|const)\b') {
        $count += $m.Declaration.Variables.Count
    }
}
if ((Part WeaponsState operationReplay) -cne 'internal readonly WeaponOperationReplayCore operationReplay = new WeaponOperationReplayCore();') {
    throw 'Each state must own exactly one core'
}
Ordered (Part WeaponOperationReplayCore ClearLocalVfx) @('BeginVfxSample();','ClearPendingReload();')
Ordered (Part WeaponOperationReplayCore BeginVfxSample) @('gunVfxOverrideAddress = 0u;')
Ordered (Part WeaponOperationReplayCore ClearPendingReload) @('reloadScenePendingGun = null;', 'reloadScenePendingBits = 0;')
Ordered (Part WeaponRemoteVisual ClearLocalGunVfxQueues) @('gunVfxEvents.Clear();','secondaryGunVfxEvents.Clear();',
    'operationReplay.ClearLocalVfx();','port.ResetLocalAim();')
Ordered ([IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerShooterContactCue.cs'))) @('internal void ResetLocalAim() { owner.ResetLocalAimDeadzoneState(); }')
Ordered (Part Weapons InstallGunPresentationHooks) @('operationReplay.BindReplay(ReplayRemoteGunVfx);','remoteGunVfxRetire = RetireRemoteGunVfx;')
Ordered ([IO.File]::ReadAllText((Join-Path $src 'Runtime/EtgMultiplayerMod.cs'))) @('InstallGunPresentationHooks(h);','operationReplay.BindReplay(ReplayRemoteHandGunVfx);')
Ordered (Part WeaponsState WeaponDescriptorPublicationCore) @('now >= owner.operationReplay.FailureLogAt','weaponDescriptorFailSuppressed = 0;', 'owner.operationReplay.RecordFailureLog(now);','plugin.LogDescriptor("WEAPON: descriptor failed')
Ordered $projection.EtgMultiplayerWeapons.ToString() @('operationReplay.UpdatePhase(weaponsState, false, phase, gun)',
    'operationReplay.UpdatePhase(weaponsState, true, secondaryPhase, secondary)',
    'DrainGunVfxEvents(gunInHand, phase)','DrainSecondaryGunVfxEvents(secondaryInHand, secondaryPhase)',
    'operationReplay.SampleShot(weaponsState, false, gunInHand, phase, primaryBefore)',
    'operationReplay.SampleShot(weaponsState, true, secondaryInHand, secondaryPhase, secondaryBefore)',
    'WeaponMuzzleOverrideOffset, weaponsState.operationReplay.OverrideAddress',
    'WeaponPhaseOffset + 1, weaponsState.operationReplay.PrimaryId',
    'WeaponSecondaryOffset + 11, weaponsState.operationReplay.SecondaryId')
Ordered $projection.EtgMultiplayerWeaponRemoteVisual.ToString() @('operationReplay.Replay(slot);','operationReplay.Replay(~slot);')
# W12-06 moved the phase and casing routines, not their per-instance diagnostic sites.
$playback = $projection.EtgMultiplayerWeaponRemoteOperation
if ($playback.Identifier.ValueText -cne 'RemoteGunOperationPlayback' -or
    $playback.Modifiers.ToString() -cne 'internal static') { throw 'Wrong remote operation owner' }
foreach ($site in @(@('RecordOperationReset',4),@('RecordReloadCancelSkip',3))) {
    if ([regex]::Matches($playback.ToString(), ('operationReplay\.' + $site[0] + '\(\)')).Count -ne $site[1]) {
        throw "Changed playback $($site[0]) sites"
    }
}
$sites = $projection.Values -join ' '
foreach ($method in 'RecordOperationReset','RecordReloadCancelSkip') {
    if ([regex]::Matches($sites,"operationReplay\.$method\(\)").Count -ne 5) { throw "Changed $method sites" }
}
"Roslyn: src=$($files.Count) state fields=142->$count core=9 external writes/ref/out=0/0/0 mutable escapes=0 negatives=$($negative.Count)"

# Compile the descriptor algorithm under its real owner, reached through the plugin's ref-forwarder.
$descriptor = $projection.EtgMultiplayerWeaponDescriptorWire
if ($descriptor.Identifier.ValueText -cne 'WeaponDescriptorFlow' -or $descriptor.Modifiers.ToString() -cne 'internal static' -or
    $projection.EtgMultiplayerPlayerMeshes.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { throw 'Wrong descriptor flow or host' }
$portAlias = @($descriptor.Parent.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Port' })
if ($portAlias.Count -ne 1) { throw 'Expected descriptor port alias' }

# Execute real phase, shadow shot, native event, clear and log paths with scene dependencies stubbed.
$source = @(
[IO.File]::ReadAllText($owner)
'namespace EtgMultiplayer {'
$portAlias[0].ToString()
@'
    using System.Collections.Generic;
    using System.Globalization;
    class Gun {
        public bool IsFiring, IsReloading;
        public int PickupObjectId;
        public ProjectileModule DefaultModule;
    }
    class ProjectileModule { public enum ShootStyle { SemiAutomatic } public ShootStyle shootStyle; }
    class Projectile {}
    class PlayerController { public Gun CurrentGun, CurrentSecondaryGun; }
    class GameManager { public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer = new PlayerController(); }
    static class Time {
        internal static int frameCount;
        internal static bool fail;
        static float now;
        internal static float unscaledTime { get { if (fail) throw new InvalidOperationException(); return now; } set { now=value; } }
    }
    internal sealed class EtgMultiplayerWeaponsState {
'@
foreach ($f in 'operationReplay','primaryShot','lastLocalPhase','lastSecondaryPhase','localPhaseStartedAt','gunVfxEvents',
    'secondaryGunVfxEvents','gunVfxDropped','reloadSceneCaptured','reloadSceneDropped','reloadSceneDeferred',
    'reloadSceneCoalesced','reloadScenePendingDropped','reloadSceneLogs') { Part WeaponsState $f }
'} internal static class WeaponDescriptorFlow {'
Part WeaponDescriptorWire UpdateOperation
'} public class EtgMultiplayerPlugin {'
'internal struct WeaponDescriptorPort {'
Part PlayerMeshes PhaseIdle WeaponDescriptorPort
Part PlayerMeshes owner WeaponDescriptorPort
Part PlayerMeshes WeaponDescriptorPort WeaponDescriptorPort
'internal EtgMultiplayerWeaponsState State { get { return owner.weaponsState; } }'
'internal void ResetLocalAim() { owner.ResetLocalAimDeadzoneState(); }'
'}'
foreach ($f in 'weaponsState','PhaseIdle','PhaseFire','PhaseThrowPrep','ShadowShotBit','ShadowShotHand','FlagFireCaptured',
    'FlagFinalPool','FlagCriticalPool','FlagEmptyReload','FlagLifeOrbRelease','GunVfxFireNormal','GunVfxFireFinal','GunVfxFireCritical',
    'GunVfxReloadNormal','GunVfxReloadEmpty','GunVfxLifeOrbRelease','GunVfxFireOverride','GunVfxEventsPerSample','ReloadSceneLogLimit') {
    Part Weapons $f
}
foreach ($m in 'ShadowShotPulse','UpdateOperation','LogWeaponFailure') { Part PlayerMeshes $m }
foreach ($m in 'GunVfxEvent','DrainGunVfxEvents','DrainSecondaryGunVfxEvents') { Part WeaponNativeVfx $m }
Part WeaponReloadScene QueueReloadSceneEvent
Part WeaponRemoteVisual ClearLocalGunVfxQueues
'private void ClearLocalGunVfxQueues() { ClearLocalGunVfxQueues(new WeaponDescriptorPort(this)); }'
@'
    bool sessionStarted = true;
    int logs;
    static int checks;
    static void Check(bool ok,string label) { checks++; if (!ok) throw new Exception(label); }
    static bool ShadowShotRequiresAuthoritativeRelay(Projectile p) { return false; }
    static string ReloadSceneCaseFor(int id) { return "case"; }
    void LogBoth(string text) { logs++; }
    void ResetLocalAimDeadzoneState() {
        var c=weaponsState.operationReplay;
        Check(c.OverrideAddress==0 && c.PendingFor(null) && c.PendingBits==0,"clear precedes aim reset");
    }
    static void Defaults(WeaponOperationReplayCore c) {
        Check(c.PrimaryId==0 && c.SecondaryId==0 && c.OverrideAddress==0,"initial ids/address");
        Check(c.PendingFor(null) && c.PendingBits==0 && c.OperationResets==0 && c.CancelSkips==0 && c.FailureLogAt==0,"initial pending/metrics");
        c.Replay(33);
    }
    public static int Run() {
        var a=new EtgMultiplayerPlugin();
        var b=new EtgMultiplayerPlugin();
        var s=a.weaponsState;
        var c=s.operationReplay;
        var other=b.weaponsState.operationReplay;
        Defaults(c); Defaults(other);
        var g=new Gun { IsFiring=true, PickupObjectId=14, DefaultModule=new ProjectileModule { shootStyle=ProjectileModule.ShootStyle.SemiAutomatic } };
        var h=new Gun();
        GameManager.Instance.PrimaryPlayer.CurrentGun=g;
        GameManager.Instance.PrimaryPlayer.CurrentSecondaryGun=h;
        for (int i=0;i<65535;i++) c.AdvancePrimary();
        Check(c.PrimaryId==65535 && c.SecondaryId==0,"primary independent");
        c.AdvancePrimary();
        for (int i=0;i<65535;i++) c.AdvanceSecondary();
        Check(c.PrimaryId==1 && c.SecondaryId==65535,"primary skips zero");
        c.AdvanceSecondary();
        Check(c.PrimaryId==1 && c.SecondaryId==1,"secondary skips zero");
        Time.unscaledTime=5;
        Check(c.UpdatePhase(s,false,PhaseFire,g)==1 && c.PrimaryId==2 && c.SecondaryId==1 && s.localPhaseStartedAt==5,"phase primary writeback");
        Check(c.UpdatePhase(s,false,PhaseFire,g)==0 && c.PrimaryId==2,"unchanged phase");
        Check(c.UpdatePhase(s,true,PhaseReload,h)==1 && c.SecondaryId==2 && s.lastSecondaryPhase==PhaseReload && s.secondaryPhaseStartedAt==5,"phase secondary writeback");
        Time.fail=true;
        try { c.UpdatePhase(s,false,PhaseReload,g); throw new Exception("expected clock failure"); }
        catch(InvalidOperationException) { Check(c.PrimaryId==3 && s.lastLocalPhase==PhaseFire,"exceptional writeback"); }
        finally { Time.fail=false; }
        var p=new Projectile();
        Time.frameCount=7;
        s.primaryShot.Begin(g,p); s.secondaryShot.Begin(h,p);
        Check(s.primaryShot.Confirm(g,p) && s.secondaryShot.Confirm(h,p),"confirmed");
        Check(c.SampleShot(s,false,g,PhaseIdle,3)==128 && c.PrimaryId==4 && c.SecondaryId==2,"shot primary");
        Check(c.SampleShot(s,true,h,PhaseFire,2)==128 && c.SecondaryId==3 && c.PrimaryId==4,"shot secondary");
        Check(c.SampleShot(s,true,h,PhaseFire,3)==128 && c.SecondaryId==3,"pulse replay no increment");
        a.QueueReloadSceneEvent(g,1,"spawn");
        g.IsReloading=true;
        a.QueueReloadSceneEvent(g,1,"spawn");
        a.QueueReloadSceneEvent(g,2,"dig");
        Check(c.PrimaryId==5 && c.PendingBits==3 && c.PendingFor(g) && s.reloadSceneCaptured==2 && s.reloadSceneCoalesced==1,"capture/coalesce");
        s.gunVfxEvents.Enqueue(new GunVfxEvent { gun=g, kind=GunVfxFireOverride, overrideAddress=77 });
        Check(a.DrainGunVfxEvents(g,PhaseFire)==28 && c.PrimaryId==6 && c.OverrideAddress==77 && s.reloadSceneDeferred==1 && c.PendingBits==3,"fire defers bits");
        Check(a.DrainGunVfxEvents(g,PhaseIdle)==192 && c.OverrideAddress==0 && c.PendingFor(null) && c.PendingBits==0,"publish both bits once");
        s.secondaryGunVfxEvents.Enqueue(new GunVfxEvent { gun=h, kind=GunVfxFireNormal });
        Check(a.DrainSecondaryGunVfxEvents(h,PhaseFire)==4 && c.SecondaryId==4 && c.PrimaryId==6,"secondary event");
        a.QueueReloadSceneEvent(g,1,"spawn");
        GameManager.Instance.PrimaryPlayer.CurrentGun=h;
        a.QueueReloadSceneEvent(h,2,"dig");
        Check(s.reloadScenePendingDropped==1 && c.PendingFor(h) && c.PendingBits==2,"gun change");
        Check(a.DrainGunVfxEvents(null,PhaseIdle)==0 && c.PendingFor(null) && c.PendingBits==0 && s.gunVfxDropped==1,"empty hand");
        int seen=0;
        c.BindReplay(delegate(int slot) { seen=slot; });
        c.Replay(2); Check(seen==2,"primary replay");
        c.BindReplay(delegate(int slot) { seen=slot*2; throw new Exception(); });
        c.Replay(~2); Check(seen==-6,"rebind/secondary/exception");
        c.RecordOperationReset(); c.RecordReloadCancelSkip(); c.RecordReloadCancelSkip();
        c.RecordFailureLog(5f);
        int before=a.logs;
        Time.unscaledTime=6.999f; a.LogWeaponFailure("test",null);
        Check(a.logs==before && c.FailureLogAt==7f,"shared throttle before threshold");
        Time.unscaledTime=7; a.LogWeaponFailure("test",null);
        Check(a.logs==before+1 && c.FailureLogAt==9f,"2s equality");
        c.CaptureFireOverride(98); c.CaptureReload(h,3);
        s.gunVfxEvents.Enqueue(new GunVfxEvent()); s.secondaryGunVfxEvents.Enqueue(new GunVfxEvent());
        a.ClearLocalGunVfxQueues();
        Check(s.gunVfxEvents.Count==0 && s.secondaryGunVfxEvents.Count==0 && c.PrimaryId==7 && c.SecondaryId==4,"queues only");
        Check(c.OperationResets==1 && c.CancelSkips==2 && c.FailureLogAt==9,"lifetime diagnostics");
        c.Replay(5); Defaults(other);
        Check(seen==10,"binding survives reset and stays isolated");
        return checks;
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W3-08: C#5 in-memory checks=$checks isolation/defaults, both hands/wrap/ref, pending/clear order, replay/stats/2s"
