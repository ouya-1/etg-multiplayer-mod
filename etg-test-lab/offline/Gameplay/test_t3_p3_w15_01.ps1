#requires -Version 7.0
# #3000: compile the real core, owner field and both read-only facades in memory.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$paths = @(
    'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopRecoveryInteractionCore.cs'
    'Session/EtgMultiplayerRecoveryCompletion.cs'
    'Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs'
    'Runtime/EtgMultiplayerMod.cs'
) | ForEach-Object { Join-Path (Join-Path $repo 'src') $_ }
$index = New-TestInputIndex -SourceFiles $paths
$type = 'EtgMultiplayer.EtgMultiplayerPlugin'
$core = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoopRecoveryInteractionCore'
$holder = Get-TestMember -Index $index -Id "F:$type.coopRecoveryInteraction"
$resume = Get-TestMember -Index $index -Id "P:$type.clientHostResumeRequired"
$panel = Get-TestMember -Index $index -Id "P:$type.panelOpen"
if ($core.Path -ne (Get-Item -LiteralPath $paths[0]).FullName -or
    $core.Node.Parent.Members.Count -ne 1 -or $core.Node.Parent.Parent.Members.Count -ne 1 -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed') { throw 'Expected a standalone internal sealed recovery core' }
if ($holder.Path -ne (Get-Item -LiteralPath $paths[1]).FullName -or
    ($holder.Node.DescendantTokens().Text -join '') -cne 'privatereadonlyCoopRecoveryInteractionCorecoopRecoveryInteraction=newCoopRecoveryInteractionCore();') {
    throw 'Expected the original per-plugin initializer in RecoveryCompletion'
}

$source = @(
    'using System; using System.Reflection;'
    [IO.File]::ReadAllText($paths[0])
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    $holder.Source
    $resume.Source
    $panel.Source
@'
    private static int checks;
    private static void Check(bool ok, string label) {
        if (!ok) throw new InvalidOperationException(label);
        ++checks;
    }
    // Inspect the private target in the fixture; production exposes no writable view.
    private void State(bool resume, int target, bool panel, string label) {
        var field = typeof(CoopRecoveryInteractionCore).GetField("localRescueTarget",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Check(clientHostResumeRequired == resume && (int)field.GetValue(coopRecoveryInteraction) == target &&
            panelOpen == panel, label);
    }
    public static int VerifyRecoveryInteraction() {
        var t = typeof(CoopRecoveryInteractionCore);
        const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.Public | BindingFlags.NonPublic;
        var fields = t.GetFields(all);
        Check(fields.Length == 3 && Array.TrueForAll(fields, delegate(FieldInfo f) { return f.IsPrivate && !f.IsStatic; }),
            "state is private and per instance");
        var views = t.GetProperties(all);
        Check(views.Length == 2 && Array.TrueForAll(views, delegate(PropertyInfo p) {
            return p.PropertyType == typeof(bool) && !p.CanWrite && !p.GetGetMethod(true).IsStatic;
        }), "views are readonly instance booleans");

        var first = new EtgMultiplayerPlugin();
        var second = new EtgMultiplayerPlugin();
        var a = first.coopRecoveryInteraction;
        var b = second.coopRecoveryInteraction;
        Check(!Object.ReferenceEquals(a, b), "distinct plugin boxes");
        first.State(false, -1, false, "first defaults");
        second.State(false, -1, false, "second defaults");
        Check(!a.TryBeginRescuePulse(-2), "idle negative pulse refused");
        first.State(false, -1, false, "idle negative does not write target");
        Check(a.TryBeginRescuePulse(2), "begin live target");
        a.RequireHostResume(); first.State(true, 2, false, "require preserves target");
        a.OpenNetworkPanel(); a.OpenNetworkPanel(); first.State(true, 2, true, "open idempotently");
        a.ForgetRescueTargetForSlot(1); first.State(true, 2, true, "unrelated departure");
        second.State(false, -1, false, "first did not touch second");
        Check(!b.TryBeginRescuePulse(-1), "second still idle");
        Check(b.TryBeginRescuePulse(0), "zero is a live slot");
        b.ToggleNetworkPanel(); second.State(false, 0, true, "toggle second on");
        a.ClearHostResumeRequirement(); first.State(false, 2, true, "clear resume leaves siblings");
        a.RequireHostResume(); a.CloseNetworkPanel(); a.CloseNetworkPanel();
        first.State(true, 2, false, "close leaves resume and target");
        a.ToggleNetworkPanel(); first.State(true, 2, true, "toggle on leaves siblings");
        a.ToggleNetworkPanel(); first.State(true, 2, false, "toggle off leaves siblings");
        Check(a.TryBeginRescuePulse(-1), "negative after a live target accepted");
        Check(!a.TryBeginRescuePulse(-1), "cancel accepted only once");
        first.State(true, -1, false, "pulse leaves resume and panel");
        Check(a.TryBeginRescuePulse(3), "new live target");
        a.ForgetRescueTargetForSlot(3); first.State(true, -1, false, "matching departure");
        Check(!a.TryBeginRescuePulse(-1), "no extra cancel after departure");
        second.State(false, 0, true, "second still owns its live target and panel");
        b.RequireHostResume(); b.ClearRescueTarget();
        second.State(true, -1, true, "explicit target clear leaves resume and panel");
        Check(!b.TryBeginRescuePulse(-1), "no extra cancel after explicit clear");
        b.ClearHostResumeRequirement(); second.State(false, -1, true, "clear second only");
        first.State(true, -1, false, "second never reset first");
        return checks;
    }
'@
    '} }'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::VerifyRecoveryInteraction()
"W15-01 PASS C#5 in-memory owners=2 checks=$checks"
