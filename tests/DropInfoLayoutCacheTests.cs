using System;
using System.Collections.Generic;
using System.Linq;

namespace EtgMultiplayer
{
    // Offline boundaries: selection, text-generation and synthetic GUI metrics. No engine assemblies.
    class GUIStyle
    {
        public static GUIStyle none; public int fontSize; public float lineHeight;
        public static int measurements;
        public GUIStyle(float scale) { fontSize = (int)(10 * scale); lineHeight = 16 * scale; }
        public float CalcHeight(GUIContent text, float width) {
            measurements++;
            return lineHeight * (float)Math.Ceiling(text.value.Length / Math.Max(1, Math.Floor(width / fontSize)));
        }
        public Vector2 CalcSize(GUIContent text) { return new Vector2 { x = text.value.Length * fontSize }; }
    }
    class GUIContent { public string value; public GUIContent(string text) { value = text; } }
    struct Vector2 { public float x,y; public static Vector2 zero; }
    struct Rect {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h) { this.x=x; this.y=y; width=w; height=h; }
        public float xMax { get { return x+width; } } public float yMax { get { return y+height; } }
        public bool Contains(Vector2 point) { return false; } // no wheel input
    }
    static class GUI {
        public static Rect content;
        public static float VerticalScrollbar(Rect r,float y,float h,float min,float max,GUIStyle style) { return y; }
        public static void BeginScrollView(Rect r,Vector2 pos,Rect view,GUIStyle h,GUIStyle v) { content=view; }
        public static void EndScrollView() { }
    }
    enum EventType { Repaint, ScrollWheel }
    class Event { public static Event current=new Event(); public EventType type; public Vector2 mousePosition,delta; public void Use() { } }
    static class Mathf {
        public static float Min(float a,float b) { return Math.Min(a,b); } public static float Max(float a,float b) { return Math.Max(a,b); }
        public static float Abs(float n) { return Math.Abs(n); } public static float Ceil(float n) { return (float)Math.Ceiling(n); }
        public static int RoundToInt(float n) { return (int)Math.Round(n); } public static float Clamp(float n,float a,float b) { return Min(b,Max(a,n)); }
    }
    struct Color { public float a; public static Color white=new Color { a=1 }; }
    class PickupObject { public int PickupObjectId,quality; public string entry; }
    class Gun : PickupObject { } class ShopItemController { public int ModifiedPrice; } class JournalEntry { public static int ReloadDataSemaphore; }
    class tk2dSpriteCollectionData { public int GetInstanceID() { return 1; } }
    class Visible { public bool enabled=true, activeInHierarchy=true; }
    class tk2dBaseSprite { public Visible renderer=new Visible(),gameObject=new Visible(); public Color color=Color.white; public int spriteId; public tk2dSpriteCollectionData Collection; }
    class PickupHighlightCandidate { public int instanceId; public PickupObject pickup; public tk2dBaseSprite sprite=new tk2dBaseSprite(); public object native; }
    class SettlementIcon { }

    partial class CacheTest
    {
        const float PickupHighlightMinAlpha = .01f;
        PickupHighlightCandidate candidate = new PickupHighlightCandidate();
        string configNote = "";
        int DropInfoTextGeneration;
        bool TryGetSelectedPickupHighlight(out PickupHighlightCandidate result) { result=candidate; return candidate.pickup!=null; }
        int DropInfoOwnerBucket(PickupObject p) { return 0; } int DropInfoSynergySignature() { return 0; }
        int DropInfoGunStatsSignature(Gun g) { return 0; } string ShareKeyName() { return "F"; } string DropInfoTextSynergyActive() { return ""; }
        DropInfoRow BuildDropInfoRow(PickupHighlightCandidate c,float w,float s) { return new DropInfoRow { description=c.pickup.entry, itemNote=configNote }; }
        DropInfoVisualModel BuildDropInfoVisual(DropInfoRow r) { return new DropInfoVisualModel { fullEntryText=r.description, itemNote=r.itemNote }; }
        Rect drawnPanel, drawnShare, drawnLabel;
        void ClearDropInfoIcon() { } void RecordDropInfoRect(int x,int y,int w,int h,float s) { drawnPanel = new Rect(x,y,w,h); } void EmitDropInfoLine() { }
        void RecordShareLabel(Rect rect, string text, GUIStyle style) { drawnLabel=rect; }
        void LogBoth(string message) { Console.WriteLine(message); }
        void DrawDropInfoScrollbarVisual(Rect r,float y,float h,float total,float scale) { }

        readonly List<float> requested = new List<float>();
        readonly List<DropInfoVisualLayout> selected = new List<DropInfoVisualLayout>();
        DropInfoVisualLayout rendered;
        DropInfoVisualModel renderedVisual;
        void DropInfoLayoutDetails(float width,float scale) {
            ProductLayoutDetails(width, scale);
            requested.Add(width); selected.Add(dropInfoVisualLayout);
        }
        void DrawDropInfoVisualBody(DropInfoVisualModel visual,DropInfoVisualLayout layout,float scale) { rendered=layout; renderedVisual=visual; }
        int failures;
        void Check(bool ok, string name) { if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }

        // Expected heights are independent hand-calculated examples for the monospaced font above.
        // Four panel draws per case. The body must actually receive the selected layout on every draw.
        void Card(string label,float panelWidth,float scale,float full,float fullHeight,float narrow,float narrowHeight) {
            bool scrolling = full != narrow;
            float[] widths = scrolling ? new[] {full,narrow,narrow} : new[] {full,full};
            DropInfoVisualLayout[] first = null;
            int cold = 0, warm = 0;
            bool reused = true, sameFrameHit = true;
            for (int frame=0; frame<4; frame++) {
                requested.Clear(); selected.Clear(); rendered=null; renderedVisual=null; GUI.content=new Rect();
                int before = GUIStyle.measurements;
                PanelFrame(panelWidth, scale);
                int measured = GUIStyle.measurements-before;
                if (frame==0) cold=measured; else warm+=measured;
                bool ordered = requested.SequenceEqual(widths);
                Check(ordered, label + " requested " + String.Join(",", requested));
                if (!ordered) continue;
                for (int i=0; i<widths.Length; i++) {
                    var layout = selected[i];
                    Check(layout!=null && layout.width==widths[i] && layout.scale==scale && layout.totalHeight==(i==0?fullHeight:narrowHeight),
                        label+" lookup " + i + " got " + (layout==null ? "null" : layout.width+"/"+layout.totalHeight+" @"+layout.scale));
                    if (first!=null && first[i]!=layout) reused=false;
                }
                Check(rendered!=null && rendered==selected[widths.Length-1] && rendered.width==narrow && rendered.totalHeight==narrowHeight
                    && GUI.content.width==narrow && GUI.content.height==narrowHeight, label+" body and scroll view use selected layout");
                Check(renderedVisual!=null && renderedVisual.fullEntryText==candidate.pickup.entry && renderedVisual.itemNote==configNote, label+" renders current item/config");
                if (selected[widths.Length-2]!=selected[widths.Length-1]) sameFrameHit=false;
                if (first==null) first=selected.ToArray();
            }
            Check(sameFrameHit, label+" body lookup rebuilt the layout just measured at that width");
            Check(cold>0 && warm==0 && reused, label+" steady-state layouts rebuilt");
            Console.WriteLine("{0}: full={1}/{2} draw={3}/{4} coldMeasures={5} warmMeasures(3 draws)={6} reused={7}", label,full,fullHeight,narrow,narrowHeight,cold,warm,reused);
        }
        void ShareGeometry() {
            candidate.pickup=new PickupObject { PickupObjectId=4,entry=new string('s',1200) };
            configNote="";
            foreach(float scale in new[] {1f,2f}) {
                float width=400*scale, limit=300*scale;
                foreach(string hint in new[] {"F", new string('w',38)}) {
                    PanelFrame(width,scale,hint);
                    Check(drawnLabel.width==376*scale, "share text inset at scale " + scale);
                    float needed=dropInfoShareStyle.CalcHeight(new GUIContent(hint),drawnLabel.width);
                    Check(drawnLabel.height>=needed, "share measured for drawn width: chars="+hint.Length+" scale="+scale);
                    Check(drawnShare.y==drawnPanel.yMax+8*scale && drawnShare.yMax==limit,
                        "long card reserves gap and bottom padding: chars="+hint.Length+" scale="+scale);
                    Console.WriteLine("share chars={0} scale={1} label={2}x{3} needed={4} bottom={5} limit={6}",
                        hint.Length,scale,drawnLabel.width,drawnLabel.height,needed,drawnShare.yMax,limit);
                }
                PanelFrame(width,scale);
                Check(drawnShare.width==0 && drawnPanel.height==limit,"no share uses full budget");
                PanelFrame(width,scale,"F",145);
                Check(drawnShare.width==0 && drawnPanel.height==145*scale,"low-height hint hidden without gap");
            }
        }
        public static int Main() {
            var t = new CacheTest();
            t.candidate.pickup=new PickupObject { PickupObjectId=1,entry="short" };
            // Header 17 + 4px gap + min line 18 = 39; 1000 chars wrap to 27/28 lines at 380/366.
            t.Card("short",400,1,380,39,380,39);
            t.candidate.pickup=new PickupObject { PickupObjectId=2,entry=new String('b',1000) };
            t.Card("long",400,1,380,454,366,470);
            t.candidate.pickup=new PickupObject { PickupObjectId=3,entry=new String('c',1500) };
            t.Card("different long item, same widths",400,1,380,662,366,694);
            t.Card("resized",360,1,340,742,326,774);
            // Scale changes while the full query width stays 340; both font metrics and the gutter change.
            t.Card("scale",365,1.25f,340,1107,322.5f,1187);
            t.configNote=new String('n',106); t.DropInfoTextGeneration++;
            t.Card("config note",365,1.25f,340,1208,322.5f,1308);
            t.ShareGeometry();
            Console.WriteLine("DROP_INFO_LAYOUT_CACHE failures=" + t.failures);
            return t.failures==0?0:1;
        }
    }
}
