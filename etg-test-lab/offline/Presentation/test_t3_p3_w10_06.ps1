# Run the real clock, geometry, probe and presentation forwarders; stub only the Unity GUI and inputs.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Source($rel) { [IO.File]::ReadAllText((Join-Path $root $rel)) }
$clock = Source 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerClock.cs'
$presentation = Source 'src/Presentation/EtgMultiplayerModPresentationUi.cs'
$clockHost = Source 'src/Presentation/EtgMultiplayerCorpsePresentation.cs'
$geometry = Source 'src/Presentation/EtgMultiplayerHudCorner.cs'
$probe = Source 'etg-test-lab/probes/RealPlayClock.cs'
$probeTests = Source 'etg-test-lab/probes/ProbeClockTests.cs'
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Syntax($s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$options)
    if (@($tree.GetDiagnostics()).Count) { throw "C#5 syntax: $($tree.GetDiagnostics())" }
    $tree.GetRoot()
}
$ns=(Syntax $clock).Members[0]
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $ns.Members[0].Identifier.ValueText -cne 'HudClock' -or ($ns.Members[0].Modifiers.Text -join ' ') -cne 'internal sealed') {
    throw 'Expected only the independent sealed clock'
}
$ui=(Syntax $presentation).Members[0].Members[0]
$plugin=@((Syntax $clockHost).DescendantNodes().Where({$_.GetType().Name -ceq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Members.Identifier.ValueText -ccontains 'DrawSystemClock'}))[0]
function Member($owner,$id) {
    $hit=@($owner.Members.Where({$_.Identifier.ValueText -ceq $id -or $_.Declaration.Variables.Identifier.ValueText -ccontains $id}))
    if ($hit.Count -ne 1) { throw "Missing/ambiguous presentation adapter: $id" }
    $hit[0].ToString()
}
$members = foreach ($id in 'suppressSystemClock','networkPresentationUi','DrawSystemClock','DrawSystemClockAboveSeqPast') {
    Member $plugin $id
}
$flow = foreach ($id in 'hudClock','DrawSystemClock','DrawSystemClockAboveSeqPast') { Member $ui $id }
$uiHost=@($plugin.Members.Where({$_.Identifier.ValueText -ceq 'NetworkUiHost'}))[0]
$port = foreach ($id in 'owner','NetworkUiHost','OverlayVisible','suppressSystemClock','sessionStarted','hosting','versionBadgeTailState') {
    Member $uiHost $id
}
$members += "internal struct NetworkUiHost { " + ($port -join [Environment]::NewLine) + " }"
$fixture=@'
namespace EtgMultiplayer {
    internal sealed class VersionBadge { internal float hudCornerShift; }
    public partial class EtgMultiplayerPlugin {
        private enum SeqPastOverlayPhase { Hidden, Showing }
        private SeqPastOverlayPhase seqPastOverlayPhase;
        private bool sessionStarted, hosting;
        private readonly VersionBadge versionBadgeTailState = new VersionBadge();
        // ADAPTERS
        static int n;
        static void Check(bool ok, string label) {
            if (!ok) throw new Exception(label);
            ++n;
        }
        public static int RunClock() {
            var owner = new EtgMultiplayerPlugin();
            var second = new EtgMultiplayerPlugin();
            var at = typeof(HudClock).GetMethod("DrawSystemClockAt", BindingFlags.NonPublic | BindingFlags.Instance);
            Check(at != null && !Object.ReferenceEquals(owner.networkPresentationUi.hudClock,second.networkPresentationUi.hudClock),"per-owner clock");
            DateTimeOffset stamp=new DateTimeOffset(2026,12,18,1,23,45,678,TimeSpan.FromHours(8));
            Event.current=new Event {type=EventType.Repaint}; Screen.width=960; Screen.height=540;
            var color = new Color(.2f,.3f,.4f,.5f); var content = new Color(.1f,.3f,.8f,.9f);
            GUI.color=color; GUI.contentColor=content; GUI.matrix=new Matrix4x4 {value=36}; GUI.depth=73;
            Func<bool> restored=delegate {return GUI.color.Equals(color) && GUI.contentColor.Equals(content) && GUI.matrix.value==36 && GUI.depth==73;};
            at.Invoke(owner.networkPresentationUi.hudClock,new object[]{stamp,true,true,owner.versionBadgeTailState});
            Check(GUI.text=="H 01:23:45.678" && restored(),"host/time and GUI restore");
            string cached=GUI.text; GUIStyle style=GUI.style;
            at.Invoke(owner.networkPresentationUi.hudClock,new object[]{stamp.AddTicks(9999),true,true,owner.versionBadgeTailState});
            Check(Object.ReferenceEquals(cached,GUI.text) && Object.ReferenceEquals(style,GUI.style),"same millisecond and role reuse");
            at.Invoke(owner.networkPresentationUi.hudClock,new object[]{stamp,true,false,owner.versionBadgeTailState});
            Check(GUI.text=="C 01:23:45.678" && !Object.ReferenceEquals(cached,GUI.text),"role invalidates cache");
            at.Invoke(owner.networkPresentationUi.hudClock,new object[]{stamp,false,true,owner.versionBadgeTailState});
            Check(GUI.text=="01:23:45.678","offline");
            at.Invoke(owner.networkPresentationUi.hudClock,new object[]{stamp.AddMilliseconds(1),false,false,owner.versionBadgeTailState});
            Check(GUI.text=="01:23:45.679","millisecond invalidates cache");
            at.Invoke(second.networkPresentationUi.hudClock,new object[]{stamp,true,true,second.versionBadgeTailState});
            Check(!Object.ReferenceEquals(cached,GUI.text) && !Object.ReferenceEquals(style,GUI.style),"isolated text/style");
            int labels=GUI.labels, backgrounds=GUI.backgrounds;
            Event.current=null; owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"null event");
            Event.current=new Event {type=EventType.Layout}; owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"layout");
            Event.current.type=EventType.Repaint;
            Screen.width=131; Screen.height=32; owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"width gate");
            Screen.width=132; Screen.height=31; owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"height gate");
            Screen.height=32; owner.suppressSystemClock=true; owner.DrawSystemClock(); owner.DrawSystemClockAboveSeqPast();
            Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"probe suppression both paths");
            owner.suppressSystemClock=false; owner.sessionStarted=true; owner.hosting=true;
            owner.DrawSystemClock();
            Check(GUI.labels==++labels && GUI.backgrounds==++backgrounds && GUI.text.StartsWith("H ") && GUI.bounds.x==6 && GUI.bounds.y==6 &&
                GUI.bounds.width==120 && GUI.bounds.height==20,"inclusive minimum and unshifted geometry");
            owner.seqPastOverlayPhase=SeqPastOverlayPhase.Showing; owner.hosting=false;
            owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"overlay owns normal draw");
            owner.versionBadgeTailState.hudCornerShift=88f; Screen.width=1920;
            owner.DrawSystemClockAboveSeqPast();
            Check(GUI.labels==++labels && GUI.backgrounds==++backgrounds && GUI.text.StartsWith("C ") &&
                GUI.bounds.x==1794 && GUI.bounds.y==94 && restored(),"overlay draws shifted clock");
            owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"normal overlay guard restored");
            GUI.fail=true; bool caught=false;
            try {owner.DrawSystemClockAboveSeqPast();} catch(InvalidOperationException) {caught=true;} finally {GUI.fail=false;}
            Check(caught && restored() && GUI.labels==labels && GUI.backgrounds==++backgrounds,"throw restores GUI");
            owner.DrawSystemClock(); Check(GUI.labels==labels && GUI.backgrounds==backgrounds,"throw restores overlay guard");
            owner.seqPastOverlayPhase=SeqPastOverlayPhase.Hidden; owner.sessionStarted=false; owner.DrawSystemClock();
            Check(GUI.text.Length==12 && GUI.labels==++labels && restored(),"ordinary offline draw resumes");
            return n;
        }
    }
}
'@
$fixture=$fixture.Replace('// ADAPTERS',($members -join [Environment]::NewLine))
$service = "namespace EtgMultiplayer { internal sealed class NetworkPresentationUi { " + ($flow -join [Environment]::NewLine) + " } }"
$inputs=@($geometry,$clock,$probe,$probeTests,$fixture,$service)
$usings=@($inputs | ForEach-Object {[regex]::Matches($_,'(?m)^using [^;]+;').Value} | Where-Object {$_} | Select-Object -Unique)
$bodies=@($inputs | ForEach-Object {$_ -creplace '(?m)^using [^;]+;', ''})
Add-Type -TypeDefinition (($usings+$bodies) -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/nowarn:0649'
if ([RealPlayProbe]::Main() -ne 0) { throw 'RealPlayClock ownership regression' }
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::RunClock()
Write-Host "W10-06 PASS clock=$n; C#5 in-memory, no game/pixel verification"
