using System;
using System.Collections;
using System.Linq;
using EtgMultiplayer;

public sealed partial class EtgLabDriver
{
    IEnumerator goopRun;

    partial void RunGunGoop(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (goopRun == null) goopRun = GoopRounds(mod, player);
        CheckSyn(Floor() == 1 && player != null && player.CurrentRoom != null
            && (bool)Member(mod, "sessionStarted") && (bool)Member(mod, "IsClient") == (role == "client"), "lost goop session");
        if (!goopRun.MoveNext()) Done();
    }

    ulong goopCut;
    string goopRecoveryCase;
    static readonly string[] GoopParticles = { "m_fireSystem", "m_fireIntroSystem", "m_fireOutroSystem", "m_elecSystem" };

    // Outside the measured window only. The native adapter removes neighbours, global ownership,
    // burn clocks and dirty meshes on BOTH ends, without publishing thousands of new clear ops.
    static bool GoopDry(EtgMultiplayerPlugin mod, object state, PlayerController p)
    {
        if ((int)Member(Member(state, "goopFloodPool"), "active") != 0
            || (byte)Member(mod, "clientGoopBaselinePhase") != 0) return false;
        bool dry = true;
        var burns = (IDictionary)Member(state, "goopCellBurns");
        var remove = typeof(EtgMultiplayerPlugin).GetMethod("GoopNativeRemoveCell", Instance);
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null) continue;
            var cells = (IDictionary)Member(m, "m_goopedCells");
            if (cells.Count != 0)
            {
                dry = false;
                foreach (var key in cells.Keys.Cast<IntVector2>().ToArray())
                    CheckSyn((bool)remove.Invoke(mod, new object[] { m, key }), "native goop cleanup failed");
            }
            // Decay can leave oil clocks after the cell is gone. Only call the manager reset
            // once empty: its bulk removal alone does not pass the client write gate.
            if (burns.Count != 0)
            {
                dry = false;
                typeof(EtgMultiplayerPlugin).GetMethod("ClearGoopNativeCells", Instance).Invoke(mod, new object[] { m });
            }
            // The lab references UnityEngine.CoreModule, not ParticleSystemModule.
            foreach (string field in GoopParticles)
            {
                var fx = (UnityEngine.Object)Member(m, field);
                if (fx == null || (int)Member(fx, "particleCount") == 0) continue;
                dry = false;
                fx.GetType().GetMethod("Clear", Type.EmptyTypes).Invoke(fx, null);
            }
            if ((bool)Member(m, "m_isPlayingFireAudio")) dry = false;
        }
        if (p.IsOnFire || p.CurrentFireMeterValue > 0)
        {
            p.IsOnFire = false;
            p.CurrentFireMeterValue = 0;
            dry = false;
        }
        return dry && burns.Count == 0 && DeadlyDeadlyGoopManager.allGoopPositionMap.Count == 0;
    }

    // Observe the same native flags as GroundSample. Never run dry cleanup during propagation.
    static int GoopConverted(string field)
    {
        int count = 0;
        foreach (var m in StaticReferenceManager.AllGoops)
        {
            if (m == null) continue;
            foreach (object cell in ((IDictionary)Member(m, "m_goopedCells")).Values)
                if ((bool)Member(cell, field)) ++count;
        }
        return count;
    }

    string GoopPhaseScope(EtgMultiplayerPlugin mod,PlayerController p)
    {
        return "\"session\":"+Quote(Member(mod,"wireSessionId").ToString())+",\"epoch\":"+Member(mod,"sessionEpoch")
            +",\"floor\":"+Floor()+",\"roomKey\":"+Quote(SSRoomKey(p.CurrentRoom))+",\"clientSlot\":"+clientLabSlot
            +",\"pairBinding\":"+GoopPairBinding(mod);
    }

    static bool GoopDecayDrained(object state,object capture)
    {
        return ((ICollection)Member(state,"pendingGoopOps")).Count==0
            && ((ICollection)Member(state,"goopUnresolvedOpIds")).Count==0
            && (int)Member(Member(state,"goopFloodPool"),"active")==0 && !(bool)Member(capture,"SnapshotRequired");
    }

    string DrainWindow(EtgMultiplayerPlugin mod,bool next)
    {
        if(role!="client") return "";
        var w=(long[])ArenaCall(mod,"GoopDrainWindow",next);
        return ",\"replayDrain\":{\"arrived\":"+w[0]+",\"applied\":"+w[1]+",\"dropped\":"+w[2]+
            ",\"oldestAgeMs\":"+w[3]+",\"maxOpMs\":"+(w[4]/1000.0).ToString("0.###",Invariant)+",\"yieldCount\":"+w[5]+"}";
    }

    void GoopTimeout(EtgMultiplayerPlugin mod,object state,object capture,string tag,string field,int round,double since,string stage)
    {
        string detail="{\"barrier\":"+Quote(tag)+",\"round\":"+round+",\"cells\":"+(field==null?0:GoopConverted(field))+
            ",\"cut\":"+HoldAppliedCut(mod,state)+",\"quietMs\":"+(int)((SynNow-since)*1000)+",\"serial\":"+PickupProbe("GroundActivity")+
            ",\"pending\":"+((ICollection)Member(state,"pendingGoopOps")).Count+
            ",\"unresolved\":"+((ICollection)Member(state,"goopUnresolvedOpIds")).Count+
            ",\"flood\":"+Member(Member(state,"goopFloodPool"),"active")+
            ",\"snapshot\":"+SynBool((bool)Member(capture,"SnapshotRequired"))+DrainWindow(mod,false)+"}";
        EmitEvent("goop_timeout",detail);
        throw new TimeoutException(tag+": goop did not settle ("+stage+") "+detail);
    }

    // Stopwatch timestamps share a monotonic origin between the two local Windows processes.
    static double GoopClock { get { return (double)System.Diagnostics.Stopwatch.GetTimestamp()/System.Diagnostics.Stopwatch.Frequency; } }

    sealed class GoopWindow
    {
        internal double Original, Cap;
        internal string Vote, Other;
        internal bool Voted, Granted;
    }

    bool GoopWindowOpen(GoopWindow w,bool growing,EtgMultiplayerPlugin mod,object state,object capture,
        string tag,string field,int round,double since,string stage)
    {
        if(w==null) {
            if(SynNow>=sweepDeadline) GoopTimeout(mod,state,capture,tag,field,round,since,stage);
            return true;
        }
        double now=GoopClock;
        if(now<w.Original) return true;
        if(now>=w.Cap) GoopTimeout(mod,state,capture,tag,field,round,since,stage);
        if(!w.Voted) {
            OwnFile(w.Vote+role+(growing?".yes":".no"),"1");
            w.Voted=true; w.Granted=growing;
        }
        if(!w.Granted) {
            if(PeerFile(w.Vote+w.Other+".yes")) w.Granted=true;
            else if(PeerFile(w.Vote+w.Other+".no")) GoopTimeout(mod,state,capture,tag,field,round,since,stage);
        }
        // A stable peer can await the other's decision but cannot accept a late cut/ready without a grant.
        return w.Granted;
    }

    IEnumerable GoopQuiet(EtgMultiplayerPlugin mod, PlayerController p, string tag, string field = null, double hardLimit=0)
    {
        object state = Member(mod, "goopState");
        object capture = Member(state, "Capture");
        var cut = typeof(EtgMultiplayerPlugin).GetMethod("GoopCut", Instance);
        if(field==null && goopRecoveryCase!=null)
        {
            // No cleanup on either end until both finish this bounded observational window.
            double until=SynNow+3.0;
            while(SynNow<until) yield return null;
            foreach(object tick in RegressionBarrier(goopRecoveryCase+".preDry")) yield return null;
            EmitEvent("goop_cleanup_start","{\"recoveryId\":"+Quote(goopRecoveryCase)+",\"frame\":"+UnityEngine.Time.frameCount+","+GoopPhaseScope(mod,p)+"}");
            PickupProbe("GroundRecovery",new object[]{null}); goopRecoveryCase=null;
        }
        GoopWindow window=null;
        if(field=="IsOnFire") {
            string otherRole=role=="host"?"client":"host";
            string name=tag+".fire-window.";
            double offset=GoopClock-SynNow;
            double original=offset+sweepDeadline, outer=offset+hardLimit;
            OwnFile(name+role,original.ToString("R",Invariant)+";"+outer.ToString("R",Invariant));
            string offer;
            while((offer=PickupRead(name+otherRole))==null) yield return null;
            string[] limits=offer.Split(';');
            original=Math.Min(original,double.Parse(limits[0],Invariant));
            outer=Math.Min(outer,double.Parse(limits[1],Invariant));
            window=new GoopWindow {Original=original, Cap=Math.Min(outer,original+1.5),
                Vote=name+"vote.", Other=otherRole};
            sweepDeadline=window.Cap-offset; // PickupRead's transport guard must allow the shared ballot.
        }
        for (int round = 0; ; ++round)
        {
            int serial = (int)PickupProbe("GroundActivity"), converted = 0;
            bool observeDecay = field=="IsElectrified" && Env("GOOP_HOLD")=="1";
            if(observeDecay) EmitEvent("goop_settle","{\"barrier\":"+Quote(tag)+",\"roundStart\":true,\"round\":"+round+"}");
            string positive=null, scope=null;
            ulong positiveCut=0;
            int positiveSerial=-1, positiveFrame=-1, positiveGeneration=-1;
            double lastGrowth=-100, previousGrowth=-100;
            double since = SynNow;
            double reportAt = since;
            float sim = BraveTime.ScaledTimeSinceStartup;
            while (true)
            {

                bool drained = role == "host"
                    ? ((ICollection)Member(state, "goopBatch")).Count == 0
                        && (ulong)Member(capture, "DeferredLiveFrom") == 0 && !(bool)Member(state, "goopReplayJobActive")
                    : ((ICollection)Member(state, "pendingGoopOps")).Count == 0
                        && ((ICollection)Member(state, "goopUnresolvedOpIds")).Count == 0
                        && !(bool)Member(capture, "SnapshotRequired");
                int now = (int)PickupProbe("GroundActivity");
                int count = field == null ? 0 : GoopConverted(field);
                if(window!=null && GoopClock<=window.Original && converted>0 && count>converted)
                { previousGrowth=lastGrowth; lastGrowth=SynNow; }
                bool growing=window!=null && !window.Voted && SynNow-lastGrowth<.65 && SynNow-previousGrowth<1.25 &&
                    drained && GoopDecayDrained(state,capture) && (byte)Member(mod,"clientGoopBaselinePhase")==0;
                // Still sample instability while waiting for a peer vote: waiting is not quiet evidence.
                bool windowOpen=GoopWindowOpen(window,growing,mod,state,capture,tag,field,round,since,"stability");
                bool allowZero=false;
                if(observeDecay && (!drained || !GoopDecayDrained(state,capture) || (byte)Member(mod,"clientGoopBaselinePhase")!=0)) positive=null;
                else if(observeDecay && drained)
                {
                    ulong observed=HoldAppliedCut(mod,state);
                    string id=GoopPhaseScope(mod,p);
                    if(positive!=null && (positiveCut!=observed || scope!=id || positiveSerial!=now || positiveGeneration!=(int)PickupProbe("GroundInstallGeneration"))) positive=null;
                    if(count>0 && observed!=0 && positive==null)
                    {
                        PickupProbe("FlushGroundOps"); // The independent observation must follow the journal/replay evidence.
                        positive=(string)PickupProbe("GroundPhaseRows");
                        positiveCut=observed; scope=id; positiveSerial=now;
                        positiveFrame=UnityEngine.Time.frameCount; positiveGeneration=(int)PickupProbe("GroundInstallGeneration");
                        EmitEvent("goop_settle","{\"barrier\":"+Quote(tag)+",\"observation\":\"positive\",\"round\":"+round+",\"cut\":"+observed+",\"generation\":"+positiveGeneration+",\"phase\":0,\"cells\":"+count+","+scope+"}");
                    }
                    allowZero=count==0 && positive!=null;
                }
                bool stable = field == null ? GoopDry(mod, state, p)
                    : (count > 0 || allowZero) && count == converted && (int)Member(Member(state, "goopFloodPool"), "active") == 0
                        && (byte)Member(mod, "clientGoopBaselinePhase") == 0;
                if (field != null && SynNow >= reportAt)
                {
                    reportAt = SynNow + .25;
                    EmitEvent("goop_settle", "{\"barrier\":" + Quote(tag) + ",\"round\":" + round + ",\"cells\":" + count
                        + ",\"pending\":" + ((ICollection)Member(state, "pendingGoopOps")).Count
                        + ",\"unresolved\":" + ((ICollection)Member(state, "goopUnresolvedOpIds")).Count
                        + ",\"snapshot\":" + SynBool((bool)Member(capture, "SnapshotRequired"))
                        + ",\"phase\":" + Member(mod, "clientGoopBaselinePhase")
                        + ",\"flood\":" + Member(Member(state, "goopFloodPool"), "active")
                        + ",\"serial\":" + now + ",\"quietMs\":" + (int)((SynNow - since) * 1000)
                        + ",\"cut\":" + (role == "host" ? (ulong)Member(state, "nextGoopOpId") - 1UL : (uint)cut.Invoke(mod, null)) + "}");
                }
                if (!stable || !drained || now != serial)
                {
                    converted = count;
                    serial = now;
                    since = SynNow;
                    sim = BraveTime.ScaledTimeSinceStartup;
                }
                else if (windowOpen && SynNow - since >= .65 && BraveTime.ScaledTimeSinceStartup - sim >= .65f) break;
                yield return null;
            }
            // A quiet receive queue alone does not prove the final datagram has arrived.
            goopCut = role == "host" ? (ulong)Member(state, "nextGoopOpId") - 1UL : (uint)cut.Invoke(mod, null);
            string prefix = tag + (field == null ? ".dry." : ".settled.") + round + ".";
            OwnFile(prefix + role, goopCut.ToString(Invariant));
            string other = role == "host" ? "client" : "host";
            string peer;
            do {
                while(!GoopWindowOpen(window,false,mod,state,capture,tag,field,round,since,"peer cut")) yield return null;
                peer=PickupRead(prefix+other); if(peer==null) yield return null;
            } while(peer==null);
            if (peer != goopCut.ToString(Invariant)) continue;
            // Both must retry the round if either side saw a straggler while waiting.
            bool quiet = (!observeDecay || GoopDecayDrained(state,capture)) && serial == (int)PickupProbe("GroundActivity")
                && (field == null ? GoopDry(mod, state, p) : converted == GoopConverted(field));
            OwnFile(prefix + "ready." + role, SynBool(quiet));
            do {
                while(!GoopWindowOpen(window,false,mod,state,capture,tag,field,round,since,"peer quiet")) yield return null;
                peer=PickupRead(prefix+"ready."+other); if(peer==null) yield return null;
            } while(peer==null);
            if (quiet && peer == "true")
            {
                if (field != null)
                    CheckSyn((!observeDecay || GoopDecayDrained(state,capture)) && serial == (int)PickupProbe("GroundActivity") && converted == GoopConverted(field),
                        tag + ": ground changed during settled handshake");
                if(observeDecay && converted==0)
                {
                    CheckSyn(positive!=null && goopCut==positiveCut && positiveCut==HoldAppliedCut(mod,state)
                        && scope==GoopPhaseScope(mod,p) && positiveSerial==serial && (byte)Member(mod,"clientGoopBaselinePhase")==0 && (int)PickupProbe("GroundInstallGeneration")==positiveGeneration && UnityEngine.Time.frameCount>positiveFrame,tag+": decay identity/cut changed");
                    EmitEvent("goop_settle","{\"barrier\":"+Quote(tag)+",\"observation\":\"expired\",\"round\":"+round+",\"cut\":"+goopCut+",\"generation\":"+positiveGeneration+",\"phase\":0,\"cells\":0,"+scope+"}");
                    EmitEvent("goop_decay","{\"caseId\":"+Quote(tag)+",\"round\":"+round+",\"cut\":"+positiveCut
                        +",\"positiveFrame\":"+positiveFrame+",\"expiredFrame\":"+UnityEngine.Time.frameCount+",\"generation\":"+positiveGeneration+","+scope+",\"positive\":"+positive+",\"expired\":"+(string)PickupProbe("GroundPhaseRows")+"}");
                }
                yield break;
            }
        }
    }

    IEnumerator GoopRounds(EtgMultiplayerPlugin mod, PlayerController p)
    {
        foreach (object tick in ReadClientSlot(mod)) yield return null;
        InstallSweepGuard();
        if (Env("GOOP_HOLD") == "1")
        {
            float beforeArmor = p.healthHaver.Armor;
            p.healthHaver.Armor += 20f;
            EmitEvent("hold_setup", "{\"armorBefore\":" + beforeArmor + ",\"armorAfter\":" + p.healthHaver.Armor + "}");
        }
        foreach (int test in new int[] {384, 132, 333, 608, 196})
        foreach (string actor in new string[] {"host","client"})
        {
            bool sustained = test != 196 && Env("GOOP_HOLD") == "1";
            sweepDeadline = SynNow + 30;
            bool local = actor == role;
            int id = test == 132 ? 384 : test;
            string tag = "goop_" + test + "_" + actor;
            string head = "{\"caseId\":" + Quote(tag) + ",\"gun\":" + id + ",\"actor\":" + Quote(actor)
                + ",\"slot\":" + (actor == "host" ? 0 : clientLabSlot) + ",\"roomKey\":" + Quote(SSRoomKey(p.CurrentRoom));
            var inv = p.inventory;
            var original = p.CurrentGun;
            var before = inv.AllGuns.ToArray();
            Gun gun = null, partner = null;
            if (local)
            {
                CheckSyn(!p.HasPickupID(id) && !p.HasPickupID(196) && original != null &&
                    (inv.maxGuns <= 0 || inv.GunCountModified + (test == 132 ? 2 : 1) <= inv.maxGuns), "inventory prerequisite");
                gun = inv.AddGunToInventory((Gun)PickupObjectDatabase.GetById(id), true);
                if (test == 132) partner = inv.AddGunToInventory((Gun)PickupObjectDatabase.GetById(196), false);
                p.stats.RecalculateStats(p,false,false);
            }
            foreach (object tick in GoopQuiet(mod, p, tag)) yield return null;
            head += ",\"cut\":" + goopCut.ToString(Invariant);
            if (sustained) head += ",\"holdSchema\":2";
            if (sustained || test == 333) head += ",\"clientSlot\":" + clientLabSlot
                + ",\"floor\":" + Floor() + ",\"epoch\":" + Member(mod,"sessionEpoch")
                + ",\"session\":" + Quote(Member(mod,"wireSessionId").ToString()) + ",\"pairBinding\":" + GoopPairBinding(mod);
            double due;
            bool valid = !local || (gun != null && gun == p.CurrentGun && !before.Contains(gun)
                && (int)EffectiveMethod.Invoke(mod,new object[]{gun}) == id
                && p.ActiveExtraSynergies.Contains(132) == (test == 132));
            EmitEvent("goop_begin",head + ",\"valid\":" + SynBool(valid) + "}");
            if(role=="client") DrainWindow(mod,true); // reset at the exact start of this case
            PickupProbe("GroundSample",tag,"base");
            if (sustained) PickupProbe("GroundHoldArm",Member(mod,"goopState"),test==132 ? "ignite" : test==608 ? "electric" : "creation");
            if (sustained) EmitEvent("hold_open","{\"holdId\":"+Quote(tag)+"}");
            foreach (object tick in RegressionBarrier(tag+".ready")) yield return null;
            if (local && valid)
            {
                sweepHoldGun = gun;
                int shotCount = 0;
                Action<Projectile> shot = delegate(Projectile projectile) {
                    if (projectile != null && ReferenceEquals(p.CurrentGun, gun)
                        && ReferenceEquals(gun.CurrentOwner, p)) ++shotCount;
                };
                if (sustained) gun.PostProcessProjectile += shot;
                try
                {
                    Gun.AttackResult ar = gun.Attack();
                    double pressed = SynNow;
                    due = pressed + (sustained ? 6 : .65);
                    int sample = 1;
                    while (SynNow < due)
                    {
                        gun.ContinueAttack();
                        if (sustained && sample <= 11 && SynNow >= pressed + .5 * sample)
                        {
                            HoldSample(mod, p, tag, actor, sample, gun, test == 132, shotCount);
                            OwnFile(tag + ".sample." + sample, tag);
                            ++sample;
                        }
                        yield return null;
                    }
                    if (sustained)
                    {
                        int acknowledged = 0;
                        for (int index = 1; index <= 11; ++index)
                            if (PickupRead(tag + ".seen." + index) == tag) ++acknowledged;
                        EmitEvent("hold_release", "{\"holdId\":" + Quote(tag) + ",\"seen\":" + acknowledged
                            + ",\"heldMs\":" + (int)((SynNow - pressed) * 1000) + "}");
                    }
                    gun.CeaseAttack(true);
                    EmitEvent("goop_fire",head + ",\"fired\":" + SynBool(ar == Gun.AttackResult.Success) + "}");
                }
                finally
                {
                    if (sustained) gun.PostProcessProjectile -= shot;
                    sweepHoldGun = null;
                }
            }
            else if (sustained && !local)
            {
                for (int index = 1; index <= 11; ++index)
                {
                    while (PickupRead(tag + ".sample." + index) == null) yield return null;
                    HoldSample(mod, p, tag, actor, index, PickupObjectDatabase.GetById(id) as Gun, test == 132, -1);
                    OwnFile(tag + ".seen." + index, tag);
                }
            }
            foreach (object tick in RegressionBarrier(tag+".stop")) yield return null;
            due = SynNow + .60;
            while (SynNow < due) yield return null;
            PickupProbe("GroundSample",tag,"laid");
            foreach (object tick in RegressionBarrier(tag+".laid")) yield return null;
            if (test == 196 && local && valid)
            {
                // #196 is clipless. Follow PlayerController's key path even on a rejected reload.
                bool unlit = (bool)PickupProbe("GroundUnlit");
                bool full = gun.ClipShotsRemaining == gun.CurrentAmmo;
                bool reload = unlit && p.CurrentGun == gun && gun.Reload();
                bool dispatch = unlit && p.CurrentGun == gun && gun.OnReloadPressed != null;
                if (dispatch) gun.OnReloadPressed(p, gun, true);
                EmitEvent("goop_key",head + ",\"unlit\":" + SynBool(unlit) + ",\"full\":" + SynBool(full) + ",\"reload\":" + SynBool(reload)
                    + ",\"pressed\":" + SynBool(dispatch) + "}");
            }
            foreach (object tick in RegressionBarrier(tag+".press")) yield return null;
            if (test == 196 || test == 608)
            {
                // Bound both the quiet interval and the matched operation-cut handshake.
                double deadline = sweepDeadline;
                sweepDeadline = Math.Min(deadline, SynNow + 5);
                string field = test == 196 ? "IsOnFire" : "IsElectrified";
                foreach (object tick in GoopQuiet(mod, p, tag, field,deadline)) yield return null;
                sweepDeadline = deadline;
            }
            else
            {
                float until = BraveTime.ScaledTimeSinceStartup + .85f;
                while (BraveTime.ScaledTimeSinceStartup < until) yield return null;
            }
            PickupProbe("GroundSample",tag,"after");
            if(role=="client") EmitEvent("goop_drain","{\"window\":"+Quote(tag)+DrainWindow(mod,false)+"}");
            if(sustained) { goopRecoveryCase=tag; PickupProbe("GroundRecovery",tag); }
            if (partner != null && !before.Contains(partner)) inv.DestroyGun(partner);
            if (gun != null && !before.Contains(gun)) inv.DestroyGun(gun);
            if (original != null && inv.AllGuns.Contains(original) && p.CurrentGun != original)
                inv.ChangeGun(inv.AllGuns.IndexOf(original) - inv.AllGuns.IndexOf(p.CurrentGun));
            p.stats.RecalculateStats(p,false,false);
            EmitEvent("goop_end",head + ",\"cleaned\":" + SynBool(inv.AllGuns.SequenceEqual(before)) + "}");
            foreach (object tick in RegressionBarrier(tag+".end")) yield return null;
        }
        foreach (object tick in GoopQuiet(mod, p, "goop_final")) yield return null;
    }

    uint GoopPairBinding(EtgMultiplayerPlugin mod)
    {
        if (role=="client") return (uint)Member(mod,"localOriginBinding");
        object peer=ArenaCall(mod,"FindPeerBySlot",(int)clientLabSlot);
        return peer==null ? 0u : (uint)Member(peer,"originBinding");
    }

    // Sample the actual journal head, not the dry barrier or an allocated but unappended ID.
    // GoopCut on the receiver excludes unresolved holes and a still-uninstalled snapshot.
    ulong HoldAppliedCut(EtgMultiplayerPlugin mod, object state)
    {
        if (role == "client") return (uint)typeof(EtgMultiplayerPlugin).GetMethod("GoopCut", Instance).Invoke(mod, null);
        var journal = (IList)Member(state, "goopJournal");
        return journal.Count == 0 ? 0UL : (ulong)Member(journal[journal.Count - 1], "opId");
    }

    void HoldSample(EtgMultiplayerPlugin mod, PlayerController p, string tag, string actor, int index, Gun sourceGun, bool synergyWindow, int shotCount)
    {
        if ((index == 3 || index == 9) && PeerFile("capture.test")) StartCoroutine(CaptureView(tag + "_" + index));
        object state = Member(mod, "goopState");
        object capture = Member(state, "Capture");
        int water = 0, electric = 0;
        uint pairBinding = GoopPairBinding(mod);
        var pending = (ICollection)Member(state,"pendingGoopOps");
        float age = 0;
        foreach (object next in pending) { age = BraveTime.ScaledTimeSinceStartup - (float)Member(next,"admittedAt"); break; }
        // Unity's ClipShotsRemaining getter can clamp by writing to numberShotsFired.
        // Read the same counters directly; sampling must never change the gun being observed.
        bool local = actor == role;
        bool sameGun = local && sourceGun != null && ReferenceEquals(sourceGun, p.CurrentGun);
        bool isFiring = local && sourceGun != null && sourceGun.IsFiring;
        int clip = -1; string cooldown = "null";
        if (local && sourceGun != null && sourceGun.DefaultModule != null && sourceGun.RuntimeModuleData != null)
        {
            ModuleShootData data;
            if (sourceGun.RuntimeModuleData.TryGetValue(sourceGun.DefaultModule, out data) && data != null)
            {
                int capacity = sourceGun.DefaultModule.GetModNumberOfShotsInClip(sourceGun.CurrentOwner);
                clip = capacity > 0 ? Math.Min(sourceGun.ammo, capacity - data.numberShotsFired) : sourceGun.ammo;
                cooldown = SynBool(data.onCooldown);
            }
        }
        ulong appliedCut = HoldAppliedCut(mod, state);
        string observation = (string)PickupProbe("GroundHoldObservation",tag,sourceGun,synergyWindow,Member(state,"goopDefinitions"));
        int backlog = ((ICollection)Member(state,"goopBatch")).Count - (int)Member(capture,"BatchSent");
        foreach (var manager in StaticReferenceManager.AllGoops)
        {
            if (manager == null || manager.goopDefinition == null
                || manager.goopDefinition.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) < 0) continue;
            var cells = (IDictionary)Member(manager, "m_goopedCells");
            water += cells.Count;
            foreach (object cell in cells.Values) if ((bool)Member(cell, "IsElectrified")) ++electric;
        }
        EmitEvent("hold_ground", "{\"holdId\":" + Quote(tag) + ",\"sample\":" + index + ",\"firing\":" + SynBool(sameGun && isFiring)
            + ",\"appliedCut\":" + appliedCut + ",\"gunMatches\":" + (local ? SynBool(sameGun) : "null")
            + ",\"sourceGunId\":" + (sourceGun == null ? -1 : sourceGun.PickupObjectId)
            + ",\"currentGunId\":" + (!local || p.CurrentGun == null ? -1 : p.CurrentGun.PickupObjectId)
            + ",\"isFiring\":" + (local ? SynBool(isFiring) : "null") + ",\"shotCount\":" + shotCount
            + ",\"ammo\":" + (!local || sourceGun == null ? -1 : sourceGun.CurrentAmmo)
            + ",\"clip\":" + clip + ",\"onCooldown\":" + cooldown
            + ",\"session\":" + Quote(Member(mod,"wireSessionId").ToString()) + ",\"epoch\":" + Member(mod,"sessionEpoch")
            + ",\"floor\":" + Floor() + ",\"room\":" + Quote(SSRoomKey(p.CurrentRoom)) + ",\"cut\":" + goopCut
            + ",\"actor\":" + Quote(actor) + ",\"slot\":" + (actor == "host" ? 0 : clientLabSlot)
            + ",\"pairBinding\":" + pairBinding + ",\"synergy132\":" + SynBool(p.ActiveExtraSynergies.Contains(132))
            + ",\"pendingOldestMs\":" + (int)(age*1000f) + ",\"unsent\":" + backlog + DrainWindow(mod,true)
            + ",\"definitionMisses\":" + Member(state,"goopDefinitionResolveMisses") + observation
            + ",\"water\":" + water + ",\"electric\":" + electric + ",\"ops\":" + PickupProbe("GroundActivity")
            + ",\"batch\":" + ((ICollection)Member(state, "goopBatch")).Count
            + ",\"pending\":" + ((ICollection)Member(state, "pendingGoopOps")).Count
            + ",\"snapshot\":" + SynBool((bool)Member(capture, "SnapshotRequired"))
            + ",\"phase\":" + Member(mod, "clientGoopBaselinePhase") + "}");
    }
}
