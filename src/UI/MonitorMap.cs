using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
    internal class MonitorMap:Control {
        public List<MonitorInfo> Monitors=new List<MonitorInfo>();
        public string Selected="", Locked="";
        // No-entry monitors (v5) are drawn with a red frame; BlockPaused draws them dimmed while blocking is off.
        public HashSet<string> Blocked=new HashSet<string>();
        public bool BlockPaused;
        // Why blocking is not active: "꺼짐" when the user turned it off, "대기" while a lock takes priority.
        public string BlockNote="꺼짐";
        public string BlockedKey="";
        static readonly Color Stop=Color.FromArgb(240,96,96);
        public Func<MonitorInfo,string> MonitorName;
        public Action<MonitorInfo> Chosen;
        readonly Dictionary<MonitorInfo,Rectangle> regions=new Dictionary<MonitorInfo,Rectangle>();
        public MonitorMap() { DoubleBuffered=true; BackColor=Theme.Card; Height=200; Cursor=Cursors.Hand; AccessibleName="모니터 배치도"; }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e); regions.Clear(); var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Monitors.Count==0) { TextRenderer.DrawText(g,"연결된 모니터를 찾는 중입니다.",Font,ClientRectangle,Theme.Muted); return; }
            var active=Monitors.Where(m=>m.Active&&!m.Bounds.IsEmpty).ToList();
            Rectangle union=Rectangle.Empty; foreach(var m in active) union=union.IsEmpty?m.Bounds:Rectangle.Union(union,m.Bounds);
            int inactive=Monitors.Count-active.Count;
            int availableHeight=Height-30-(inactive>0?55:0);
            float scale=union.IsEmpty?1:Math.Min((Width-64f)/Math.Max(1,union.Width),availableHeight/(float)Math.Max(1,union.Height));
            foreach(var m in Monitors) {
                Rectangle r;
                if(m.Active&&!union.IsEmpty&&!m.Bounds.IsEmpty) r=new Rectangle((int)((Width-union.Width*scale)/2+(m.Bounds.X-union.X)*scale),(int)(12+(availableHeight-union.Height*scale)/2+(m.Bounds.Y-union.Y)*scale),Math.Max(28,(int)(m.Bounds.Width*scale)-8),Math.Max(28,(int)(m.Bounds.Height*scale)-8));
                else { int index=Monitors.Where(x=>!x.Active).ToList().IndexOf(m); int w=Math.Min(210,(Width-40)/Math.Max(1,inactive)-8); r=new Rectangle(20+index*(w+8),Height-59,w,47); }
                regions[m]=r; bool sel=m.Id==Selected, blocked=Blocked.Contains(m.Id);
                Color frame=sel?Theme.Accent:blocked&&!BlockPaused?Stop:Theme.Border;
                Theme.Round(g,r,8,sel?Color.FromArgb(26,64,64):blocked?Color.FromArgb(48,32,40):Color.FromArgb(30,42,59),frame);
                if(blocked) using(var hatch=new HatchBrush(HatchStyle.WideUpwardDiagonal,Color.FromArgb(BlockPaused?28:60,Stop),Color.Transparent)) g.FillRectangle(hatch,Rectangle.Inflate(r,-3,-3));
                var inner=Rectangle.Inflate(r,-6,-4);
                using(var f=Theme.Font(m.Active?19:11,FontStyle.Bold)) TextRenderer.DrawText(g,m.Number.ToString()+(m.Id==Locked?"  · 잠금":""),f,new Rectangle(inner.X,inner.Y,inner.Width,Math.Max(24,inner.Height/2)),sel?Theme.Accent:Theme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                // The no-entry mark goes on the small second line, which has room for it at any monitor size.
                string mark=blocked?(BlockPaused?"진입 금지 "+BlockNote:"진입 금지"):"";
                string name=(MonitorName==null?m.Name:MonitorName(m))+(m.Active?"":" · 표시 해제");
                var lower=new Rectangle(inner.X,inner.Y+inner.Height/2,inner.Width,inner.Height/2);
                const TextFormatFlags centered=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
                using(var f=Theme.Font(9,FontStyle.Regular)) {
                    Color color=blocked&&!BlockPaused?Stop:Theme.Muted;
                    string line=mark.Length>0?mark+" · "+name:name;
                    int lineHeight=TextRenderer.MeasureText(g,"가",f).Height;
                    if(mark.Length>0 && TextRenderer.MeasureText(g,line,f).Width>lower.Width && lower.Height>=lineHeight*2) {
                        // Too wide for one line: the mark above, the name below, so neither is cut off.
                        int top=lower.Y+(lower.Height-lineHeight*2)/2;
                        TextRenderer.DrawText(g,mark,f,new Rectangle(lower.X,top,lower.Width,lineHeight),color,centered);
                        TextRenderer.DrawText(g,name,f,new Rectangle(lower.X,top+lineHeight,lower.Width,lineHeight),color,centered);
                    } else TextRenderer.DrawText(g,line,f,lower,color,centered);
                }
            }
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); foreach(var pair in regions) if(pair.Value.Contains(e.Location)) { if(Chosen!=null) Chosen(pair.Key); break; } }
    }
}
