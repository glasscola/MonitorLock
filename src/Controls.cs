using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
    internal static class Theme {
        public static readonly Color Background=Color.FromArgb(15,20,30), Card=Color.FromArgb(24,32,46), Muted=Color.FromArgb(156,173,194), Text=Color.FromArgb(236,243,250), Accent=Color.FromArgb(72,218,188), Border=Color.FromArgb(45,59,79);
        public static Font Font(float size,FontStyle style) { return new Font("맑은 고딕",size,style); }
        public static Label Label(string text,float size,Color color) { return new Label {Text=text,Font=Font(size,FontStyle.Regular),ForeColor=color,AutoSize=true,UseCompatibleTextRendering=true,BackColor=Color.Transparent,Margin=new Padding(0,0,0,8)}; }
        public static Button Button(string text,bool primary) {
            var b=new Button { Text=text,AutoSize=true,MinimumSize=new Size(108,36),Height=38,Padding=new Padding(12,3,12,3),FlatStyle=FlatStyle.Flat,BackColor=primary?Accent:Color.FromArgb(35,47,65),ForeColor=primary?Background:Text,Font=Font(10,FontStyle.Bold),Cursor=Cursors.Hand,Margin=new Padding(0,0,8,0),UseVisualStyleBackColor=false };
            b.FlatAppearance.BorderSize=primary?0:1; b.FlatAppearance.BorderColor=Border; return b;
        }
        public static void SetupForm(Form f) { f.BackColor=Background; f.ForeColor=Text; f.Font=Font(10,FontStyle.Regular); f.AutoScaleMode=AutoScaleMode.Dpi; f.AutoScaleDimensions=new SizeF(96,96); f.Icon=Program.AppIcon; }
        public static void Round(Graphics g,Rectangle r,int radius,Color fill,Color stroke) {
            using(var p=new GraphicsPath()) {
                int d=radius*2; p.AddArc(r.Left,r.Top,d,d,180,90); p.AddArc(r.Right-d,r.Top,d,d,270,90); p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.Left,r.Bottom-d,d,d,90,90); p.CloseFigure();
                using(var b=new SolidBrush(fill)) g.FillPath(b,p);
                using(var pen=new Pen(stroke,2)) g.DrawPath(pen,p);
            }
        }
    }
    internal class MonitorMap:Control {
        public List<MonitorInfo> Monitors=new List<MonitorInfo>();
        public string Selected="", Locked="";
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
                regions[m]=r; bool sel=m.Id==Selected;
                Theme.Round(g,r,8,sel?Color.FromArgb(26,64,64):Color.FromArgb(30,42,59),sel?Theme.Accent:Theme.Border);
                var inner=Rectangle.Inflate(r,-6,-4);
                using(var f=Theme.Font(m.Active?19:11,FontStyle.Bold)) TextRenderer.DrawText(g,m.Number.ToString()+(m.Id==Locked?"  · 잠금":""),f,new Rectangle(inner.X,inner.Y,inner.Width,Math.Max(24,inner.Height/2)),sel?Theme.Accent:Theme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                string label=(MonitorName==null?m.Name:MonitorName(m))+(m.Active?"":" · 표시 해제");
                using(var f=Theme.Font(9,FontStyle.Regular)) TextRenderer.DrawText(g,label,f,new Rectangle(inner.X,inner.Y+inner.Height/2,inner.Width,inner.Height/2),Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); foreach(var pair in regions) if(pair.Value.Contains(e.Location)) { if(Chosen!=null) Chosen(pair.Key); break; } }
    }
    internal class RecordDialog:Form {
        readonly Hotkeys keys;
        readonly string action;
        readonly List<Binding> bindings;
        readonly Label display,error;
        readonly Button save;
        public int[] Result;
        public RecordDialog(Hotkeys keys,string action,string title,List<Binding> bindings) {
            this.keys=keys; this.action=action; this.bindings=bindings;
            Theme.SetupForm(this); Text="단축키 설정 · "+title; ClientSize=new Size(530,300); FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
            var titleLabel=Theme.Label(title,15,Theme.Text); titleLabel.Location=new Point(24,22); Controls.Add(titleLabel);
            var hint=Theme.Label("키를 동시에 누른 뒤 모두 떼세요. 최대 3개까지 가능합니다.",10,Theme.Muted); hint.Location=new Point(24,62); hint.MaximumSize=new Size(480,0); Controls.Add(hint);
            display=Theme.Label("키 입력 대기 중…",20,Theme.Accent); display.Location=new Point(24,118); display.MaximumSize=new Size(480,52); Controls.Add(display);
            error=Theme.Label("",9,Color.FromArgb(255,166,145)); error.AutoSize=false; error.Bounds=new Rectangle(24,173,480,62); Controls.Add(error);
            save=Theme.Button("저장",true); save.Location=new Point(275,246); save.Enabled=false; save.Click+=delegate { DialogResult=DialogResult.OK; Close(); }; Controls.Add(save);
            var cancel=Theme.Button("취소",false); cancel.Location=new Point(391,246); cancel.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            Shown+=delegate { keys.Recorded=OnRecorded; keys.StartCapture(); };
            FormClosed+=delegate { keys.StopCapture(); keys.Recorded=null; };
        }
        void OnRecorded(int[] captured) {
            if(IsDisposed) return;
            BeginInvoke((Action)delegate { if(IsDisposed)return; Result=captured; display.Text=Hotkeys.Text(captured); string problem=Hotkeys.Validate(captured,action,bindings); error.Text=problem??"일반 문자 키는 게임이나 다른 프로그램의 입력과 겹칠 수 있습니다."; save.Enabled=problem==null; });
        }
    }
    internal class ConfirmDisplay:Form {
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        readonly Label countdown;
        int remaining=15;
        public ConfirmDisplay() {
            Theme.SetupForm(this); Text="화면 설정 확인"; ClientSize=new Size(490,210); StartPosition=FormStartPosition.CenterScreen; FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false; TopMost=true;
            var title=Theme.Label("이 화면 설정을 유지할까요?",16,Theme.Text); title.Location=new Point(24,24); Controls.Add(title);
            countdown=Theme.Label("15초 후 이전 화면 구성으로 돌아갑니다.",11,Theme.Muted); countdown.Location=new Point(24,76); Controls.Add(countdown);
            var yes=Theme.Button("유지",true); yes.Location=new Point(230,143); yes.Click+=delegate { DialogResult=DialogResult.OK; Close(); }; Controls.Add(yes);
            var no=Theme.Button("되돌리기",false); no.Location=new Point(350,143); no.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(no);
            AcceptButton=yes; CancelButton=no;
            timer.Interval=1000; timer.Tick+=delegate { remaining--; countdown.Text=remaining+"초 후 이전 화면 구성으로 돌아갑니다."; if(remaining<=0) { DialogResult=DialogResult.Cancel; Close(); } };
            Shown+=delegate { timer.Start(); }; FormClosed+=delegate { timer.Dispose(); };
        }
    }
}
