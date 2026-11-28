using System;
using System.Collections.Generic;
using EtgMultiplayer;
public class PickupObject { public int PickupObjectId; public EncounterTrackable encounterTrackable; public T GetComponent<T>() where T:class { return null; } }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject { }
public class EncounterTrackable { public string EncounterGuid; }
public class EnemyDatabaseEntry { public string myGuid; }
public class EnemyDatabase { public static EnemyDatabase Instance = new EnemyDatabase(); public List<EnemyDatabaseEntry> Entries=new List<EnemyDatabaseEntry>(); }
public class PickupObjectDatabase { public static int Touches; static readonly PickupObjectDatabase Db=new PickupObjectDatabase(); public static PickupObjectDatabase Instance { get { Touches++; return Db; } } public List<PickupObject> Objects=new List<PickupObject>(); }
namespace EtgMultiplayer {
    // This fixture stops before binding shadow policy (unready, over-capacity or wide).
    internal sealed partial class CompatPickupWireMap { internal void BindShadowGuns(List<PickupObject> items, Gun[] stock, CompatPickupCatalog catalog, HashSet<int> declarations){throw new InvalidOperationException("unusable map reached shadow binding");} }
    public static class ContentManifest { public static uint Fingerprint(IList<string> e,IList<int> g){return 42u;} }
    public partial class EtgMultiplayerPlugin {
        static readonly Gun[] stockShadowGuns = new Gun[0];
        CompatPickupWireMap pickupWireMap; bool contentFingerprintReady; uint contentFingerprint; string contentFingerprintError,contentFingerprintDetail;
        static void LogBoth(string s) { }
        static int Main() {
            var plugin=new EtgMultiplayerPlugin();
            if(plugin.LocalContentFingerprint()!=0u) return 1;
            var db=PickupObjectDatabase.Instance; EnemyDatabase.Instance.Entries.Add(new EnemyDatabaseEntry{myGuid="enemy"});
            for(int i=0;i<=65535;i++){ db.Objects.Add(i==0 ? new Gun{PickupObjectId=0} : new PickupObject{PickupObjectId=i}); if(i>=824) CompatApi.RegisterPickup("m:"+i,i); }
            int before=PickupObjectDatabase.Touches;
            if(plugin.LocalContentFingerprint()!=0u || PickupObjectDatabase.Touches!=before+1 || plugin.contentFingerprintDetail.IndexOf("exceeds",StringComparison.Ordinal)<0 || plugin.pickupWireMap!=null) {Console.WriteLine("FAIL initial-retry-and-refusal"); return 1;}
            if(plugin.LocalContentFingerprint()!=0u || PickupObjectDatabase.Touches!=before+1){Console.WriteLine("FAIL permanent-capacity-refusal-rescanned"); return 1;}
            Console.WriteLine("PASS deferred-db-retried; oversized-table-refused-once");
            db.Objects.Clear();db.Objects.Add(new Gun{PickupObjectId=0});
            while(db.Objects.Count<70000) db.Objects.Add(null);
            db.Objects.Add(new Gun{PickupObjectId=70000,encounterTrackable=new EncounterTrackable{EncounterGuid="wide"}});
            var wide=new EtgMultiplayerPlugin(); before=PickupObjectDatabase.Touches;
            if(wide.LocalContentFingerprint()!=0u || !wide.contentFingerprintReady || wide.LocalContentFingerprint()!=0u || PickupObjectDatabase.Touches!=before+1){Console.WriteLine("FAIL wide-disk-id-must-not-admit");return 1;}
            Console.WriteLine("PASS wide-disk-id-blocked-before-admission");
            db.Objects.RemoveRange(65535,db.Objects.Count-65535);
            db.Objects.Add(new Gun{PickupObjectId=65535,encounterTrackable=new EncounterTrackable{EncounterGuid="sentinel"}});
            var sentinel=new EtgMultiplayerPlugin();
            if(sentinel.LocalContentFingerprint()!=0u || sentinel.pickupWireMap==null || !sentinel.pickupWireMap.HasWideLocalIds){Console.WriteLine("FAIL local-gun-collides-with-0xffff");return 1;}
            Console.WriteLine("PASS local-gun-at-0xffff-refused-before-seat");return 0;
        }
    }
}
