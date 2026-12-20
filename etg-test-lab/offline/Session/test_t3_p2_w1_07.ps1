# Offline, in-memory only: project the production owner, filter and selection against fake df controls.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$ui = Join-Path $src 'Gameplay/ItemsAndOther/UI/EtgMultiplayerBrowserUi.cs'
$menu = [IO.File]::ReadAllText((Join-Path (Split-Path $ui) 'EtgMultiplayerMenu.cs'))
$names = 'browser(Compatible|Details|Distance|FilterDirty|Icons|Join|Joinable|Next|Page|Previous|Search|SearchIcon|StateIcon)'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Check-Source([string]$code, [string]$path) {
    if ($code -cnotmatch "\b$names\b|\\[uU]") { return }
    $tree = [CSharpSyntaxTree]::ParseText($code,$options)
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        if ($node -is [FieldDeclarationSyntax]) {
            foreach ($var in $node.Declaration.Variables) {
                if ($var.Identifier.ValueText -cnotmatch "^$names$") { continue }
                if ($path -ne $ui -or $node.Parent.Identifier.ValueText -cne 'BrowserControlsManager' -or
                    $node.Modifiers.ToString() -cne 'private') { throw "Unexpected field $var in $path" }
            }
        }
        if ($node -is [IdentifierNameSyntax] -and $node.Identifier.ValueText -ceq 'browserIcons') {
            # No alias, return, or forwarding of the backing array; individual icons are UI handles.
            $p = $node.Parent
            if (!(($p -is [AssignmentExpressionSyntax] -and $p.Left -eq $node) -or
                  ($p -is [ElementAccessExpressionSyntax] -and $p.Expression -eq $node) -or
                  ($p -is [MemberAccessExpressionSyntax] -and $p.Name.Identifier.ValueText -ceq 'Length') -or
                  ($p -is [BinaryExpressionSyntax] -and $p.Right.ToString() -eq 'null') -or
                  ($p -is [ForEachStatementSyntax] -and $p.Expression -eq $node))) {
                throw "Forbidden icon escape: $p in $path"
            }
        }
        if ($node -is [AssignmentExpressionSyntax]) { $target = $node.Left }
        elseif ($node -is [ArgumentSyntax] -and $node.RefKindKeyword.ValueText -in 'ref','out') { $target = $node.Expression }
        elseif (($node -is [PostfixUnaryExpressionSyntax] -or $node -is [PrefixUnaryExpressionSyntax]) -and
                $node.OperatorToken.ValueText -in '++','--') { $target = $node.Operand }
        else { continue }
        while ($target -is [ParenthesizedExpressionSyntax] -or $target -is [ElementAccessExpressionSyntax]) {
            $target = $target.Expression
        }
        if ($target -is [MemberAccessExpressionSyntax]) { $target = $target.Name }
        if ($target -isnot [IdentifierNameSyntax] -or $target.Identifier.ValueText -cnotmatch "^$names$") { continue }
        $scope = $node.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if ($path -ne $ui -or $scope.Identifier.ValueText -cne 'BrowserControlsManager' -or $node -is [ArgumentSyntax]) {
            throw "Forbidden write: $node in $path"
        }
    }
}
$files = @(Get-ChildItem $src -File -Recurse -Force -Filter '*.cs')
foreach ($file in $files) { Check-Source ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
$negative = 0
foreach ($bad in 'this.browserJoin = null;', 'browserPage++;', 'browserIcons[0] = null;', 'F(ref browserPage);', 'F(out browserNext);') {
    try { Check-Source "class Other { void M(){ $bad } }" 'negative' }
    catch { if ($_.Exception.Message -notlike 'Forbidden write:*') { throw }; $negative++; continue }
    throw "Missed: $bad"
}
try { Check-Source 'class BrowserControlsManager { object Leak(){ return browserIcons; } }' $ui }
catch { if ($_.Exception.Message -notlike 'Forbidden icon escape:*') { throw }; $negative++ }
if ($negative -ne 6) { throw 'Icon alias not detected' }

$body = [IO.File]::ReadAllText($ui)
$tree = [CSharpSyntaxTree]::ParseText($body,$options)
if (@($tree.GetDiagnostics()).Count) { throw ($tree.GetDiagnostics() -join '; ') }
function One-BrowserMember($type, [string]$name) {
    $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous browser member $($type.Identifier).$name" }
    $nodes[0]
}
$service = One-BrowserMember $tree.GetRoot().Members[0] RoomBrowserPresentation
$manager = One-BrowserMember $service BrowserControlsManager
$chromeField = One-BrowserMember $manager chrome
$chromeMethod = One-BrowserMember $manager Chrome
if ($chromeField.Modifiers.ToString() -cne 'private' -or $chromeField.Declaration.Type.ToString() -cne 'EtgMultiplayer.LobbyChromePresentation' -or
    $chromeMethod.ToString() -notmatch 'if \(chrome == null\) chrome = new EtgMultiplayer\.LobbyChromePresentation\(host\);\s*return chrome;') { throw 'Chrome must stay a separate lazy instance owner' }
$hostPath = Join-Path (Split-Path $ui) 'EtgMultiplayerBackgroundInputGuard.cs'
$hostTree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($hostPath),$options)
$hostPart = One-BrowserMember $hostTree.GetRoot().Members[0] EtgMultiplayerPlugin
$port = One-BrowserMember $hostPart RoomBrowserHost
$keep = @(
    'internal static class RoomBrowserPresentation {'
    (One-BrowserMember $service BrowserRowsPerPage).ToString()
    'internal sealed class BrowserControlsManager {'
    foreach ($m in $manager.Members) {
        if ($m -ne $chromeField -and $m -ne $chromeMethod) { $m.ToString() }
    }
    '}'
    foreach ($name in 'SelectedBrowserRoom','CanVerifyRoom','BrowserFilterDue','RefreshBrowserFilter','SelectBrowserRow') {
        $member = (One-BrowserMember $service $name).ToString()
        if ($name -in 'BrowserFilterDue','RefreshBrowserFilter') { $member.Replace('private static','internal static') } else { $member }
    }
    '}'
    foreach ($name in 'BrowserUiDisplayState','browserControls','browserUiDisplayState','browserJoin','SelectBrowserRow') { (One-BrowserMember $hostPart $name).ToString() }
    'internal struct RoomBrowserHost {'
    foreach ($name in 'owner','RoomBrowserHost','Display','Menu','Template','InputAtlas','RoomRows','Rooms','Revision','OnlyJoinable','OnlyCompatible','Nearby','Busy','Validating','NeedsRepair','RequestDirectory','VerifyRoom','Now','Button','Label','Sprite','StyleInput') {
        (One-BrowserMember $port $name).ToString()
    }
    '}'
)
$keep = ($keep -join [Environment]::NewLine).Replace('RoomBrowserNative','RoomBrowserHost').Replace('RoomBrowserDisplay','BrowserUiDisplayState')
function Check-Order($text, $steps) {
    $pos = -1
    foreach ($step in $steps) {
        $pos = $text.IndexOf($step,$pos+1,[StringComparison]::Ordinal)
        if ($pos -lt 0) { throw "Order: $step" }
    }
}
Check-Order $menu @('directoryFriends = false;', 'browserControls.DirectoryChanged();','directoryFriends = true;', 'browserControls.DirectoryChanged();', 'networkSteamRoomRows = null;', 'browserControls.ClearForRebuild();', 'lobbyChrome.ClearForRebuild();', 'ClearBrowserPresentation();')
$chrome = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerLobbyPresentation.cs'))
$chromeClear = [regex]::Matches($chrome, '(?ms)(?:internal|private) void ClearForRebuild\(\)\s*\{.*?^\s*\}')
if ($chromeClear.Count -ne 1) { throw 'Missing lobby chrome clear owner' }
Check-Order $chromeClear[0].Value @('menuBackdrop = menuTopBand = menuBottomBand = menuDivider = menuGate = null;')
Check-Order $body @('void DirectoryChanged()', 'browserFilterDirty = true;', 'browserPage = 0;', 'void FilterChanged(', 'browserPage = 0;', 'browserFilterDirty = true;', 'host.RequestDirectory();', 'void FilterRebuilt(', 'browserFilterDirty = false;', 'host.Display.browserFilterRevision = host.Revision;', 'browserPage = Mathf.Clamp(', 'void ClearForRebuild()', 'browserSearch = null;', 'browserIcons = null;', 'browserSearchIcon = browserStateIcon = null;', 'browserJoin = browserPrevious = browserNext = browserJoinable = browserCompatible = browserDistance = null;', 'browserDetails = null;')

Check-Order (One-BrowserMember $port RequestDirectory).ToString() @('owner.RequestSteamDirectory(true);')

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
#pragma warning disable 0649
public class EtgMultiplayerPlugin {
    internal class dfTextureSprite {
        public string name;
        public bool IsVisible, IsInteractive, CanFocus;
        public object Texture;
        public Vector2 Size;
    }
    internal class dfTextbox : dfTextureSprite {
        public object Font, Padding; public dfAtlas Atlas;
        public string Text, BackgroundSprite, SelectionSprite;
        public int MaxLength;
        public bool SelectOnFocus;
        public float TextScale;
        public dfPivotPoint Pivot;
    }
    internal class NetworkAddressTextbox : dfTextbox {}
    internal class dfAtlas {}
    internal class Texture2D { public string Name; }
    internal delegate void MouseEventHandler();
    internal class dfButton : NetworkAddressTextbox { public MouseEventHandler Click; }
    internal class dfLabel { public bool ProcessMarkup; }
    internal class dfPanel { public T AddControl<T>() where T:new() { return new T(); } }
    class MainMenu { public dfButton NewGameButton = new dfButton(); }
    class RectOffset { public RectOffset(int a,int b,int c,int d) {} }
    internal struct Vector2 { public Vector2(float a,float b) {} }
    internal enum dfPivotPoint { TopLeft }
    static class Time { public static float unscaledTime; }
    static class SteamRoomText { public static string Clean(string s,int limit) { return s.Trim(); } }
    static class Mathf { public static int Clamp(int n,int min,int max) { return Math.Min(max,Math.Max(n,min)); } }
    internal class SteamRoomListing { public string Name, Id; public bool Joinable, Compatible; }
    dfPanel networkMenu;
    MainMenu networkMainMenu = new MainMenu();
    NetworkAddressTextbox networkAddressInput = new NetworkAddressTextbox();
    dfButton[] networkSteamRoomRows = { new dfButton(), new dfButton(), new dfButton(), new dfButton(), new dfButton() };
    bool directoryOnlyJoinable, directoryOnlyCompatible, directoryNearby;
    bool directoryBusy;
    string directoryJoinTarget="", steamAvailabilityReason="";
    static class SteamGameBridge { public const string InstallFailure="repair"; }
    uint directoryRevision;
    List<SteamRoomListing> directoryRooms = new List<SteamRoomListing>();
    string joined;
    int requests;
    void JoinDirectoryRoom(string id) { joined = id; }
    void RequestSteamDirectory(bool force) {
        Check(force && browserControls.Page == 0 && browserControls.FilterDirty, "reset before request");
        requests++;
    }
    static void LobbyInputStyle(dfTextbox t) {}
    Texture2D LobbySprite(string name, bool enabled) { return new Texture2D { Name = name }; }
    dfButton CreateNetworkMenuButton(string name, MouseEventHandler action) { return new dfButton { name=name, Click=action }; }
    dfLabel CreateNetworkMenuLabel(string name) { return new dfLabel(); }
    // PRODUCT
    void RefreshBrowserFilter() { RoomBrowserPresentation.RefreshBrowserFilter(new RoomBrowserHost(this), browserControls, browserUiDisplayState); }
    bool BrowserFilterDue() { return RoomBrowserPresentation.BrowserFilterDue(new RoomBrowserHost(this), browserControls, browserUiDisplayState); }
    static int checks;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        checks++;
    }
    public static int Run() {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        var x = a.browserControls;
        var y = b.browserControls;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        var type = typeof(RoomBrowserPresentation.BrowserControlsManager);
        var fields = type.GetFields(flags);
        Check(fields.Length==13 && type.GetFields(flags|BindingFlags.Static).Length==13, "13 per instance fields");
        foreach (var f in fields) Check(f.IsPrivate, f.Name);
        foreach (var p in type.GetProperties(flags)) Check(!p.CanWrite, p.Name);
        foreach (var m in type.GetMethods(flags)) {
            Type t = m.ReturnType;
            Check(t == typeof(void) || t == typeof(int) || t == typeof(bool) || t == typeof(dfButton)
                || t == typeof(dfLabel) || t == typeof(NetworkAddressTextbox) || t == typeof(dfTextureSprite), m.Name);
        }
        Check(!typeof(EtgMultiplayerPlugin).GetProperty("browserJoin",flags).CanWrite, "read-only join");
        Check(x != y && x.Page == 0 && x.FilterDirty && !x.EnsureBuilt(new RoomBrowserHost(a)), "initial");
        a.networkMenu = new dfPanel();
        b.networkMenu = new dfPanel();
        Check(x.EnsureBuilt(new RoomBrowserHost(a)) && !x.EnsureBuilt(new RoomBrowserHost(a)) && y.EnsureBuilt(new RoomBrowserHost(b)), "lazy build");
        Check(x.Search.Text=="" && x.Search.MaxLength==48 && a.browserJoin==x.Join && a.browserJoin!=b.browserJoin, "defaults");
        for (int i=0;i<5;i++) {
            Check(x.IconAt(i)!=y.IconAt(i) && !x.IconAt(i).IsVisible, "icon isolation");
            x.IconAt(i).IsVisible=true;
        }
        x.HideIcons();
        for (int i=0;i<5;i++) Check(!x.IconAt(i).IsVisible, "hidden");
        for (int i=0;i<11;i++) a.directoryRooms.Add(new SteamRoomListing {
            Id=i.ToString(), Name="room"+i, Joinable=i!=0, Compatible=i!=1 });
        a.RefreshBrowserFilter();
        Check(!x.FilterDirty && !a.BrowserFilterDue(), "applied");
        x.Previous.Click(); Check(x.Page==0,"lower");
        x.Next.Click(); x.Next.Click(); x.Next.Click(); Check(x.Page==2,"last partial");
        a.SelectBrowserRow(0);
        a.directoryJoinTarget="9"; x.Join.Click(); Check(a.joined==null,"existing verification retains its target");
        a.directoryJoinTarget=""; x.Join.Click(); Check(a.joined=="10","join selected");
        a.directoryRooms.RemoveAt(10); a.directoryRevision++; a.RefreshBrowserFilter(); x.Next.Click();
        Check(x.Page==1 && a.browserUiDisplayState.browserFilterRevision==1,"exact page clamp");
        var old = x.IconAt(0);
        x.ClearForRebuild();
        foreach (var f in fields) if (!f.FieldType.IsValueType) Check(f.GetValue(x)==null, "cleared "+f.Name);
        Check(!x.FilterDirty && x.Page==1 && x.EnsureBuilt(new RoomBrowserHost(a)) && x.IconAt(0)!=old, "rebuild retains filter/page");
        x.Joinable.Click(); a.RefreshBrowserFilter(); Check(a.browserUiDisplayState.browserFiltered.Count==9,"joinable");
        x.Next.Click(); x.Compatible.Click(); a.RefreshBrowserFilter(); Check(a.browserUiDisplayState.browserFiltered.Count==8,"compatible");
        x.Next.Click(); x.Distance.Click(); a.RefreshBrowserFilter(); Check(a.requests==3 && a.directoryNearby,"distance");
        x.Next.Click(); x.DirectoryChanged(); Check(x.Page==0 && x.FilterDirty,"directory");
        a.RefreshBrowserFilter(); x.Next.Click(); x.Search.Text="not found"; a.RefreshBrowserFilter();
        Check(x.Page==1 && !a.BrowserFilterDue(),"debounce");
        Time.unscaledTime=0.3f; a.RefreshBrowserFilter();
        Check(x.Page==0 && !x.FilterDirty && a.browserUiDisplayState.browserFiltered.Count==0,"empty clamp");
        Check(y.FilterDirty && y.Page==0 && y.Search.Text=="" && b.requests==0,"independent");
        return checks;
    }
}
'@
Add-Type -TypeDefinition ($fixture.Replace('// PRODUCT', $keep)) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W1-07 src=$($files.Count) fields=13 externalWrites=0 refOut=0 collectionReturns=0 negatives=$negative/6 CSharp5 checks=$count"
