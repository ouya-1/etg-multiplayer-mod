# Offline C# 5: exercise host credit, client removal/mirror, and real lobby compatibility comparison.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter 'EtgMultiplayer*.cs')
function Resolve-Source([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -eq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0].FullName
}
$runtime = Get-Content -Raw -LiteralPath (Resolve-Source 'EtgMultiplayerSharedKeys.cs')
$pickups = Get-Content -Raw -LiteralPath (Resolve-Source 'EtgMultiplayerPickups.cs')
$protocol = Get-Content -Raw -LiteralPath (Resolve-Source 'EtgMultiplayerProtocol.cs')
$lobby = Get-Content -Raw -LiteralPath (Resolve-Source 'EtgMultiplayerSteamLobby.cs')
$compat = [regex]::Match($protocol, 'public const int CompatibilityRevision = (\d+);').Groups[1].Value
$schema = [regex]::Match($lobby, 'public const int SchemaVersion = (\d+);').Groups[1].Value
$admit = [regex]::Matches($lobby, '(?ms)^        public bool (?:MatchesCapabilities|MatchesTransport)\(.*?^        \}')
$finish = [regex]::Match($pickups, '(?ms)^        private void FinishClientPickupOutcome\(.*?^        \}').Value
$sharedRemoval = [regex]::Match($finish, '(?ms)^            if \(mine && OrdinarySharedKey.*?^            \}').Value
if ($compat -ne '412' -or !$schema -or $admit.Count -ne 2 -or !$sharedRemoval -or
    !$finish.Contains('if (completedPickupGrants.Contains(id)) return;') -or
    !$finish.Contains('completedPickupGrants.Add(id);')) { throw 'Missing shared-key compatibility/removal contract' }
$lobbyMethods = ($admit | ForEach-Object Value) -join "`n"
function Method($name) {
    $m = [regex]::Matches($runtime, "(?ms)^        private (?:static )?\w+ $name\(.*?^        \}")
    if ($m.Count -ne 1) { throw "Expected one production method: $name" }
    $m[0].Value
}
$probe = @"
using System;
using EtgMultiplayer;
using EtgMultiplayerMod;

class Pickups {
    class PickupObject { public int PickupObjectId; }
    class KeyBulletPickup : PickupObject { public bool IsRatKey; public int numberKeyBullets; }
    class PickupState { public int pickupId; }
    class PickupOutcome { public PickupState state; public PickupObject localPickup; }
    class PlayerConsumables { public int KeyBullets = 1; }
    class PlayerController { public PlayerConsumables carriedConsumables = new PlayerConsumables(); }
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class GameUIRoot { public static bool HasInstance = true; public static GameUIRoot Instance = new GameUIRoot(); }
    class Lobby {
        public const int SchemaVersion = $schema;
        public int MetadataVersion = SchemaVersion, Protocol, Recovery = 5;
        public string ContentHash = "fixture", TransportCapability = "sockets";
        $lobbyMethods
    }
    static class PickupObjectDatabase {
        public static bool HasInstance = true;
        public static KeyBulletPickup prefab;
        public static PickupObject GetById(int id) { return id == prefab.PickupObjectId ? prefab : null; }
    }
    readonly SharedKeyLedger sharedKeyLedger = new SharedKeyLedger();
    Guid sharedKeyRun = Guid.NewGuid();
    int sharedKeyFloor = 1;
    int broadcasts;
    byte[] snapshot;
    bool SharedKeysActive = true, sharedKeyMirrorApplying;
    int sharedKeyBalance = 1, removed, marked;
    long sharedKeyVersion = -1;
    readonly System.Collections.Generic.HashSet<int> completedPickupGrants = new System.Collections.Generic.HashSet<int>();
    void NoteSharedKeyCollected() { marked++; }
    void DestroyGroundPickup(PickupObject p, string reason) { removed++; }
    void DoorLog(string key, string message) {}
    void ClientFinish(int id, PickupOutcome outcome, bool mine) {
        if (completedPickupGrants.Contains(id)) return;
        bool granted = false;
        $sharedRemoval
        if (granted) completedPickupGrants.Add(id);
    }
    bool SharedKeyHostReady() { return true; }
    void BroadcastSharedKeySnapshot() { broadcasts++; snapshot = SharedKeyWire.Encode(SharedKeySnapshot()); }

$(Method 'IsOrdinarySharedKey')
$(Method 'OrdinarySharedKey')
$(Method 'CreditSharedKeyPickup')
$(Method 'SharedKeySnapshot')
$(Method 'ApplySharedKeyMirror')

    static void MixedCompatibility() {
        const int current = $compat, old = 408;
        var a = new Lobby { Protocol = current };
        var peer = new Lobby { Protocol = current };
        if (!a.MatchesCapabilities(peer.Protocol, 5, "fixture", "sockets")
            || !peer.MatchesCapabilities(a.Protocol, 5, "fixture", "sockets"))
            throw new Exception(current + " same-generation admission");
        foreach (int previous in new int[] { old, 409, 410, 411 }) {
            var b = new Lobby { Protocol = previous };
            if (!a.MatchesCapabilities(current, 5, "fixture", "sockets")
                || a.MatchesCapabilities(previous, 5, "fixture", "sockets")
                || b.MatchesCapabilities(current, 5, "fixture", "sockets"))
                throw new Exception(current + " <-> " + previous + " admission");
        }
    }

    void Run(int id, int amount) {
        GameManager.Instance = new GameManager();
        sharedKeyLedger.ResetForNewRun(sharedKeyRun);
        var state = new PickupState { pickupId = id };
        var key = new KeyBulletPickup { PickupObjectId = id, numberKeyBullets = amount };
        PickupObjectDatabase.prefab = key;
        if (!IsOrdinarySharedKey(key) || OrdinarySharedKey(state, key) != key ||
            OrdinarySharedKey(state, null) != key) throw new Exception("ground, claim or recovery " + id);
        if (!CreditSharedKeyPickup(13, key) || CreditSharedKeyPickup(13, key) || broadcasts != 1)
            throw new Exception("one credit per netId " + id);
        SharedKeyPacket result;
        if (!SharedKeyWire.TryDecode(snapshot, out result) || result.Phase != SharedKeyPhase.Snapshot ||
            result.Balance != 1 + amount || result.Version != 1) throw new Exception("balance/version " + id);
        var wallet = GameManager.Instance.PrimaryPlayer.carriedConsumables;
        var outcome = new PickupOutcome { state = state, localPickup = key };
        ClientFinish(13, outcome, true);
        ClientFinish(13, outcome, true);
        if (removed != 1 || marked != 1 || wallet.KeyBullets != 1)
            throw new Exception("client ACK replay granted or removed twice " + id);
        ApplySharedKeyMirror(result.Balance, result.Version);
        ApplySharedKeyMirror(result.Balance, result.Version);
        ApplySharedKeyMirror(1, 0);
        if (wallet.KeyBullets != 1 + amount) throw new Exception("client snapshot was not idempotent " + id);
        key.IsRatKey = true;
        if (OrdinarySharedKey(state, key) != null || OrdinarySharedKey(state, null) != null ||
            CreditSharedKeyPickup(14, key)) throw new Exception("rat flag " + id);
    }
    static int Main() {
        try {
            if (SharedKeysTests.Main() != 0) return 1;
            new Pickups().Run(67, 1);
            new Pickups().Run(147, 1);
            new Pickups().Run(147, 2);
            MixedCompatibility();
            Console.WriteLine("PASS: 3 shared ground key cases (host credit, client replay/mirror); 408/412, 409/412, 410/412 and 411/412 blocked both ways; 412 peers admitted both ways");
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
"@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('.shared-keys-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $tmp 'Pickups.cs'
$exe = Join-Path $tmp 'Pickups.exe'
$files = @('DifficultyRules', 'SharedKeysCore', 'SharedKeys') | ForEach-Object { Resolve-Source "EtgMultiplayer$_.cs" }
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $tmp
try {
    $env:TEMP = $env:TMP = $tmp
    [IO.File]::WriteAllText($cs, $probe)
    $defines = '/define:ETGM_DIFFICULTY_OFFLINE_TEST;ETGM_SHARED_KEY_SETTLEMENT_TEST'
    & $csc /nologo /langversion:5 /codepage:65001 $defines /main:Pickups "/out:$exe" $files (Join-Path $PSScriptRoot '../World/SharedKeysTests.cs') $cs
    if ($LASTEXITCODE) { throw "Shared key compilation failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Shared key tests failed: $LASTEXITCODE" }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if ((Get-Item -LiteralPath $tmp).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected scratch link' }
    [IO.File]::Delete($cs)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($tmp)
}
