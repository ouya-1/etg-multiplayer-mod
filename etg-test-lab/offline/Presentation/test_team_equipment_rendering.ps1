#requires -Version 7.2
param([ValidateSet(1)][int]$MaxParallel = 1)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$src = Join-Path $PSScriptRoot '../../../src/Gameplay'
$ui = Join-Path $src 'ItemsAndOther/UI'
function Members($file, $include, $exclude = @()) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file))
    foreach ($node in $tree.GetRoot().Members[0].Members.Where({ $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })[0].Members) {
        $name = if ($node.Declaration) { $node.Declaration.Variables[0].Identifier.ValueText } else { $node.Identifier.ValueText }
        if ((!$include -or $name -in $include) -and $name -notin $exclude) { $node.ToString() }
    }
}
$source = @(
    @'
using System;
using System.Collections.Generic;
using System.Text;
namespace Dungeonator { class Dungeon {} }
namespace EtgMultiplayer {
    struct Vector2 {
        public float x,y;
        public Vector2(float x, float y) { this.x=x; this.y=y; }
    }
    struct Vector3 { public float x,y; }
    struct Rect {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h) { this.x=x; this.y=y; width=w; height=h; }
        public float xMax => x+width;
        public float yMax => y+height;
        public Vector2 center => new Vector2(x+width/2,y+height/2);
        public static Rect zero;
        public bool Contains(Vector2 p) => p.x>=x && p.x<xMax && p.y>=y && p.y<yMax;
    }
    struct Color {
        public static Color white;
        public Color(float r,float g,float b,float a) {}
        public static Color Lerp(Color a,Color b,float t) => a;
    }
    struct Matrix4x4 { public static Matrix4x4 identity; public float angle; }
    class Texture { public int width=512, height=1024; }
    class RenderTexture : Texture {}
    class Material { public Texture mainTexture = new Texture(); }
    class tk2dSpriteDefinition {
        public enum FlipMode { None, Tk2d, TPackerCW }
        public FlipMode flipped;
        public Material materialInst, material = new Material();
        public Vector2[] uvs = { new Vector2(0,0), new Vector2(.5f,0), new Vector2(0,.125f), new Vector2(.5f,.125f) };
    }
    class tk2dSpriteCollectionData {
        public tk2dSpriteDefinition[] spriteDefinitions = new tk2dSpriteDefinition[12];
        public int GetSpriteIdByName(string key,int fallback) => key=="journal" ? 9 : fallback;
    }
    class tk2dBaseSprite { public tk2dSpriteCollectionData Collection; public int spriteId; }
    class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
    class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
    class Animator {
        public tk2dSpriteAnimationClip idle;
        public tk2dSpriteAnimationClip GetClipByName(string name) => name=="idle_E" ? idle : null;
    }
    class EncounterTrackable { public EncounterTrackable journalData; public string AmmonomiconSprite; }
    class AmmonomiconController {
        public static bool HasInstance=true;
        public static AmmonomiconController Instance=new AmmonomiconController();
        public tk2dSpriteCollectionData EncounterIconCollection;
    }
    class PickupObject {
        public int PickupObjectId, quality;
        public tk2dBaseSprite sprite;
        public bool CanBeDropped=true;
        public bool CanActuallyBeDropped(PlayerController p) => CanBeDropped;
    }
    class Gun : PickupObject {
        public int DefaultSpriteID, form;
        public bool InfiniteAmmo, usesDirectionalIdleAnimations;
        public string idleAnimation;
        public Animator spriteAnimator;
        public EncounterTrackable encounterTrackable;
        public static int reads;
        public tk2dBaseSprite GetSprite() { reads++; return sprite; }
    }
    class PlayerItem : PickupObject {}
    class PassiveItem : PickupObject {}
    class SynergyCompletionItem : PassiveItem {}
    static class PickupObjectDatabase {
        public static int reads;
        public static Dictionary<int,PickupObject> items = new Dictionary<int,PickupObject>();
        public static PickupObject GetById(int id) { reads++; return items[id]; }
    }
    class PlayerController {
        public PlayerController inventory => this;
        public List<Gun> AllGuns=new List<Gun>();
        public List<PlayerItem> activeItems=new List<PlayerItem>();
        public List<PassiveItem> passiveItems=new List<PassiveItem>();
        public bool EverHadMap, IsGhost;
        public int characterIdentity;
        public int GetInstanceID() => 1;
    }
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public Dungeonator.Dungeon Dungeon=new Dungeonator.Dungeon();
        public PlayerController PrimaryPlayer=new PlayerController();
        public bool IsLoadingLevel;
    }
    class AdvancedSynergyEntry {}
    class Peer { public byte charIdentity; }
    class PlayerVitals { public string equipText; public int equipmentRevision; }
    class GlobalItemIds { public const int Map=137; }
    enum KeyCode { None, U, Escape }
    enum EventType { Layout, Repaint, ScrollWheel }
    class Event { public static Event current=new Event(); public EventType type; }
    static class Screen { public static int width=900,height=540; }
    static class Time { public static int frameCount; }
    static class Input {
        public static Vector3 mousePosition;
        public static KeyCode key;
        public static float wheel;
        public static float GetAxis(string name) => wheel;
        public static bool GetKeyDown(KeyCode code) => code==key;
        public static bool GetMouseButton(int index) => false;
        public static bool GetMouseButtonDown(int index) => false;
    }
    class Minimap {
        public static bool HasInstance;
        public static Minimap Instance;
        public bool IsFullscreen;
        public void ToggleMinimap(bool on) {}
    }
    class BraveInput { public GungeonActions ActiveActions; public static void ConsumeAllAcrossInstances(GungeonActions.GungeonActionType action) {} }
    class GungeonActions {
        public GungeonActions PauseAction;
        public bool WasPressed;
        public void Suppress() {}
        public enum GungeonActionType { Shoot }
    }
    static class NetworkPresentationUi {
        public static void ReleaseInput(ref PlayerController p,string source) { p=null; }
        public static void SyncInput(PlayerController next,ref PlayerController p,string source) { p=next; }
    }
    static class Mathf {
        public static float Min(float a,float b) => Math.Min(a,b);
        public static float Max(float a,float b) => Math.Max(a,b);
        public static float Abs(float x) => Math.Abs(x);
        public static float Round(float x) => (float)Math.Round(x);
        public static int RoundToInt(float x) => (int)Math.Round(x);
        public static float Clamp(float x,float a,float b) => Max(a,Min(b,x));
    }
    enum TextAnchor { UpperLeft, MiddleLeft, MiddleRight, MiddleCenter }
    class GUIStyle { public bool wordWrap; public GUIStyle normal => this; public Color textColor; }
    static class UiTheme {
        public static Color Backdrop, Band, Surface, SurfaceRaised, Line, Border, Muted, Faint, Brass, BrassBright, Ink, Crimson, CrimsonDeep, SurfaceHover, Mint;
        static GUIStyle style = new GUIStyle();
        public static GUIStyle Text(int px,TextAnchor a,bool b) => style;
        public static Color WithAlpha(Color c,float a) => c;
        public static void Fill(Rect r,Color c) {}
        public static void Panel(Rect r,Color a,Color b,float s) {}
        public static void Frame(Rect r,Color c,float s) {}
        public static void ShadowedLabel(Rect r,string t,int px,Color c,TextAnchor a,bool b,float s) {}
    }
    static class UiSkin { public static void ShadowLabel(Rect r,string t,GUIStyle s) {} }
    static class GUIUtility { public static void RotateAroundPivot(float angle,Vector2 center) { GUI.matrix.angle += angle; } }
    static class GUI {
        public static Color color, contentColor, backgroundColor;
        public static Matrix4x4 matrix;
        public static int draws, depth;
        public static Rect area, uv;
        public static Texture last;
        public static float angle;
        public static Vector2 BeginScrollView(Rect r, Vector2 p, Rect content) { depth++; return p; }
        public static void EndScrollView() { depth--; }
        public static void DrawTextureWithTexCoords(Rect r,Texture texture,Rect coords,bool alpha) {
            draws++; last=texture; area=r; uv=coords; angle=matrix.angle;
        }
    }
    static class TeamHudPresentation { public static string FitHudLabel(string s,int n) => s; }
    static class DropInfoDetails { public static string ItemType(PickupObject item,EtgMultiplayerPlugin game) => "item"; }
    public class EtgMultiplayerPlugin {
        const int MaxPeers=3;
        int mySlot, DropInfoTextGeneration;
        bool IsClient, localDowned, sessionStarted=true;
        Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        Dictionary<int,string> playerNames=new Dictionary<int,string>();
        Peer PeerForSlot(int slot) => null;
        int EffectiveGunPickupId(Gun g) => g.form>0 ? g.form : g.PickupObjectId;
        string DisplayName(int slot) => "P"+slot;
        bool IsCoopDown(int slot) => false;
        bool IsMinimapTeamEquipmentBlocked() => GameManager.Instance.IsLoadingLevel;
        bool ShouldShowMinimapTeamEquipmentHint() => false;
        KeyCode TeamEquipmentToggleKey() => KeyCode.U;
        void ClearMinimapDockHoverState() {}
        void ClearHoveredTeammateTeleport() {}
        void TryGetBraveInput(int slot,out BraveInput input) { input=null; }
        Color SlotColor(int slot) => Color.white;
        float HudScale() => 1;
        bool DropInfoIsEnglish() => true;
        void DrawMinimapTopTextHint(int count,float scale,bool english) {}
        static string DropInfoName(PickupObject p) => "Gear"+p.PickupObjectId;
        static string DropInfoQualityText(int q) => "B";
        static Color DropInfoQualityColor(int q) => Color.white;
        string DropInfoDescription(PickupObject p,Gun g) => "details";
        float DropInfoTextHeight(GUIStyle s,string t,float w) => 12;
        TeamEquipmentSynergyRule[] EnsureTeamEquipmentSynergyRules() => new[] {
            new TeamEquipmentSynergyRule { Name="Pair", MandatoryGunIds=new[]{444,404}, NumberObjectsRequired=2 }
        };
'@
    Members "$ui/EtgMultiplayerMinimapTeamEquipment.cs" @() @(
        'TeamEquipmentToggleKey','IsMinimapTeamEquipmentBlocked','ShouldShowMinimapTeamEquipmentHint',
        'EnsureTeamEquipmentSynergyRules','ResolveTeamEquipmentSynergyName','InjectTeammateSynergiesIntoDockTooltip',
        'InjectTeammateSynergiesIntoGroundDropInfo','DrawMinimapTopTextHint')
    Members "$ui/EtgMultiplayerMinimapDockDrop.cs" @('FitDropInfoIcon')
    Members "$src/Combat/EtgMultiplayerDeathSummaryRegistry.cs" @(
        'SettlementIcon','settlementIcons','localWeaponIcons','EquipmentAtlasIcon','DrawEquipmentIcon',
        'ResolvePickupIcon','CachedPickupIcon','CaptureRuntimeWeaponIcons','PrepareSettlementItemIcon','DrawTeamItemIcon')
    @'
        static void Check(bool ok,string name) { if (!ok) throw new Exception(name); }
        static tk2dSpriteCollectionData atlas = new tk2dSpriteCollectionData();
        static Gun Register(int id,int sprite) {
            var g=new Gun { PickupObjectId=id, sprite=new tk2dBaseSprite { Collection=atlas,spriteId=sprite } };
            PickupObjectDatabase.items[id]=g;
            return g;
        }
        void Frame(KeyCode key=KeyCode.None) {
            Time.frameCount++;
            Input.key=key;
            TickTeamEquipmentOverlay(true);
            Event.current.type=EventType.Layout;
            int before=GUI.draws;
            DrawMinimapTeamEquipmentUi();
            Check(GUI.draws==before && GUI.depth==0,"layout drew tiles or left a scroll group open");
            Event.current.type=EventType.Repaint;
            DrawMinimapTeamEquipmentUi();
            Check(GUI.depth==0,"repaint left a scroll group open");
        }
        void Run() {
            for (int i=0;i<atlas.spriteDefinitions.Length;i++) atlas.spriteDefinitions[i]=new tk2dSpriteDefinition();
            int[] ids={444,404,417,181,95};
            for (int i=0;i<ids.Length;i++) {
                var gun=Register(ids[i],i+1);
                Check(ResolvePickupIcon(gun).texture==atlas.spriteDefinitions[i+1].material.mainTexture,"template "+ids[i]);
            }
            var special=Register(51,0);
            Check(ResolvePickupIcon(special)==null,"uninitialized frame zero");
            var other=new tk2dSpriteCollectionData();
            other.spriteDefinitions[0]=new tk2dSpriteDefinition();
            special.idleAnimation="idle";
            special.usesDirectionalIdleAnimations=true;
            special.spriteAnimator=new Animator { idle=new tk2dSpriteAnimationClip { frames=new[] {
                new tk2dSpriteAnimationFrame { spriteCollection=other, spriteId=0 } } } };
            Check(ResolvePickupIcon(special).texture==other.spriteDefinitions[0].material.mainTexture,"directional idle on other atlas");
            special.spriteAnimator=null;
            special.encounterTrackable=new EncounterTrackable { journalData=new EncounterTrackable { AmmonomiconSprite="journal" } };
            AmmonomiconController.Instance.EncounterIconCollection=atlas;
            Check(ResolvePickupIcon(special).texture==atlas.spriteDefinitions[9].material.mainTexture,"journal");
            var def=atlas.spriteDefinitions[2];
            foreach (var mode in new[]{tk2dSpriteDefinition.FlipMode.Tk2d,tk2dSpriteDefinition.FlipMode.TPackerCW}) {
                def.flipped=mode;
                float u=mode==tk2dSpriteDefinition.FlipMode.Tk2d ? .25f : 0;
                def.uvs=new[]{new Vector2(u,0),new Vector2(u,.25f),new Vector2(.25f-u,0),new Vector2(.25f-u,.25f)};
                var icon=ResolvePickupIcon(PickupObjectDatabase.items[404]);
                GUI.matrix.angle=5;
                DrawEquipmentIcon(new Rect(0,0,32,32),icon);
                Check(GUI.angle==95 && GUI.matrix.angle==5 && GUI.area.width==16 && GUI.area.height==32,"rotation, fit, restore");
                Check(GUI.uv.xMax==u && GUI.uv.x==.25f-u && GUI.uv.y==0 && GUI.uv.yMax==.25f,"signed UV corners");
            }
            var player=GameManager.Instance.PrimaryPlayer;
            var local=(Gun)PickupObjectDatabase.items[444];
            player.AllGuns.Add(local);
            playerVitals[1]=new PlayerVitals { equipText="404" };
            Rect panel,close;
            ComputeTeamEquipmentOverlayRects(1,out panel,out close);
            Input.mousePosition=new Vector3 { x=panel.x+190, y=Screen.height-panel.y-65 };
            Frame(KeyCode.U);
            Check(teamEquipmentUi.overlayOpen && teamEquipmentUi.inputLockedPlayer==player,"open and lock");
            Check(teamEquipmentUi.hoveredPickupId==444 && teamEquipmentUi.tooltipCache.exchangeTitles.Count==1,"tooltip");
            Check(teamEquipmentUi.linkedHighlightKeys.Contains(TeamEquipmentSynergyCore.MakeItemKey(1,404)),"linked swap");
            Stable(2,2);
            for(int i=0;i<10;i++) { Frame(KeyCode.Escape); Check(teamEquipmentUi.inputLockedPlayer==null,"release"); Frame(KeyCode.U); }
            int reads=Gun.reads;
            Frame(KeyCode.U);
            Check(!teamEquipmentUi.overlayOpen,"toggle closed");
            Frame(KeyCode.U);
            Check(teamEquipmentUi.overlayOpen && Gun.reads==reads,"reopen without icon rebuild");
            playerVitals[1].equipText="417";
            Frame();
            Check(teamEquipmentUi.linkedHighlightKeys.Count==0 && teamEquipmentUi.tooltipCache.exchangeTitles.Count==0,"same-length roster change");
            local.form=95;
            playerVitals[1].equipText="444";
            Frame();
            PrepareSettlementItemIcon(444);
            DrawTeamItemIcon(0,444,panel,1,Color.white);
            Check(GUI.last==atlas.spriteDefinitions[5].material.mainTexture,"transformed local");
            DrawTeamItemIcon(1,444,panel,1,Color.white);
            Check(GUI.last==atlas.spriteDefinitions[1].material.mainTexture,"other owner's same id");
            for(int slot=1;slot<=3;slot++) {
                var many=new List<int>();
                for(int i=0;i<120;i++) { int id=1000*slot+i; Register(id,i%5+1); many.Add(id); }
                playerVitals[slot]=new PlayerVitals { equipText=string.Join(",",many) };
            }
            Frame();
            Input.mousePosition.y=Screen.height-panel.yMax+30;
            Input.wheel=-100;
            Frame(); Input.wheel=0;
            Check(teamEquipmentUi.scrollPos.y>0 && teamEquipmentUi.hoveredSlot==3,"scroll and hover last member " + teamEquipmentUi.hoveredSlot+" offset "+teamEquipmentUi.scrollPos.y);
            Stable(4,361);
            playerVitals.Remove(3);
            playerVitals.Remove(2);
            playerVitals[1].equipText="404";
            Frame();
            Check(teamEquipmentUi.scrollPos.y==0,"clamp after roster shrink");
            var party=teamEquipmentUi.cachedAnalysis;
            player.characterIdentity++;
            Frame();
            Check(party!=teamEquipmentUi.cachedAnalysis,"character replacement");
            GameManager.Instance.IsLoadingLevel=true;
            Frame();
            Check(!teamEquipmentUi.overlayOpen && settlementIcons.Count==0 && localWeaponIcons.Count==0,"floor release");
            GameManager.Instance.IsLoadingLevel=false;
            Frame(KeyCode.U);
            sessionStarted=false;
            Frame();
            Check(teamEquipmentUi.cachedAnalysis==null && settlementIcons.Count==0,"session release");
        }
        void Stable(int members,int count) {
            int db=PickupObjectDatabase.reads, sprites=Gun.reads, draws=GUI.draws;
            var party=teamEquipmentUi.cachedAnalysis;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<240;i++) Frame();
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            int painted=GUI.draws-draws;
            Console.WriteLine($"{members}P {count} items 240 frames draws={painted} database={PickupObjectDatabase.reads-db} sprites={Gun.reads-sprites} managed={bytes}B");
            Check(painted>0 && (members==2 ? painted==720 : painted<count*240),"visible grid and tooltip");
            Check(party==teamEquipmentUi.cachedAnalysis && db==PickupObjectDatabase.reads && sprites==Gun.reads,"stable reuse");
        }
        public static void Test() { new EtgMultiplayerPlugin().Run(); }
    }
}
'@
    [IO.File]::ReadAllText("$ui/EtgMultiplayerTeamEquipmentSynergyCore.cs").Replace('using System;','').Replace('using System.Collections.Generic;','')
) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -WarningAction SilentlyContinue -IgnoreWarnings
[EtgMultiplayer.EtgMultiplayerPlugin]::Test()
Write-Output 'TEAM EQUIPMENT RENDER PASS'
