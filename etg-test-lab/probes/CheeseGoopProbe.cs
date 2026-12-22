using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;

public sealed partial class RuntimeDiffProbe
{
    static string groundCase;
    static readonly StringBuilder groundOps = new StringBuilder(4096);
    static int groundSerial, groundTotal, groundApplied, groundBaseline;
    static int GroundActivity() { return groundSerial; }
    static bool groundInstalled;
    static long holdSentBytes, holdRecvBytes;
    static readonly Dictionary<string,string> holdFirst = new Dictionary<string,string>();
    static void GroundFirst(string stage, string fields)
    {
        if (groundCase == null || holdFirst.ContainsKey(stage)) return;
        holdFirst.Add(stage,"{\"frame\":" + UnityEngine.Time.frameCount + fields + "}");
    }
    static string XY(float x,float y)
    {
        return ",\"x\":" + x.ToString("R",CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString("R",CultureInfo.InvariantCulture);
    }
    static string ShapeTrace(byte kind,float bx,float by,float cx)
    {
        return ",\"kind\":"+kind+",\"bx\":"+bx.ToString("R",CultureInfo.InvariantCulture)
            +",\"by\":"+by.ToString("R",CultureInfo.InvariantCulture)+",\"cx\":"+cx.ToString("R",CultureInfo.InvariantCulture);
    }
    static string OpTrace(object op,string kind)
    {
        return ",\"opId\":" + GroundRead(op,"opId") + ",\"defIndex\":" + GroundRead(op,"definitionIndex")
            + XY((float)GroundRead(op,"ax"),(float)GroundRead(op,"ay")) + ShapeTrace((byte)GroundRead(op,kind),(float)GroundRead(op,"bx"),(float)GroundRead(op,"by"),(float)GroundRead(op,"cx"));
    }
    static object holdGoopState;
    static IList holdRegistry;
    static string holdTransform;
    static ulong holdQueuedOp;
    static Dictionary<string,string> trialGround;
    static void GroundHoldArm(object state,string transform)
    {
        holdGoopState=state;
        holdRegistry=(IList)GroundRead(state,"goopDefinitions");
        holdTransform=transform;
    }
    static bool HoldKind(byte kind)
    {
        return holdTransform=="ignite" ? kind==5 || kind==8 || kind==13 :
            holdTransform=="electric" ? kind==7 || kind==10 : kind<=3 || kind==11;
    }
    static int FirstWireOffset(byte[] b)
    {
        for(int off=0;off+60<=b.Length;off+=44)
            if(HoldKind(b[off+38])) return off;
        return -1;
    }
    static string FirstWire(byte[] b,int off)
    {
        return ",\"opId\":" + BitConverter.ToUInt64(b,off+16) + ",\"defIndex\":" + BitConverter.ToUInt16(b,off+32)
            + XY(BitConverter.ToSingle(b,off+39),BitConverter.ToSingle(b,off+43)) + ShapeTrace(b[off+38],BitConverter.ToSingle(b,off+47),BitConverter.ToSingle(b,off+51),BitConverter.ToSingle(b,off+55));
    }
    static string IntentTrace(byte[] b)
    {
        return ",\"intentSeq\":" + BitConverter.ToUInt32(b,16) + ",\"binding\":" + BitConverter.ToUInt32(b,8)
            + ",\"slot\":" + b[14] + ",\"floor\":" + BitConverter.ToUInt16(b,6)
            + XY(BitConverter.ToSingle(b,26),BitConverter.ToSingle(b,30));
    }
    static bool HoldIntent(byte[] b) { return groundCase != null && b != null && b.Length >= 34 && b[4]==0x49 && b[12]==0x80; }
    static void GroundIntent(byte[] __0,bool __runOriginal)
    {
        if (__runOriginal && HoldIntent(__0)) GroundFirst("intentSendCall",IntentTrace(__0));
    }
    static uint AcceptedSeq(object plugin,int slot)
    {
        var windows = (Array)GroundRead(plugin,"gunGoopWindows");
        return (uint)GroundRead(windows.GetValue(slot),"sequence");
    }
    static void GroundBeforeAccept(object __instance,byte[] __0,out uint __state)
    {
        __state = HoldIntent(__0) && __0[14]>=1 && __0[14]<=3 ? AcceptedSeq(__instance,__0[14]) : 0;
    }
    static void GroundAccepted(object __instance,byte[] __0,uint __state,bool __runOriginal)
    {
        if (!__runOriginal || !HoldIntent(__0) || __0[14]<1 || __0[14]>3) return;
        uint seq = BitConverter.ToUInt32(__0,16);
        if (seq != __state && AcceptedSeq(__instance,__0[14]) == seq) GroundFirst("intentAccepted",IntentTrace(__0));
    }
    static void GroundBroadcast(byte[] __0,bool __result,bool __runOriginal)
    {
        if (groundCase==null || !__runOriginal || !__result || __0==null || __0.Length<60 || __0[4]!=0x48) return;
        holdSentBytes+=__0.Length;
        int off=FirstWireOffset(__0);
        if(off>=0) GroundFirst("broadcast",FirstWire(__0,off));
    }
    static long ReceivedCount(object plugin) { return (long)GroundRead(GroundRead(plugin,"goopState"),"goopOpsReceived"); }
    static void GroundBeforeQueue(object __instance,out long __state) { __state=groundCase==null ? 0 : ReceivedCount(__instance); }
    static void GroundQueued(object __instance,byte[] __0,long __state,bool __runOriginal)
    {
        if (groundCase==null || !__runOriginal || __0==null || __0.Length<60 || ReceivedCount(__instance)<=__state) return;
        holdRecvBytes+=__0.Length;
        int off=FirstWireOffset(__0);
        if(off<0 || holdFirst.ContainsKey("enqueued")) return;
        foreach(object pending in (IEnumerable)GroundRead(GroundRead(__instance,"goopState"),"pendingGoopOps"))
        {
            object op=GroundRead(pending,"op");
            if((ulong)GroundRead(op,"opId")==BitConverter.ToUInt64(__0,off+16))
            {
                holdQueuedOp=(ulong)GroundRead(op,"opId");
                GroundFirst("enqueued",OpTrace(op,"kind")); break;
            }
        }
    }
    static void GroundDirty(DeadlyDeadlyGoopManager __instance,IntVector2 __0,bool __runOriginal)
    {
        if (groundCase==null || !__runOriginal || __instance.goopDefinition==null) return;
        if (holdRegistry==null || (holdFirst.ContainsKey("nativeCell") && holdFirst.ContainsKey("dirty"))) return;
        int index=holdRegistry.IndexOf(__instance.goopDefinition);
        if(index<0) return;
        string fields=",\"definition\":"+Quote(__instance.goopDefinition.name)+",\"defIndex\":"+index+",\"cellX\":"+__0.x+",\"cellY\":"+__0.y;
        if(active.role=="client")
        {
            if(trialGround==null || holdQueuedOp==0 || !(bool)GroundRead(holdGoopState,"applyingNetworkGoop")) return;
            ulong live=(ulong)GroundRead(GroundRead(holdGoopState,"Causality"),"OpId");
            if(live!=holdQueuedOp) return;
            string row="{\"frame\":"+UnityEngine.Time.frameCount+",\"opId\":"+live+fields+"}";
            if(!trialGround.ContainsKey("dirty")) trialGround.Add("dirty",row);
            if(!trialGround.ContainsKey("nativeCell") && ((IDictionary)GroundRead(__instance,"m_goopedCells")).Contains(__0))
                trialGround.Add("nativeCell",row);
            return;
        }
        GroundFirst("dirty",fields);
        if (((IDictionary)GroundRead(__instance,"m_goopedCells")).Contains(__0)) GroundFirst("nativeCell",fields);
    }

    // Read native inputs before replay (never infer the expected cells from two equal results).
    static void GroundBeforeReplay(object __0,out Dictionary<string,string> __state)
    {
        __state=trialGround;
        trialGround=null;
        if(holdRegistry==null || holdQueuedOp==0 || holdFirst.ContainsKey("applied") ||
            (ulong)GroundRead(__0,"opId")!=holdQueuedOp) return;
        trialGround=new Dictionary<string,string>();
        int index=Convert.ToInt32(GroundRead(__0,"definitionIndex"));
        if(index<0 || index>=holdRegistry.Count) return;
        var def=holdRegistry[index] as GoopDefinition;
        DeadlyDeadlyGoopManager found=null;
        foreach(var m in StaticReferenceManager.AllGoops)
            if(m!=null && def!=null && m.goopDefinition==def) { if(found!=null) return; found=m; }
        if(found==null) return;
        var map=(IDictionary)GroundRead(found,"m_goopedCells");
        if(map==null || map.Count>4096) return;
        var rows=new List<string>();
        foreach(DictionaryEntry entry in map)
        {
            if(entry.Value==null) return;
            var pos=(IntVector2)entry.Key;
            float life=(float)GroundRead(entry.Value,"remainingLifespan");
            bool finiteLife=def.usesLifespan || (bool)GroundRead(entry.Value,"lifespanOverridden");
            bool live=!finiteLife || life>def.fadePeriod;
            rows.Add("["+pos.x+","+pos.y+","+Yes((bool)GroundRead(entry.Value,"IsFrozen"))+","+Yes(live)+"]");
        }
        trialGround.Add("applyBefore","{\"frame\":"+UnityEngine.Time.frameCount+OpTrace(__0,"kind")+
            ",\"definition\":"+Quote(def.name)+",\"canIgnite\":"+Yes(def.CanBeIgnited)+
            ",\"canElectrify\":"+Yes(def.CanBeElectrified)+",\"cells\":["+String.Join(",",rows.ToArray())+"]}");
    }

    partial void InstallCheeseGoopProbe(string labScenario)
    {
        if (labScenario != "gun_goop") return;
        Install("gun_goop", delegate {
            Type t = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
            if (role == "host")
            {
                Type journal = t.Assembly.GetType("EtgMultiplayer.GoopLiveJournalPolicy", true);
                Patch(AccessTools.Method(journal,"Append"),null,"GroundPublished");
                Patch(AccessTools.Method(t,"HandleGunGoop"),"GroundBeforeAccept","GroundAccepted");
                Patch(AccessTools.Method(t,"BroadcastWorldPacket",new Type[]{typeof(byte[])}),null,"GroundBroadcast");
            }
            else
            {
                Patch(AccessTools.Method(t,"ApplyGoopOp"),"GroundBeforeReplay","GroundReplayed");
                Patch(AccessTools.Method(t,"SendWorldPacket"),null,"GroundIntent");
                Patch(AccessTools.Method(t,"HandleGoopOps"),"GroundBeforeQueue","GroundQueued");
            }
            Patch(AccessTools.Method(typeof(DeadlyDeadlyGoopManager),"SetDirty", new Type[]{typeof(IntVector2)}),null,"GroundDirty");
            groundInstalled = true;
        });
    }

    static object GroundRead(object o, string field)
    {
        return Read(Member(o.GetType(), field),o);
    }

    static void GroundPublished(object __2, bool __runOriginal)
    {
        if (__runOriginal) GroundOp(__2, true, "op");
    }

    static void GroundReplayed(object __0, bool __result, bool __runOriginal,Dictionary<string,string> __state)
    {
        try
        {
            if(__runOriginal && __result && trialGround!=null)
                foreach(var pair in trialGround) if(!holdFirst.ContainsKey(pair.Key)) holdFirst.Add(pair.Key,pair.Value);
            GroundOp(__0, __runOriginal && __result, "kind");
        }
        finally { trialGround=__state; }
    }

    static void GroundOp(object op, bool ok, string kind)
    {
        // Include out-of-window attempts in the driver's silence clock, never in case evidence.
        ++groundSerial;
        if (groundCase == null) return;
        try
        {
            // Keep every id, transform, coordinate and result, but only enqueue one row per 128 attempts.
            if (groundOps.Length != 0) groundOps.Append(',');
            groundOps.Append('[').Append(GroundRead(op,"opId")).Append(',').Append(GroundRead(op,kind))
                .Append(',').Append(GroundRead(op,"definitionIndex"))
                .Append(',').Append(Convert.ToString(GroundRead(op,"ax"),CultureInfo.InvariantCulture))
                .Append(',').Append(Convert.ToString(GroundRead(op,"ay"),CultureInfo.InvariantCulture))
                .Append(',').Append(Yes(ok)).Append(']');
            if (ok)
            {
                ++groundApplied;
                string stage = kind=="op" ? "append" : "applied";
                if (!holdFirst.ContainsKey(stage) && HoldKind((byte)GroundRead(op,kind)) &&
                    (kind=="op" || holdQueuedOp==(ulong)GroundRead(op,"opId"))) GroundFirst(stage,OpTrace(op,kind));
            }
            if (++groundTotal % 128 == 0) FlushGroundOps();
        }
        catch (Exception) { groundInstalled = false; }
    }

    static void FlushGroundOps()
    {
        if (groundOps.Length == 0) return;
        active.Add("goop_ops", "{\"caseId\":" + Quote(groundCase) + ",\"items\":[" + groundOps + "]}");
        groundOps.Length = 0;
    }

    static bool GroundUnlit()
    {
        FlushGroundOps();
        bool found = false;
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null) continue;
            foreach (object cell in ((IDictionary)GroundRead(m,"m_goopedCells")).Values)
            {
                if ((bool)GroundRead(cell,"IsOnFire")) return false;
                found = true;
            }
        }
        return found;
    }

    // Compare the actual projectile modifier reference; a look-alike asset name is insufficient.
    static bool HoldsDefinition(Gun gun,bool synergy,GoopDefinition definition)
    {
        if (definition==null || gun==null) return false;
        var modules=gun.Volley==null ? null : gun.Volley.projectiles;
        int count=modules==null ? 1 : modules.Count;
        for(int n=0;n<count;n++)
        {
            ProjectileModule module=modules==null ? gun.DefaultModule : modules[n];
            if(module==null || module.projectiles==null) continue;
            foreach(var projectile in module.projectiles)
            {
                if(projectile==null) continue;
                foreach(var gm in projectile.GetComponents<GoopModifier>())
                    if(gm.goopDefinition==definition && gm.IsSynergyContingent==synergy &&
                        (!synergy || (int)gm.RequiredSynergy==132)) return true;
            }
        }
        return false;
    }

    // Witness an indexed, nondegenerate coloured triangle at its actual world-space interior.
    // Chunk bounds/unused vertices/transparent preallocated faces are not cell evidence.
    static Dictionary<IntVector2,int> DrawnCells(DeadlyDeadlyGoopManager manager,IDictionary map,
        UnityEngine.Camera camera,UnityEngine.Plane[] planes,HashSet<IntVector2> transparent)
    {
        var drawn=new Dictionary<IntVector2,int>();
        var renderers=(UnityEngine.MeshRenderer[,])GroundRead(manager,"m_mrs");
        if(renderers==null || planes==null) return drawn;
        var ambiguous=new HashSet<IntVector2>();
        bool complete=true;
        foreach(var r in renderers)
        {
            if(r==null || !r.enabled || !r.gameObject.activeInHierarchy ||
                (camera.cullingMask & (1<<r.gameObject.layer))==0 ||
                !UnityEngine.GeometryUtility.TestPlanesAABB(planes,r.bounds)) continue;
            var mf=r.GetComponent<UnityEngine.MeshFilter>();
            var mesh=mf==null ? null : mf.sharedMesh;
            if(mesh==null || mesh.vertexCount==0) continue;
            if(!mesh.isReadable) { complete=false; continue; }
            var verts=mesh.vertices; var colors=mesh.colors32; var materials=r.sharedMaterials;
            if(colors==null || colors.Length!=verts.Length) { complete=false; continue; }
            for(int sub=0;sub<mesh.subMeshCount && sub<materials.Length;sub++)
            {
                if(materials[sub]==null) continue;
                if(mesh.GetTopology(sub)!=UnityEngine.MeshTopology.Triangles) { complete=false; continue; }
                var ii=mesh.GetTriangles(sub);
                for(int j=0;j+2<ii.Length;j+=3)
                {
                    int a=ii[j],b=ii[j+1],c=ii[j+2];
                    bool clear=colors[a].a==0 && colors[b].a==0 && colors[c].a==0;
                    var u=r.transform.TransformPoint(verts[a]); var v=r.transform.TransformPoint(verts[b]);
                    var w=r.transform.TransformPoint(verts[c]);
                    if(UnityEngine.Mathf.Abs((v.x-u.x)*(w.y-u.y)-(v.y-u.y)*(w.x-u.x))<1e-8f) continue;
                    var center=(u+v+w)/3f;
                    var view=camera.WorldToViewportPoint(center);
                    if(view.z<camera.nearClipPlane || view.z>camera.farClipPlane ||
                        view.x<0 || view.x>1 || view.y<0 || view.y>1) continue;
                    float g=DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
                    var pos=new IntVector2(UnityEngine.Mathf.FloorToInt(center.x/g),UnityEngine.Mathf.FloorToInt(center.y/g));
                    if(!map.Contains(pos)) continue;
                    if(clear) transparent.Add(pos);
                    else if(colors[a].a!=0 && colors[b].a!=0 && colors[c].a!=0) drawn[pos]=r.GetInstanceID();
                    else ambiguous.Add(pos);
                }
            }
        }
        if(!complete) transparent.Clear();
        transparent.ExceptWith(ambiguous);
        transparent.ExceptWith(drawn.Keys);
        return drawn;
    }

    static string GroundHoldObservation(string tag,Gun sourceGun,bool synergy,IList registry)
    {
        var defs=new List<string>(); var camera=UnityEngine.Camera.main;
        var planes=camera==null ? null : UnityEngine.GeometryUtility.CalculateFrustumPlanes(camera);
        foreach(var m in StaticReferenceManager.AllGoops)
        {
            if(m==null) continue;
            var map=(IDictionary)GroundRead(m,"m_goopedCells");
            if(map.Count==0) continue;
            var definition=m.goopDefinition;
            string def=definition==null ? null : definition.name;
            int index=registry==null || definition==null ? -1 : registry.IndexOf(definition);
            var transparent=new HashSet<IntVector2>();
            var drawn=DrawnCells(m,map,camera,planes,transparent);
            var clearKeys=new List<string>();
            foreach(var cell in transparent) clearKeys.Add("["+cell.x+","+cell.y+"]");
            var keys=new List<string>(); var chunks=new HashSet<int>();
            foreach(DictionaryEntry entry in map)
            {
                var pos=(IntVector2)entry.Key; int renderer; drawn.TryGetValue(pos,out renderer);
                bool burn=(bool)GroundRead(entry.Value,"IsOnFire"), charge=(bool)GroundRead(entry.Value,"IsElectrified");
                bool frozen=(bool)GroundRead(entry.Value,"IsFrozen");
                keys.Add("["+pos.x+","+pos.y+","+Yes(burn)+","+Yes(charge)+","+Yes(frozen)+","+renderer+"]");
                if(renderer!=0)
                {
                    chunks.Add(renderer);
                    GroundFirst("drawableChunk",",\"definition\":"+Quote(def)+",\"defIndex\":"+index+",\"cellX\":"+pos.x+
                        ",\"cellY\":"+pos.y+",\"renderer\":"+renderer);
                }
            }
            defs.Add("{\"definition\":"+Quote(def)+",\"defIndex\":"+index+
                ",\"sourceDefinition\":"+Yes(HoldsDefinition(sourceGun,synergy,definition))+
                ",\"transparentCells\":["+String.Join(",",clearKeys.ToArray())+"],\"cells\":["+String.Join(",",keys.ToArray())+"],\"drawableChunks\":"+chunks.Count+"}");
        }
        var markers=new List<string>();
        foreach(var kv in holdFirst) markers.Add(Quote(kv.Key)+":"+kv.Value);
        return ",\"observed\":"+Yes(groundCase==tag && groundInstalled)+",\"defs\":["+String.Join(",",defs.ToArray())
            +"],\"first\":{"+String.Join(",",markers.ToArray())+"},\"sentGoopBytes\":"+holdSentBytes+",\"admittedGoopBytes\":"+holdRecvBytes;
    }

    static void GroundSample(string tag,string phase)
    {
        if (phase == "base")
        {
            groundCase = tag;
            holdFirst.Clear(); holdSentBytes=holdRecvBytes=0; holdRegistry=null; holdGoopState=null; holdTransform=null; holdQueuedOp=0; trialGround=null;
            groundTotal = groundApplied = 0;
        }
        FlushGroundOps();
        var cells = new List<string>();
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null) continue;
            IDictionary map = (IDictionary)GroundRead(m,"m_goopedCells");
            if (m.goopDefinition == null && map.Count != 0) { groundInstalled = false; continue; }
            foreach (DictionaryEntry entry in map)
            {
                IntVector2 pos = (IntVector2)entry.Key;
                string key = Quote(m.goopDefinition.name) + "," + pos.x + "," + pos.y;
                object data = entry.Value;
                cells.Add("[" + key + "," + Yes((bool)GroundRead(data,"IsOnFire"))
                    + "," + Yes((bool)GroundRead(data,"IsElectrified")) + "," + Yes((bool)GroundRead(data,"IsFrozen")) + "]");
            }
        }
        // A baseline is an observation, not a mask: never subtract pre-existing cells.
        if (phase == "base") groundBaseline = cells.Count;
        active.Add("goop_grid","{\"caseId\":" + Quote(tag) + ",\"phase\":" + Quote(phase)
            + ",\"ready\":" + Yes(groundInstalled) + ",\"baseline\":" + groundBaseline
            + ",\"ops\":" + groundTotal + ",\"applied\":" + groundApplied
            + ",\"cells\":[" + String.Join(",",cells.ToArray()) + "]}");
        if (phase == "after") groundCase = null;
    }
}
