$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Get-Content -LiteralPath (Join-Path $project 'decompiled\BashelliskDeathController.cs') -Raw
$start = $source.IndexOf('private IEnumerator OnDeathCR()', [StringComparison]::Ordinal)
if ($start -lt 0) { throw 'Native Bashellisk death entry missing' }
$open = $source.IndexOf('{', $start)
$depth = 1
$end = $open + 1
while ($depth -gt 0 -and $end -lt $source.Length) {
    if ($source[$end] -eq '{') { $depth++ }
    if ($source[$end] -eq '}') { $depth-- }
    $end++
}
if ($depth -ne 0) { throw 'Native Bashellisk death entry incomplete' }
$method = $source.Substring($start, $end - $start)
$harness = @'
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
 public class Object {
  public static implicit operator bool(Object o) { return o != null; }
  public static void Destroy(Object o) { Trace.Events.Add("destroy:" + ((GameObject)o).name); }
 }
 public class GameObject : Object { public string name; public GameObject(string n) { name=n; } }
 public struct Vector2 { public static Vector2 zero; }
 public class WaitForSeconds { public float seconds; public WaitForSeconds(float s) { seconds=s; } }
}
public static class Trace { public static List<string> Events=new List<string>(); }
public enum CoreDamageTypes { None }
public enum DamageCategory { Unstoppable }
public enum ColliderType { HitBox }
public class Health : UnityEngine.Object {
 public void ApplyDamage(float n, Vector2 v, string s, CoreDamageTypes c, DamageCategory d) {
  if(n != 100000f || d != DamageCategory.Unstoppable) throw new System.Exception("native pickup damage changed");
  Trace.Events.Add("pickup-damage");
 }
 public void DeathAnimationComplete(object a, object b) { Trace.Events.Add("complete"); }
}
public class AI { public bool StealthDeath; }
public class Animator {
 public void PlayUntilCancelled(string clip, bool suppressHitStates) {
  if(clip != "die" || !suppressHitStates) throw new System.Exception("native animation changed");
  Trace.Events.Add("die");
 }
}
public class Body { public Vector2 GetUnitCenter(ColliderType t) { return Vector2.zero; } }
public class VFXPool {
 public string name; public VFXPool(string n) { name=n; }
 public void SpawnAtPosition(Vector2 p) { Trace.Events.Add("fx:" + name); }
}
public class Breakable { public VFXPool breakVfx; }
public class BashelliskSegment : UnityEngine.Object {
 public bool enabled=true;
 public GameObject gameObject;
 public Body specRigidbody=new Body();
}
public class BashelliskBodyController : BashelliskSegment { public Breakable majorBreakable; }
public class BashelliskBodyPickupController : UnityEngine.Object { public Health healthHaver=new Health(); }
public class Behavior { public bool enabled=true; }
public class BashelliskHeadController : BashelliskSegment {
 public Behavior behaviorSpeculator=new Behavior();
 public Animator aiAnimator=new Animator();
 public LinkedList<BashelliskSegment> Body=new LinkedList<BashelliskSegment>();
 public LinkedList<BashelliskBodyPickupController> AvailablePickups=new LinkedList<BashelliskBodyPickupController>();
 public void StopAllCoroutines() { Trace.Events.Add("stop-head"); }
}
public static class AkSoundEngine {
 public static void PostEvent(string s, GameObject o) { Trace.Events.Add("sound:" + s); }
}
public class BraveBehaviour {
 public Health healthHaver=new Health(); public AI aiActor=new AI();
 public GameObject gameObject=new GameObject("head");
 public BashelliskHeadController head;
 public T GetComponent<T>() where T:class { return head as T; }
}
public class NativeDeathContract : BraveBehaviour {
 public VFXPool HeadVfx=new VFXPool("head");
 __METHOD__
 static int checks;
 static void Check(bool ok,string name) { checks++; if(!ok) throw new System.Exception(name); }
 static BashelliskBodyController Part(string name) {
  return new BashelliskBodyController { gameObject=new GameObject(name),
   majorBreakable=new Breakable { breakVfx=new VFXPool(name) } };
 }
 public static int Run() {
  Trace.Events.Clear(); checks=0;
  var c=new NativeDeathContract();
  c.head=new BashelliskHeadController { gameObject=c.gameObject };
  var near=Part("near"); var tail=Part("tail");
  c.head.Body.AddLast(c.head); c.head.Body.AddLast(near); c.head.Body.AddLast(tail);
  c.head.AvailablePickups.AddLast(new BashelliskBodyPickupController());
  IEnumerator it=c.OnDeathCR();
  Check(Trace.Events.Count==0,"factory cannot execute native work");
  Check(it.MoveNext(),"tail yields");
  Check(!c.head.enabled && !c.head.behaviorSpeculator.enabled,"native AI stopped");
  Check(c.head.AvailablePickups.Count==0 && Trace.Events.Contains("pickup-damage"),
   "native iterator has authoritative pickup damage, not a client-safe visual entry");
  Check(Trace.Events.Contains("fx:tail") && Trace.Events.Contains("destroy:tail")
   && !Trace.Events.Contains("destroy:near"),"tail first, near still present");
  Check(((WaitForSeconds)it.Current).seconds==0.3f,"first native interval");
  Check(it.MoveNext(),"near yields");
  Check(Trace.Events.Contains("fx:near") && Trace.Events.Contains("destroy:near")
   && !Trace.Events.Contains("fx:head"),"near before head");
  Check(System.Math.Abs(((WaitForSeconds)it.Current).seconds-0.27f)<0.00001f,"interval decays");
  Check(!it.MoveNext(),"head finishes without another yield");
  Check(Trace.Events.Contains("fx:head") && c.aiActor.StealthDeath
   && Trace.Events.IndexOf("complete")<Trace.Events.IndexOf("destroy:head"),"native finalization order");
  int count=Trace.Events.Count;
  Check(!it.MoveNext() && Trace.Events.Count==count,"no repeated completion");
  return checks;
 }
}
'@
Add-Type -TypeDefinition $harness.Replace('__METHOD__', $method)
$checks = [NativeDeathContract]::Run()
"BASHELLISK-NATIVE-CONTRACT PASS checks=$checks nativeUnityExecution=False productReplayTested=False"
