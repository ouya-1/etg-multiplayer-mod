using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace UnityEngine { public static class Color { public static Color32 white { get { return new Color32(255,255,255,255); } } } }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }

namespace EtgMultiplayer
{
    // Allocation endpoints only. No renderer, native callback, projectile script, or network is run.
    internal static partial class CompatShotShell
    {
        internal static tk2dSprite CreateNeutral(string name) { return new tk2dSprite { Collection = new Collection(), spriteId = 0, name = name }; }
    }
    internal class ReplaySpriteMesh { internal void Apply(tk2dBaseSprite sprite, bool perp) { } }
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class Peer { public bool playerShotShell; }
        private bool ShadowPlayerGunsEnabled = true;
        private CompatPickupWireMap pickupWireMap;
        private readonly List<uint> casingCalls = new List<uint>();
        private void SpawnRemoteFireCasing(PlayerShot shot) { casingCalls.Add(shot.frame.id); }
        private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { }
        internal static bool ShadowShotRequiresAuthoritativeRelay(Projectile p) { return false; }
        private static void TickTeammateTrailZone(PlayerShot shot, Vector3 position) { }
        private void WatchProjectile(Projectile shot) { }
        private void LogBoth(string text) { }
        private SendResult TrySendTo(byte[] data, PeerHandle target)
        { sent.Add(new Transmission { data = (byte[])data.Clone(), target = target, result = SendResult.Sent }); return SendResult.Sent; }

        private static Gun zero, external;
        private static CompatPickupWireMap map;
        private static Projectile Prefab(string name)
        { return new Projectile { name = name, sprite = new tk2dBaseSprite { Collection = new Collection { name = name }, spriteId = 2 } }; }
        private static void SetUp()
        {
            Time.unscaledTime = 10; StaticReferenceManager.AllProjectiles.Clear();
            var db = PickupObjectDatabase.Instance.Objects; db.Clear(); db.AddRange(new PickupObject[905]);
            zero = new Gun { PickupObjectId = 0 }; db[0] = zero;
            external = new Gun { PickupObjectId = 904 }; db[904] = external;
            zero.DefaultModule.projectiles.Add(Prefab("stock"));
            external.DefaultModule.projectiles.Add(Prefab("normal"));
            var charged = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Charged };
            charged.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = Prefab("low") });
            charged.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = Prefab("high") });
            external.Volley = new ProjectileVolleyData(); external.Volley.projectiles.Add(external.DefaultModule); external.Volley.projectiles.Add(charged);
            var catalog = new CompatPickupCatalog(); catalog.Register("test:external", 904); // Named but NOT declared shadow-safe.
            map = CompatPickupWireMap.Build(db, catalog); map.BindShadowGuns(db, new Gun[] { zero }, catalog, new HashSet<int>());
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentGun = zero };
            zero.CurrentOwner = external.CurrentOwner = GameManager.Instance.PrimaryPlayer;
        }
        private static EtgMultiplayerPlugin Endpoint(int slot)
        {
            var p = slot == 0 ? Host() : Client(slot); p.pickupWireMap = map;
            foreach (Peer peer in p.peers.Values)
            {
                peer.playerShotShell = peer.assignedSlot != 3;
                // Input boundary: the Hello handler has admitted this peer. The target snapshot itself is product code.
                if (!p.IsClient) p.playerShotAcceptedRecipients[peer.assignedSlot-1] = p.CapturePlayerShotTarget(peer);
            }
            return p;
        }
        private Projectile MakeShot(string type, float x)
        {
            bool fired = type == "native" || type == "normal" || type == "high";
            Gun g = type == "normal" || type == "high" ? external : zero;
            var module = type == "high" ? g.Volley.projectiles[1] : g.DefaultModule;
            Projectile art = type == "high" ? module.chargeProjectiles[1].Projectile : module.projectiles[0];
            var shot = new Projectile { name = art.name + "(Clone)002", PossibleSourceGun = g, Owner = GameManager.Instance.PrimaryPlayer, beam = type == "beam" };
            shot.sprite.Collection = art.sprite.Collection; shot.sprite.spriteId = 2;
            shot.sprite.transform.position = new Vector3(x, 3, 4); shot.sprite.FlipX = true;
            shot.sprite.transform.eulerAngles = new Vector3(0, 0, 65); shot.sprite.scale = new Vector3(2, 3, 1);
            shot.sprite.HeightOffGround = 0.75f; shot.sprite.color = new Color32(2, 4, 6, 8);
            shot.specRigidbody.Velocity = new Vector2(7, -2);
            if (type == "neutral" || type == "body" || type == "pending")
            {
                shot.name = "item-orb"; shot.transform.position = new Vector3(x,7,-2);
                shot.transform.eulerAngles = new Vector3(0,0,123); shot.transform.lossyScale = new Vector3(3,2,1);
                shot.HasDefaultTint = true; shot.DefaultTintColor = new Color32(13,17,19,23);
                if (type == "neutral") shot.sprite = null;
                else shot.sprite.Collection = type == "pending" ? null : new Collection { name = "unlisted" };
            }
            if (fired) { Instance = this; g.LastProjectile = shot; RememberFiredShot(g, module); }
            return shot;
        }
        private Projectile Add(string type, float x) { var p = MakeShot(type,x); CaptureLocalPlayerShot(p); return p; }
        private void Tick() { Time.unscaledTime += 0.051f; TickPlayerShotProduction(0.051f); }
        private static byte[] Payload(byte[] wrapped)
        {
            WireEnvelope env; string error;
            Require(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out env, out error), "invalid envelope: " + error);
            byte opcode = wrapped[env.InnerOffset+4];
            if (ShotRecordLayout.IsPacked(wrapped, opcode))
            { Require(ShotRecordLayout.IsComplete(wrapped,opcode), "bad packed batch"); return ShotRecordLayout.Expand(wrapped,opcode); }
            return wrapped.Skip(env.InnerOffset).ToArray();
        }
        private byte[] Batch(int recipient, byte op = 0x77)
        {
            var matches = sent.Where(t => t.target.id == 100 + recipient && t.data[WireProtocol.EnvelopeSize+4] == op).ToArray();
            Require(matches.Length == 1, "expected one batch for slot " + recipient + ", got " + matches.Length);
            return Payload(matches[0].data);
        }
        private bool Receive(byte[] data)
        { currentEnvelopeBinding = BitConverter.ToUInt32(data,16); return HandlePlayerShots(data); }
        private void Relay(byte[] data)
        { currentEnvelopeBinding = BitConverter.ToUInt32(data,16); RelayPlayerShotPacket(data, new PeerHandle(101),data[4] == 0x78); }
        private PlayerShot Received(int slot, uint id) { return teammateShots[PlayerShotKey(slot,id)]; }
        private static int Row(byte[] packet, uint id)
        {
            for (int i=0;i<packet[6];i++) { int at=24+i*52; if (BitConverter.ToUInt32(packet,at)==id) return at; }
            throw new InvalidOperationException("missing row " + id);
        }
        private static bool Rgba(Color32 c, int r, int g, int b, int a) { return c.r==r && c.g==g && c.b==b && c.a==a; }
        private static void Neutral(string type)
        {
            var h=Endpoint(0); var shot=h.Add(type,11);
            Require(h.localPlayerShots.ContainsKey(shot),"missing neutral shell");
            if (type=="neutral") shot.transform.position.x=15; else shot.sprite.transform.position.x=15;
            h.Tick(); var packet=h.Batch(2); int at=Row(packet,1);
            Require(packet[at+8]==3 && BitConverter.ToUInt16(packet,at+4)==65535 && packet[at+6]==0 && packet[at+7]==0,"neutral identity");
            var client=Endpoint(2); Require(client.Receive(packet),"neutral receive"); var got=client.Received(0,1);
            Require(got.frame.kind==3 && got.frame.template==65535 && got.frame.position.x==15 && got.frame.velocity.x==7 && got.frame.velocity.y==-2,"neutral pose/velocity");
            if (type=="neutral") Require(got.frame.position.y==7 && got.frame.position.z==-2 && got.frame.angle==123 && got.frame.scale.x==3 && got.frame.scale.y==2 && got.frame.flags==1 && got.height==0 && Rgba(got.color,13,17,19,23),"root sample/tint");
            else Require(got.frame.flags==3 && got.frame.spriteId==2 && got.height==0.75f && Rgba(got.color,2,4,6,8),"unmatched sprite sample");
            client.TickTeammateShots(.01f);
            Require(client.casingCalls.Count==0 && got.visual!=null && got.visual.spriteId==0 && got.visual.renderer.enabled,"neutral draw endpoint or casing");
        }
        private static void Hint(bool charge)
        {
            var h=Endpoint(0); h.Add(charge ? "high" : "normal",13); h.Tick(); byte[] packet=h.Batch(2); int at=Row(packet,1);
            Require(packet[at+8]==3,"wire art kind"); Require(((packet[at+9]&32)!=0)==charge,"charge art lost");
            Require(BitConverter.ToUInt16(packet,at+4)==824 && packet[at+6]==(charge?1:0) && packet[at+7]==(charge?1:0),"wrong stable gun/module/variant");
            var c=Endpoint(2); Require(c.Receive(packet),"hint receive"); var got=c.Received(0,1); c.TickTeammateShots(.01f);
            var art=charge?external.Volley.projectiles[1].chargeProjectiles[1].Projectile:external.DefaultModule.projectiles[0];
            Require(got.frame.kind==(charge?2:1) && got.frame.flags==3 && got.visual.Collection==art.sprite.Collection && got.visual.spriteId==2 && c.casingCalls.Count==0,"decoded template/flags/casing");
        }
        private static void Routes()
        {
            var h=Endpoint(0); var native=h.Add("native",1); var beam=h.Add("beam",2); var allowed=h.Add("stock",3); h.CaptureLocalPlayerShot(allowed); h.Tick();
            Require(!h.localPlayerShots.ContainsKey(native) && !h.localPlayerShots.ContainsKey(beam) && h.playerShotBeamSkipped==1 && h.localPlayerShots.Count==1,"native or beam duplicated");
            var p=h.Batch(3); int at=Row(p,1); Require(p[6]==1 && p[at+8]==1 && BitConverter.ToUInt16(p,at+4)==0,"gun zero confused with sentinel");
            var c=Endpoint(3); Require(c.Receive(p) && c.Received(0,1).frame.template==0 && c.casingCalls.SequenceEqual(new uint[]{1}),"ordinary shot path");
        }
        private static void RetryAndBounds()
        {
            var h=Endpoint(0); var pending=h.Add("pending",2); Require(h.localPlayerShots.Count==0 && h.playerShotNotReady==1,"unready sprite consumed");
            pending.name="stock(Clone)"; pending.sprite.Collection=zero.DefaultModule.projectiles[0].sprite.Collection; h.CaptureLocalPlayerShot(pending);
            var foreign=h.MakeShot("stock",2); foreign.Owner=new AIActor(); h.CaptureLocalPlayerShot(foreign);
            var invalid=h.MakeShot("neutral",float.NaN); h.CaptureLocalPlayerShot(invalid);
            var tooBig=h.MakeShot("normal",7); tooBig.sprite.scale.x=101; h.CaptureLocalPlayerShot(tooBig);
            h.Tick(); Require(h.localPlayerShots.Count==1 && h.localPlayerShots.ContainsKey(pending) && h.Batch(2)[6]==1,"retry or local bounds");
        }
        private static void MixedRows(byte[] packet, bool modern)
        {
            Require(packet[6]==(modern?4:3),"missing mixed records");
            if (modern) { int n=Row(packet,2); Require(packet[n+8]==3 && BitConverter.ToUInt16(packet,n+4)==65535,"neutral missing"); }
            int z=Row(packet,4), a=Row(packet,1), b=Row(packet,3);
            Require(packet[z+8]==1 && BitConverter.ToUInt16(packet,z+4)==0 && packet[a+8]==(modern?3:1) && packet[b+8]==(modern?3:2),"representable kind");
            Require((packet[a+9]&32)==0 && ((packet[b+9]&32)!=0)==modern,"charge art lost");
            Require(BitConverter.ToUInt16(packet,a+4)==824 && BitConverter.ToUInt16(packet,b+4)==824 && packet[b+6]==1 && packet[b+7]==1,"hint identity changed");
        }
        private static byte[] Mixed(bool relay)
        {
            var sender=Endpoint(relay?1:0); foreach (string kind in new[]{"normal","neutral","high","stock"}) sender.Add(kind,8);
            sender.Tick(); var modern=sender.Batch(relay?0:2); MixedRows(modern,true);
            var h=sender;
            if (relay) { h=Endpoint(0); h.Relay(modern); h.Tick(); Require(!h.sent.Any(t=>t.target.id==101),"echo to shooter"); MixedRows(h.Batch(2),true); }
            byte[] old=h.Batch(3); MixedRows(old,false); return old;
        }
        // Independently authored receiver vector. In particular, wire gun zero is a REAL hinted shell;
        // only 65535 is absence. Never use the product serializer as its own validation oracle.
        private static byte[] Vector()
        {
            var p=new byte[24+2*52]; U32(p,0,0x4D475445); p[4]=0x77; p[6]=2; p[7]=255; U32(p,8,1); U32(p,12,4); U32(p,16,10); U32(p,20,10000);
            foreach(int i in new[]{0,1}) { int at=24+i*52; U32(p,at,(uint)(1+i)); p[at+8]=3; p[at+9]=1; Float(p,at+36,100); Float(p,at+40,-100); Float(p,at+44,1000); }
            p[76+4]=255; p[76+5]=255; return p;
        }
        private static void U32(byte[] p,int at,uint n) { Buffer.BlockCopy(BitConverter.GetBytes(n),0,p,at,4); }
        private static void Float(byte[] p,int at,float n) { Buffer.BlockCopy(BitConverter.GetBytes(n),0,p,at,4); }
        private static void Input()
        {
            var p=Vector(); var c=Endpoint(2); Require(c.Receive(p),"valid shell batch rejected");
            Require(c.Received(0,1).frame.kind==1 && c.Received(0,1).frame.template==0 && c.Received(0,2).frame.kind==3 && c.Received(0,2).frame.template==65535,"sentinel and zero decoded alike");
            U32(p,8,2); Float(p,24+12,32); Require(c.Receive(p) && c.Received(0,1).frame.position.x==32,"subsequent hinted pose rejected");
            U32(p,8,3); p[24+9]|=32; Float(p,24+12,44); Require(c.Receive(p) && c.Received(0,1).frame.position.x==32 && c.shotDescriptionDrops==1,"changed hint rewrote existing identity");
            U32(p,8,4); p[24+9]=1; p[24+8]=1; Require(c.Receive(p) && c.Received(0,1).frame.position.x==32 && c.shotDescriptionDrops==2,"native record replaced same-id hinted gun zero");
            U32(p,8,5); p[24+8]=3; Require(c.Receive(p) && c.Received(0,1).frame.position.x==44 && c.casingCalls.Count==0,"intact identity failed to resume");
        }
        private static void Invalid()
        {
            var changes=new Action<byte[],int>[] { (p,o)=>p[o+6]=1, (p,o)=>p[o+7]=1, (p,o)=>p[o+9]|=32,
                (p,o)=>p[o+8]=1, (p,o)=>p[o+8]=4, (p,o)=>p[o+9]|=64, (p,o)=>{p[o+4]=0;p[o+5]=0;p[o+8]=2;p[o+9]|=32;},
                (p,o)=>{p[o+4]=0xff;p[o+5]=0x7f;}, (p,o)=>Float(p,o+12,float.NaN), (p,o)=>Float(p,o+24,float.PositiveInfinity),
                (p,o)=>Float(p,o+12,100001), (p,o)=>Float(p,o+24,-100001), (p,o)=>Float(p,o+40,-100.01f), (p,o)=>Float(p,o+44,1001), (p,o)=>U32(p,o,1), (p,o)=>U32(p,o,0) };
            foreach(var change in changes) { var p=Vector(); p[24+8]=1; change(p,76); var c=Endpoint(2); Require(!c.Receive(p) && c.teammateShots.Count==0 && c.casingCalls.Count==0,"invalid trailing row partially applied"); }
        }
        private static void StableTargets(bool relay)
        {
            var h=Endpoint(0); var sender=relay?Endpoint(1):h; var shot=sender.Add("neutral",11);
            Require(sender.localPlayerShots.ContainsKey(shot),"missing neutral shell");
            PlayerShotProductionTarget last=null; bool changed=false;
            for (int i=0;i<4;i++)
            {
                h.sent.Clear(); sender.sent.Clear(); shot.transform.position.x=11+i; sender.Tick();
                if (relay) { h.Relay(sender.Batch(0)); h.Tick(); }
                var entry=h.playerShotProduction[PlayerShotKey(relay?1:0,1)]; var target=entry.targets.SingleOrDefault(t=>t.slot==3);
                if(i>0 && target!=null && !ReferenceEquals(last,target)) changed=true;
                last=target; var fresh=h.Batch(2); Require(BitConverter.ToSingle(fresh,Row(fresh,1)+12)==11+i && !h.sent.Any(t=>t.target.id==103),"new peer starved/old peer sent");
            }
            Require(!changed,"old target recreated");
        }
        private static void Terminal()
        {
            var h=Endpoint(0); var shot=h.Add("neutral",8); Require(h.localPlayerShots.ContainsKey(shot),"missing neutral shell");
            h.Tick(); var client=Endpoint(2); Require(client.Receive(h.Batch(2)),"live"); shot.transform.position.x=20; h.ForgetLocalPlayerShot(shot); h.sent.Clear(); h.Tick();
            var replay=h.Batch(2); int at=Row(replay,1); Require((replay[at+9]&16)!=0 && BitConverter.ToSingle(replay,at+12)==20 && BitConverter.ToSingle(replay,at+24)==0 && client.Receive(replay),"terminal root sample");
            h.sent.Clear(); Time.unscaledTime+=0.21f; h.Tick(); var end=h.Batch(2,0x78); Require(client.HandlePlayerShotEnds(end) && client.teammateShots.Count==0 && !h.sent.Any(t=>t.target.id==103),"terminal cleanup or stray old End");
        }
        private static int failures;
        private static void Case(string name, Action body)
        {
            SetUp(); try { body(); Console.WriteLine("PASS " + name); }
            catch (InvalidOperationException e) { failures++; Console.WriteLine("FAIL "+name+": "+e.Message); }
            catch (Exception e) { failures++; Console.WriteLine("ERROR "+name+": "+e); }
        }
        public static int Main(string[] args)
        {
            if (args[0]=="emit" || args[0]=="consume") foreach(bool relay in new[]{false,true})
            {
                string name=relay?"old-relay":"old-local", path=Path.Combine(args[1],name+".bin");
                Case(name,delegate {
                    if(args[0]=="emit") File.WriteAllBytes(path,Mixed(relay));
                    else { var c=Endpoint(3); var data=File.ReadAllBytes(path); Require(c.Receive(data) && c.teammateShots.Count==3 && c.Received(relay?1:0,3).frame.kind==2 && c.Received(relay?1:0,4).frame.template==0,"old decoder rejected representable batch"); }
                });
            }
            else {
                Case("capture-neutral",delegate{Neutral("neutral");}); Case("capture-body",delegate{Neutral("body");});
                Case("hint-normal",delegate{Hint(false);}); Case("hint-charged",delegate{Hint(true);});
                Case("native-beam-gun0",Routes); Case("pending-owner-local-bounds",RetryAndBounds);
                Case("receive",Input); Case("reject-whole-batch",Invalid);
                Case("mixed-local",delegate{Mixed(false);}); Case("mixed-relay",delegate{Mixed(true);});
                Case("target-local",delegate{StableTargets(false);}); Case("target-relay",delegate{StableTargets(true);}); Case("terminal",Terminal);
            }
            return failures==0?0:1;
        }
    }
}
