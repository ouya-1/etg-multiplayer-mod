using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks,failures;
        private static void Check(bool value,string name)
        { checks++;if(!value) { failures++;Console.WriteLine("FAIL "+name); } }
        private static AIActor Actor(float health)
        {
            AIActor actor=new AIActor { HasOverrideDodgeRollDeath=true,OverrideDodgeRollDeath="squish" };
            actor.healthHaver=new HealthHaver { gameActor=actor,currentHealth=health };
            actor.specRigidbody.aiActor=actor;
            actor.knockbackDoer=new KnockbackDoer { actor=actor };
            actor.spriteAnimator.clips.Add("squish",new tk2dSpriteAnimationClip { name="squish" });
            actor.spriteAnimator.clips.Add("death",new tk2dSpriteAnimationClip { name="death" });
            return actor;
        }
        private static EtgMultiplayerPlugin Client(AIActor actor,out PlayerController player)
        {
            player=new PlayerController();player.healthHaver=new HealthHaver { gameActor=player };
            GameManager.Instance=new GameManager { PrimaryPlayer=player };
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin { IsClient=true };
            plugin.enemyStates.Add(7,new EnemyState { actor=actor,floor=2 });Instance=plugin;
            return plugin;
        }
        private static EtgMultiplayerPlugin Host(AIActor actor)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin { hosting=true,hostHitBudget=8 };
            plugin.enemyStates.Add(7,new EnemyState { actor=actor,floor=2 });return plugin;
        }
        private static void DamageCase(bool lethal,bool deferred)
        {
            AIActor replica=Actor(lethal?2:100),authority=Actor(lethal?2:100);
            PlayerController player;
            EtgMultiplayerPlugin client=Client(replica,out player),host=Host(authority);
            int events=0;PlayerController eventOwner=null;
            player.OnRolledIntoEnemy+=(owner,enemy)=>{ events++;eventOwner=owner; };
            player.Contact(replica);player.Contact(replica);
            Check(client.sent.Count==1,"native roll list deduplicates preCollision/postfix and repeat contacts");
            Check(events==1 && eventOwner==player,"native OnRolledIntoEnemy fires once on owning client");
            if(client.sent.Count==0) return;
            byte[] packet=client.sent[0];
            Check(packet.Length==32 && packet[6]==EnemyHitNativePlayerRoll,"roll source survives ordinary hit packet");
            Check(replica.healthHaver.calls==0,"replica does not apply health damage");
            Instance=host;host.hostHitBudget=deferred?0:8;Peer peer=new Peer();
            host.HandleEnemyHit(packet,new PeerHandle(),peer);
            if(deferred) { Check(authority.healthHaver.calls==0,"deferred roll waits for host drain");host.DrainDeferredHostHits(1); }
            host.HandleEnemyHit(packet,new PeerHandle(),peer);
            Check(authority.healthHaver.calls==1,"host retry applies damage once");
            Check(authority.healthHaver.lastSource=="DODGEROLL" && lastObservedSlot==1,"host roll source and participant attribution");
            Check(authority.healthHaver.overrideDeathAnimation=="","host restores temporary death override");
            Check(events==1,"host does not invoke local owner roll effects for remote hit");
            if(lethal) {
                Check(authority.healthHaver.IsDead && authority.healthHaver.lastDeathOverride=="squish","slime uses native roll override while taking fatal damage");
                byte flags=CaptureRollDeathFlag(authority,EnemyDeathProfiles.VariantNormal);
                Check(flags==128,"descriptor captures actual roll death clip after temporary override reset");
                byte[] deathPacket=host.BuildEnemyDeathPacket(new List<EnemyDeathDescriptor> {
                    new EnemyDeathDescriptor { id=7,flags=flags,corpsePolicy=EnemyDeathProfiles.CorpseNone }
                },0,1,23);
                Check(DeathStreamWire.IsDeathPacket(deathPacket)&&DeathStreamWire.ReadStreamSeq(deathPacket)==23,
                    "death stream shape accepts high descriptor flag without changing sequence");
                client.ParseDeathRecords(deathPacket);
                flags=client.pendingDeathDescriptors[7].flags;
                Check(flags==128,"actual death packet builder and parser preserve high flag");
                bool played,directional;string path;
                var clip=EnemyDeathProfiles.Resolve(replica,replica.healthHaver,replica.spriteAnimator,255,out played,out directional,out path,flags);
                Check(clip!=null&&clip.name==authority.healthHaver.lastDeathOverride&&played,"client resolves same authored slime roll death");
            }
            Instance=client;client.HandleEnemyHitAck(host.acks[0]);
            Check(client.pendingEnemyHits.Count==0,"roll ACK retires retry");
            player.NewRoll();player.Contact(replica);
            Check(client.sent.Count==2&&events==2,"next native roll can hit same actor again");
        }
        private static void Boundaries()
        {
            foreach(string mode in new[]{"standing","blink","ghost","fall","dead","down","checkpoint","settlement","untracked","table","death-frozen","freeze-mirror"}) {
                AIActor actor=Actor(mode=="freeze-mirror"?2:100);PlayerController player;
                EtgMultiplayerPlugin client=Client(actor,out player);
                if(mode=="standing")player.IsDodgeRolling=false;
                if(mode=="blink")player.DodgeRollIsBlink=true;
                if(mode=="ghost")player.IsGhost=true;
                if(mode=="fall")player.IsFalling=true;
                if(mode=="dead")player.healthHaver.IsDead=true;
                if(mode=="down")client.localDowned=true;
                if(mode=="checkpoint")client.CheckpointLocalBlocked=true;
                if(mode=="settlement")client.settlementPending=true;
                if(mode=="untracked")client.enemyStates.Clear();
                if(mode=="table")actor.tableClear=false;
                if(mode=="death-frozen")actor.frozenDeath=new FreezeOnDeath { IsDeathFrozen=true };
                if(mode=="freeze-mirror")actor.freezeTint=true;
                int events=0;player.OnRolledIntoEnemy+=(owner,enemy)=>events++;
                player.Contact(actor);
                Check(client.sent.Count==0&&events==0,"no unintended roll damage or buff: "+mode);
            }
            AIActor target=Actor(100);PlayerController local;
            EtgMultiplayerPlugin plugin=Client(target,out local);
            local.IsDodgeRolling=false;local.Update();
            Check(target.specRigidbody.ignoreMask==3,"standing retains player layer isolation");
            local.IsDodgeRolling=true;local.Update();
            Check(target.specRigidbody.ignoreMask==0,"roll start enables player contact");
            int writes=target.specRigidbody.maskWrites;local.Update();local.Update();
            Check(target.specRigidbody.maskWrites==writes,"steady roll does not traverse/rewrite collision masks");
            local.IsDodgeRolling=false;local.Update();
            Check(target.specRigidbody.ignoreMask==3,"roll end restores layer isolation");
            plugin.UpdateReplicaRollCollision(target.specRigidbody);
            Check(target.specRigidbody.ignoreMask==3,"new/refreshed replica initializes current mask");
        }
        private static void NativeBoundaries()
        {
            AIActor actor=Actor(2);PlayerController player;EtgMultiplayerPlugin plugin=Client(actor,out player);
            plugin.IsClient=false;plugin.hosting=true;int events=0;player.OnRolledIntoEnemy+=(owner,enemy)=>events++;
            player.Contact(actor);
            Check(actor.healthHaver.IsDead&&events==1&&lastObservedSlot==0,"host local native roll keeps damage and callback attribution");
            Check(CaptureRollDeathFlag(actor,0)==128,"host local roll also publishes squish descriptor");
            actor=Actor(100);plugin=Client(actor,out player);actor.IsFrozen=true;actor.freezeEffect=new GameActorFreezeEffect();
            player.Contact(actor);
            Check(plugin.sent.Count==0&&actor.knockbackDoer.calls==1,"actual frozen nonlethal contact keeps native knockback only");
            actor.healthHaver.currentHealth=40;player.Contact(actor);
            Check(plugin.sent.Count==1&&plugin.sent[0][6]==(EnemyHitNativePlayerFrozenRoll|1),"native frozen shatter keeps ignore-frames and distinct source");
            AIActor authority=Actor(40);EtgMultiplayerPlugin host=Host(authority);Instance=host;
            host.HandleEnemyHit(plugin.sent[0],new PeerHandle(),new Peer());
            Check(authority.healthHaver.IsDead&&authority.healthHaver.lastSource=="DODGEROLL OF AWESOME"&&authority.healthHaver.lastFrames,
                "real frozen path transports native damage category and source");
            actor=Actor(100);plugin=Client(actor,out player);actor.healthHaver.IsBoss=true;player.stats.rollMultiplier=4;
            player.Contact(actor);
            Check(plugin.sent.Count==1&&BitConverter.ToSingle(plugin.sent[0],16)==20,"roll uses roll stat without unrelated boss multiplier");
            if(plugin.sent.Count==0) return;
            authority=Actor(100);authority.healthHaver.vulnerable=false;host=Host(authority);Instance=host;
            host.HandleEnemyHit(plugin.sent[0],new PeerHandle(),new Peer());
            Check(authority.healthHaver.currentHealth==100,"authority native invulnerability remains effective");
            authority=Actor(2);authority.healthHaver.overrideDeathAnimation="other";Instance=Host(authority);
            ApplyRemoteEnemyDamage(authority.healthHaver,5,new Vector2(),"unused",CoreDamageTypes.None,DamageCategory.Normal,false,null,false,EnemyHitNativePlayerRoll);
            Check(authority.healthHaver.lastDeathOverride=="other"&&authority.healthHaver.overrideDeathAnimation=="other","existing authored death override retains priority");
            HealthHaver nonActor=new HealthHaver { gameActor=player };Instance=null;
            ApplyRemoteEnemyDamage(nonActor,1,new Vector2(),"ordinary",CoreDamageTypes.None,DamageCategory.Normal,false,null,false,0);
            Check(nonActor.calls==1,"ordinary damage does not dereference absent AIActor");
        }
        public static int Main()
        {
            new EtgMultiplayerPlugin().InstallCombatHooks(new Harmony("etgm.fixture.roll.1344"));
            foreach(bool lethal in new[]{false,true}) foreach(bool deferred in new[]{false,true})DamageCase(lethal,deferred);
            Boundaries();NativeBoundaries();
            Console.WriteLine("ROLL_DAMAGE checks="+checks+" failures="+failures+" nativeUnity=false");
            return failures==0?0:1;
        }
    }
}
