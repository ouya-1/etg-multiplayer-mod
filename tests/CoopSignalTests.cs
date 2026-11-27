using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static int checks, failures;
        static void Expect(bool condition, string name)
        {
            if (!condition) { Console.WriteLine("FAIL " + name); failures++; }
            checks++;
        }

        static void Ping(EtgMultiplayerPlugin end, int owner, float x, float y, string step)
        {
            float px, py;
            Expect(end.TryGetCoopPing(owner, out px, out py) && Near(px, x) && Near(py, y),
                step + ": peer " + end.mySlot + " should show P" + (owner + 1) + " at " + x + ", " + y);
        }

        static bool Near(float a, float b) { return Math.Abs(a - b) < .01f; }

        static void Phrase(EtgMultiplayerPlugin end, int owner, byte id, string step)
        {
            byte actual;
            Expect(end.TryGetCoopPhrase(owner, out actual) && actual == id,
                step + ": peer " + end.mySlot + " should show phrase " + id + " from P" + (owner + 1));
        }

        static void EmptySlot(EtgMultiplayerPlugin end, int owner, string step)
        {
            float x, y; byte id;
            Expect(!end.TryGetCoopPing(owner, out x, out y) && !end.TryGetCoopPhrase(owner, out id),
                step + ": peer " + end.mySlot + " should have no signal from P" + (owner + 1));
        }

        // Every player is both a source and a recipient, with different simultaneous
        // values per owner. A host echo is not a substitute for a remote peer observing it.
        static void FourWay(EtgMultiplayerPlugin[] ends)
        {
            for (int i = 0; i < ends.Length; i++)
            {
                ends[i].SendCoopPing(3.25f + i, -7.5f - 2*i);
                ends[i].SendCoopPhrase((byte)i);
            }
            Deliver();
            foreach (var end in ends)
                for (int i = 0; i < ends.Length; i++)
                {
                    Ping(end, i, 3.25f + i, -7.5f - 2*i, "four-way");
                    Phrase(end, i, (byte)i, "four-way");
                }
            Time.unscaledTime = 101.49f;
            int before = sent.Count;
            ends[3].SendCoopPhrase(4);
            Expect(sent.Count == before, "cooldown: same seat does not enqueue a second phrase before 1.5s");
            ends[2].SendCoopPing(-2, 0);
            Deliver();
            foreach (var end in ends) Phrase(end, 3, 3, "cooldown keeps previous phrase");
            Time.unscaledTime = 101.5f;
            ends[3].SendCoopPhrase(5);
            Deliver();
            foreach (var end in ends)
            {
                Ping(end, 2, -2, 0, "replace own marker");
                Phrase(end, 2, 2, "replacing marker leaves phrase");
                Ping(end, 3, 6.25f, -13.5f, "replacing phrase leaves marker");
                Phrase(end, 3, 5, "cooldown elapsed exactly, replace own phrase");
            }
        }

        static void DuplicateAndLifetime()
        {
            var ends = Four();
            ends[1].SendCoopPhrase(4); ends[2].SendCoopPing(12,-30);
            Deliver();
            var original = sent.ToArray();
            int before = sent.Count;
            Time.unscaledTime = 103.99f;
            // Duplicate both the incoming request and every delivered relay. Reapply must
            // neither send a second relay nor extend the original display lifetime.
            foreach (var d in original) pending.Enqueue(d);
            Deliver();
            Expect(sent.Count == before, "duplicate uplinks produce no relay");
            foreach (var end in ends) { Phrase(end,1,4,"just before expiry"); Ping(end,2,12,-30,"still visible"); }
            Time.unscaledTime = 104f;
            foreach (var end in ends) EmptySlot(end,1,"phrase expired without duplicate refresh");
            Time.unscaledTime = 105.99f;
            foreach (var end in ends) Ping(end,2,12,-30,"just before ping expiry");
            Time.unscaledTime = 106f;
            foreach (var end in ends) EmptySlot(end,2,"ping expired without duplicate refresh");
        }

        static void RosterAndFloor()
        {
            var ends=Four(); var host=ends[0]; var peer=host.remotePlayers[3]; peer.floor=2;
            // P4 still thinks it is on the current floor. P1's admitted remote floor is authoritative.
            ends[3].SendCoopPhrase(5); Deliver();
            foreach (var end in ends.Take(3)) EmptySlot(end,3,"wrong-floor source not relayed");
            host.SendCoopPing(9,2); Deliver();
            foreach (var end in ends.Take(3)) Ping(end,0,9,2,"current-floor recipients");
            EmptySlot(ends[3],0,"wrong-floor recipient omitted");
            peer.floor=3;
            ends[2].SendCoopPhrase(3);
            var uplink=pending.Peek(); int count=sent.Count;
            // Same source bytes presented on a different member's transport handle.
            host.HandleWorldEnvelope(uplink.packet,new PeerHandle {slot=1});
            Expect(sent.Count==count,"different connection cannot relay a valid P3 message");
            EmptySlot(host,2,"wrong transport source cannot overwrite author"); Deliver();
            foreach (var end in ends) Phrase(end,2,3,"correct transport source accepted");
        }

        static void Transitions()
        {
            var ends=Four();
            ends[1].SendCoopPing(10,20); ends[1].SendCoopPhrase(0); ends[2].SendCoopPhrase(1); Deliver();
            foreach (var end in ends) { Ping(end,1,10,20,"before leave"); Phrase(end,1,0,"before leave"); }
            for (int i=0;i<4;i++) if (i!=1)
            {
                ends[i].RemoveRemotePlayer(1);
                EmptySlot(ends[i],1,"left seat immediately gone");
                Phrase(ends[i],2,1,"other seat survives leave");
            }
            ends=Four();
            ends[0].SendCoopPing(2,3); ends[2].SendCoopPhrase(2); Deliver();
            var stale=sent.ToArray();
            foreach (var end in ends)
            {
                Ping(end,0,2,3,"before floor change"); Phrase(end,2,2,"before floor change");
                end.PrepareCoopFloorLoad(4);
                end.myFloor=end.hostFloorCounter=4;
            }
            foreach (var d in stale) pending.Enqueue(d);
            Deliver();
            foreach (var end in ends)
            {
                EmptySlot(end,0,"old floor marker"); EmptySlot(end,2,"old floor phrase");
                Expect(end.envelopeFloorRejects>0,"real envelope floor gate observed delayed signal on seat "+end.mySlot);
            }
            ends=Four(); ends[3].SendCoopPhrase(5); ends[0].SendCoopPing(1,2); Deliver();
            foreach (var end in ends)
            {
                Phrase(end,3,5,"before session end"); end.ResetCoopSession();
                EmptySlot(end,0,"session ended"); EmptySlot(end,3,"session ended");
            }
        }
        static void SetView(int width,int height,Rect rect,float units)
        {
            Screen.width=width; Screen.height=height; GameManager.Instance=new GameManager(); Minimap.Instance=new Minimap();
            Camera c=GameManager.Instance.MainCameraController.Camera;
            c.pixelRect=rect; c.aspect=rect.width/rect.height; c.orthographicSize=units; c.transform.position=new Vector3(0,0,-10);
            BraveCameraUtility.rect=new Rect(rect.x/width,rect.y/height,rect.width/width,rect.height/height); BraveCameraUtility.ASPECT=c.aspect;
            GameManager.Options.CurrentLanguage=StringTableManager.GungeonSupportedLanguages.ENGLISH;
            Application.isFocused=true; Event.current.type=EventType.Repaint;
        }
        static void InputStep(EtgMultiplayerPlugin end,float x,float y,KeyCode down=KeyCode.None,KeyCode held=KeyCode.None,KeyCode up=KeyCode.None)
        {
            Input.mousePosition=new Vector2(x,y); Input.down=down; Input.held=held; Input.up=up; end.TickSignals();
        }
        static void Draw(EtgMultiplayerPlugin end) { UiTheme.calls.Clear(); end.DrawSignals(); }
        static UiTheme.Call[] Text(string text) { return UiTheme.calls.Where(c=>c.text==text).ToArray(); }
        static void FrameAt(EtgMultiplayerPlugin end,float x,float y,int owner,string step)
        {
            Draw(end); var frames=UiTheme.calls.Where(c=>c.kind=="frame").ToArray();
            Expect(frames.Length==1 && Near(frames[0].rect.center.x,x) && Near(frames[0].rect.center.y,y)
                && frames[0].color.Equals(SlotColor(owner)) && Text("P"+(owner+1)).Length==1,step);
        }
        static Bounds SpriteAt(float x,float y) { return new Bounds {center=new Vector3(x,y,0),extents=new Vector3(.5f,.5f,.1f)}; }

        static void Bearings()
        {
            var ends=Four(); var end=ends[2];
            foreach (var size in new[]{new Rect(100,65,800,600),new Rect(35,45,1600,600)})
            {
                SetView((int)(size.width+210),(int)(size.height+110),size,10);
                float right=10*size.width/size.height; var body=new GameObject(); end.ghosts[0]=body;
                var peer=end.remotePlayers[0]; peer.netPos=new Vector2(right+20,0);
                body.sprite.renderer.bounds=SpriteAt(0,0); Draw(end);
                Expect(Text("P1").Length==0,"bearing/net-out-render-in: no arrow despite offscreen network pose");
                body.sprite.renderer.bounds=SpriteAt(right+.25f,0); Draw(end);
                Expect(Text("P1").Length==0,"bearing/partly visible body: no arrow");
                peer.netPos=new Vector2(0,0); body.sprite.renderer.bounds=SpriteAt(right+10,0); Draw(end);
                var ids=Text("P1");
                Expect(ids.Length==1 && Text("→").Length==1 && ids[0].rect.xMax<=size.xMax && ids[0].rect.xMax>size.xMax-10
                    && Near(ids[0].rect.center.y,Screen.height-size.center.y) && ids[0].color.Equals(SlotColor(0)),
                    "bearing/net-in-render-out: right-edge arrow for displayed host in viewport, not window");
                // Same physical slope under both aspects, well away from the sector boundary.
                body.sprite.renderer.bounds=SpriteAt(-right-20,right+20); Draw(end);
                Expect(Text("↖").Length==1,"bearing/upper left physical slope at aspect "+size.width/size.height);
                peer.floor=2; Draw(end); Expect(Text("P1").Length==0,"different-floor body not shown"); peer.floor=3;
            }
            foreach (int i in new[]{0,1,3})
            {
                var body=new GameObject(); body.sprite.renderer.bounds=SpriteAt(60,0); end.ghosts[i]=body; end.remotePlayers[i].netPos=new Vector2(60,0);
            }
            Draw(end); var rows=UiTheme.calls.Where(c=>c.text=="P1" || c.text=="P2" || c.text=="P4").ToArray();
            Expect(rows.Length==3 && Text("→").Length==3 && Text("P3").Length==0,"three remote seat badges, no local badge");
            foreach (var a in rows) foreach (var b in rows) if (a.text!=b.text)
                Expect(!a.rect.Overlaps(b.rect),"same-bearing seat labels remain separate: "+a.text+"/"+b.text);
        }

        static void MapAndWorld()
        {
            var ends=Four(); var author=ends[1]; var viewer=ends[3];
            SetView(2200,920,new Rect(100,60,2000,800),10);
            var map=Minimap.Instance; map.IsFullscreen=true; GameManager.Instance.PrimaryPlayer.CurrentInputState=PlayerInputState.OnlyMovement;
            map.transform.position=new Vector3(100,50,0);
            Camera cam=map.cameraRef; cam.aspect=16f/9f; cam.pixelRect=new Rect(0,0,512,288); cam.orthographicSize=3.2f;
            cam.transform.position=new Vector3(105,54,-5);
            // Window (1300,560) is texture UV (.60,.625), giving map delta (+1.6,+.8)
            // on the panned/zoomed native camera, not the gameplay camera nor its texture pixel rect.
            InputStep(author,1300,560,KeyCode.H); Deliver();
            foreach (var end in ends) Ping(end,1,52.8f,38.4f,"panned expanded map to dungeon world");
            FrameAt(viewer,1300,360,1,"receiving seat projects on original map cursor");
            cam.transform.position=new Vector3(106.6f,54.8f,-5); cam.orthographicSize=1.6f;
            FrameAt(viewer,1100,460,1,"pan and zoom do not move stored world point");
            cam.transform.position=new Vector3(105,54,-5);
            FrameAt(viewer,1500,260,1,"twice the zoom doubles displacement on map");
            int before=sent.Count;
            InputStep(author,200,460,KeyCode.H); Expect(sent.Count==before,"map inventory/side panel cannot send");
            var room=GameManager.Instance.Dungeon.data.room; room.RevealedOnMap=false;
            InputStep(author,1300,560,KeyCode.H); Draw(viewer);
            Expect(sent.Count==before && !UiTheme.calls.Any(c=>c.kind=="frame"),"unexplored map does not place or reveal point");
            room.RevealedOnMap=true; map.IsFullscreen=false; GameManager.Instance.PrimaryPlayer.CurrentInputState=PlayerInputState.AllInput;
            var c=GameManager.Instance.MainCameraController.Camera; c.transform.position=new Vector3(52.8f,38.4f,-10);
            FrameAt(viewer,1100,460,1,"closing map returns same dungeon point to world camera");
            InputStep(author,1300,560,KeyCode.H); Deliver();
            foreach (var end in ends) Ping(end,1,57.8f,40.9f,"world cursor through aim plane");
            FrameAt(viewer,1300,360,1,"receiving world overlay round trip");
            before=sent.Count; InputStep(author,25,10,KeyCode.H); Expect(sent.Count==before,"letterbox pixel is not a world input");
        }

        static void NeverMap()
        {
            var ends=Four(); SetView(1600,900,new Rect(0,0,1600,900),10);
            Minimap map=Minimap.Instance; map.IsFullscreen=true; map.MinimapMode=Minimap.MinimapDisplayMode.NEVER;
            GameManager.Instance.PrimaryPlayer.CurrentInputState=PlayerInputState.OnlyMovement;
            map.cameraRef.aspect=16f/9f; map.cameraRef.orthographicSize=9; map.cameraRef.transform.position=new Vector3(5,5,-10);
            InputStep(ends[2],800,450,KeyCode.H); Deliver();
            Ping(ends[0],2,40,40,"NEVER: actual open map H reaches host");
            ends[0].SendCoopPing(72,40); Deliver(); Draw(ends[2]);
            Expect(UiTheme.calls.Any(c=>c.kind=="frame" && c.color.Equals(SlotColor(0)) && Near(c.rect.center.x,1000) && Near(c.rect.center.y,450)),
                "NEVER: received host point visible at projected cursor on open map");
            var room=GameManager.Instance.Dungeon.data.room; room.PreventMinimapUpdates=true; int before=sent.Count;
            InputStep(ends[2],800,450,KeyCode.H); Draw(ends[2]);
            Expect(!UiTheme.calls.Any(c=>c.kind=="frame") && sent.Count==before,"room forbids minimap: no placement or projection");
            room.PreventMinimapUpdates=false; map.TemporarilyPreventMinimap=true;
            InputStep(ends[2],800,450,KeyCode.H); Draw(ends[2]);
            Expect(!UiTheme.calls.Any(c=>c.kind=="frame") && sent.Count==before,"temporarily forbidden boss map: nothing exposed");
        }

        static void Wheel()
        {
            string[][] captions={new[]{"Group up","Open this chest","Need a key","Enter boss room","Help me","Gear for you"},new[]{"集合","来开箱","缺钥匙","进Boss","救我","给你装备"}};
            Vector2[] dirs={new Vector2(0,96),new Vector2(83,48),new Vector2(83,-48),new Vector2(0,-96),new Vector2(-83,-48),new Vector2(-83,48)};
            var ends=Four(); var author=ends[1]; SetView(1000,800,new Rect(50,50,900,600),10);
            float cx=500, cy=350;
            for(int lang=0;lang<2;lang++) for(byte id=0;id<6;id++)
            {
                GameManager.Options.CurrentLanguage=(StringTableManager.GungeonSupportedLanguages)lang; Time.unscaledTime+=2;
                int before=sent.Count; InputStep(author,cx,cy,KeyCode.T,KeyCode.T);
                InputStep(author,cx+dirs[id].x,cy+dirs[id].y,held:KeyCode.T); Draw(author);
                foreach (int n in Enumerable.Range(0,6))
                {
                    var labels=Text(captions[lang][n]).Where(row=>row.kind=="label").ToArray();
                    Expect(labels.Length==1 && Math.Abs(labels[0].rect.center.x-cx-dirs[n].x)<1 && Math.Abs(labels[0].rect.center.y-(Screen.height-cy)+dirs[n].y)<1,
                        "wheel layout lang="+lang+" sector="+n);
                }
                Expect(sent.Count==before,"holding wheel sends nothing");
                InputStep(author,cx+dirs[id].x,cy+dirs[id].y,up:KeyCode.T); Deliver();
                Expect(sent.Count-before==3,"release sends one uplink plus two relays, no echo");
                foreach(var end in ends) Phrase(end,1,id,"wheel sector "+id);
                Draw(ends[3]); Expect(Text(captions[lang][id]).Length==1 && Text("P2").Length==1,"localized speech identifies sender");
                int after=sent.Count; InputStep(author,cx+dirs[id].x,cy+dirs[id].y,up:KeyCode.T); Expect(sent.Count==after,"release not repeated");
            }
            Time.unscaledTime+=2; int initial=sent.Count;
            InputStep(author,cx,cy,KeyCode.T,KeyCode.T); InputStep(author,cx,cy+96,held:KeyCode.T); InputStep(author,cx,cy,up:KeyCode.T);
            InputStep(author,cx+90,cy,KeyCode.T,KeyCode.T); InputStep(author,cx+90,cy,up:KeyCode.T);
            InputStep(author,cx,cy,KeyCode.T,KeyCode.T); InputStep(author,cx,cy+96,held:KeyCode.T);
            Application.isFocused=false; InputStep(author,cx,cy+96,held:KeyCode.T); Application.isFocused=true; InputStep(author,cx,cy+96,up:KeyCode.T);
            Expect(sent.Count==initial,"center, unmoved and focus-loss cancellations send nothing");
            InputStep(author,cx,cy,KeyCode.T,KeyCode.T); Draw(author);
            Rect cancel=Text("取消").Single().rect;
            InputStep(author,cancel.xMax-3,Screen.height-cancel.center.y,up:KeyCode.T); Deliver();
            Expect(sent.Count==initial,"wheel/cancel card: click 3px inside its right edge sends nothing");
            Time.unscaledTime+=2; InputStep(author,cx,cy,KeyCode.T,KeyCode.T); Draw(author);
            Rect top=Text("集合").Single(c=>c.kind=="label").rect;
            InputStep(author,top.xMax-2,Screen.height-top.center.y,up:KeyCode.T); Deliver();
            foreach (var end in ends) Phrase(end,1,0,"wheel/card edge belongs to displayed top phrase, not neighboring sector");
        }
        public static void RunCoopSignals()
        {
            checks=failures=0;
            FourWay(Four()); RosterAndFloor(); DuplicateAndLifetime(); Transitions();
            Console.WriteLine("Four in-memory plugin instances: product envelope, author binding, signal store, transport delivery and lifecycle slices exercised.");
            Bearings(); MapAndWorld(); NeverMap(); Wheel();
            Console.WriteLine("COOP-SIGNALS checks="+checks+" failures="+failures+"; drawing is captured UiTheme calls, not UI pixels or native input.");
            if(failures!=0) throw new Exception(failures+" coop signal assertions failed");
        }
    }
}
