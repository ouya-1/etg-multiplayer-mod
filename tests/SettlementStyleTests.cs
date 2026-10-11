using System;
using System.Collections.Generic;
public enum TextAnchor { MiddleLeft, MiddleCenter, LowerCenter }
public enum TextClipping { Clip }
public struct Color { public Color(float r,float g,float b){} public static Color white; }
public class StyleState { public Color textColor; }
public class GUIStyle {
    public GUIStyle(){} public GUIStyle(GUIStyle source){ if(source==null)throw new Exception("null source style"); }
    public int fontSize; public TextAnchor alignment; public TextClipping clipping; public bool wordWrap;
    public StyleState normal=new StyleState();
}
public class Skin { public GUIStyle label=new GUIStyle(); }
public static class GUI { public static Skin skin=new Skin(); }
public static class Screen { public static int height; }
public static class Mathf {
    public static float Clamp(float x,float min,float max){return Math.Max(min,Math.Min(max,x));}
    public static float Abs(float x){return Math.Abs(x);} public static int RoundToInt(float x){return (int)Math.Round(x);}
    public static int Max(int a,int b){return Math.Max(a,b);}
}
public partial class EtgMultiplayerPlugin {
    private GUIStyle settlementTitleStyle, settlementHeadStyle, settlementCellStyle, settlementNameStyle, settlementPickupNameStyle;
    private float settlementPanelScale=-1f;
    private bool settlementVisible=true, settlementPending, settlementFinalized=true, settlementPanelTextWrapFree;
    private object deathSummaryPage;
    private int nativeFontSize;
    private void ResolveNativeSkin(){}
    private class PlayerRunStats { public Guid participantId; }
    private class SettlementViewRow { public bool present; public PlayerRunStats stats; }
    private PlayerRunStats RowStatsOf(SettlementViewRow row){return row.stats;}
    private static int checks;
    private static void Check(bool ok,string name){checks++;if(!ok)throw new Exception("FAIL "+name);}
    public static int Main(){try{Run();Console.WriteLine("PASS settlement style/participant checks="+checks+" (stub, not Unity acceptance)");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    private static void Run(){
        foreach(int font in new int[]{0,16}) {
            var p=new EtgMultiplayerPlugin();p.nativeFontSize=font;Screen.height=540;
            try{p.DrawSettlementStyles();}catch(NullReferenceException){throw new Exception("FAIL first settlement style initialization");}
            Check(p.settlementTitleStyle!=null&&p.settlementHeadStyle!=null&&p.settlementCellStyle!=null&&p.settlementNameStyle!=null,"all styles initialized");
            var title=p.settlementTitleStyle;
            p.DrawSettlementStyles();Check(object.ReferenceEquals(title,p.settlementTitleStyle),"same scale cache retained");
            Screen.height=2160;p.DrawSettlementStyles();
            Check(!object.ReferenceEquals(title,p.settlementTitleStyle)&&p.settlementHeadStyle.fontSize==26&&p.settlementCellStyle.fontSize==28,"resolution change rebuild");
            Check(p.settlementTitleStyle.fontSize==(font>0?font+4:40),"title size");
            Check(p.settlementPanelTextWrapFree,"clipping retained");
        }
        var pickup=new EtgMultiplayerPlugin();Screen.height=2160;
        Check(pickup.PickupNameStyle().fontSize==18,"pickup first call scale");
        Screen.height=540;Check(pickup.PickupNameStyle().fontSize==9,"pickup resolution change");
#if PARTICIPANTS
        var q=new EtgMultiplayerPlugin();
        Check(!q.TeamSettlementParticipant(null),"null row omitted");
        Check(!q.TeamSettlementParticipant(new SettlementViewRow{stats=new PlayerRunStats()}),"empty reserved seat omitted");
        Check(q.TeamSettlementParticipant(new SettlementViewRow{present=true}),"connected pending row retained");
        Check(q.TeamSettlementParticipant(new SettlementViewRow{stats=new PlayerRunStats{participantId=Guid.NewGuid()}}),"departed participant retained");
        var rows=new List<SettlementViewRow>();for(int i=0;i<4;i++)rows.Add(new SettlementViewRow{present=i<2,stats=new PlayerRunStats()});
        int count=0;foreach(var r in rows)if(q.TeamSettlementParticipant(r))count++;
        Check(count==2,"two peers two columns");rows[2].present=rows[3].present=true;count=0;
        foreach(var r in rows)if(q.TeamSettlementParticipant(r))count++;Check(count==4,"four peers four columns");
#endif
    }
}
