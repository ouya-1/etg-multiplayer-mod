#requires -Version 7.0
# D10: only compile an offline policy/entry-shell fixture, never the mod.
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$file='src/Session/EtgMultiplayerDifficultyModes.cs'
$pin='c549c3c28d5e194968ee9eebbc95827a9c33b554'
$policyPath=Join-Path $root $file
$ctx=Join-Path $root 'src/Runtime/EtgPluginContext.cs'
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Types([string]$s) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "Syntax: $d" } }
    $tree.GetRoot().Members[0].Members
}
function Member($parent,$name) {
    $result=@($parent.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($result.Count -ne 1) { throw "Missing or duplicate: $name" }; $result[0]
}
function Tok($node) { ($node.DescendantTokens() | ForEach-Object Text) -join ' ' }
function Same($a,$b) { if ($a -cne $b) { throw 'pinned contract mismatch' } }
$base=(& git --no-lazy-fetch -C $root show ($pin+':'+$file)) -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'Pinned D10 source unavailable' }
$prev=@(Types $base)
$next=@(Types ([IO.File]::ReadAllText($policyPath)))
$plugin=$next | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}
$old=$prev | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}
$helper=$next | Where-Object {$_.Identifier.ValueText -ceq 'ChallengeSessionPolicy'}
Same (Tok $prev[0]) (Tok $next[0])
foreach ($name in 'ChallengeAttemptTranspiler','ChallengeSaveTranspiler','ConsumeChallengeRootMark','MarkChallengeRootSkipAttemptIncrement') {
    Same (Tok (Member $plugin $name)) (Tok (Member $old $name))
}
$reg=Member $plugin 'RegisterDifficultyModesPatches'
$ref=Member $old 'RegisterDifficultyModesPatches'
$stmts=@($reg.Body.Statements); $baseStmts=@($ref.Body.Statements | ForEach-Object { Tok $_ })
Same ($reg.ParameterList.ToString()) ($ref.ParameterList.ToString())
Same (Tok $stmts[0]) 'if ( difficultyModeRole == null ) difficultyModeRole = CreateSessionRoleView ( ) ;'
$actions=@($stmts | Select-Object -Skip 1 | ForEach-Object { Tok $_ })
# The plugin's rule-card wrapper is bypassed by normal board layout.
$expected = $baseStmts.Clone()
$expected[5] = $baseStmts[5].Replace('"LayoutRuleCard"', '"LayoutSteamBoard"')
function VerifyHooks($candidate) { Same ($expected -join '|') ($candidate -join '|') }
VerifyHooks $actions
if ($baseStmts.Count -ne 6) { throw 'Expected selector, iterator guard and four ordered patches' }
function MustReject($candidate) {
    try { VerifyHooks $candidate } catch { if ($_.Exception.Message -ceq 'pinned contract mismatch') { return }; throw }
    throw 'Accepted bad hook contract'
}
$swapped=$actions.Clone(); $swapped[2],$swapped[3]=$swapped[3],$swapped[2]; MustReject $swapped
MustReject ($actions[0..4]); MustReject ($actions + $actions[5])
$guard=$actions.Clone(); $guard[1]=$guard[1].Replace('c__Iterator0','c__Iterator1'); MustReject $guard
MustReject $baseStmts
$kinds=($helper.Modifiers | ForEach-Object Text) -join ' '
Same $kinds 'internal static'
$roleField=@($plugin.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'difficultyModeRole' })
if ($roleField.Count -ne 1) { throw 'Missing per-instance difficulty role' }
Same (Tok $roleField[0]) 'private IEtgSessionRoleView difficultyModeRole ;'
$source=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerSession.cs'))
$session=(Types $source) | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}
$protocol=[IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerProtocol.cs'))
if ($protocol -cnotmatch 'public const byte Revision = 255;') { throw 'Unexpected wire revisions' }

$fixture=@"
using System;
namespace EtgMultiplayer {
$($helper.ToString())
enum ChallengeModeType { Off, On }
static class ChallengeManager { internal static ChallengeModeType ChallengeModeType; }
struct RunDifficultyRules {
    internal const byte FlagTurbo = 32;
    internal byte flags;
    internal bool HasFlag(byte bit) { return (flags & bit) != 0; }
}
class EtgMultiplayerPlugin {
    $($roleField[0].ToString())
    $((Member $session 'CreateSessionRoleView').ToString())
    $((Member $session 'SessionRoleView').ToString())
    $((Member $plugin 'ChallengeClientTurboPostfix').ToString())
    $((Member $plugin 'ApplyOfflinePlayerChallenge').ToString())
    void Bind() { $($stmts[0].ToString()) }
    enum LinkState { Idle, Connected }
    LinkState link=LinkState.Idle;
    int hostFloorCounter=0, myFloor=0;
    byte mySlot=0;
    bool IsClient, hosting, sessionStarted, hasLockedFloorDifficulty, challengeTurboMirror;
    uint sessionEpoch, challengeTurboEpoch;
    RunDifficultyRules activeFloorDifficultyRules;
    static EtgMultiplayerPlugin Instance;
    static int checks;
    static void Test(bool result, string name) { if (!result) throw new Exception(name); ++checks; }
    static bool Turbo(bool value) { ChallengeClientTurboPostfix(ref value); return value; }
    static bool Save() {
        ChallengeManager.ChallengeModeType=ChallengeModeType.Off;
        ApplyOfflinePlayerChallenge(ChallengeModeType.On);
        return ChallengeManager.ChallengeModeType==ChallengeModeType.On;
    }
    public static int Main() {
        Test(!Turbo(false) && Turbo(true) && Save(), "null plugin");
        var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin();
        p.Bind(); var first=p.difficultyModeRole; q.Bind(); p.Bind();
        Test(ReferenceEquals(first,p.difficultyModeRole) && !ReferenceEquals(first,q.difficultyModeRole), "per-instance cold binding");
        q.IsClient=true; q.sessionStarted=true; q.sessionEpoch=17;
        q.challengeTurboEpoch=17; q.challengeTurboMirror=true;
        // Explicit independent role cases: idle, offline-started, host lobby,
        // host started, client lobby, client started. Idle is not a client.
        for (int role=0; role<6; ++role) {
            p.sessionStarted=(role&1)!=0; p.hosting=role==2 || role==3; p.IsClient=role==4 || role==5;
            for (int kind=0; kind<4; ++kind) for (int bits=0; bits<16; ++bits) {
                p.sessionEpoch=kind==0 ? 0u : 17u;
                p.challengeTurboEpoch=kind<=1 ? 0u : kind==2 ? 18u : 17u;
                bool original=(bits&1)!=0, mirror=(bits&2)!=0, locked=(bits&4)!=0, floor=(bits&8)!=0;
                p.challengeTurboMirror=mirror; p.hasLockedFloorDifficulty=locked;
                p.activeFloorDifficultyRules.flags=(byte)(floor ? 32 : 1);
                Instance=p;
                bool expected=role!=5 ? original : kind==3 ? mirror : locked ? floor : original;
                Test(Turbo(original)==expected,"turbo role/epoch/lock priority");
                Test(Save()==(role==0),"online save write");
                Instance=q; Test(Turbo(false) && !Save(),"wrong instance");
            }
        }
        var mi=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        if (mi==null) throw new Exception("Allocation counter unavailable");
        var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),mi);
        for (int i=0;i<2048;++i) { Turbo(false); Save(); }
        bytes(); long start=bytes();
        for (int i=0;i<100000;++i) { Turbo(false); Save(); }
        long delta=bytes()-start; Test(delta==0,"managed allocations: "+delta);
        Console.WriteLine("D10 PASS checks="+checks+" two live roles; 100000 warm pairs bytes="+delta);
        return 0;
    }
} }
"@
$scratch=Join-Path ([IO.Path]::GetTempPath()) ('etgm-p3b10-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $scratch -ErrorAction Stop
$cs=Join-Path $scratch 'Fixture.cs'; $exe=Join-Path $scratch 'Fixture.exe'; $dll=Join-Path $scratch 'Offline.dll'
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
try {
    [IO.File]::WriteAllText($cs,$fixture)
    & $csc /noconfig /nologo /langversion:5 /optimize+ /warnaserror+ /target:exe "/out:$exe" $ctx $cs
    if ($LASTEXITCODE) { throw "Fixture compiler exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Fixture exit $LASTEXITCODE" }
    & $csc /noconfig /nologo /langversion:5 /warnaserror+ /target:library /define:ETGM_DIFFICULTY_OFFLINE_TEST "/out:$dll" $policyPath
    if ($LASTEXITCODE) { throw "Offline-only compiler exit $LASTEXITCODE" }
    'D10 source/ABI shells: four hooks verified, five hook mutation negatives rejected, C#5 /offline compiled; wire 255; native=false'
} finally {
    foreach ($owned in $cs,$exe,$dll) { [IO.File]::Delete($owned) }
    [IO.Directory]::Delete($scratch,$false)
}
