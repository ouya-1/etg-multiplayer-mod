#requires -Version 7.0
param([switch]$HelpersOnly)
function Get-W1009Parts([string]$repo) {
    $ui='src/Gameplay/ItemsAndOther/UI'
    $src=[IO.File]::ReadAllText((Join-Path $repo "$ui/EtgMultiplayerDropInfoToggle.cs"))
    $key=[IO.File]::ReadAllText((Join-Path $repo "$ui/EtgMultiplayerKeyOptions.cs"))
    $ports=[regex]::Match($key,'(?ms)^        // W10-09:.*?^        // End W10-09\.\r?\n')
    if(!$ports.Success -or $src -match 'partial class EtgMultiplayerPlugin' -or $src -notmatch 'internal sealed class DropInfoToggleBinding'){throw 'W10-09 ownership'}
    $old=(& git --no-optional-locks -C $repo show ('d089073c41436e7920ea6cc6b16b22cd2647b7e7:'+$ui+'/EtgMultiplayerDropInfoToggle.cs')) -join [char]10
    if($LASTEXITCODE){throw 'missing W10 baseline'}
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $op=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    function Tree1009($s){$r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$op);if(@($r.GetDiagnostics()|? Severity -eq Error).Count){throw 'C#5 syntax'};$r.GetRoot().Members[0]}
    $a=(Tree1009 $old).Members[0];$ns=Tree1009 $src;$b=$ns.Members[1]
    function Name1009($m){if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){$m.Declaration.Variables[0].Identifier.ValueText}else{$m.Identifier.ValueText}}
    function Tokens1009($m){($m.DescendantTokens().Text -join ' ')}
    $map=[ordered]@{'owner . DropInfoLog'='LogBoth';'owner . DropInfoCycleKey'='PickupCycleKey';'owner . DropInfoScale'='HudScale';'owner . DropInfoConfigEnabled'='cfgDropInfoEnabled == null || cfgDropInfoEnabled . Value';'owner . DropInfoConfigKey'='cfgDropInfoToggleKey != null ? cfgDropInfoToggleKey . Value : KeyCode . F8';'owner . DropInfoSetConfig ( enabled )'='if ( cfgDropInfoEnabled != null ) cfgDropInfoEnabled . Value = enabled';'owner . DropInfoSave ( )'='Config . Save ( )'}
    foreach($m in $a.Members){
        $n=Name1009 $m;$match=@($b.Members|? {(Name1009 $_) -ceq $n});if($n -ceq 'DropInfoLabel'){$match=@($ns.Members[0])}
        if($match.Count -ne 1){throw "member $n"}
        $live=Tokens1009 $match[0];foreach($from in $map.Keys){$live=$live.Replace($from,$map[$from])}
        $expected=Tokens1009 $m;if($expected.StartsWith('private ') -and $live.StartsWith('internal ')){$live='private '+$live.Substring(9)}
        if($live -cne $expected){throw "W10 method drift: $n"}
        if($match[0].Modifiers.Text -contains 'internal' -and $m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]){
            $target=if($m.Modifiers.Text -contains 'static'){'DropInfoToggleBinding.'}else{'DropInfoBinding.'}
            $argsText=$m.ParameterList.Parameters.Identifier.ValueText -join ', '
            if(!$ports.Value.Contains($target+$n+'('+$argsText+');')){throw "Missing forwarding $n"}
        }
    }
    if(!$ports.Value.Contains('new DropInfoToggleBinding(this)')){throw 'W10 owner wiring'}
    return @{Old=$old;Ports=$ports.Value;Key=$key;Live=$src;Count=$a.Members.Count}
}
if($HelpersOnly){return}
$ErrorActionPreference='Stop';$root=Split-Path -Parent $PSScriptRoot
$d=Get-W1009Parts $root
& (Join-Path $PSScriptRoot 'test_t3_p3_w7_05.ps1')
"PASS W10-09 C#5 service: $($d.Count) baseline members, forwarding, two instances and alternate languages."
