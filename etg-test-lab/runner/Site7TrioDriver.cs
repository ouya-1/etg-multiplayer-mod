using System;
using System.Collections;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    string TrioName { get { return scenario == "site7_trio" ? Env("TRIO_INSTANCE") : role; } }
    string TrioInstanceDir()
    {
        string n=TrioName; int gen;
        if ((role=="host" ? n!="Host" : n!="A" && n!="B") || !Int32.TryParse(Env("TRIO_GEN"),out gen) || gen<1 || gen>8)
            throw new InvalidOperationException("Invalid trio instance");
        return n+(gen==1?"-":"_gen")+gen;
    }
    bool TrioAll(string suffix) { return PeerFile("Host-"+suffix)&&(PeerFile("A-"+suffix)||(suffix=="done.ok"&&PeerFile("A-gen2-sealed")))&&(PeerFile("B-"+suffix)||(suffix=="done.ok"&&PeerFile("B-gen2-sealed"))); }
    int TrioRoster(EtgMultiplayerPlugin mod)
    {
        int slot=role=="host"?0:Convert.ToInt32(Member(mod,"mySlot"));
        if (slot<0 || slot>2 || (slot==0)!=(role=="host")) return 0;
        if (!PeerFile(TrioName+"-slot")) OwnFile(TrioName+"-slot",slot.ToString(Invariant));
        if (!TrioAll("slot")) return 0;
        int mask=0; foreach(string n in new[]{"Host","A","B"}) {
            int x; if(!Int32.TryParse(PickupRead(n+"-slot"),out x)||x<0||x>2||(mask&(1<<x))!=0) return 0;
            mask|=1<<x;
        } return mask;
    }
    int trioStep,traceIndex;
    double trioStart,trioReleased,trioNextPeer; bool trioSecond;
    Gun trioGun,trioBasic;
    string TrioFields(int slot) { return "{\"caseId\":"+Quote(Env("TRIO_CASE"))+",\"run\":"+Quote(Env("RUN_ID"))+",\"instance\":"+Quote(TrioName)+",\"generation\":"+Env("TRIO_GEN")+",\"pickupObjectId\":92,\"actorSlot\":"+slot; }

    // Read, never drain, the trace that the actual product populates. Save each
    // observed row before process exit; only the normal batch end proves completeness.
    void ObserveTrioRows(EtgMultiplayerPlugin mod,int src)
    {
        object t=Member(Member(mod,"authoredAudioTransportState"),"site7");
        var rows=(string[])Member(t,"rows"); if(rows==null)return;
        int used=Convert.ToInt32(Member(t,"used"));
        while(traceIndex<used) {
            string row=rows[traceIndex++];
            EmitEvent("trio_live_detail",TrioFields(src)+",\"detail\":"+Quote(row)+"}");
            if(TrioName=="B" && row.Contains(" stage=PostEvent ") && row.Contains(" kind=StartPlay ") && row.Contains(" slot="+src+" ") && !row.Contains(" playingId=0 ") && !PeerFile("B-played"))
                OwnFile("B-played",row);
        }
    }
    bool trioHadB,trioRejoined;object trioOldPeer;
    uint trioOldBinding;
    double trioJoinTime; bool trioRecoveryObserved;
    void TrioSealAndExit(string fields,string marker) {
        EmitEvent("case_end",fields+"}");FlushProbe();OwnFile(marker,"1");finished=true;quitSent=true;Application.Quit();
    }
    // A replacement uses real game handshake; never write mySlot or a receiver entry.
    void TrioReplacement(EtgMultiplayerPlugin mod,PlayerController p) {
        int src=Int32.Parse(PickupRead("A-slot"),Invariant);string f=TrioFields(src);
        if(trioStep==0){trioJoinTime=SynNow;EmitEvent("case_begin",f+"}");trioStep=1;}
        ObserveTrioRows(mod,src);
        int actual=Convert.ToInt32(Member(mod,"mySlot"));
        int old=Int32.Parse(PickupRead(TrioName+"-slot"),Invariant);
        if(!trioRejoined && actual==old && actual>0 && (bool)Member(mod,"sessionStarted") &&
            p!=null && p.inventory!=null && p.CurrentRoom!=null && !GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel) {
            trioRejoined=true;
            EmitEvent("trio_gen2_join",f+",\"actualSlot\":"+actual+",\"binding\":"+Member(mod,"localOriginBinding")+"}"); OwnFile(TrioName+"-gen2-joined","1");
            if(TrioName=="A"){trioGun=p.inventory.AddGunToInventory(PickupObjectDatabase.GetById(92) as Gun,true);if(trioGun!=null && trioGun==p.CurrentGun){trioGun.Attack();trioGun.CeaseAttack(false);}}
        }
        if(SynNow-trioJoinTime>=24){EmitEvent("trio_gen2_result",f+",\"joined\":"+(trioRejoined?"true":"false")+",\"actualSlot\":"+actual+"}");TrioSealAndExit(f,TrioName+"-gen2-sealed");}
    }
    void TrioFairSample(EtgMultiplayerPlugin mod,object peer,int dst,string fields) {
        var peers=(IDictionary)Member(mod,"authoredAudioPeers");
        object delivery=peers[Member(peer,"handle")];
        if(delivery==null || !object.ReferenceEquals(Member(delivery,"connection"),peer))return;
        var lanes=(Array)Member(mod,"projectileHostLanes");object lane=lanes.GetValue(dst);
        int projectile=0;
        if(lane!=null && object.ReferenceEquals(Member(lane,"peer"),peer))
            projectile=Convert.ToInt32(Member(lane,"count"))+Convert.ToInt32(Member(Member(lane,"ends"),"Count"));
        var sender=Member(delivery,"sender");
        EmitEvent("trio_service",fields+",\"binding\":"+Member(peer,"originBinding")+",\"target\":"+dst+",\"projectile\":"+projectile+",\"ordinary\":"+Member(Member(delivery,"ordinary"),"Count")+",\"queued\":"+Member(sender,"Count")+",\"stream\":"+Member(sender,"Stream")+",\"next\":"+Member(sender,"NextSequence")+"}");
    }
    void TrioTick(EtgMultiplayerPlugin mod, PlayerController p)
    {
        // Keep observing the host and allow clean sealing while a real loading transition is in progress.
        if(trioStep<2 && (p==null||p.inventory==null||p.CurrentRoom==null))return;
        int slot=Int32.Parse(PickupRead("A-slot"),Invariant);
        string fields=TrioFields(slot);
        string c=Env("TRIO_CASE");
        if(trioStep==0) {
            EmitEvent("case_begin",fields+"}");
            if (TrioName=="A") EmitEvent("trio_gen1_join",fields+",\"actualSlot\":"+Member(mod,"mySlot")+",\"binding\":"+Member(mod,"localOriginBinding")+"}");
            OwnFile(TrioName+"-armed", "1"); trioStep=1; return;
        }
        // A copied trace row's tMonoMs is its poll time, not its native call time.
        // Anchor the host recovery observation in the receiver's own frame clock.
        if(c=="grace" && TrioName=="B" && !trioRecoveryObserved && PeerFile("Host-B-recovered")) {
            string anchor=PickupRead("Host-B-recovered");
            if(String.IsNullOrEmpty(anchor) || !anchor.EndsWith("}")) throw new InvalidOperationException("Invalid trio recovery marker");
            uint localBinding=Convert.ToUInt32(Member(mod,"localOriginBinding"));
            int localSlot=Convert.ToInt32(Member(mod,"mySlot"));
            EmitEvent("trio_recovery_seen",anchor.Substring(0,anchor.Length-1)+",\"localOriginBinding\":"+localBinding+",\"localSlot\":"+localSlot+"}"); trioRecoveryObserved=true;
        }
        ObserveTrioRows(mod,slot);
        if(trioStep>=2 && PeerFile(TrioName+"-please-seal")){TrioSealAndExit(fields,TrioName+"-gen1-sealed");return;}
        if (TrioName=="Host" && SynNow>=trioNextPeer) {
            trioNextPeer=SynNow+(c=="fairness"?.04:.10);
            int dst=Int32.Parse(PickupRead("B-slot"),Invariant);
            var peers=(IDictionary)Member(mod,"peers"); bool seen=false;
            foreach(DictionaryEntry entry in peers) {
                object peer=entry.Value;
                if(Convert.ToInt32(Member(peer,"assignedSlot"))!=dst)continue;
                seen=true;trioHadB=true;
                uint binding=Convert.ToUInt32(Member(peer,"originBinding"));if(trioOldBinding==0 && binding!=0){trioOldBinding=binding;trioOldPeer=peer;}
                if(c=="fairness")TrioFairSample(mod,peer,dst,fields);
                float age=Convert.ToSingle(Member(peer,"lastRx"));
                float limit=Convert.ToSingle(mod.GetType().GetMethod("EffectivePeerTimeout",Instance).Invoke(mod,new object[]{peer}));
                string data=fields+",\"target\":"+dst+",\"age\":"+age.ToString("R",Invariant)+",\"limit\":"+limit.ToString("R",Invariant)+",\"binding\":"+Member(peer,"originBinding")+"}";
                EmitEvent("trio_peer",data);
                if(limit>=30 && age>=8 && age<30 && binding==trioOldBinding && !PeerFile("Host-B-grace-window")) OwnFile("Host-B-grace-window",data);
                if(c=="grace" && binding!=0 && binding==trioOldBinding && age<8 && PeerFile("Host-B-grace-window") && !PeerFile("Host-B-recovered"))
                    OwnFile("Host-B-recovered",data);
                if(limit==30 && PeerFile("B-played") && !PeerFile("Host-B-loading")) OwnFile("Host-B-loading",data);
            }
            if(!seen && trioHadB){
                bool held=(bool)mod.GetType().GetMethod("ParticipantSlotReserved",Instance).Invoke(mod,new object[]{dst});
                float oldAge=trioOldPeer==null?0:Convert.ToSingle(Member(trioOldPeer,"lastRx"));
                float oldLimit=trioOldPeer==null?0:Convert.ToSingle(mod.GetType().GetMethod("EffectivePeerTimeout",Instance).Invoke(mod,new object[]{trioOldPeer}));
                string retired=fields+",\"oldAge\":"+oldAge.ToString("R",Invariant)+",\"oldLimit\":"+oldLimit.ToString("R",Invariant)+",\"target\":"+dst+",\"oldBinding\":"+trioOldBinding+",\"held\":"+(held?"true":"false")+"}";
                EmitEvent("trio_peer_absent",retired);
                if(c=="timeout_rebind" && oldAge>=oldLimit && oldLimit>=8 && PeerFile("B-played") && !PeerFile("Host-B-retired"))OwnFile("Host-B-retired",retired);
            }
        }
        if(trioStep==1) {
            if(!TrioAll("armed"))return;
            if(TrioName=="A") {
                Gun prefab=PickupObjectDatabase.GetById(92) as Gun;
                if(prefab==null)throw new InvalidOperationException("Missing source fixture");
                trioGun=p.inventory.AddGunToInventory(prefab,true);
                if(trioGun==null||trioGun.CurrentOwner!=p||trioGun!=p.CurrentGun)throw new InvalidOperationException("Source fixture not equipped");
                trioGun.Attack();
            }
            trioStart=SynNow;trioStep=2;
        }
        if(trioStep==2) {
            if(trioGun!=null)trioGun.ContinueAttack();
            if(!PeerFile("B-played") && SynNow-trioStart<8)return;
            if(c=="grace" && !PeerFile("Host-B-grace-window") && SynNow-trioStart<15)return;
            if(c=="grace" && !PeerFile("Host-B-grace-window"))
                EmitEvent("trio_grace_blocked",fields+",\"reason\":\"NO_LEGAL_SAME_FLOOR_LOAD_WITH_LIVE_VOICE\"}");
            if(c=="timeout_rebind" && !PeerFile("Host-B-retired") && SynNow-trioStart<20)return;
            if(trioGun!=null)trioGun.CeaseAttack(false);
            trioReleased=SynNow;trioStep=3;
        }
        if(trioStep==3 && !trioSecond && SynNow-trioReleased>.6 && TrioName=="A" && (Env("TRIO_CASE")=="source_gen" || Env("TRIO_CASE")=="fairness")) {
            trioSecond=true;
            if(Env("TRIO_CASE")=="fairness" && p!=null && p.inventory!=null){
                Gun basic=p.inventory.AddGunToInventory(PickupObjectDatabase.GetById(38) as Gun,true);
                if(basic!=null && basic==p.CurrentGun) {trioBasic=basic;basic.Attack();}
            }else if(trioGun!=null && p!=null && p.CurrentGun==trioGun){trioGun.Attack();trioGun.CeaseAttack(false);OwnFile("A-second-fired","1");}
        }
        if(trioBasic!=null){if(SynNow-trioReleased<4)trioBasic.ContinueAttack();else {trioBasic.CeaseAttack(false);trioBasic=null;}}
        if(c=="fairness" && trioStep==3 && TrioName=="A" && SynNow-trioReleased>4 && !PeerFile("A-pressure-end"))OwnFile("A-pressure-end","1");
        if(c=="timeout_rebind" && TrioName=="A" && PeerFile("B-gen2-joined") && !trioSecond && trioGun!=null && p!=null && p.CurrentGun==trioGun){trioSecond=true;trioGun.Attack();trioGun.CeaseAttack(false);}
        if((c=="source_gen"||c=="timeout_rebind") && trioStep==3 && SynNow-trioReleased<65 && !PeerFile((c=="source_gen"?"A":"B")+"-gen2-sealed"))return;
        if(trioStep==3 && SynNow-trioReleased>(Env("TRIO_CASE")=="normal"?6:18)) {
            EmitEvent("case_end",fields+"}");OwnFile(TrioName+"-sealed","1");trioStep=4;
        }
        if(trioStep==4 && PeerFile("Host-sealed") && (PeerFile("A-sealed")||PeerFile("A-gen2-sealed")) && (PeerFile("B-sealed")||PeerFile("B-gen2-sealed")))Done();
    }
}
