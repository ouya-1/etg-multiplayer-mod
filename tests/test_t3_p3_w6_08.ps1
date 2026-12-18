#requires -Version 7.0
# W6-08: compare production expressions with the immutable pre-extraction revision.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = '1158ae39fe5b563c1f12f649010a5a53ef99eeb2'
$path = 'src/Gameplay/Combat/EtgMultiplayerEnemyFormKeybullet.cs'
$before = (git -C $root show "${base}:$path") -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) { throw 'Missing fixed historical source' }
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path (Join-Path $PSHOME "$dll.dll") }
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit([string]$code) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$opt)
    if (@($t.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'C#5 source invalid' }
    $t.GetRoot()
}
function Member($cls,$name) {
    $a = @($cls.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($a.Count -ne 1) { throw "Member missing/duplicated: $name" }; $a[0]
}
function Tokens($node) { ($node.DescendantTokens() | ForEach-Object Text) -join ' ' }
$old = (Unit $before).Members[0].Members[0]
$ownerNamespace = (Unit ([IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerEnemyReplicaLifecycle.cs')))).Members[0]
$form = Member $ownerNamespace EtgMultiplayerPlugin
$new = (Unit ([IO.File]::ReadAllText((Join-Path $root $path)))).Members[0]
if ($new.Name.ToString() -cne 'EtgMultiplayer' -or $new.Members.Count -ne 1 -or $new.Members[0].Identifier.Text -cne 'KeybulletFadePresentation' -or $new.Members[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Expected exactly one namespace presentation helper, no plugin partial' }
$oldApply = Member $old ApplyKeybulletFade
$realTry = @($oldApply.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] })[-1]
$core = $new.Members[0]
$drawing = (Tokens (Member $core Apply).Body).Replace('blendShader','KeybulletBlendShader').Replace('vertexColor','KeybulletVertexColor')
if ($drawing -cne (Tokens $realTry.Block)) { throw 'Rendering operations/order changed' }
$expectedApply = (Tokens $oldApply).Replace((Tokens $realTry.Block),'{ keybulletFadePresentation . Apply ( actor , disappearing , fade ) ; }')
if ($expectedApply -cne (Tokens (Member $form ApplyKeybulletFade))) { throw 'Lifecycle/gating/failure ordering changed' }
foreach ($n in 'KeybulletBlendShader','KeybulletVertexColor','keybulletFades','keybulletFadeActor','keybulletFadeScratch','TickKeybulletFades','ClearKeybulletFades') {
    if ((Tokens (Member $old $n)) -cne (Tokens (Member $form $n))) { throw "Historical reflection/lifecycle mismatch: $n" }
}
$record = Member $form KeybulletFade
if ((Tokens (Member $old KeybulletFade)) -cne (Tokens $record).Replace('internal sealed class KeybulletFade','private sealed class KeybulletFade')) { throw 'Historical fade record fields changed' }
if ((Tokens (Member $form keybulletFadePresentation)) -cne 'private readonly KeybulletFadePresentation keybulletFadePresentation = new KeybulletFadePresentation ( KeybulletBlendShader , KeybulletVertexColor ) ;') { throw 'Shader inputs/instance ownership changed' }
$roster = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayEnemyRoster.cs'))
if (!$roster.Contains('Field<IDictionary>("keybulletFades")') -or !$roster.Contains('!ReferenceEquals(owner, actor)')) { throw 'RealPlay reflection/actor pairing changed' }
'PASS W6-08: C#5; historical render sequence/owner gates, instance fields, lifecycle and reflection verified. No RealPlay.'
