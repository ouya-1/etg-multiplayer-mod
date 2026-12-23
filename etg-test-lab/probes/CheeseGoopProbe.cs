using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;

public sealed partial class RuntimeDiffProbe
{
    static string groundCase, recoveryCase;
    static void GroundRecovery(string tag) { recoveryCase=tag; }
    static readonly StringBuilder groundOps = new StringBuilder(4096);
    static int groundSerial, groundTotal, groundApplied, groundBaseline;
    static int groundInstallGeneration;
    static int GroundInstallGeneration() { return groundInstallGeneration; }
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
    static DeadlyDeadlyGoopManager holdElectricManager;
    static int holdElectricDefinition;
    struct ElectricVisit
    {
        public object cell; // Preserve the identity of the game's non-public cell.
        public bool before, delayed;
        public ulong op;
    }
    // A coroutine can resume after ApplyGoopOp has returned. A matching position or
    // time is NOT ownership: the active native flood must carry this op and manager.
    static bool ElectricScope(DeadlyDeadlyGoopManager manager,out bool delayed)
    {
        delayed=false;
        if(groundCase==null || holdTransform!="electric" || holdQueuedOp==0 ||
            holdGoopState==null || active.role!="client" || !ReferenceEquals(manager,holdElectricManager) ||
            holdRegistry==null || holdElectricDefinition<0 || holdElectricDefinition>=holdRegistry.Count ||
            !ReferenceEquals(holdRegistry[holdElectricDefinition],manager.goopDefinition)) return false;
        bool direct=trialGround!=null && (bool)GroundRead(holdGoopState,"applyingNetworkGoop") &&
            (ulong)GroundRead(GroundRead(holdGoopState,"Causality"),"OpId")==holdQueuedOp;
        object flood=GroundRead(holdGoopState,"goopTransformFlood");
        if(flood==null) return direct;
        object timing=GroundRead(flood,"timing");
        if(timing==null || (ulong)GroundRead(timing,"opId")!=holdQueuedOp ||
            !ReferenceEquals(GroundRead(timing,"manager"),manager) ||
            (int)GroundRead(timing,"generation")!=(int)GroundRead(holdGoopState,"goopTransformGeneration")) return false;
        delayed=!direct;
        return direct || holdFirst.ContainsKey("applied");
    }
    static void ElectricMark(string name,string fields,bool delayed)
    {
        var target=delayed ? holdFirst : trialGround;
        if(target!=null && !target.ContainsKey(name))
            target.Add(name,"{\"frame\":"+UnityEngine.Time.frameCount+fields+"}");
    }
    static string ElectricFields(DeadlyDeadlyGoopManager m,IntVector2 pos,bool delayed)
    {
        return ",\"opId\":"+holdQueuedOp+",\"definition\":"+Quote(m.goopDefinition.name)+
            ",\"defIndex\":"+holdElectricDefinition+",\"cellX\":"+pos.x+",\"cellY\":"+pos.y+",\"async\":"+Yes(delayed);
    }
    static void GroundBeforeElectric(DeadlyDeadlyGoopManager __instance,IntVector2 __0,out ElectricVisit __state)
    {
        __state=default(ElectricVisit);
        bool delayed;
        if(!ElectricScope(__instance,out delayed)) return;
        var map=(IDictionary)GroundRead(__instance,"m_goopedCells");
        object data=map==null ? null : map[__0];
        if(data==null) return;
        __state.cell=data; __state.before=(bool)GroundRead(data,"IsElectrified"); __state.delayed=delayed; __state.op=holdQueuedOp;
    }
    static void GroundAfterElectric(DeadlyDeadlyGoopManager __instance,IntVector2 __0,ElectricVisit __state,bool __runOriginal)
    {
        if(!__runOriginal || __state.cell==null || __state.op!=holdQueuedOp) return;
        bool delayed;
        if(!ElectricScope(__instance,out delayed) || delayed!=__state.delayed) return;
        var map=(IDictionary)GroundRead(__instance,"m_goopedCells");
        if(map==null || !ReferenceEquals(map[__0],__state.cell)) return;
        bool after=(bool)GroundRead(__state.cell,"IsElectrified");
        string fields=ElectricFields(__instance,__0,delayed)+",\"beforeElectric\":"+Yes(__state.before)+",\"afterElectric\":"+Yes(after);
        if(!__state.before && after)
        {
            ElectricMark("electricChanged",fields,delayed);
            ElectricMark("nativeCell",fields,delayed);
        }
        if(__state.before && after) ElectricMark("electricAlreadyCharged",fields,delayed);
        if(delayed) ElectricMark("electricAsync",fields,true);
    }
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
        if(holdTransform=="electric" && active.role=="client")
        {
            // SetDirty is a presentation signal, not proof of a charge transition.
            bool delayed;
            if(!holdFirst.ContainsKey("dirty") && ElectricScope(__instance,out delayed))
                ElectricMark("dirty",ElectricFields(__instance,__0,delayed),delayed);
            return;
        }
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
        if(holdTransform=="electric") { holdElectricManager=found; holdElectricDefinition=index; }
        var map=(IDictionary)GroundRead(found,"m_goopedCells");
        if(map==null || map.Count>4096) return;
        var rows=new List<string>();
        var chargedBefore=new List<string>();
        foreach(DictionaryEntry entry in map)
        {
            if(entry.Value==null) return;
            var pos=(IntVector2)entry.Key;
            float life=(float)GroundRead(entry.Value,"remainingLifespan");
            bool finiteLife=def.usesLifespan || (bool)GroundRead(entry.Value,"lifespanOverridden");
            bool live=!finiteLife || life>def.fadePeriod;
            if(holdTransform=="electric" && (bool)GroundRead(entry.Value,"IsElectrified"))
                chargedBefore.Add("["+pos.x+","+pos.y+"]");
            rows.Add("["+pos.x+","+pos.y+","+Yes((bool)GroundRead(entry.Value,"IsFrozen"))+","+Yes(live)+"]");
        }
        trialGround.Add("applyBefore","{\"frame\":"+UnityEngine.Time.frameCount+OpTrace(__0,"kind")+
            ",\"definition\":"+Quote(def.name)+",\"canIgnite\":"+Yes(def.CanBeIgnited)+
            ",\"canElectrify\":"+Yes(def.CanBeElectrified)+",\"chargedBefore\":["+String.Join(",",chargedBefore.ToArray())+"],\"cells\":["+String.Join(",",rows.ToArray())+"]}");
    }

    // These hooks report committed actions, not a request, inferred queue gap, or a quiet frame.
    static bool GroundSnapshotActive() { return recoveryCase!=null || groundCase!=null && (holdGoopState!=null || groundCase.StartsWith("goop_333_",StringComparison.Ordinal)); }
    static void GroundSnapshot(object mod,string phase,uint id,ulong cut,uint hash,int floor,int receiver,uint binding,bool nonempty,uint decoded,uint? occupied)
    {
        if(!GroundSnapshotActive()) return;
        FlushGroundOps();
        active.Add(recoveryCase==null?"goop_snapshot":"goop_recovery_snapshot",(recoveryCase==null?"{\"caseId\":"+Quote(groundCase):"{\"recoveryId\":"+Quote(recoveryCase))+",\"decodedSlots\":"+decoded+",\"occupiedCells\":"+(occupied.HasValue?occupied.Value.ToString(CultureInfo.InvariantCulture):"null")+",\"phase\":"+Quote(phase)+
            ",\"baselineId\":"+id+",\"opCut\":"+cut+",\"aggregate\":"+hash+
            ",\"session\":"+Quote(GroundRead(mod,"wireSessionId").ToString())+",\"epoch\":"+GroundRead(mod,"sessionEpoch")+
            ",\"floor\":"+floor+",\"receiver\":"+receiver+",\"binding\":"+binding+",\"nonempty\":"+Yes(nonempty)+"}");
    }
    // The offered packets are immutable, including cached retransfers. Scan RLE runs, not native cells.
    static uint? OfferedOccupied(List<byte[]> packets,uint id,uint declared)
    {
        uint slots=0, occupied=0;
        for(int i=1;i<packets.Count-1;i++)
        {
            byte[] b=packets[i];
            if(b==null || b.Length<38 || b[4]!=0x4e || b[5]!=packets[0][5] || BitConverter.ToUInt32(b,6)!=id) return null;
            int bytes=BitConverter.ToUInt16(b,32), part=0;
            if(bytes%27!=0 || b.Length!=34+bytes+4) return null;
            for(int at=34;at<34+bytes;at+=27)
            {
                uint n=b[at]; if(n==0) return null;
                part+=(int)n; if((b[at+2]&128)==0) occupied+=n;
            }
            if(part!=BitConverter.ToUInt16(b,30)) return null;
            slots+=(uint)part;
            if(slots>declared) return null;
        }
        return slots==declared ? (uint?)occupied : null;
    }
    static void GroundBaselineOffered(object __instance,object __0,uint __1,List<byte[]> __2,bool __runOriginal)
    {
        if(!__runOriginal || !GroundSnapshotActive()
            || __0==null || __2==null || __2.Count<2) return;
        byte[] begin=__2[0], end=__2[__2.Count-1];
        if(begin==null || begin.Length!=36 || begin[4]!=0x4d || end==null || end.Length!=14 || end[4]!=0x4f
            || BitConverter.ToUInt32(begin,6)!=__1 || BitConverter.ToUInt32(end,6)!=__1) return;
        // Called only after tracker.TryOpen for this exact peer; use the immutable transfer, not a later host cut.
        GroundSnapshot(__instance,"offer",__1,BitConverter.ToUInt64(begin,28),BitConverter.ToUInt32(end,10),
            Convert.ToInt32(GroundRead(__instance,"GoopTransferFloor")),Convert.ToInt32(GroundRead(__0,"assignedSlot")),
            Convert.ToUInt32(GroundRead(__0,"originBinding")),BitConverter.ToUInt16(begin,14)>0 && BitConverter.ToUInt32(begin,24)>0,BitConverter.ToUInt32(begin,24),OfferedOccupied(__2,__1,BitConverter.ToUInt32(begin,24)));
    }
    static void GroundBaselineInstalled(object __instance,uint __0,bool __runOriginal)
    {
        if(!__runOriginal || !GroundSnapshotActive()) return;
        // MarkGoopBaselineVerified runs only after successful install, sent receipt and PublishGoopBaselineCut.
        object receipt=GroundRead(GroundRead(__instance,"baselineReceipts"),"LastApplied");
        if(receipt==null || Convert.ToUInt32(GroundRead(receipt,"BaselineId"))!=__0
            || Convert.ToUInt32(GroundRead(__instance,"clientGoopBaselineId"))!=__0) return;
        ++groundInstallGeneration;
        GroundSnapshot(__instance,"installed",__0,Convert.ToUInt64(GroundRead(__instance,"clientGoopBaselineOpCut")),
            Convert.ToUInt32(GroundRead(receipt,"AggregateHash")),Convert.ToInt32(GroundRead(receipt,"Floor")),
            Convert.ToInt32(GroundRead(__instance,"mySlot")),Convert.ToUInt32(GroundRead(__instance,"localOriginBinding")),Convert.ToInt32(GroundRead(receipt,"cells"))>0,
            Convert.ToUInt32(GroundRead(__instance,"clientGoopBaselineDecodedCells")),Convert.ToUInt32(GroundRead(receipt,"cells")));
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
                Patch(AccessTools.Method(t,"NoteGoopChargeTransfer"),null,"GroundBaselineOffered");
                Patch(AccessTools.Method(t,"HandleGunGoop"),"GroundBeforeAccept","GroundAccepted");
                Patch(AccessTools.Method(t,"BroadcastWorldPacket",new Type[]{typeof(byte[])}),null,"GroundBroadcast");
            }
            else
            {
                Patch(AccessTools.Method(typeof(DeadlyDeadlyGoopManager),"ElectrifyCell",new Type[]{typeof(IntVector2)}),"GroundBeforeElectric","GroundAfterElectric");
                Patch(AccessTools.Method(t,"ApplyGoopOp"),"GroundBeforeReplay","GroundReplayed");
                Patch(AccessTools.Method(t,"SendWorldPacket"),null,"GroundIntent");
                Patch(AccessTools.Method(t,"MarkGoopBaselineVerified"),null,"GroundBaselineInstalled");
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
        // 132 is a catalog entry index, not a CustomSynergyType enum value.
        var db=GameManager.Instance==null ? null : GameManager.Instance.SynergyManager;
        var entry=db==null || db.synergies==null || db.synergies.Length<=132 ? null : db.synergies[132];
        if(synergy && (entry==null || entry.bonusSynergies==null)) return false;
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
                    if(ReferenceEquals(gm.goopDefinition,definition) && gm.IsSynergyContingent==synergy &&
                        (!synergy || entry.bonusSynergies.Contains(gm.RequiredSynergy))) return true;
            }
        }
        return false;
    }

    // Witness an indexed, nondegenerate coloured triangle at its actual world-space interior.
    // Chunk bounds/unused vertices/transparent preallocated faces are not cell evidence.
    static Dictionary<IntVector2,int> DrawnCells(DeadlyDeadlyGoopManager manager,IDictionary map,
        UnityEngine.Camera camera,UnityEngine.Plane[] planes,HashSet<IntVector2> transparent,int[] reject,int[,] layers)
    {
        var drawn=new Dictionary<IntVector2,int>();
        var renderers=(UnityEngine.MeshRenderer[,])GroundRead(manager,"m_mrs");
        if(renderers==null) { ++reject[0]; return drawn; }
        if(planes==null) ++reject[1];
        var ambiguous=new HashSet<IntVector2>();
        bool complete=true;
        foreach(var r in renderers)
        {
            if(r==null) { ++reject[0]; continue; }
            int layer=r.gameObject.layer;
            ++layers[layer,0]; if(r.enabled) ++layers[layer,1]; if(r.gameObject.activeInHierarchy) ++layers[layer,2];
            if(!r.enabled || !r.gameObject.activeInHierarchy) { ++reject[0]; continue; }
            ++layers[layer,3];
            if(planes==null) continue;
            if((camera.cullingMask & (1<<r.gameObject.layer))==0) { ++reject[4]; continue; }
            if(!UnityEngine.GeometryUtility.TestPlanesAABB(planes,r.bounds)) { ++reject[1]; continue; }
            var mf=r.GetComponent<UnityEngine.MeshFilter>();
            var mesh=mf==null ? null : mf.sharedMesh;
            if(mesh==null || mesh.vertexCount==0) { ++reject[2]; continue; }
            if(!mesh.isReadable) { ++reject[2]; complete=false; continue; }
            var verts=mesh.vertices; var colors=mesh.colors32; var materials=r.sharedMaterials;
            if(colors==null || colors.Length!=verts.Length) { ++reject[3]; complete=false; continue; }
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                if(materials==null || sub>=materials.Length || materials[sub]==null) { ++reject[5]; continue; }
                if(mesh.GetTopology(sub)!=UnityEngine.MeshTopology.Triangles) { ++reject[6]; complete=false; continue; }
                var ii=mesh.GetTriangles(sub);
                for(int j=0;j+2<ii.Length;j+=3)
                {
                    int a=ii[j],b=ii[j+1],c=ii[j+2];
                    bool clear=colors[a].a==0 && colors[b].a==0 && colors[c].a==0;
                    var u=r.transform.TransformPoint(verts[a]); var v=r.transform.TransformPoint(verts[b]);
                    var w=r.transform.TransformPoint(verts[c]);
                    if(UnityEngine.Mathf.Abs((v.x-u.x)*(w.y-u.y)-(v.y-u.y)*(w.x-u.x))<1e-8f) { ++reject[7]; continue; }
                    var center=(u+v+w)/3f;
                    var view=camera.WorldToViewportPoint(center);
                    if(view.z<camera.nearClipPlane || view.z>camera.farClipPlane ||
                        view.x<0 || view.x>1 || view.y<0 || view.y>1) { ++reject[1]; continue; }
                    float g=DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
                    var pos=new IntVector2(UnityEngine.Mathf.FloorToInt(center.x/g),UnityEngine.Mathf.FloorToInt(center.y/g));
                    if(!map.Contains(pos)) continue;
                    if(clear) { ++reject[3]; transparent.Add(pos); }
                    else if(colors[a].a!=0 && colors[b].a!=0 && colors[c].a!=0) drawn[pos]=r.GetInstanceID();
                    else { ++reject[3]; ambiguous.Add(pos); }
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
            // This is CPU mesh/vertex-alpha evidence, including on NullDevice; never desktop pixels.
            var reject=new int[8];
            var layers=new int[32,4];
            var drawn=DrawnCells(m,map,camera,planes,transparent,reject,layers);
            var layerRows=new List<string>();
            for(int l=0;l<32;l++) if(layers[l,0]>0) layerRows.Add("{\"layer\":"+l+",\"total\":"+layers[l,0]+
                ",\"enabled\":"+layers[l,1]+",\"active\":"+layers[l,2]+",\"activeEnabled\":"+layers[l,3]+"}");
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
                ",\"rendererLayers\":["+String.Join(",",layerRows.ToArray())+"],\"sourceDefinition\":"+Yes(HoldsDefinition(sourceGun,synergy,definition))+
                ",\"meshReject\":{\"rendererUnavailable\":"+reject[0]+",\"cameraOrFrustum\":"+reject[1]+",\"meshAbsentOrUnreadable\":"+reject[2]+",\"alphaNotQualified\":"+reject[3]+",\"cameraLayer\":"+reject[4]+",\"missingMaterial\":"+reject[5]+",\"nonTriangles\":"+reject[6]+",\"degenerate\":"+reject[7]+"}"+
                ",\"transparentCells\":["+String.Join(",",clearKeys.ToArray())+"],\"cells\":["+String.Join(",",keys.ToArray())+"],\"drawableChunks\":"+chunks.Count+"}");
        }
        var candidates=new List<string>();
        foreach(var c in UnityEngine.Camera.allCameras)
            if(c!=null && candidates.Count<16) candidates.Add("{\"id\":"+c.GetInstanceID()+",\"name\":"+Quote(c.name)+
                ",\"mask\":"+c.cullingMask+",\"main\":"+Yes(c==camera)+"}");
        var markers=new List<string>();
        foreach(var kv in holdFirst) markers.Add(Quote(kv.Key)+":"+kv.Value);
        return ",\"observed\":"+Yes(groundCase==tag && groundInstalled)+",\"cameraPresent\":"+Yes(camera!=null)
            +",\"mainCameraMask\":"+(camera==null?"null":camera.cullingMask.ToString())+",\"cameraCandidates\":["+String.Join(",",candidates.ToArray())+"]"
            +",\"meshEvidence\":\"cpuGeometry\",\"desktopPixelsObserved\":false"
            +",\"graphicsDevice\":"+Quote(UnityEngine.SystemInfo.graphicsDeviceType.ToString())+",\"defs\":["+String.Join(",",defs.ToArray())
            +"],\"first\":{"+String.Join(",",markers.ToArray())+"},\"sentGoopBytes\":"+holdSentBytes+",\"admittedGoopBytes\":"+holdRecvBytes;
    }

    // Exact native footprint at the observed cut. No forced transformation or baseline.
    static string GroundPhaseRows()
    {
        var rows=new List<string>();
        foreach(var m in StaticReferenceManager.AllGoops)
        {
            if(m==null) continue;
            foreach(DictionaryEntry e in (IDictionary)GroundRead(m,"m_goopedCells"))
            {
                if(m.goopDefinition==null || e.Value==null) return "null";
                var pos=(IntVector2)e.Key;
                rows.Add("["+Quote(m.goopDefinition.name)+","+pos.x+","+pos.y+","+Yes((bool)GroundRead(e.Value,"IsOnFire"))
                    +","+Yes((bool)GroundRead(e.Value,"IsElectrified"))+","+Yes((bool)GroundRead(e.Value,"IsFrozen"))+"]");
            }
        }
        rows.Sort(StringComparer.Ordinal);
        return "["+String.Join(",",rows.ToArray())+"]";
    }

    static void GroundSample(string tag,string phase)
    {
        if (phase == "base")
        {
            groundCase = tag;
            holdFirst.Clear(); holdSentBytes=holdRecvBytes=0; holdRegistry=null; holdGoopState=null; holdTransform=null; holdQueuedOp=0; trialGround=null;
            holdElectricManager=null; holdElectricDefinition=-1;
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
