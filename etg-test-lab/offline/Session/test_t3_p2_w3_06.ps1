#requires -Version 7.0
# T3-P2-W3-06 / #2659. Real manager and getters, in-memory control doubles, no game.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$fields = 'menuBackdrop','menuTopBand','menuBottomBand','menuDivider','menuGate',
          'menuSubtitle','menuFieldTitle','menuVisibilityTitle','menuFacts','menuGateCaption','menuIpTab','menuRoomIdButton'
$aliases = 'menuDivider','menuGate','menuFieldTitle','menuVisibilityTitle','menuGateCaption'
$props = $fields -creplace '^menu',''
$pattern = ($fields -join '|') + '|lobbyChrome|\\[uU]|\p{Cf}'

function Check-Access($root, $owner, $path) {
    foreach ($node in $root.DescendantNodes()) {
        if ($node -is [VariableDeclaratorSyntax] -and $node.Identifier.ValueText -cin $fields) {
            if (!$owner -or $node.Parent.Parent.Parent -ne $owner -or
                $node.Parent.Parent.Modifiers.ToString() -cne 'private') { throw "Bad storage: $node in $path" }
        }
        if ($node -is [PropertyDeclarationSyntax] -and $node.Identifier.ValueText -cin $fields) {
            $name = $node.Identifier.ValueText
            $body = $node.AccessorList.Accessors[0].Body.DescendantTokens().Text -join ''
            $rootView = $path -ceq 'EtgMultiplayerLifecycle.cs' -and $node.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
                $node.Modifiers.ToString() -ceq 'private' -and $name -cin $aliases -and
                $body -ceq ('{returnlobbyChrome.' + ($name -creplace '^menu','') + ';}')
            $boardView = $path -ceq 'EtgMultiplayerMenu.cs' -and $node.Parent.Identifier.ValueText -ceq 'LobbyBoardPort' -and
                $node.Parent.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
                $node.Modifiers.ToString() -ceq 'internal' -and $name -cin 'menuDivider','menuFieldTitle','menuGateCaption','menuVisibilityTitle' -and
                $body -ceq ('{returnowner.' + $name + ';}')
            if ((!$rootView -and !$boardView) -or $node.AccessorList.Accessors.Count -ne 1 -or $node.AccessorList.Accessors[0].Keyword.Text -cne 'get') {
                throw "Bad facade: $node in $path"
            }
        }
        if ($node -is [AssignmentExpressionSyntax]) { $target = $node.Left }
        elseif ($node -is [ArgumentSyntax] -and $node.RefKindKeyword.Text -in 'ref','out') { $target = $node.Expression }
        elseif (($node -is [PrefixUnaryExpressionSyntax] -or $node -is [PostfixUnaryExpressionSyntax]) -and
                $node.OperatorToken.Text -in '++','--','&') { $target = $node.Operand }
        else { continue }
        while ($target -is [ParenthesizedExpressionSyntax]) { $target = $target.Expression }
        if ($target -is [MemberAccessExpressionSyntax]) {
            if ($target.Expression.ToString() -cmatch '\blobbyChrome$' -and $target.Name.Identifier.ValueText -cin $props) {
                throw "Forbidden: $node in $path"
            }
            $target = $target.Name
        }
        # menuGateCaption.Text = ... updates the UI, not its reference.
        if ($target -isnot [IdentifierNameSyntax] -or $target.Identifier.ValueText -cnotin $fields) { continue }
        $scope = $node.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if (!$owner -or $scope -ne $owner -or $node -isnot [AssignmentExpressionSyntax]) {
            throw "Forbidden: $node in $path"
        }
    }
}

$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($file in $files) {
    $code = [IO.File]::ReadAllText($file.FullName)
    $tree = [CSharpSyntaxTree]::ParseText($code,$options)
    if ($code -cnotmatch $pattern -and $file.Name -cne 'EtgMultiplayerBrowserUi.cs') { continue }
    $owner = $null
    if ($file.Name -cin 'EtgMultiplayerLobbyPresentation.cs','EtgMultiplayerMenu.cs','EtgMultiplayerLifecycle.cs','EtgMultiplayerBrowserUi.cs') {
        $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        if ($errors.Count) { throw "$file C#5: $errors" }
        $top = $tree.GetRoot().Members[0].Members
        if ($file.Name -ceq 'EtgMultiplayerLobbyPresentation.cs') {
            $owner = $core = $top | Where-Object { $_.Identifier.ValueText -ceq 'LobbyChromePresentation' }
        } elseif ($file.Name -ceq 'EtgMultiplayerMenu.cs') {
            $menu = $top | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
        } elseif ($file.Name -ceq 'EtgMultiplayerLifecycle.cs') {
            $presentation = $top | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
        } else {
            $browser = $top | Where-Object { $_.Identifier.ValueText -ceq 'RoomBrowserPresentation' }
            $manager = $browser.Members | Where-Object { $_.Identifier.ValueText -ceq 'BrowserControlsManager' }
        }
    }
    Check-Access $tree.GetRoot() $owner $file.Name
}

$bad = 'this.menuGate = null;', 'p.menuSubtitle += x;', '++menuFacts;', 'menuIpTab--;',
       'F(ref p.menuDivider);', 'F(out menuRoomIdButton);', 'lobbyChrome.Gate = null;', 'menu\u0042ackdrop = null;'
$negatives = 0
foreach ($case in $bad) {
    $fake = [CSharpSyntaxTree]::ParseText("class Outside { void F() { $case } }",$options)
    try { Check-Access $fake.GetRoot() $null 'synthetic' }
    catch { if ($_.Exception.Message -notlike 'Forbidden:*') { throw }; $negatives++; continue }
    throw "Missed negative: $case"
}

function Member($type,$name) {
    $found = @(foreach ($m in $type.Members) {
        if ($m -is [FieldDeclarationSyntax]) {
            if ($m.Declaration.Variables[0].Identifier.ValueText -ceq $name) { $m }
        } elseif ($m.Identifier.ValueText -ceq $name) { $m }
    })
    if ($found.Count -ne 1) { throw "Expected one $name" }
    $found[0]
}
$storage = foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax]) {
        foreach ($v in $m.Declaration.Variables) { if ($v.Identifier.ValueText -cin $fields) { $v.Identifier.ValueText } }
    } elseif ($m -is [PropertyDeclarationSyntax] -and $m.Identifier.ValueText -cin $props) {
        if ($m.Type.ToString() -cnotin 'dfTextureSprite','dfLabel','dfButton' -or
            $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "Bad getter: $m" }
    }
}
if (($storage -join ',') -cne ($fields -join ',')) { throw 'Storage mismatch' }
$binding = Member $presentation 'lobbyChrome'
if (($binding.DescendantTokens().Text -join '') -cne 'privateEtgMultiplayer.LobbyChromePresentationlobbyChrome{get{returnbrowserControls.Chrome(newEtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort(this));}}') { throw 'Owner binding' }
$chromeField = Member $manager 'chrome'
$chromeFactory = Member $manager 'Chrome'
if (($chromeField.DescendantTokens().Text -join '') -cne 'privateEtgMultiplayer.LobbyChromePresentationchrome;' -or
    ($chromeFactory.Body.DescendantTokens().Text -join '') -cne '{if(chrome==null)chrome=newEtgMultiplayer.LobbyChromePresentation(host);returnchrome;}') { throw 'Manager must retain one lazy Chrome per instance' }
$facades = foreach ($field in $aliases) { (Member $presentation $field).ToString() }
$layout = (Member $presentation 'LayoutMenuPresentation').Body
$build = Member $core 'LayoutMenuPresentation'
if (($layout.DescendantTokens().Text -join '') -cne '{lobbyChrome.LayoutMenuPresentation();}' -or
    @($build.Body.Statements | Where-Object { $_.ToString() -ceq 'EnsureBuilt();' }).Count -ne 1) { throw 'Build site' }
$tail = (Member $menu 'ClearNativeNetworkMenu').Body.Statements
if (($tail[-3..-1] -join '') -cne 'browserControls.ClearForRebuild();lobbyChrome.ClearForRebuild();ClearBrowserPresentation();') {
    throw 'Browser reset order'
}
# Chained assignments execute right to left within each group; keep the original expression trees.
$expected = 'menuBackdrop=menuTopBand=menuBottomBand=menuDivider=menuGate=null;' +
            'menuSubtitle=menuFieldTitle=menuVisibilityTitle=menuFacts=menuGateCaption=null;menuIpTab=menuRoomIdButton=null;'
if ((((Member $core 'ClearForRebuild').Body.Statements -join '') -replace '\s','') -cne $expected) { throw 'Reset order' }

$fixture = @'
public class EtgMultiplayerPlugin {
    class dfControl {
        public string name, Text, Tooltip;
        public float X, Y, Width, Height;
        public int Color;
        public bool IsVisible, IsEnabled = true;
    }
    class dfTextureSprite : dfControl { }
    class dfLabel : dfControl { public bool WordWrap; public TextAlignment TextAlignment; }
    class dfButton : dfControl { public Action Click; }
    class InputBox : dfControl {
        public float TextScale;
        public bool ReadOnly;
        public InputBox Font { get { return this; } }
        public int FontSize = 16;
    }
    /*page*/
    static class LobbyMetrics {
        public const float LobbyMargin = 32, LobbyGap = 16, LobbyRow = 44, LobbyAction = 48, LobbyFooter = 86;
        public static float LobbyTopActionY(float scale) { return 40; }
        public static float LobbyTextScale(float pixels, int size, float scale) { return 1; }
    }
    static class SteamRoomText { public static string Clean(string text, int limit) { return text.Trim(); } }
    enum SteamRoomVisibility { Unselected, Friends }
    enum ButtonKind { Primary, Secondary, Quiet }
    enum CheckState { Checked, Unchecked }
    static void LobbyPlace(dfControl widget, float x, float y, float width, float height, float scale) {
        widget.X = x * scale; widget.Y = y * scale; widget.Width = width * scale; widget.Height = height * scale;
    }
    const int LobbyMuted = 0, LobbyCoral = 1, LobbyMint = 2;
    static float LobbyLine(float scale) { return 1; }
    static string FitLobbyLabel(dfLabel label, string text) { return text; }
    static void LobbyPlaceRaw(dfControl widget, float x, float y, float width, float height) { }
    static void SetLobbySegment(dfButton button, bool selected, string text, bool enabled, bool tab) {
        button.Text = text; button.IsEnabled = enabled;
    }
    static void LobbyHeading(dfLabel label, int size) { }
    static void LobbyLabelStyle(dfLabel label, int size) { }
    static void LobbyActionStyle(dfButton button, ButtonKind kind, string icon = null, bool browser = false) { }
    static void SetLobbyCheck(dfButton button, CheckState state, string text, bool enabled) { button.IsEnabled = enabled; }
    static void SetVisibilitySegments(bool enabled) { }
    static float LobbyPixelsPerUnit(InputBox box) { return 1; }
    enum TextAlignment { Left, Center }
    enum NetworkMenuView { Closed, Choose, Join }
    enum UiTheme { Surface, Band, Brass, Border, Line }
    enum Texture2D { whiteTexture }
    enum Color { white }
    const int LobbyRule = 0;
    class LobbyFrame { }
    LobbyFrame ruleCard = new LobbyFrame(), menuListFrame, menuDetailFrame;
    dfTextureSprite menuHeaderRule, menuSearchRing;
    NetworkMenuView view;
    class MenuList : List<string> { public float Width = 1280; }
    readonly MenuList networkMenu = new MenuList();
    static dfTextureSprite LobbyImage(List<string> menu, string name, object texture, object color) {
        menu.Add(name);
        return new dfTextureSprite { name = name };
    }
    static LobbyFrame LobbyMakeFrame(List<string> menu, string name, object edge, object fill, bool rivets) {
        menu.Add(name); return new LobbyFrame();
    }
    object LobbySprite(string key, bool browser) { Check(key == "gate_0" && !browser, "gate sprite"); return key; }
    static void LobbyStackFrame(List<dfControl> back, LobbyFrame frame) { Check(frame != null, "frame"); }
    static void LobbySendBack(List<dfControl> back) {
        Check(back.Count == 12 && back[0].name == "EtgmDecorBackground" && back[7].name == "EtgmDecorDivider", "stack");
    }
    dfLabel CreateNetworkMenuLabel(string name) { networkMenu.Add(name); return new dfLabel { name = name }; }
    dfButton CreateNetworkMenuButton(string name, Action click) {
        networkMenu.Add(name); return new dfButton { name = name, Click = click };
    }
    void SetNetworkMenuView(NetworkMenuView next) { view = next; }

    readonly dfButton hostButton = new dfButton(), joinButton = new dfButton(), reconnectButton = new dfButton(),
        createButton = new dfButton(), continueHostButton = new dfButton(), backButton = new dfButton();
    readonly InputBox roomName = new InputBox { Text = "My Room" };
    readonly SteamLobbySession steamLobby = new SteamLobbySession(true);
    string steamError = "";
    bool chinese, offline;
    class Checkpoint { public Checkpoint floor { get {return this;} } public int generation = 3; }
    class SaveManager { public const int CurrentSaveSlot = 2; }
    class Tail { public bool waitingForRecovery; }
    readonly Tail menuTailState = new Tail();
    Checkpoint availableHostCheckpoint;
    object availableClientJournal, bufferedHostCheckpoint, bufferedClientJournal;
    string hostCheckpointError, recoveryError;
    dfLabel networkSteamStatus { get { return createStatus; } }
    string MenuText(string en, string zh) { return chinese ? zh : en; }
    readonly dfButton publicButton = new dfButton(), friendsButton = new dfButton();
    readonly dfLabel directStatus = new dfLabel(), createStatus = new dfLabel();
    private struct LobbyChromePort {
        private readonly EtgMultiplayerPlugin owner;
        internal LobbyChromePort(EtgMultiplayerPlugin owner) : this() {
            this.owner = owner;
            Join = owner.joinButton;
            Reconnect = owner.reconnectButton;
            MidRunJoin = new dfButton();
            ContinueHost = owner.continueHostButton;
            Back = owner.backButton;
            Public = owner.publicButton;
            Friends = owner.friendsButton;
            Title = new dfLabel();
            Address = new InputBox();
            AddressLabel = new dfLabel();
            Status = owner.directStatus;
            SteamStatus = owner.createStatus;
        }
        internal MenuList Menu {get{return owner.networkMenu;}}
        internal bool SteamAvailable {get{return !owner.offline;}}
        internal bool IsConnecting, IsJoin, IsCreate, IsClient, HasSteamLobby, UsesUdp, FriendDirectory;
        internal string LinkProblem;
        internal dfLabel Title;
        /*lobbyState*/
        internal dfButton Host { get { return owner.hostButton; } }
        internal dfButton Create { get { return owner.createButton; } }
        internal InputBox RoomName { get { return owner.roomName; } }
        internal string Text(string english, string chinese) { return owner.chinese ? chinese : english; }
        internal SteamRoomVisibility Visibility { get { return SteamRoomVisibility.Friends; } }
        internal bool AllowsMidRunJoin, NeedsRepair;
        internal dfButton Back, Join, MidRunJoin, Reconnect, ContinueHost, Public, Friends, SteamHost, SteamJoin, Browse;
        internal dfLabel Status, SteamStatus, AddressLabel;
        internal InputBox Address;
        internal LobbyFrame RuleCard {get{return owner.ruleCard;}}
        internal LobbyFrame Frame(string name, object edge, object fill, bool rivets){return LobbyMakeFrame(Menu,name,edge,fill,rivets);}
        internal object Sprite(string name,bool browser){return owner.LobbySprite(name,browser);}
        internal dfLabel Label(string name){return owner.CreateNetworkMenuLabel(name);}
        internal dfButton CreateDirectTab(string name){return owner.CreateChromeNavigationButton(name,NetworkMenuView.Choose);}
        internal dfButton CreateRoomIdButton(string name){return owner.CreateChromeNavigationButton(name,NetworkMenuView.Join);}
    }
    private readonly BrowserControlsManager browserControls = new BrowserControlsManager();
    /*real*/
    dfControl ReadChromeField(string name){
        return (dfControl)typeof(LobbyChromePresentation).GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(lobbyChrome);
    }
    dfControl ReadMidRunJoin(){
        object host = typeof(LobbyChromePresentation).GetField("host",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(lobbyChrome);
        return (dfControl)typeof(LobbyChromePort).GetField("MidRunJoin",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(host);
    }
    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); ++checks; }
    dfControl[] Controls() {
        LobbyChromePresentation c = lobbyChrome;
        Check(menuGate == c.Gate && menuDivider == c.Divider && menuGateCaption == c.GateCaption &&
            menuFieldTitle == c.FieldTitle && menuVisibilityTitle == c.VisibilityTitle, "facades");
        return new dfControl[] {ReadChromeField("menuBackdrop"),ReadChromeField("menuTopBand"),ReadChromeField("menuBottomBand"),c.Divider,c.Gate,ReadChromeField("menuSubtitle"),c.FieldTitle,
            c.VisibilityTitle,ReadChromeField("menuFacts"),c.GateCaption,c.IpTab,c.RoomIdButton};
    }
    void Defaults() { foreach (dfControl c in Controls()) Check(c == null, "defaults/reset"); }
    dfControl[] Build() {
        networkMenu.Clear();
        lobbyChrome.EnsureBuilt();
        const string order = "EtgmDecorBackground EtgmDecorTop EtgmDecorBottom EtgmDecorTopRule EtgmDecorBottomRule " +
            "EtgmDecorTitleBar EtgmDecorDivider EtgmDecorTabRule EtgmDecorGateFrame EtgmDecorListFrame EtgmDecorDetailFrame " +
            "EtgmDecorHeaderRule EtgmDecorSearchRing EtgmDecorAddressRing EtgmDecorRoomNameRing EtgmDecorGate " +
            "EtgmPageSubtitle EtgmPageFieldTitle EtgmPageVisibility EtgmPageFacts EtgmPageGateCaption EtgmIpTab EtgmRoomIdJoin";
        Check(String.Join(" ",networkMenu) == order, "construction order");
        dfControl[] items = Controls();
        int[] indices = {0,1,2,6,15,16,17,18,19,20,21,22};
        for (int i = 0; i < items.Length; i++) Check(items[i].name == networkMenu[indices[i]], "identity");
        Check(((dfLabel)ReadChromeField("menuFacts")).WordWrap && menuGateCaption.TextAlignment == TextAlignment.Center, "styles");
        Check(view == NetworkMenuView.Closed, "no eager callback");
        lobbyChrome.EnsureBuilt();
        Check(networkMenu.Count == 23 && ReadChromeField("menuBackdrop") == items[0], "build once");
        return items;
    }
    void CheckHome() {
        foreach (bool local in new[]{true,false})
        foreach (bool noSteam in new[]{true,false})
        foreach (bool checkpoint in new[]{false,true})
        foreach (bool journal in new[]{false,true}) {
            chinese = local; offline = noSteam;
            availableHostCheckpoint = checkpoint ? new Checkpoint() : null;
            availableClientJournal = journal ? new object() : null;
            RefreshMenuRecoveryStatus();
            Check(createStatus.Text.Contains("2"), "current slot");
            Check(createStatus.Text.Contains(local ? "没有可继续" : "No multiplayer save") == (!checkpoint && !journal), "empty slot");
            Check(createStatus.Text.Contains(local ? "楼层检查点 3" : "Floor checkpoint 3") == checkpoint, "host progress");
            Check(createStatus.Text.Contains(local ? "上次的房主" : "previous host") == journal, "client journal");
            foreach (var page in new[]{new LobbyLayout(1280,720),new LobbyLayout(1280,960),new LobbyLayout(1680,720)}) {
                lobbyChrome.LayoutLobbyHeader(page.Width - 340, 1, 1, false, true, false);
                lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
                Check(joinButton.IsEnabled && joinButton.Text.Contains(local ? "局域网加入" : "JOIN LAN"), "LAN remains discoverable");
                Check(menuGateCaption.Text.Contains(local ? "继续上一局" : "CONTINUE LAST RUN"), "resume heading");
                Check(continueHostButton.IsEnabled == checkpoint && reconnectButton.IsEnabled == journal, "independent recovery availability");
                Check(hostButton.IsEnabled && createButton.IsEnabled == !offline, "LAN host independent of Steam");
                var controls = new dfControl[]{lobbyChrome.IpTab, publicButton, friendsButton, backButton,
                    menuFieldTitle, joinButton, menuVisibilityTitle, hostButton, createButton, ReadMidRunJoin(),
                    ReadChromeField("menuFacts"), directStatus, menuGate, menuGateCaption, createStatus, continueHostButton, reconnectButton};
                for (int i=0; i<controls.Length; i++) {
                    dfControl a=controls[i];
                    Check(a.Width>0 && a.Height>0 && a.X>=0 && a.Y>=0 && a.X+a.Width<=page.Width && a.Y+a.Height<=page.Bottom, "home bounds: " + i);
                    for (int j=0; j<i; j++) {
                        dfControl b=controls[j];
                        Check(a.X+a.Width<=b.X || b.X+b.Width<=a.X || a.Y+a.Height<=b.Y || b.Y+b.Height<=a.Y, "home overlap: "+i+"/"+j);
                    }
                }
            }
        }
        chinese = offline = false;
        availableHostCheckpoint = null;
        availableClientJournal = null;
        bufferedClientJournal = new object();
        RefreshMenuRecoveryStatus();
        Check(menuTailState.waitingForRecovery && createStatus.Text.Contains("Loading"), "pending load is not an empty slot");
        bufferedClientJournal = null;
        recoveryError = "journal error";
        hostCheckpointError = "checkpoint error";
        RefreshMenuRecoveryStatus();
        Check(!menuTailState.waitingForRecovery && createStatus.Text.Contains(recoveryError)
            && createStatus.Text.Contains(hostCheckpointError), "preserve both errors");
        availableHostCheckpoint = new Checkpoint();
        availableClientJournal = new object();
    }
    void CheckHostButtons() {
        var page = new LobbyLayout(1280,720);
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(hostButton.IsEnabled && hostButton.Text == "QUICK HOST" && continueHostButton.IsEnabled && backButton.IsEnabled, "direct host, continuation and back available");
        Check(joinButton.IsEnabled && reconnectButton.IsEnabled, "join and reconnect available");
        int operation = steamLobby.BeginCreateLobby("76561198000000001");
        directStatus.Text = "Opening Steam + LAN room...";
        createStatus.Text = "CREATING ROOM...";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(!hostButton.IsEnabled && !continueHostButton.IsEnabled
            && !joinButton.IsEnabled && !reconnectButton.IsEnabled && !backButton.IsEnabled,
            "direct host, join, reconnect, continuation and back disabled during Steam creation");
        Check(!ReadMidRunJoin().IsEnabled, "direct mid-run join disabled during Steam creation");
        lobbyChrome.LayoutLobbyHeader(920, 1, 1, false, true, false);
        Check(!publicButton.IsEnabled && !friendsButton.IsEnabled && !lobbyChrome.IpTab.IsEnabled
            && !backButton.IsEnabled && !createButton.IsEnabled, "navigation locked during quick host");
        Check(hostButton.Text.Contains("CREATING"), "direct host progress while pending");
        lobbyChrome.LayoutLobbyHeader(920, 1, 1, false, false, false);
        Check(backButton.IsEnabled, "custom creation can still be cancelled");
        lobbyChrome.LayoutLobbyForm(page, 1, false, true, false);
        Check(!createButton.IsEnabled && roomName.ReadOnly && !ReadMidRunJoin().IsEnabled, "named room pending");
        Check(!steamLobby.HandleLobbyCreated(operation, false, "") && steamLobby.Phase == SteamLobbyPhase.Idle,
            "failed callback returns to idle");
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        lobbyChrome.LayoutLobbyHeader(920, 1, 1, false, true, false);
        Check(publicButton.IsEnabled && friendsButton.IsEnabled && lobbyChrome.IpTab.IsEnabled && createButton.IsEnabled, "navigation restored");
        Check(hostButton.IsEnabled && hostButton.Text == "QUICK HOST" && continueHostButton.IsEnabled
            && joinButton.IsEnabled && reconnectButton.IsEnabled && backButton.IsEnabled && ReadMidRunJoin().IsEnabled,
            "direct retry, join, reconnect, continuation and back after failure");
        lobbyChrome.LayoutLobbyForm(page, 1, false, true, false);
        Check(createButton.IsEnabled && !roomName.ReadOnly && ReadMidRunJoin().IsEnabled, "named room retry");
        Check(directStatus.Text == "Steam room creation failed. Please retry." && createStatus.Text == directStatus.Text,
            "failed callback left progress: " + directStatus.Text + " / " + createStatus.Text);
        directStatus.Text = "Save slot 1";
        createStatus.Text = "Steam unavailable";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        lobbyChrome.LayoutLobbyForm(page, 1, false, true, false);
        Check(directStatus.Text == "Save slot 1" && createStatus.Text == "Steam unavailable", "preserve newer status");
        steamLobby.BeginCreateLobby("76561198000000001");
        directStatus.Text = "Opening Steam + LAN room...";
        steamLobby.Leave("operation-timeout");
        steamError = "Steam request timed out. Please retry.";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        string timeoutStatus = directStatus.Text;
        Check(hostButton.IsEnabled && continueHostButton.IsEnabled
            && joinButton.IsEnabled && reconnectButton.IsEnabled && backButton.IsEnabled && ReadMidRunJoin().IsEnabled,
            "timeout permits retry, join, reconnect, continuation and back");
        operation = steamLobby.BeginCreateLobby("76561198000000001");
        directStatus.Text = "Opening Steam + LAN room...";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(directStatus.Text == "Opening Steam + LAN room..." && !hostButton.IsEnabled, "retry ignores previous timeout");
        Check(steamLobby.HandleLobbyCreated(operation, true, "109775241000000001"), "created before publication");
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(backButton.IsEnabled, "successful creation restores direct-page back");
        steamLobby.Leave("publish-failed");
        steamError = "Room publication failed. Please retry.";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(timeoutStatus == "Steam request timed out. Please retry." && directStatus.Text == steamError
            && ReadMidRunJoin().IsEnabled,
            "direct host timeout / publication: " + timeoutStatus + " / " + directStatus.Text);
        directStatus.Text = "Save slot 2";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(directStatus.Text == "Save slot 2", "publication error preserves newer status");
        operation = steamLobby.BeginCreateLobby("76561198000000001");
        directStatus.Text = "Opening Steam + LAN room...";
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(directStatus.Text == "Opening Steam + LAN room..." && !hostButton.IsEnabled, "retry pending");
        Check(steamLobby.HandleLobbyCreated(operation, true, "109775241000000001"), "retry accepted");
        lobbyChrome.LayoutLobbyForm(page, 1, true, false, false);
        Check(directStatus.Text == "Opening Steam + LAN room...", "success must not show failure");
        roomName.Text = "";
        lobbyChrome.LayoutLobbyForm(page, 1, false, true, false);
        Check(!createButton.IsEnabled, "blank room name stays disabled");
    }
    public static int Run() {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        a.Defaults(); b.Defaults();
        var first = a.Build(); b.Defaults();
        a.CheckHome();
        a.CheckHostButtons();
        var other = b.Build();
        a.lobbyChrome.IpTab.Click();
        Check(a.view == NetworkMenuView.Choose && b.view == NetworkMenuView.Closed, "IP choose");
        b.lobbyChrome.RoomIdButton.Click();
        Check(b.view == NetworkMenuView.Join && a.view == NetworkMenuView.Choose, "ID join");
        a.lobbyChrome.ClearForRebuild(); a.Defaults();
        a.lobbyChrome.ClearForRebuild(); a.Defaults();
        a.view = NetworkMenuView.Closed;
        var fresh = a.Build();
        var still = b.Controls();
        for (int i = 0; i < first.Length; i++)
            Check(first[i] != fresh[i] && other[i] == still[i] && first[i] != other[i], "isolation and rebuild");
        a.lobbyChrome.RoomIdButton.Click();
        Check(a.view == NetworkMenuView.Join, "rebuilt callback");
        return checks;
    }
}
'@
$chromeStorage = foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax] -and $m.Declaration.Type.ToString() -cin 'dfTextureSprite','dfLabel','dfButton','Frame') {
        $m.ToString() -creplace '^private Frame ', 'private LobbyFrame '
    }
}
$chromeViews = foreach ($prop in 'Divider','Gate','FieldTitle','VisibilityTitle','GateCaption','IpTab','RoomIdButton') { (Member $core $prop).ToString() }
$managerCode = ('private sealed class BrowserControlsManager {' + $chromeField.ToString() + $chromeFactory.ToString() + '}').
    Replace('EtgMultiplayer.LobbyChromePresentation','LobbyChromePresentation').Replace('EtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort','LobbyChromePort')
$bindingCode = $binding.ToString().Replace('EtgMultiplayer.LobbyChromePresentation','LobbyChromePresentation').Replace('EtgMultiplayer.EtgMultiplayerPlugin.LobbyChromePort','LobbyChromePort')
$real = @(
    'private sealed class LobbyChromePresentation { readonly LobbyChromePort host; internal LobbyChromePresentation(LobbyChromePort host) {this.host=host;}'
    $chromeStorage
    $chromeViews
    (Member $core 'EnsureBuilt').ToString().Replace('private void EnsureBuilt()', 'internal void EnsureBuilt()')
    (Member $core 'ClearForRebuild').ToString()
    (Member $core 'LayoutLobbyHeader').ToString().Replace('private void LayoutLobbyHeader', 'internal void LayoutLobbyHeader')
    (Member $core 'LayoutLobbyForm').ToString().Replace('private void LayoutLobbyForm', 'internal void LayoutLobbyForm')
    '}'
    $managerCode
    $bindingCode
    (Member $menu 'RefreshMenuRecoveryStatus').ToString()
    (Member $presentation 'CreateChromeNavigationButton').ToString()
) + $facades
$port = Member $presentation 'LobbyChromePort'
$metrics = Get-Content -Raw (Join-Path $src 'Diagnostics/EtgMultiplayerLobbyMetrics.cs')
$page = Member ([CSharpSyntaxTree]::ParseText($metrics,$options).GetRoot().Members[0]) 'LobbyLayout'
$fixture = $fixture.Replace('/*page*/', $page.ToString())
$lobbyState = $port.Members | Where-Object { $_.Identifier.ValueText -cin 'CreatingLobby','LobbyCreateError','CanContinueHost','CanReconnect' }
$fixture = $fixture.Replace('/*lobbyState*/', ($lobbyState -join [Environment]::NewLine))
$steam = Get-Content -Raw (Join-Path $src 'Networking/EtgMultiplayerSteamLobby.cs')
$transport = Get-Content -Raw (Join-Path $src 'Networking/EtgMultiplayerTransport.cs')
$channel = Member ([CSharpSyntaxTree]::ParseText($transport,$options).GetRoot().Members[0]) 'ChannelId'
$source = @('using EtgMultiplayer;', $steam, "namespace EtgMultiplayer { $channel }",
    $fixture.Replace('/*real*/',($real -join [Environment]::NewLine))) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/warn:0'
$checks = [EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W3-06 #2659 src=$($files.Count) private=12 facades=5 externalWrites=0 refOut=0 mutableReturns=0 negatives=$negatives/$($bad.Count) C#5 checks=$checks defaults/build/reset/isolation/rebuild=PASS IP=Choose RoomId=Join"
