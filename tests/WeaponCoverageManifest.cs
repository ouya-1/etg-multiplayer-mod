using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

public static class WeaponCoverageManifest
{
    [Serializable] public sealed class Document { public int schemaVersion; public Mechanism[] mechanisms; }
    [Serializable] public sealed class Mechanism
    {
        public string id;
        public int gunId;
        public string name;
        public string style;
        public int modules;
        public string projectileComponent;
        public string gunBoolean;
        public string action;
        [NonSerialized] public string problem;
        [NonSerialized] public string fingerprint;
    }
    private static List<Mechanism> mechanisms;
    public static List<Mechanism> All()
    {
        if (mechanisms != null) return mechanisms;
        Document doc = TestDungeonAssets.ReadJson<Document>(File.ReadAllText(
            Path.Combine(TestDungeonAssets.DirectoryPath, "weapons.json")));
        if (doc == null || doc.schemaVersion != 1 || doc.mechanisms == null || doc.mechanisms.Length < 16)
            throw new InvalidDataException("weapons.json requires schema 1 and explicit mechanism profiles");
        mechanisms = new List<Mechanism>(doc.mechanisms);
        HashSet<string> ids = new HashSet<string>();
        foreach (Mechanism m in mechanisms)
        {
            if (!ids.Add(m.id)) throw new InvalidDataException("Duplicate weapon mechanism " + m.id);
            Gun gun = PickupObjectDatabase.GetById(m.gunId) as Gun;
            m.problem = Validate(gun, m);
            m.fingerprint = gun == null ? "MISSING" : Fingerprint(gun);
        }
        return mechanisms;
    }
    public static string Validate(Gun gun, Mechanism m)
    {
        if (gun == null || gun.DefaultModule == null) return m.id + ": missing native gun/module " + m.gunId;
        int modules = gun.Volley == null ? 1 : gun.Volley.projectiles.Count;
        if (gun.name != m.name || gun.DefaultModule.shootStyle.ToString() != m.style || modules != m.modules)
            return m.id + ": actual gun=" + gun.name + " style=" + gun.DefaultModule.shootStyle + " modules=" + modules;
        if (!string.IsNullOrEmpty(m.gunBoolean))
        {
            System.Reflection.FieldInfo field = typeof(Gun).GetField(m.gunBoolean);
            if (field == null || field.FieldType != typeof(bool) || !(bool)field.GetValue(gun))
                return m.id + ": native gun field " + m.gunBoolean + " is not true";
        }
        if (!string.IsNullOrEmpty(m.projectileComponent))
        {
            bool found = false;
            foreach (Projectile p in Projectiles(gun))
                foreach (Component component in p.GetComponents<Component>())
                    if (component != null && component.GetType().Name == m.projectileComponent) found = true;
            if (!found) return m.id + ": missing native projectile component " + m.projectileComponent;
        }
        if (m.style == "Charged" && gun.DefaultModule.chargeProjectiles.Count == 0)
            return m.id + ": missing charge projectile resources";
        return "";
    }
    public static List<Projectile> Projectiles(Gun gun)
    {
        List<Projectile> result = new List<Projectile>();
        List<ProjectileModule> modules = gun.Volley == null
            ? new List<ProjectileModule> { gun.DefaultModule } : gun.Volley.projectiles;
        foreach (ProjectileModule module in modules)
        {
            foreach (Projectile p in module.projectiles ?? new List<Projectile>())
                if (p != null && !result.Contains(p)) result.Add(p);
            foreach (ProjectileModule.ChargeProjectile charge in module.chargeProjectiles
                ?? new List<ProjectileModule.ChargeProjectile>())
                if (charge != null && charge.Projectile != null && !result.Contains(charge.Projectile)) result.Add(charge.Projectile);
        }
        return result;
    }
    public static string Fingerprint(Gun gun)
    {
        StringBuilder text = new StringBuilder(TestDungeonAssets.ResourceFingerprint(gun.gameObject));
        List<ProjectileModule> modules = gun.Volley == null
            ? new List<ProjectileModule> { gun.DefaultModule } : gun.Volley.projectiles;
        foreach (ProjectileModule m in modules)
            text.Append('|').Append(m.shootStyle).Append(':').Append(m.burstShotCount)
                .Append(':').Append(m.angleVariance.ToString("R", CultureInfo.InvariantCulture))
                .Append(':').Append(m.cooldownTime.ToString("R", CultureInfo.InvariantCulture));
        foreach (Projectile p in Projectiles(gun))
            text.Append('|').Append(TestDungeonAssets.ResourceFingerprint(p.gameObject))
                .Append(':').Append(p.baseData.damage.ToString("R", CultureInfo.InvariantCulture))
                .Append(':').Append(p.baseData.speed.ToString("R", CultureInfo.InvariantCulture))
                .Append(':').Append(p.baseData.range.ToString("R", CultureInfo.InvariantCulture));
        return TestDungeonAssets.Sha256(Encoding.UTF8.GetBytes(text.ToString()));
    }
    public static Mechanism ById(string id)
    {
        foreach (Mechanism m in All()) if (m.id == id) return m;
        throw new InvalidDataException("Unregistered weapon mechanism " + id);
    }
    public static void WriteManifest(string path)
    {
        List<string> lines = new List<string> { "mechanism\tgunId\tname\tstyle\tmodules\taction\tresourceSHA256\tproblem" };
        foreach (Mechanism m in All())
            lines.Add(m.id + "\t" + m.gunId + "\t" + m.name + "\t" + m.style + "\t" + m.modules
                + "\t" + m.action + "\t" + m.fingerprint + "\t" + m.problem);
        if (File.Exists(path)) throw new IOException("Weapon evidence already exists: " + path);
        File.WriteAllLines(path, lines.ToArray());
    }
}
