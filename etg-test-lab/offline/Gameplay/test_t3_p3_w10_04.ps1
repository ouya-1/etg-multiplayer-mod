#requires -Version 7.0
# C#5 in memory: actual selector, catalog, card renderer and DropInfoPanel's real fallback branch.
# Unity components and label calls are fixtures. Pixels, fonts and a running game are not tested.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$files = 'src/World/EtgMultiplayerInteractableInfo.cs','src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs',
    'src/World/EtgMultiplayerNpcWikiData.cs','src/World/EtgMultiplayerShrineRules.cs','src/Gameplay/ItemsAndOther/UI/EtgMultiplayerDropInfoPanel.cs'
$index = New-TestInputIndex -SourceFiles @($files | ForEach-Object { Join-Path $root $_ })
$trees = @($index.Compilation.SyntaxTrees)
$domain = $trees[0].GetRoot().Members[0]
$types = @($domain.Members)
if ($types.Count -ne 1 -or $types[0].Identifier.ValueText -cne 'InteractableInfo' -or
    $types[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Domain has a plugin partial or wrong owner' }
$panel = $trees[1].GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
$members = @($panel.Members.Where({$null -ne $_.ExplicitInterfaceSpecifier -and
    $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'InteractableInfo.IView'}))
$draw = $panel.Members.Where({$_.Identifier.ValueText -ceq 'DrawDropInfoPanel'})[0]
$prefix = @()
foreach ($statement in $draw.Body.Statements) {
    $prefix += $statement.ToString()
    if ($statement.Kind().ToString() -ceq 'IfStatement' -and $statement.Condition.ToString() -ceq 'dropInfoRow == null') { break }
}
if (!$prefix[-1].Contains('if (!interactableInfo.Draw(this, scale, dropInfoNameStyle, dropInfoBadgeStyle, dropInfoBodyStyles))') -or
    $members.Count -ne 10) { throw 'Panel fallback/adapter not projected' }
$need = 'interactableInfo dropInfoBodyStyles dropInfoNameStyle dropInfoBadgeStyle DropInfoPanelPad DropInfoPanelTopOffset DropInfoPanelMaxWidth DropInfoPanelGap DropInfoTransitionLogCap dropInfoMeasureContent dropInfoRectX dropInfoRectScale dropInfoScreenW'.Split(' ')
$fields = @($panel.Members.Where({($_.Kind().ToString() -ceq 'FieldDeclaration' -and
    @($_.Declaration.Variables.Identifier.ValueText | Where-Object {$_ -cin $need}).Count -gt 0) -or
    ($_.Kind().ToString() -ceq 'PropertyDeclaration' -and $_.Identifier.ValueText -ceq 'dropInfoRectScale')}))
$boundsOwner = $trees[4].GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq 'DropInfoPanelPresentation'})[0]
$boundsMembers=@($boundsOwner.Members.Where({$_.Identifier.ValueText -ceq 'Bounds' -or
    $_.Declaration.Variables.Identifier.ValueText -ccontains 'RectScale' -or
    $_.Declaration.Variables.Identifier.ValueText -ccontains 'MaxWidth'}))
if ($boundsMembers.Count -ne 3) { throw 'Missing actual bounds owner or state' }
$boundsCode='internal sealed class DropInfoPanelPresentation {' + (($boundsMembers | ForEach-Object ToString) -join [char]10) + '}'

if ($fields.Count -ne $need.Count) { throw 'Incomplete field projection' }
$helpers = @('DropInfoPanelBounds','FitDropInfoMultiline','DropInfoLineHeight','DropInfoTextHeight','MeasureDropInfoWidth','RecordDropInfoRect' |
    ForEach-Object { $n = $_; $found = @($panel.Members.Where({$_.Identifier.ValueText -ceq $n}))
        if ($found.Count -ne 1) { throw "Missing panel member $n" }; $found[0] })
$kind = $trees[3].GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq 'ShrineKind'})[0]
$code = @'
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Dungeonator;
using UnityEngine;

namespace UnityEngine {
    public struct Color { public int id; public Color(int i) { id=i; } }
    public struct Vector2 { public float x,y; public Vector2(float a,float b) { x=a; y=b; } }
    public struct Rect {
        public float x,y,width,height; public Rect(float a,float b,float w,float h){x=a;y=b;width=w;height=h;}
        public float xMax {get{return x+width;}} public float yMax {get{return y+height;}}
    }
    public class Transform { public Transform parent; public string name; }
    public class GameObject { public bool activeInHierarchy=true; public string name; }
    public class Component {
        static int nextId; int id=++nextId; public int GetInstanceID(){return id;}
        public GameObject gameObject = new GameObject(); public Transform transform = new Transform();
        public Component attached, parentComponent;
        public T GetComponent<T>() where T:Component { return this as T ?? attached as T; }
        public T GetComponentInParent<T>() where T:Component { return GetComponent<T>() ?? parentComponent as T; }
    }
    public class MonoBehaviour : Component, IPlayerInteractable {
        public float distance; public int distanceReads; public bool throws;
        public float GetDistanceToPoint(Vector2 pos){distanceReads++; if(throws) throw new Exception("distance"); return distance;}
    }
    public class GUIContent {public string text;}
    public class GUIStyleState {public Color textColor;}
    public class GUIStyle {
        public GUIStyleState normal=new GUIStyleState(); public float lineHeight=14f; public int fontSize=12;
        public Vector2 CalcSize(GUIContent text){return new Vector2(text.text.Length*3f,16);}
        public static readonly List<string> measured=new List<string>();
        public float CalcHeight(GUIContent text,float width){measured.Add(text.text);return 16f;}
    }
    public static class Mathf {
        public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);}
        public static float Round(float a){return (float)Math.Round(a);} public static int RoundToInt(float a){return (int)Math.Round(a);}
        public static float Ceil(float a){return (float)Math.Ceiling(a);}
    }
    public static class Time { public static float unscaledTime; }
    public static class Screen {public static int width=1280,height=720;}
}
public interface IPlayerInteractable {float GetDistanceToPoint(Vector2 pos);}
namespace Dungeonator {
    public class RoomHandler {
        public readonly List<IPlayerInteractable> items=new List<IPlayerInteractable>();
        public static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public int scans; public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables(){scans++;return items.AsReadOnly();}
    }
}
public class PlayerController {public RoomHandler CurrentRoom; public bool IsGhost; public Vector2 CenterPosition;}
public class GameManager {public static GameManager Instance; public static bool HasInstance{get{return Instance!=null;}} public PlayerController PrimaryPlayer;}
class PickupObject:MonoBehaviour{} class ShopItemController:MonoBehaviour{} class RewardPedestal:MonoBehaviour{}
class FlippableCover:MonoBehaviour{} class KickableObject:MonoBehaviour{} class DungeonDoorController:MonoBehaviour{}
class DungeonDoorSubsidiaryBlocker:MonoBehaviour{} class TeleporterController:MonoBehaviour{}
class NoteDoer:MonoBehaviour{} class BrazierController:MonoBehaviour{} class InteractableLock:MonoBehaviour{}
class Renderer {public bool enabled=true;} class HeartDispenser:MonoBehaviour{public Renderer renderer = new Renderer();}
class GunberMuncherController:MonoBehaviour{public int RequiredNumberOfGuns;}
class WitchCauldronController:MonoBehaviour{} class SellCellController:MonoBehaviour{} class MirrorController:MonoBehaviour{}
class CrestDoorController:MonoBehaviour{} class FireplaceController:MonoBehaviour{} class BabyDragunJailController:MonoBehaviour{}
class SecretFloorInteractableController:MonoBehaviour{}
class Chest:MonoBehaviour{
    public bool IsOpen,IsBroken,IsLocked,IsLockBroken,IsRainbowChest,IsGlitched;
    public enum SpecialChestIdentifier {NORMAL,SECRET_RAINBOW,RAT} public SpecialChestIdentifier ChestIdentifier;
}
class AdvancedShrineController:MonoBehaviour{} class ShrineController:MonoBehaviour{} class BeholsterShrineController:MonoBehaviour{}
class ChallengeShrineController:MonoBehaviour{} class FoyerAlternateGunShrineController:MonoBehaviour{}
class TalkDoer:MonoBehaviour{} class TalkDoerLite:MonoBehaviour{}
class BaseShopController:MonoBehaviour {
    public bool IsBeetleMerchant;
    public enum AdditionalShopType {CURSE,KEY,GOOP,TRUCK,BLANK,BLACKSMITH,FOYER_META,RESRAT_SHORTCUT,NONE}
    public AdditionalShopType baseShopType;
}
namespace EtgMultiplayer {
    static class UiTheme {
        public static Color Surface,Border,Band,Brass,Line;
        public static Color BrassBright=new Color(12),Muted=new Color(34);
        public static Color WithAlpha(Color color,float alpha){return color;}
        public static int fills,panels; public static void Panel(Rect r,Color a,Color b,float unit){panels++;}
        public static void Fill(Rect r,Color color){fills++;}
    }
    static class UiSkin {
        public static readonly List<string> labels=new List<string>();
        public static readonly List<GUIStyle> styles=new List<GUIStyle>();
        public static readonly List<Color> colors=new List<Color>();
        public static void ShadowLabel(Rect r,string text,GUIStyle style){labels.Add(text);styles.Add(style);colors.Add(style.normal.textColor);}
    }
    struct ShrineMarkers {public ShrineKind kind;}
    static class ShrineRules {public static ShrineKind Classify(ShrineMarkers m){return m.kind;}}
'@ + [char]10 + $kind.ToString() + [char]10 + '}' + [char]10 + $domain.ToString() + [char]10 +
    $trees[2].GetRoot().Members[0].ToString() + [char]10 + 'namespace EtgMultiplayer { ' + $boundsCode + [char]10 + @'
    public class EtgMultiplayerPlugin : InteractableInfo.IView {
'@ + [char]10 + ((@($fields) + @($members) + @($helpers) | ForEach-Object ToString) -join [char]10) + [char]10 + @'
        readonly DropInfoPanelPresentation dropInfoPresentation=new DropInfoPanelPresentation();
        class RowState {public bool dropInfoVisible; public long dropInfoDisappearLogs;}
        RowState dropInfoState=new RowState(); object dropInfoRow;
        bool gate=true; float scale=1f,teamBottom; public int pickups;
        string hint="hide"; ShrineKind shrine=ShrineKind.Unknown;
        static bool chinese,menuEnglish=true;
        static bool UiLanguageIsChinese(){return chinese;}
        static string MenuText(string en,string zh){return menuEnglish?en:zh;}
        ShrineMarkers ShrineMarkersOf(Component c){return new ShrineMarkers{kind=shrine};}
        float HudScale(){return scale;} bool DropInfoPanelGate(){return gate;}
        Vector2 HudOrigin(){return new Vector2(3,4);} float TeamVitalsBottom(){return teamBottom;}
        string DropInfoTextEllipsis(){return "...";} string DropInfoHideHintText(){return hint;}
        void EnsureDropInfoStyles(float s){} void SyncDropInfoRow(float s){} void ClearDropInfoIcon(){}
        static void LogBoth(string s){} void EmitDropInfoLine(){}
        EtgMultiplayerPlugin(){
            dropInfoNameStyle=new GUIStyle(); dropInfoNameStyle.normal.textColor=new Color(88);
            dropInfoBadgeStyle=new GUIStyle();dropInfoBodyStyles.Summary=new GUIStyle();dropInfoBodyStyles.Hint=new GUIStyle();
        }
        void PanelFrame(){
'@ + [char]10 + ($prefix -join [char]10) + [char]10 + @'
            pickups++;
        }
        static int checks;
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static T Item<T>(float d,string name) where T:MonoBehaviour,new(){T t=new T();t.distance=d;t.gameObject.name=name;return t;}
        static void Frame(EtgMultiplayerPlugin panel,float t){
            Time.unscaledTime=t; GUIStyle.measured.Clear();UiSkin.labels.Clear();UiSkin.styles.Clear();UiSkin.colors.Clear(); UiTheme.panels=UiTheme.fills=0;panel.PanelFrame();
        }
        static void None(EtgMultiplayerPlugin panel,string why){
            Check(UiTheme.panels==0 && UiSkin.labels.Count==0 && panel.dropInfoRectX==0 && panel.dropInfoRectY==0 &&
                panel.dropInfoRectW==0 && panel.dropInfoRectH==0,why);
        }
        static void Card(EtgMultiplayerPlugin p,string title,string badge,string body,string why){
            Check(UiTheme.panels==1 && UiSkin.labels.Count==(p.hint==""?3:4) && p.dropInfoRectW>0 && p.dropInfoRectH>0,why+" drawn");
            // The production line-height fitter measures the full title first; with this one-line bound
            // its minimum height (lineHeight + 1) exceeds lineHeight + 0.5, even before W10.
            Check(GUIStyle.measured.Count>0 && GUIStyle.measured[0]==title,why+" selected title");
            Check(UiSkin.labels[0]=="..." && UiSkin.labels[1]==badge && UiSkin.labels[2]==body,why+" rendered text: "+string.Join("|",UiSkin.labels.ToArray()));
            Check(UiSkin.styles[0]==p.dropInfoNameStyle && UiSkin.styles[1]==p.dropInfoBadgeStyle && UiSkin.styles[2]==p.dropInfoBodyStyles.Summary,why+" bound styles");
            Check(UiSkin.colors[0].id==UiTheme.BrassBright.id && p.dropInfoNameStyle.normal.textColor.id==88,why+" restore title color");
            if(p.hint!="")Check(UiSkin.labels[3]==p.hint && UiSkin.styles[3]==p.dropInfoBodyStyles.Hint &&
                UiSkin.colors[3].id==UiTheme.Muted.id,why+" hint");
        }
        public static int Run(){
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(), b=new EtgMultiplayerPlugin();
            RoomHandler room=new RoomHandler(); List<IPlayerInteractable> loose=RoomHandler.unassignedInteractableObjects;
            Frame(a,0);None(a,"no manager");
            GameManager gm=GameManager.Instance=new GameManager();Frame(a,0);None(a,"no player");
            PlayerController player=gm.PrimaryPlayer=new PlayerController();Frame(a,0);None(a,"no room");
            player.CurrentRoom=room;player.IsGhost=true;Frame(a,0);None(a,"ghost");Check(room.scans==0,"guards do not schedule a scan");player.IsGhost=false;
            MonoBehaviour unknown=Item<MonoBehaviour>(.01f,"qxz");room.items.Add(unknown);
            PickupObject pickup=Item<PickupObject>(.02f,"mirror");room.items.Add(pickup);
            HeartDispenser hidden=Item<HeartDispenser>(.03f,"dispenser");hidden.renderer.enabled=false;room.items.Add(hidden);
            MirrorController inactive=Item<MirrorController>(.04f,"mirror");inactive.gameObject.activeInHierarchy=false;room.items.Add(inactive);
            room.items.Add(Item<Chest>(-1f,"chest"));room.items.Add(Item<MirrorController>(.5f,"mirror"));
            room.items.Add(Item<CrestDoorController>(.5f,"crestDoor"));
            HeartDispenser heart=Item<HeartDispenser>(.5f,"heart");loose.Add(heart);
            string mirror="Reflects a hidden Red/Black chest inside; opening it shatters the mirror and adds Curse.";
            string hearts="Stores spare red hearts picked up at full HP for later use (each player has a separate balance in co-op).";
            Frame(a,0);Card(a,"Magic Mirror","Station",mirror,"equal room and loose: first room wins");
            Check(pickup.distanceReads==0 && inactive.distanceReads==0 && hidden.distanceReads==0,"ineligible never competes");
            Check(a.dropInfoRectX==13 && a.dropInfoRectY==292 && a.dropInfoRectW==400 && a.dropInfoScreenW==1280 && a.dropInfoScreenH==720,"HUD position/record");
            heart.distance=.49f;
            Frame(b,.05f);Card(b,"Heart Dispenser","Station",hearts,"independent second scan");
            Frame(a,.099f);Card(a,"Magic Mirror","Station",mirror,"first cache survives second instance");
            Check(room.scans==2,"scan throttle before boundary");
            Frame(a,.1f);Card(a,"Heart Dispenser","Station",hearts,"closer loose at boundary");Check(room.scans==3,"exact 0.1 refresh");
            chinese=true;Frame(a,.21f);Card(a,"存心机（心形分配器）","设施","满血时地面红心可按交互键存进这里，受伤后随时回来取出回血（联机各自独立槽位）。","same ID language change");
            room.items.Clear();loose.Clear();room.items.Add(unknown);Frame(a,1);None(a,"unrecognized ordinary object clears prior card");
            chinese=false;heart.distance=2.8f;room.items.Add(heart);Frame(a,2);None(a,"radius exact equality rejected");
            heart.distance=2.799f;Frame(a,3);Card(a,"Heart Dispenser","Station",hearts,"just inside radius");
            unknown.throws=true;Frame(a,4);None(a,"exception clears");unknown.throws=false;
            room.items.Clear();TalkDoerLite npc=Item<TalkDoerLite>(0,"NPC_Qxz_Friend(Clone)");room.items.Add(npc);
            Frame(a,5);Card(a,"Qxz Friend","NPC","Interact to speak, trade, or start a quest or special event.","unknown NPC cleaned");
            npc.gameObject.name="NPC_(Clone)";menuEnglish=false;chinese=true;Frame(a,6);
            Card(a,"地牢 NPC","NPC","靠近按交互键与其对话，可触发交易、任务或特殊事件。","empty cleaned name falls back");
            chinese=false;menuEnglish=true;room.items.Clear();npc=Item<TalkDoerLite>(0,"qxz");
            npc.transform.parent=new Transform{name="forgeblacksmith"};room.items.Add(npc);
            NpcWikiEntry wiki=NpcWikiCatalog.FindById("blacksmith");Frame(a,7);Card(a,wiki.titleEn,wiki.categoryEn,wiki.summaryEn,"parent NPC wiki");
            npc.parentComponent=new BaseShopController{baseShopType=BaseShopController.AdditionalShopType.GOOP};
            npc.gameObject.name="forgeblacksmith";wiki=NpcWikiCatalog.FindById("goopton");
            Frame(a,8); // same ID/state/language keeps its cached display
            Check(GUIStyle.measured[0]=="Blacksmith" && UiSkin.labels[0]=="...","identity key prevents unchanged-state refresh");
            room.items.Clear();Frame(a,9);None(a,"empty room");
            room.items.Add(npc);Frame(a,10);Card(a,wiki.titleEn,wiki.categoryEn,wiki.summaryEn,"shop type precedes raw NPC wiki");
            room.items.Clear();Chest chest=Item<Chest>(0,"synergy_chest");room.items.Add(chest);
            chest.IsLocked=chest.IsRainbowChest=chest.IsGlitched=true;Frame(a,11);
            Card(a,"Rainbow Chest","Chest","Drops 8 items across tiers (all pickable unless Rainbow Mode is active).","rainbow before glitch and synergy");
            chest.IsRainbowChest=false;Frame(a,12);Card(a,"Glitch Chest","Chest","Warps directly to a glitched chamber with a double Beholster boss fight.","state hash changed same ID");
            chest.IsGlitched=false;Frame(a,13);Card(a,"Synergy Chest","Chest","High chance to drop an item that synergizes with your current gear.","name branch after glitch");
            chest.IsOpen=true;Frame(a,14);None(a,"opened chest");
            room.items.Clear();AdvancedShrineController shrine=Item<AdvancedShrineController>(0,"Shrine_(Clone)");room.items.Add(shrine);
            menuEnglish=false;Frame(a,15);Card(a,"神秘祭坛","祭坛","交互可向祭坛祈祷，触发对应的增益、献祭或诅咒效果。","menu language independent of known-entry language");
            a.shrine=ShrineKind.Ammo;room.items.Clear();Frame(a,16);room.items.Add(shrine);Frame(a,17);
            Card(a,"Ammo Shrine","Shrine","Refills ammo for all held guns at the cost of +3.5 Curse.","classified shrine wins");
            Screen.width=202;Frame(a,18);None(a,"179px width");
            Screen.width=203;Screen.height=373;Frame(a,19);None(a,"71px height");
            Screen.height=374;a.hint="";Frame(a,20);Card(a,"Ammo Shrine","Shrine","Refills ammo for all held guns at the cost of +3.5 Curse.","180x72 exact, empty footer");
            Check(a.dropInfoRectW==180 && a.dropInfoRectH<=72,"clipped to available");
            Screen.width=1280;Screen.height=720;a.teamBottom=50f;Frame(a,21);
            Check(a.dropInfoRectY==62,"team vitals placement");
            int scans=room.scans;a.dropInfoRow=new object();Frame(a,22);
            Check(a.pickups==1 && UiSkin.labels.Count==0 && room.scans==scans,"pickup row wins and skips interactable scan");
            a.dropInfoRow=null;a.gate=false;Frame(a,23);None(a,"closed outer panel gate");Check(room.scans==scans,"closed gate skips scan");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"T3-P3-W10-04 PASS C#5 checks=$count; real card + panel adapter/fallback; drawing calls only, screenshots unverified"
