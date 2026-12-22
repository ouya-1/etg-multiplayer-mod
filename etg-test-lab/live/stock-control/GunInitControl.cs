using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;

// Diagnostic fixture without multiplayer mod. This is NOT uninstrumented stock play.
[BepInPlugin(Id, "Stock gun initialization diagnostic", "1.0.0")]
public sealed class GunInitControl : BaseUnityPlugin
{
    public const string Id = "etg.testlab.stockgun";
    readonly int[] ids = { 35, 752, 753, 754 };
    readonly List<string> rows = new List<string>();
    readonly HashSet<int> seen = new HashSet<int>();
    GunInventory lastInventory;
    PlayerController lastPlayer;
    string rt, baseline;
    int step, index;
    const BindingFlags B = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static string Q(string s) {
        if (s == null) return "null";
        var b = new StringBuilder("\"");
        foreach (char c in s) {
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        }
        return b.Append('"').ToString();
    }
    static string Bool(bool b) { return b ? "true" : "false"; }
    static void Need(bool x, string why) { if (!x) throw new InvalidDataException(why); }
    static void Same(string x, string y) {
        Need(String.Equals(Path.GetFullPath(x.Trim()).TrimEnd('\\','/'),Path.GetFullPath(y.Trim()).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase),"Isolation mismatch: " + y);
    }
    void Start() {
        try {
            string r = Path.GetFullPath(Environment.GetEnvironmentVariable("ETG_STOCK_RT"));
            Same(r, Directory.GetParent(Paths.BepInExRootPath).FullName);
            Same(File.ReadAllText(Path.Combine(r,"generation-probe-owned.txt")),Directory.GetParent(r).FullName);
            Same(File.ReadAllText(Path.Combine(r,"save-preloader.txt")),Path.Combine(r,"save"));
            Same(SaveManager.SavePath,Path.Combine(r,"save"));
            Same(SaveManager.OldSavePath,Path.Combine(r,"save-legacy"));
            Same(Paths.PluginPath,Path.Combine(r,"BepInEx/plugins"));
            Need(Chainloader.PluginInfos.Count == 1 && Chainloader.PluginInfos.ContainsKey(Id),"Unexpected loaded plugins");
            Need(!AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name.IndexOf("EtgMultiplayer",StringComparison.OrdinalIgnoreCase)>=0),"Multiplayer assembly loaded");
            rt = r;
            Foyer.DoIntroSequence = false;
        } catch (Exception ex) { Fail(ex); }
    }
    void Fail(Exception ex) {
        enabled = false;
        if (rt != null) File.WriteAllText(Path.Combine(rt,"fixture-error.txt"),ex.ToString());
        Logger.LogError(ex.ToString()); Application.Quit();
    }
    static bool MenuReady(MainMenuFoyerController m) {
        PropertyInfo p = m.GetType().GetProperty("Initialized",B);
        return p != null ? (bool)p.GetValue(m,null) : (bool)m.GetType().GetField("Initialized",B).GetValue(m);
    }
    void Update() {
        if (rt == null || !GameManager.HasInstance) return;
        try { Tick(GameManager.Instance); } catch (Exception e) { Fail(e); }
    }
    void Tick(GameManager gm) {
        if (gm.IsLoadingLevel) return;
        if (step == 0) {
            var m = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (m == null || !MenuReady(m)) return;
            m.GetType().GetMethod("NewGameInternal",B).Invoke(m,null); step++; return;
        }
        if (step == 1) {
            if (Foyer.Instance == null || Foyer.Instance.CurrentSelectedCharacterFlag == null) return;
            var flag = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>().FirstOrDefault(f=>f.CharacterPrefabPath=="PlayerRogue" && !f.IsAlternateCostume && f.CanBeSelected());
            if (flag == null) return;
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f,flag)); step++; return;
        }
        var p = gm.PrimaryPlayer;
        if (p == null || p.characterIdentity != PlayableCharacters.Pilot || p.IsInputOverridden || p.CurrentRoom == null) return;
        if (step == 2) { if (!gm.IsFoyer) return; gm.LoadCustomLevel("tt_castle"); step++; return; }
        if (gm.IsFoyer || gm.Dungeon == null || Dungeonator.Dungeon.IsGenerating || gm.IsPaused || p.inventory == null || p.CurrentGun == null || p.IsInCombat) return;
        if (System.Object.ReferenceEquals(p,lastPlayer) || System.Object.ReferenceEquals(p.inventory,lastInventory)) return;
        Need(seen.Add(p.GetInstanceID()),"Restart did not provide unique player");
        var inv = p.inventory;
        Need(!ids.Any(x=>inv.ContainsGun(x)) && (inv.maxGuns<=0 || inv.GunCountModified<inv.maxGuns),"Inventory precondition");
        string state = p.characterIdentity + ":" + String.Join(",",inv.AllGuns.Select(g=>g.PickupObjectId.ToString()).ToArray()) + ":" + p.CurrentGun.PickupObjectId + ":" + inv.maxGuns;
        if (baseline == null) baseline = state;
        Need(state == baseline,"Fresh inventory/character differs");
        int id = ids[index];
        var prefab = PickupObjectDatabase.GetById(id) as Gun;
        Need(prefab != null && prefab.PickupObjectId == id && prefab.sprite != null,"Missing native gun/sprite");
        int frame = prefab.DefaultSpriteID;
        var col = prefab.sprite.Collection;
        Need(col != null && frame >= 0 && frame < col.spriteDefinitions.Length,"Invalid native default sprite frame");
        var pts = col.GetAttachPoints(frame); // frame table, not the child transform list
        var names = pts == null ? null : pts.Select(a=>a == null ? null : a.name).ToArray();
        // Keep actual per-record offsets, including null entries. Raw names alone cannot
        // distinguish absent frame data from a populated row lacking PrimaryHand.
        string data = pts == null ? "null" : "[" + String.Join(",",pts.Select(a=>a == null ? "null" :
            "{\"name\":"+Q(a.name)+",\"x\":"+Q(a.position.x.ToString("R",CultureInfo.InvariantCulture))+
            ",\"y\":"+Q(a.position.y.ToString("R",CultureInfo.InvariantCulture))+"}").ToArray()) + "]";
        bool primary = names != null && Array.IndexOf(names,"PrimaryHand") >= 0;
        bool prototype = prefab.quality == PickupObject.ItemQuality.EXCLUDED;
        Need(prototype == (id != 35),"Unexpected database role");
        var pre = inv.AllGuns.ToArray();
        Gun added = null; Exception error = null;
        try { added = inv.AddGunToInventory(prefab,true); } catch (Exception e) { error = e; }
        bool success = error == null && added != null && added != prefab && added.PickupObjectId == id && inv.AllGuns.Contains(added) && p.CurrentGun == added && inv.AllGuns.Count == pre.Length + 1;
        string row = "{\"role\":"+Q(prototype ? "excluded_prototype" : "positive_control")+",\"id\":"+id+",\"player\":"+p.GetInstanceID()+",\"state\":"+Q(state)+",\"collection\":"+Q(col.spriteCollectionName)+",\"frame\":"+frame+",\"attachPoints\":"+
          (names == null ? "null" : "["+String.Join(",",names.Select(Q).ToArray())+"]")+",\"primaryHand\":"+Bool(primary)+",\"ok\":"+Bool(success)+
          ",\"frameAttachRecords\":"+data+",\"exceptionType\":"+Q(error==null?null:error.GetType().FullName)+",\"exceptionMessage\":"+Q(error==null?null:error.Message)+
          ",\"exception\":"+Q(error==null?null:error.ToString())+",\"stack\":"+Q(error==null?null:error.StackTrace)+"}";
        rows.Add(row);
        File.WriteAllText(Path.Combine(rt,"case-"+id+".json"),row);
        index++;
        if (index == ids.Length) {
            File.WriteAllText(Path.Combine(rt,"contrast.json"),"{\"schema\":2,\"mode\":\"fixture_without_multiplayer\",\"protocol\":\"pilot-fresh/native-AddGunToInventory(prefab,true)/v2\",\"gameMvid\":"+Q(typeof(Gun).Assembly.ManifestModule.ModuleVersionId.ToString("D"))+",\"unityVersion\":"+Q(Application.unityVersion)+",\"modMvid\":null,\"cases\":["+String.Join(",",rows.ToArray())+"]}");
            enabled=false; Application.Quit(); return;
        }
        lastPlayer=p; lastInventory=inv;
        gm.QuickRestart(); // never reuse a player/inventory or a failed partially initialized clone
    }
}
