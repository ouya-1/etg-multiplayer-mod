#requires -Version 7
$ErrorActionPreference = 'Stop'
foreach ($name in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$rsp = Get-Content -LiteralPath 'build/product-compile.rsp'
$references = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$owned = @('src/Gameplay/ItemsAndOther/UI/EtgMultiplayerDropInfoPanel.cs', 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs')
$parallel = @(& git -c core.quotePath=false diff --name-only HEAD -- src | Where-Object { $_ -notin $owned })
foreach ($line in $rsp) {
    $entry = $line.Trim('"')
    if ($entry.StartsWith('-r:')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($entry.Substring(3)))
    } elseif ($entry.EndsWith('.cs') -and ($entry -notlike '-*')) {
        $relative = [IO.Path]::GetRelativePath((Get-Location).Path, $entry).Replace('\','/')
        if ($relative -in $parallel) {
            $source = (& git show "HEAD:$relative") -join [Environment]::NewLine
            if ($LASTEXITCODE -ne 0) { throw "Cannot isolate parallel edits in $relative." }
        } else {
            $source = [IO.File]::ReadAllText($entry)
        }
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse, $entry, [Text.Encoding]::UTF8))
    }
}
if ($trees.Count -lt 2) { throw 'Missing production source list.' }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('DropInfoGate', $trees, $references, $options)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }

$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
function ReadSource($rel) {
    $s = [IO.File]::ReadAllText((Join-Path $root $rel))
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    return $t.GetRoot()
}
$file = ReadSource 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerDropInfoPanel.cs'
$adapter = ReadSource 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs'
$controller = $file.Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'DropInfoPanelPresentation' }
$owner = $adapter.Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
$iconRead = $owner.Members | Where-Object { $_.Identifier.Text -ceq 'DropInfoIcon' }
$iconClear = $owner.Members | Where-Object { $_.Identifier.Text -ceq 'ClearDropInfoIcon' }
if (!$controller -or !$iconRead -or !$iconClear) { throw 'Missing production code fixture inputs' }
$view = $adapter.Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
if ($view.BaseList.ToString() -notmatch 'DropInfoPanelPresentation.IContext') { throw 'Missing host port' }
if ($file.ToFullString() -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'Plugin partial remains in exit file.' }
if ($view.BaseList.ToString() -notmatch 'DropInfoDetails.ISynergyContext' -or $view.BaseList.ToString() -notmatch 'InteractableInfo.IView') { throw 'Lost a required adapter interface.' }
$presenter=$controller.ToFullString()
foreach($method in $controller.Members | Where-Object {$_.Identifier.Text -in 'DropInfoLayoutDetails','BuildDropInfoVisualLayout','PopulateStatRows','SyncDropInfoRow'}) {
    $presenter=$presenter.Replace($method.ToFullString(),'')
}
$source = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
internal struct Vector2 { public float x,y; public Vector2(float a,float b) {x=a;y=b;} }
internal static class Mathf { public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);} public static float Abs(float a){return Math.Abs(a);} }
internal static class Screen { internal static float width,height; }
internal sealed class tk2dSpriteCollectionData { internal int GetInstanceID(){return 42;} }
internal class PickupObject { internal int PickupObjectId; internal int quality=1; }
internal sealed class Gun:PickupObject {}
internal sealed class ShopItemController { internal int ModifiedPrice=2; }
internal sealed class Inventory { internal List<Gun> AllGuns=new List<Gun>(); }
internal sealed class PlayerController { internal Gun CurrentGun=null, CurrentSecondaryGun=null; internal List<int> ActiveExtraSynergies=new List<int>(); internal Inventory inventory=new Inventory(); internal List<PickupObject> passiveItems=new List<PickupObject>(),activeItems=new List<PickupObject>(); }
internal sealed class GameManager { internal static GameManager Instance=new GameManager(); internal static bool HasInstance {get{return Instance!=null;}} internal PlayerController PrimaryPlayer=new PlayerController(),SecondaryPlayer=null; }
internal sealed class JournalEntry { internal static int ReloadDataSemaphore=0; }
internal static class DropInfoDetails { internal static int GunStatsSignature(Gun gun){return gun.PickupObjectId;} }
internal sealed class Sprite { internal tk2dSpriteCollectionData Collection=new tk2dSpriteCollectionData(); internal int spriteId=4; }
internal sealed class EtgMultiplayerPlugin {
    internal struct PickupHighlightCandidate { internal PickupObject pickup; internal int instanceId; internal Sprite sprite; internal object native; }
}
__PRESENTER__
internal sealed class PanelFixture : DropInfoPanelPresentation.IContext {
    internal int locale;
    public int OwnerBucket(PickupObject pickup){return 0;}
    public int TextGeneration {get{return locale;}}
    public string ShareKeyName(){return "F";}
    private sealed class SettlementIcon {}
    private sealed class DropInfoRow { internal tk2dSpriteCollectionData collection; internal int spriteId; }
    private sealed class State {
        internal SettlementIcon dropInfoCurrentIcon; internal tk2dSpriteCollectionData dropInfoIconCollection;
        internal int dropInfoIconSpriteId=-1; internal bool dropInfoIconResolved;
    }
    private readonly State dropInfoState=new State();
    private readonly DropInfoPanelPresentation dropInfoPresentation=new DropInfoPanelPresentation();
    private int reads, destroys;
    private SettlementIcon ResolveCollectionIcon(tk2dSpriteCollectionData collection,int id){reads++;return id==0?null:new SettlementIcon();}
    private void DestroySettlementTexture(SettlementIcon icon){if(icon!=null)destroys++;}
    __ICON_READ__
    __ICON_CLEAR__
    internal static void Check(){
        var a=new PanelFixture();var b=new PanelFixture();var p=a.dropInfoPresentation;
        var c=new EtgMultiplayerPlugin.PickupHighlightCandidate{instanceId=55,pickup=new PickupObject{PickupObjectId=99},sprite=new Sprite(),native=null};
        int s=p.ComputeDropInfoSignature(c,a);
        if(!p.CanReuseRow(true,s,s,1,1)||p.CanReuseRow(false,s,s,1,1)||p.CanReuseRow(true,s,s,1,2))throw new Exception("cache reuse");
        GameManager.Instance.PrimaryPlayer.passiveItems.Add(new PickupObject{PickupObjectId=3});
        int changed=p.ComputeDropInfoSignature(c,a);
        if(p.CanReuseRow(true,s,changed,1,1))throw new Exception("stale inventory details");
        a.locale++; if(p.CanReuseRow(true,changed,p.ComputeDropInfoSignature(c,a),1,1))throw new Exception("stale language details");
        var row=new DropInfoRow{collection=c.sprite.Collection,spriteId=0};
        if(a.DropInfoIcon(row)!=null || a.DropInfoIcon(row)!=null || a.reads!=1)throw new Exception("missing icon retried");
        row.spriteId=1;var icon=a.DropInfoIcon(row);
        if(icon==null || a.DropInfoIcon(row)!=icon || a.reads!=2 || b.reads!=0)throw new Exception("key or instance isolation");
        b.DropInfoIcon(row);a.ClearDropInfoIcon();a.ClearDropInfoIcon();
        if(a.destroys!=1 || a.dropInfoState.dropInfoIconResolved || b.destroys!=0 || !b.dropInfoState.dropInfoIconResolved)throw new Exception("clear/owner");
        float pad,x,top,avail,width;Screen.height=400;Screen.width=15;
        p.Bounds(1,new Vector2(2,0),40,out pad,out x,out top,out avail,out width);
        if(width!=0 || top!=48 || avail!=342)throw new Exception("narrow layout");
    }
}
public static class DropPanelW22Check {public static void Run(){PanelFixture.Check();}}
}
'@
$source = $source.Replace('__PRESENTER__',$presenter).Replace('__ICON_READ__',$iconRead.ToString()).Replace('__ICON_CLEAR__',$iconClear.ToString())
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.DropPanelW22Check]::Run()
'PASS: inventory/locale invalidation, scale, missing icon, per-instance double clear, narrow bounds.'