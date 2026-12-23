using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

[BepInPlugin("etg.testlab.catalog", "ETG Test Lab Catalog Exporter", "1.0.0")]
public sealed class CatalogExporterPlugin : BaseUnityPlugin
{
    const string Id = "etg.testlab.catalog";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    readonly List<string> warnings = new List<string>();
    string output, done;

    static bool Headless
    {
        get { return SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null; }
    }

    static bool EmptyModes()
    {
        if (!Headless) return false;
        Resolution[] modes = Screen.resolutions;
        return modes == null || modes.Length == 0;
    }

    static bool ResolutionPrefix() { return !EmptyModes(); }
    static bool InfoPrefix() { return !EmptyModes(); }

    static bool RecommendedPrefix(ref Resolution __result)
    {
        if (!EmptyModes()) return true;
        __result = new Resolution { width = 1280, height = 720, refreshRate = 60 };
        return false;
    }

    static bool LanguagePrefix(ref StringTableManager.GungeonSupportedLanguages __result)
    {
        if (!Headless || SteamManager.Initialized) return true;
        __result = StringTableManager.GungeonSupportedLanguages.ENGLISH;
        return false;
    }

    static void Patch(Harmony h, Type type, string method, string prefix)
    {
        var target = AccessTools.Method(type, method, Type.EmptyTypes);
        var hook = AccessTools.Method(typeof(CatalogExporterPlugin), prefix);
        if (target == null || hook == null)
            throw new MissingMethodException(type.FullName, method);
        h.Patch(target, prefix: new HarmonyMethod(hook));
    }

    static string Absolute(string path)
    {
        if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) ||
            (Path.DirectorySeparatorChar == '\\' && Path.GetPathRoot(path).Length < 3))
            throw new InvalidDataException("Expected an absolute path: " + path);
        return Path.GetFullPath(path);
    }

    static void RequirePath(string actual, string expected)
    {
        if (actual == null || !string.Equals(Absolute(actual.Trim()).TrimEnd('\\', '/'),
                           Absolute(expected).TrimEnd('\\', '/'),
                           StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Isolation mismatch: " + expected);
    }

    void VerifyRunner()
    {
        string run = Path.GetDirectoryName(output);
        string marker = Path.Combine(run, "generation-probe-owned.txt");
        DirectoryInfo parent = Directory.GetParent(run);
        if (!File.Exists(marker) && (parent == null ||
            !parent.Name.StartsWith("etg-catalog-", StringComparison.OrdinalIgnoreCase)))
            return;
        if (parent == null) throw new InvalidDataException("Missing runner parent");
        RequirePath(File.ReadAllText(marker), parent.FullName);
        RequirePath(Path.GetDirectoryName(done), run);
        RequirePath(Paths.BepInExRootPath, Path.Combine(run, "BepInEx"));
        string save = Path.Combine(run, "save");
        RequirePath(File.ReadAllText(Path.Combine(run, "save-preloader.txt")), save);
        RequirePath(File.ReadAllText(Path.Combine(run, "save-patch.txt")), save);
        RequirePath(SaveManager.SavePath, save);
        RequirePath(SaveManager.OldSavePath, Path.Combine(run, "save-legacy"));
    }

    void Awake()
    {
        try
        {
            done = Absolute(Environment.GetEnvironmentVariable("ETG_LAB_CATALOG_DONE"));
            output = Absolute(Environment.GetEnvironmentVariable("ETG_LAB_CATALOG_OUT"));
            if (string.Equals(output, done, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Output and sentinel must differ");
            VerifyRunner();
            if (Headless)
            {
                var h = new Harmony(Id);
                Patch(h, typeof(GameManager), "LoadResolutionFromOptions", "ResolutionPrefix");
                Patch(h, typeof(BraveOptionsMenuItem), "UpdateInfoControl", "InfoPrefix");
                Patch(h, typeof(GameOptions), "GetRecommendedResolution", "RecommendedPrefix");
                Patch(h, typeof(PlatformInterfaceSteam), "OnGetPreferredLanguage", "LanguagePrefix");
            }
            StartCoroutine(ExportWhenReady());
        }
        catch (Exception e) { Finish(e); }
    }

    IEnumerator ExportWhenReady()
    {
        float deadline = Time.realtimeSinceStartup + 25f;
        Exception failure = null;
        bool ready = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            try { ready = GameManager.HasInstance; }
            catch (Exception e) { failure = e; }
            if (ready || failure != null) break;
            yield return null;
        }
        if (failure == null)
        {
            try
            {
                if (!ready) throw new TimeoutException("GameManager not ready after 25s");
                File.WriteAllText(output, Export(), Utf8);
            }
            catch (Exception e) { failure = e; }
        }
        Finish(failure);
    }

    void Finish(Exception error)
    {
        try
        {
            if (error != null) Logger.LogError(error);
            if (done != null && !string.Equals(output, done, StringComparison.OrdinalIgnoreCase))
                File.WriteAllText(done, error == null ? "OK" : "ERR:" + error.GetType().Name, Utf8);
        }
        catch (Exception e) { Logger.LogError(e); }
        finally { Application.Quit(); }
    }

    static string Quote(string value)
    {
        if (value == null) return "null";
        var s = new StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            if (c == '"' || c == '\\') s.Append('\\').Append(c);
            else if (c < 32 || char.IsSurrogate(c))
                s.Append("\\u").Append(((int)c).ToString("x4", Inv));
            else s.Append(c);
        }
        return s.Append('"').ToString();
    }

    static string Value(object x)
    {
        if (x == null) return "null";
        if (x is string || x is Enum) return Quote(x.ToString());
        if (x is bool) return (bool)x ? "true" : "false";
        if (x is List<string>) return "[" + string.Join(",", ((List<string>)x).ToArray()) + "]";
        if (x is float)
        {
            float f = (float)x;
            if (float.IsNaN(f) || float.IsInfinity(f))
                throw new InvalidDataException("Non-finite float");
            return f.ToString("R", Inv);
        }
        if (x is int) return ((int)x).ToString(Inv);
        throw new InvalidDataException("Unsupported JSON type: " + x.GetType());
    }

    static string Obj(params object[] fields)
    {
        var s = new StringBuilder("{");
        for (int i = 0; i < fields.Length; i += 2)
        {
            if (i != 0) s.Append(',');
            s.Append(Quote((string)fields[i])).Append(':').Append(Value(fields[i + 1]));
        }
        return s.Append('}').ToString();
    }

    void Warn(string message) { warnings.Add(Quote(message)); }

    List<string> Rows<T>(string key, List<T> source, Converter<T, string> convert)
        where T : class
    {
        if (source == null || source.Count == 0)
            throw new InvalidDataException(key + " database missing or empty");
        var result = new List<string>(source.Count);
        for (int i = 0; i < source.Count; i++)
        {
            try
            {
                T item = source[i];
                if (item == null) throw new InvalidDataException("Null entry");
                result.Add(convert(item));
            }
            catch (Exception e) { Warn(key + "[" + i.ToString(Inv) + "]: " + e.Message); }
        }
        if (result.Count == 0) throw new InvalidDataException("No valid " + key);
        return result;
    }

    string Pickup(PickupObject p)
    {
        if (!p) throw new InvalidDataException("Missing pickup");
        Gun g = p as Gun;
        PlayerItem a = p as PlayerItem;
        string name = p.name, display = null, style = null;
        string label = "pickup " + p.PickupObjectId.ToString(Inv);
        try { display = p.EncounterNameOrDisplayName; }
        catch (Exception e) { Warn(label + " displayName: " + e.Message); }
        if (string.IsNullOrEmpty(display)) display = name;
        if (g != null)
        {
            try
            {
                ProjectileModule module = g.DefaultModule;
                if (module == null) Warn(label + " DefaultModule is null");
                else style = module.shootStyle.ToString();
            }
            catch (Exception e) { Warn(label + " DefaultModule: " + e.Message); }
        }
        return Obj("pickupObjectId", p.PickupObjectId, "name", name,
            "displayName", display, "type", p.GetType().FullName, "quality", p.quality,
            "isGun", g != null, "isActiveItem", a != null, "isPassiveItem", p is PassiveItem,
            "gunClass", g == null ? null : (object)g.gunClass,
            "isAudioLoop", g == null ? null : (object)g.isAudioLoop,
            "infiniteAmmo", g == null ? null : (object)g.InfiniteAmmo,
            "shootStyle", style,
            "usesRechargeLikeActiveItem", g == null ? null : (object)g.UsesRechargeLikeActiveItem,
            "consumable", a == null ? null : (object)a.consumable,
            "timeCooldown", a == null ? null : (object)a.timeCooldown,
            "damageCooldown", a == null ? null : (object)a.damageCooldown,
            "roomCooldown", a == null ? null : (object)a.roomCooldown);
    }

    string EntryName(AssetBundleDatabaseEntry e)
    {
        try { return e.name; }
        catch (Exception ex) { Warn("Entry " + e.myGuid + " name: " + ex.Message); return null; }
    }

    string Enemy(EnemyDatabaseEntry e)
    {
        return Obj("myGuid", e.myGuid, "unityGuid", e.unityGuid,
            "encounterGuid", e.encounterGuid, "name", EntryName(e), "path", e.path,
            "isNormalEnemy", e.isNormalEnemy, "isInBossTab", e.isInBossTab,
            "difficulty", e.difficulty, "placeableWidth", e.placeableWidth,
            "placeableHeight", e.placeableHeight,
            "forcedPositionInAmmonomicon", e.ForcedPositionInAmmonomicon);
    }

    string Encounter(EncounterDatabaseEntry e)
    {
        return Obj("myGuid", e.myGuid, "unityGuid", e.unityGuid,
            "path", e.path, "name", EntryName(e), "pickupObjectId", e.pickupObjectId,
            "shootStyleInt", e.shootStyleInt, "isPlayerItem", e.isPlayerItem,
            "isPassiveItem", e.isPassiveItem, "isInfiniteAmmoGun", e.isInfiniteAmmoGun,
            "proxyEncounterGuid", e.ProxyEncounterGuid);
    }

    static List<string> IntList(List<int> a)
    {
        return (a ?? new List<int>()).ConvertAll(x => x.ToString(Inv));
    }

    static List<string> StrList(List<string> a)
    {
        return (a ?? new List<string>()).ConvertAll(Quote);
    }

    void Attempt(string key, System.Action read)
    {
        try { read(); }
        catch (Exception e) { Warn(key + ": " + e.Message); }
    }

    List<string> SynergyRows()
    {
        var rows = new List<string>();
        Attempt("synergies", delegate {
            var a = GameManager.Instance.SynergyManager.synergies;
            if (a == null || a.Length == 0) { Warn("Empty synergies"); return; }
            for (int i = 0; i < a.Length; i++)
            {
                var s = a[i];
                if (s == null) continue;
                Attempt("synergy " + i.ToString(Inv), delegate {
                    rows.Add(Obj("index", i, "nameKey", s.NameKey ?? "",
                        "activationStatus", s.ActivationStatus,
                        "mandatoryGunIds", IntList(s.MandatoryGunIDs),
                        "mandatoryItemIds", IntList(s.MandatoryItemIDs),
                        "optionalGunIds", IntList(s.OptionalGunIDs),
                        "optionalItemIds", IntList(s.OptionalItemIDs),
                        "numberObjectsRequired", s.NumberObjectsRequired,
                        "activeWhenGunUnequipped", s.ActiveWhenGunUnequipped,
                        "requiresAtLeastOneGunAndOneItem", s.RequiresAtLeastOneGunAndOneItem,
                        "ignoreLichEyeBullets", s.IgnoreLichEyeBullets,
                        "bonusSynergies", StrList(s.bonusSynergies == null ? null :
                            s.bonusSynergies.ConvertAll(x => x.ToString())),
                        "statModifierCount", s.statModifiers == null ? 0 : s.statModifiers.Count));
                });
            }
        });
        return rows;
    }

    string Processor(PickupObject p, MonoBehaviour c, string src)
    {
        var names = new HashSet<string>();
        var ids = new HashSet<int>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (Type t = c.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
        {
            foreach (var f in t.GetFields(flags))
            {
                Type k = f.FieldType;
                if (k == typeof(CustomSynergyType)) names.Add(f.GetValue(c).ToString());
                else if (k == typeof(List<CustomSynergyType>) || k == typeof(CustomSynergyType[]))
                {
                    var a = (IEnumerable<CustomSynergyType>)f.GetValue(c);
                    if (a != null) foreach (var v in a) names.Add(v.ToString());
                }
                else if (k == typeof(int))
                {
                    string n = f.Name.ToLowerInvariant();
                    if (!n.Contains("gunid") && !n.Contains("armoredid")) continue;
                    int id = (int)f.GetValue(c);
                    if (id >= 0) ids.Add(id);
                }
            }
        }
        var g = c as GunFormeSynergyProcessor;
        if (g != null && g.Formes != null)
        {
            foreach (var x in g.Formes)
            {
                if (x == null) continue;
                if (x.FormeID >= 0) ids.Add(x.FormeID);
                if (x.RequiresSynergy) names.Add(x.RequiredSynergy.ToString());
            }
        }
        var ns = new List<string>(names); ns.Sort(StringComparer.Ordinal);
        var gs = new List<int>(ids); gs.Sort();
        return Obj("ownerPickupId", p.PickupObjectId, "ownerName", p.name ?? "",
            "ownerKind", p is Gun ? "gun" : p is PlayerItem ? "active" :
                p is PassiveItem ? "passive" : "other",
            "source", src, "typeName", c.GetType().Name,
            "synergyTypes", StrList(ns), "targetGunIds", IntList(gs));
    }

    void Scan(PickupObject p, GameObject root, bool shot, List<string> rows)
    {
        foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (!c) continue;
            string n = c.GetType().Name;
            if (!n.Contains("Synergy") && n != "ArmoredGunModifier") continue;
            Attempt(n + " on " + p.PickupObjectId.ToString(Inv), delegate {
                rows.Add(Processor(p, c, shot ? "projectile" :
                    c.gameObject == root ? "pickup" : "child"));
            });
        }
    }

    List<string> ProcessorRows(List<PickupObject> items)
    {
        var rows = new List<string>();
        foreach (var p in items)
        {
            if (!p) continue;
            string key = "processors " + p.PickupObjectId.ToString(Inv);
            Attempt(key, delegate { Scan(p, p.gameObject, false, rows); });
            Gun g = p as Gun;
            if (!g) continue;
            var seen = new HashSet<int>();
            System.Action<Projectile> visit = q => Attempt(key + " projectile", delegate {
                if (q && seen.Add(q.gameObject.GetInstanceID()))
                    Scan(p, q.gameObject, true, rows);
            });
            System.Action<ProjectileModule> scan = m => {
                if (m == null) return;
                if (m.projectiles != null) foreach (var q in m.projectiles) visit(q);
                if (m.chargeProjectiles != null)
                    foreach (var x in m.chargeProjectiles) if (x != null) visit(x.Projectile);
            };
            Attempt(key + " volley", delegate {
                var v = g.RawSourceVolley;
                if (v != null && v.projectiles != null)
                    foreach (var m in v.projectiles) scan(m);
            });
            Attempt(key + " single", delegate { scan(g.singleModule); });
            Attempt(key + " default", delegate { scan(g.DefaultModule); });
        }
        return rows;
    }

    string Export()
    {
        var p = PickupObjectDatabase.Instance;
        var e = EnemyDatabase.Instance;
        var c = EncounterDatabase.Instance;
        if (p == null || e == null || c == null)
            throw new InvalidDataException("Required catalog database unavailable");
        var pickups = Rows("pickups", p.Objects, Pickup);
        var enemies = Rows("enemies", e.Entries, Enemy);
        var encounters = Rows("encounters", c.Entries, Encounter);
        var synergies = SynergyRows();
        var synergyProcessors = ProcessorRows(p.Objects);
        return Obj("schemaVersion", 1, "exportedAtUtc", DateTime.UtcNow.ToString("o", Inv),
            "unityVersion", Application.unityVersion, "graphicsDeviceType", SystemInfo.graphicsDeviceType,
            "pickups", pickups, "enemies", enemies, "encounters", encounters,
            "synergies", synergies, "synergyProcessors", synergyProcessors, "warnings", warnings);
    }
}
