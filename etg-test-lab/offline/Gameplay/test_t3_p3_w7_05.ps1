#requires -Version 7.0
# In memory only. Compile both *entire* source pairs under C#5 and compare the
# public observations of the old and new bindings. No game, filesystem, or config IO.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base='6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$ui='src/Gameplay/ItemsAndOther/UI'
$utf8=[Text.UTF8Encoding]::new($false,$true)
function Read-Source($name) { [IO.File]::ReadAllText((Join-Path $repo "$ui/EtgMultiplayerDropInfo$name.cs"),$utf8) }
function Before($name) {
    $lines=@(& git -C $repo cat-file blob ("${base}:$ui/EtgMultiplayerDropInfo$name.cs"))
    if($LASTEXITCODE){throw "Missing baseline: $name"}
    return ($lines -join [char]10)
}
$copy=Read-Source Text
. (Join-Path $PSScriptRoot 'helpers/DropInfoProjection.ps1') -HelpersOnly
$w1009=Get-W1009Parts $repo
$bind=$w1009.Live
if ($copy -notmatch '(?s)namespace EtgMultiplayer\s*\{\s*(?://[^\n]*\n\s*)*internal static class DropInfoText\b' -or $copy -match 'partial class|EtgMultiplayerPlugin|UnityEngine|BepInEx|JsonUtility') { throw 'W7-05: standalone copy' }
if ($bind -notmatch '\[Serializable\]\s+private sealed class DropInfoTextDocument' -or $bind -notmatch 'private readonly DropInfoTextLocalState dropInfoTextLocalState = new DropInfoTextLocalState\(\)') { throw 'W7-05: private binding' }
$stub=@'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
namespace BepInEx { public static class Paths { public static string ConfigPath { get { throw new NotSupportedException(); } } } }
namespace UnityEngine {
    public enum KeyCode { None, F8, V, K }
    public enum TextAnchor { MiddleCenter }
    public class GUIStyle {
        public GUIStyle(GUIStyle s) {} public TextAnchor alignment; public bool wordWrap; public int fontSize;
        public Normal normal=new Normal(); public float CalcHeight(GUIContent c,float w){return 3f;}
    }
    public class Normal { public int textColor; }
    public class GUIContent { public GUIContent(string s){} }
    public struct Rect { public Rect(float a,float b,float c,float d){} }
    public static class GUI { public class Skin { public GUIStyle box; } public static Skin skin=new Skin(); public static string last; public static void Box(Rect r,string s,GUIStyle v){last=s;} }
    public static class Mathf { public static int Max(int a,int b){return Math.Max(a,b);} public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);} public static int RoundToInt(float n){return (int)Math.Round(n);} }
    public static class Screen { public const float width=800f; }
    public static class Time { public static float unscaledTime; }
    public static class JsonUtility { public static T FromJson<T>(string s) {throw new NotSupportedException();} public static string ToJson(object o,bool pretty){throw new NotSupportedException();} }
}
public class PickupObject {public enum ItemQuality { A, EXCLUDED, MISSING }}
public class ProjectileModule {public enum ShootStyle { Automatic, Beam, MISSING }}
public enum GunClass { PISTOL, MISSING }
public class ShopItemController {public enum ShopCurrencyType { COINS, MISSING }}
'@
$fixture=@'
namespace EtgMultiplayer {
using UnityEngine;
public partial class EtgMultiplayerPlugin {
    class Opt<T> { public T Value; }
    class ConfigStub { public int saves; public void Save(){saves++;} }
    Opt<bool> cfgDropInfoEnabled;
    Opt<KeyCode> cfgDropInfoToggleKey;
    ConfigStub Config=new ConfigStub();
    KeyCode PickupCycleKey=KeyCode.V;
    string log;
    void LogBoth(string s){log=s;}
    float HudScale(){return 1f;}
    static class UiTheme{public const int BrassBright=5;}
    static string MenuText(string en,string zh){return AppDomain.CurrentDomain.GetData("ETGM_UI_EN")!=null?en:zh;}

    // This part stays on the host in both the pinned and current assemblies.
    public static void CheckHostToggle() {
        var p=new EtgMultiplayerPlugin();
        p.cfgDropInfoEnabled=new Opt<bool> { Value=true };
        bool start=p.DropInfoEnabled;
        p.ToggleDropInfoPanelEnabled();
        bool first=p.DropInfoEnabled;
        p.ToggleDropInfoPanelEnabled();
        bool second=p.DropInfoEnabled;
        if (!start || first || !second)
            throw new Exception("host toggle: "+start+"->"+first+"->"+second);
    }

    public static string[] W705Run(bool en) {
        var outp=new List<string>();
        var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin();
        object old=AppDomain.CurrentDomain.GetData("ETGM_UI_EN");
        try {
            AppDomain.CurrentDomain.SetData("ETGM_UI_EN",en?(object)"true":null);
            var builtin=DropInfoTextBuiltin();
            if (!Object.ReferenceEquals(builtin,DropInfoTextBuiltin()) ||
                Object.ReferenceEquals(DropInfoTextBuiltinEnglish(),DropInfoTextBuiltinChinese()) ||
                DropInfoTextBuiltinEnglish().labels==DropInfoTextBuiltinChinese().labels ||
                !MatchesUnmodifiedDropInfoTemplate(builtin,en) || MatchesUnmodifiedDropInfoTemplate(builtin,!en)) throw new Exception("cache/language");
            foreach (var field in typeof(DropInfoTextDocument).GetFields(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly)) {
                object val=field.GetValue(builtin);
                var arr=val as string[];
                outp.Add("field:"+field.Name+":"+field.FieldType.Name+":"+(arr==null ? val.ToString() : string.Join("|",arr)));
            }
            if (builtin.labels.Length!=Enum.GetNames(typeof(DropInfoLabel)).Length) throw new Exception("labels");
            foreach(DropInfoLabel label in Enum.GetValues(typeof(DropInfoLabel))) outp.Add(p.DropInfoTextLabel(label));
            p.BindDropInfoText(null);
            outp.Add(p.DropInfoTextTitle()); outp.Add(p.DropInfoTextQualityLabel()); outp.Add(p.DropInfoTextEllipsis());
            outp.Add(p.DropInfoTextCycleHint()); p.PickupCycleKey=KeyCode.K; outp.Add(p.DropInfoTextCycleHint());
            for(int i=0;i<=5;i++) outp.Add(p.DropInfoTextOwnerNote(i,"Q"));
            var doc=new DropInfoTextDocument(); doc.title="X"; doc.labels=new string[]{"custom","",null};
            doc.qualityKeys=new string[]{"A","unpaired"}; doc.qualityTexts=new string[]{"override"};
            doc.styleKeys=new string[]{"Automatic"}; doc.styleTexts=new string[]{"style"};
            doc.noteKeys=new string[]{"13"}; doc.noteTexts=new string[]{"note"};
            p.BindDropInfoText(doc);
            foreach (DropInfoLabel label in Enum.GetValues(typeof(DropInfoLabel))) outp.Add(p.DropInfoTextLabel(label));
            if (p.DropInfoTextTitle()!="X" || q.DropInfoTextTitle()!=builtin.title ||
                p.DropInfoTextTypeLabel()!="custom" || p.DropInfoTextTypeGun()!=builtin.labels[1] ||
                p.DropInfoTextTypeActive()!=builtin.labels[2] || p.DropInfoTextTypePassive()!=builtin.labels[3] ||
                p.DropInfoTextGeneration!=2 || q.DropInfoTextGeneration!=0) throw new Exception("isolation/fallback");
            outp.Add(p.DropInfoTextSource()); outp.Add(q.DropInfoTextSource());
            foreach (PickupObject.ItemQuality k in Enum.GetValues(typeof(PickupObject.ItemQuality))) outp.Add(p.DropInfoTextQuality(k));
            foreach (ProjectileModule.ShootStyle k in Enum.GetValues(typeof(ProjectileModule.ShootStyle))) {outp.Add(p.DropInfoTextStyleOverride(k));outp.Add(p.DropInfoTextStyleFallback(k));}
            outp.Add(p.DropInfoTextItemNote(13));outp.Add(p.DropInfoTextItemNote(14));
            outp.Add(p.DropInfoTextGunClass(GunClass.PISTOL));outp.Add(p.DropInfoTextCurrency(ShopItemController.ShopCurrencyType.COINS));
            if(!p.DropInfoEnabled||p.DropInfoToggleKey!=KeyCode.F8) throw new Exception("default configuration");
            outp.Add(p.DropInfoHideHintText());
            p.cfgDropInfoToggleKey=new Opt<KeyCode>(); p.cfgDropInfoEnabled=new Opt<bool>();
            p.cfgDropInfoToggleKey.Value=KeyCode.None;outp.Add(p.DropInfoHideHintText());
            p.cfgDropInfoToggleKey.Value=KeyCode.K; outp.Add(p.DropInfoHideHintText());
            Time.unscaledTime=2f;
            for(int i=0;i<2;i++) {
                p.ToggleDropInfoPanelEnabled(); outp.Add(p.log); outp.Add(p.dropInfoToggleState.dropInfoToggleNoticeText);
                outp.Add(p.DropInfoEnabled.ToString()); outp.Add(p.Config.saves.ToString(CultureInfo.InvariantCulture));
                GUI.last=null;p.DrawDropInfoToggleNotice();outp.Add(GUI.last);
                Time.unscaledTime=p.dropInfoToggleState.dropInfoToggleNoticeUntil;GUI.last=null;p.DrawDropInfoToggleNotice();
                if(GUI.last!=null || q.Config.saves!=0 || q.dropInfoToggleState.dropInfoToggleNoticeText!=null)throw new Exception("expiry/instance");
            }
        } finally { AppDomain.CurrentDomain.SetData("ETGM_UI_EN",old); }
        return outp.ToArray();
    }
}
}
'@
# C# using declarations belong to each source unit. Move them inside its namespace.
function Unit($source,$ns) {
    $match=[regex]::Match($source,'(?m)^namespace EtgMultiplayer\s*\{')
    if (!$match.Success) {throw "Missing namespace: $ns"}
    $usings=[regex]::Matches($source.Substring(0,$match.Index),'(?m)^using [A-Za-z0-9.]+;').Value -join [char]10
    return ("namespace $ns {" + [char]10 + $usings + [char]10 + $source.Substring($match.Index+$match.Length))
}
$beforeNs='W705Before'
$oldText=Before Text
$oldToggle=Before Toggle
function New-W1009Pair([string]$ns,[string]$copySrc,[string]$portSrc) {
    $start=$fixture.IndexOf('    public static string[] W705Run')
    $hostStub=$fixture.Substring(0,$start).Replace('namespace EtgMultiplayer {',"namespace $ns {")
    $hostStub=[regex]::Replace($hostStub,'(?m)^    (?=class Opt|class ConfigStub|Opt<|ConfigStub Config|KeyCode PickupCycleKey|string log)','    internal ')
    $hostStub=$hostStub.Replace('    static class UiTheme{public const int BrassBright=5;}','')
    $hostStub+='public static void CheckTemplateEdits(bool en) { DropInfoToggleBinding.CheckTemplateEdits(en); }'
    $hostStub+=$portSrc+[char]10+'internal DropInfoToggleBinding TestBinding {get{return DropInfoBinding;}} public static string[] W705Run(bool en){return DropInfoToggleBinding.W705Run(en);} public static int Check(){var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();if(object.ReferenceEquals(a.DropInfoBinding,b.DropInfoBinding)||!object.ReferenceEquals(a.DropInfoBinding,a.DropInfoBinding))throw new Exception("binding ownership");if(a.DropInfoToggleKey!=KeyCode.F8||!a.DropInfoEnabled)throw new Exception("defaults");a.cfgDropInfoEnabled=new Opt<bool>();a.SetDropInfoPanelEnabled(true);if(!a.DropInfoEnabled||a.Config.saves!=1||b.Config.saves!=0)throw new Exception("save isolation");return 3;}} internal static class UiTheme {public const int BrassBright=5;} }'
    $probe=$fixture.Substring($start).TrimEnd()
    $probe=$probe.Substring(0,$probe.LastIndexOf('}')).TrimEnd()
    $probe=$probe.Substring(0,$probe.LastIndexOf('}')).TrimEnd()
    $probe=$probe.Replace('new EtgMultiplayerPlugin();','new EtgMultiplayerPlugin().TestBinding;').Replace('new Opt<','new EtgMultiplayerPlugin.Opt<')
    foreach($dep in 'PickupCycleKey','log','cfgDropInfoToggleKey','cfgDropInfoEnabled','Config'){
        $probe=$probe.Replace("p.$dep","p.owner.$dep").Replace("q.$dep","q.owner.$dep")
    }
    $probe+=@'

    public static void CheckTemplateEdits(bool english) {
        var template = CreateDropInfoTextBuiltin(english);
        if (!MatchesUnmodifiedDropInfoTemplate(template, english))
            throw new Exception("fresh language template refused");
        var lost = new List<string>();
        foreach (var field in typeof(DropInfoTextDocument).GetFields()) {
            var edited = CreateDropInfoTextBuiltin(english);
            if (field.FieldType == typeof(string[])) {
                var values = (string[])field.GetValue(edited);
                if (values.Length == 0) values = new string[1];
                else values = (string[])values.Clone();
                values[values.Length - 1] = "custom";
                field.SetValue(edited, values);
            } else if (field.FieldType == typeof(string)) field.SetValue(edited, "custom");
            else field.SetValue(edited, 2);
            if (MatchesUnmodifiedDropInfoTemplate(edited, english)) lost.Add(field.Name);
        }
        if (lost.Count != 0) throw new Exception("custom fields treated as defaults: " + String.Join(", ", lost.ToArray()));
    }
'@
    $liveBind=$w1009.Live.TrimEnd();$at=$liveBind.LastIndexOf('}');$at=$liveBind.LastIndexOf('}',$at-1)
    $liveBind=$liveBind.Insert($at,$probe+[char]10)
    return (Unit $copySrc $ns)+[char]10+(Unit $liveBind $ns)+[char]10+$hostStub
}
$all=$stub+[char]10+(New-W1009Pair 'EtgMultiplayer' $copy $w1009.Ports)+[char]10+(Unit $oldText $beforeNs)+[char]10+(Unit $oldToggle $beforeNs)+[char]10+$fixture.Replace('namespace EtgMultiplayer {','namespace W705Before {')
$copySite='return english ? "Drop" : "掉落物";'
$keySite='cfgDropInfoToggleKey.Value : KeyCode.F8;'
if ([regex]::Matches($copy,[regex]::Escape($copySite)).Count -ne 1 -or [regex]::Matches($w1009.Ports,[regex]::Escape($keySite)).Count -ne 1){throw 'Negative control injection site changed'}
$all+=[char]10+(New-W1009Pair 'W705CopyMutant' $copy.Replace($copySite,'return english ? "NEG-W705-EN" : "掉落物";') $w1009.Ports)
$all+=[char]10+(New-W1009Pair 'W705KeyMutant' $copy $w1009.Ports.Replace($keySite,'cfgDropInfoToggleKey.Value : KeyCode.None;'))
$toggleSite='DropInfoBinding.ToggleDropInfoPanelEnabled();'
if ([regex]::Matches($w1009.Ports,[regex]::Escape($toggleSite)).Count -ne 1){throw 'Host toggle control injection site changed'}
$guarded=$w1009.Ports.Replace($toggleSite,'if (DropInfoEnabled) '+$toggleSite)
$all+=[char]10+(New-W1009Pair 'W705HostGuardMutant' $copy $guarded)
Add-Type -TypeDefinition $all -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[W705Before.EtgMultiplayerPlugin]::CheckHostToggle()
[EtgMultiplayer.EtgMultiplayerPlugin]::CheckHostToggle()
try { [W705HostGuardMutant.EtgMultiplayerPlugin]::CheckHostToggle(); throw 'Host guard control escaped' }
catch { if($_.Exception.GetBaseException().Message -cne 'host toggle: True->False->False'){throw} }
'PASS W7-05 host toggle: pinned and current True->False->True; in-memory guarded host rejected at True->False->False'
[void][EtgMultiplayer.EtgMultiplayerPlugin]::Check()
$observations=0
foreach($en in $false,$true) {
    [EtgMultiplayer.EtgMultiplayerPlugin]::CheckTemplateEdits($en)
    $expected=[W705Before.EtgMultiplayerPlugin]::W705Run($en)
    $actual=[EtgMultiplayer.EtgMultiplayerPlugin]::W705Run($en)
    if ($actual.Length -ne $expected.Length -or $expected.Length -lt 135) {throw "Observation count: expected $($expected.Length); actual $($actual.Length)"}
    for($i=0;$i -lt $expected.Length;$i++) {
        if(-not [string]::Equals($expected[$i],$actual[$i],[StringComparison]::Ordinal)){throw "language=$en obs[$i]: expected <$($expected[$i])>; actual <$($actual[$i])>"}
    }
    $observations+=$actual.Length
}
$zhExpected=[W705Before.EtgMultiplayerPlugin]::W705Run($false)
$zhControl=[W705CopyMutant.EtgMultiplayerPlugin]::W705Run($false)
if(-not [string]::Equals(($zhExpected -join [char]0),($zhControl -join [char]0),[StringComparison]::Ordinal)){throw 'English-only mutant also broke Chinese'}
$enExpected=[W705Before.EtgMultiplayerPlugin]::W705Run($true)
$enControl=[W705CopyMutant.EtgMultiplayerPlugin]::W705Run($true)
$index=[array]::IndexOf($enExpected,'field:title:String:Drop')
if($index -lt 0 -or $enControl[$index] -cne 'field:title:String:NEG-W705-EN'){throw 'English title control escaped pinned oracle'}
try { [void][W705KeyMutant.EtgMultiplayerPlugin]::W705Run($true); throw 'Default-key control escaped' }
catch { if($_.Exception.GetBaseException().Message -cne 'default configuration'){throw} }
"PASS W7-05 C#5: 2 mutation controls; $observations observations vs $base, complete old/new source pairs, both languages, private JSON schema, full label tables, two instances, toggles and expiry"
