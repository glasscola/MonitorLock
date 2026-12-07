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
        public static void Finish(Form f) { f.ResumeLayout(false); f.PerformLayout(); }
        // Rows built after the form has scaled need the same DPI factor applied by hand.
        public static void Fit(Control host,Control child) { float factor=host.DeviceDpi/96f; if(Math.Abs(factor-1)>0.01f) child.Scale(new SizeF(factor,factor)); }
        // Layout stays suspended until Finish, so WinForms scales the finished layout to the screen DPI (as designer code does).
        public static void SetupForm(Form f) { f.SuspendLayout(); f.BackColor=Background; f.ForeColor=Text; f.Font=Font(10,FontStyle.Regular); f.AutoScaleMode=AutoScaleMode.Dpi; f.AutoScaleDimensions=new SizeF(96,96); f.Icon=Program.AppIcon; }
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
            var hint=Theme.Label("키나 마우스 휠·옆 버튼을 동시에 누른 뒤 모두 떼세요. 최대 3개까지 가능합니다.",10,Theme.Muted); hint.Location=new Point(24,62); hint.MaximumSize=new Size(480,0); Controls.Add(hint);
            display=Theme.Label("키 입력 대기 중…",20,Theme.Accent); display.Location=new Point(24,118); display.MaximumSize=new Size(480,52); Controls.Add(display);
            error=Theme.Label("",9,Color.FromArgb(255,166,145)); error.AutoSize=false; error.Bounds=new Rectangle(24,173,480,62); Controls.Add(error);
            save=Theme.Button("저장",true); save.Location=new Point(275,246); save.Enabled=false; save.Click+=delegate { DialogResult=DialogResult.OK; Close(); }; Controls.Add(save);
            var cancel=Theme.Button("취소",false); cancel.Location=new Point(391,246); cancel.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            Shown+=delegate { keys.Recorded=OnRecorded; keys.StartCapture(); };
            FormClosed+=delegate { keys.StopCapture(); keys.Recorded=null; };
            Theme.Finish(this);
        }
        void OnRecorded(int[] captured) {
            if(IsDisposed) return;
            BeginInvoke((Action)delegate { if(IsDisposed)return; Result=captured; display.Text=Hotkeys.Text(captured); string problem=Hotkeys.Validate(captured,action,bindings); error.Text=problem??(captured.Any(Hotkeys.IsMouse)?"등록한 마우스 버튼은 다른 프로그램에 전달되지 않습니다. (예: 브라우저의 뒤로/앞으로)":"일반 문자 키는 게임이나 다른 프로그램의 입력과 겹칠 수 있습니다."); save.Enabled=problem==null; });
        }
    }
    // Lists running programs with a visible window, most recently used first.
    internal class AppPicker:Form {
        readonly ListView list;
        readonly ImageList images=new ImageList {ImageSize=new Size(24,24),ColorDepth=ColorDepth.Depth32Bit};
        readonly HashSet<string> registered;
        readonly Button add;
        public AppWindow Result;
        public AppPicker(IEnumerable<string> registeredExe) {
            registered=new HashSet<string>(registeredExe,StringComparer.OrdinalIgnoreCase);
            Theme.SetupForm(this); Text="자동 잠금할 게임 선택"; ClientSize=new Size(640,480); FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
            var title=Theme.Label("실행 중인 프로그램",15,Theme.Text); title.Location=new Point(24,20); Controls.Add(title);
            var hint=Theme.Label("게임을 먼저 실행한 뒤 고르세요. 최근에 사용한 창이 위에 있고, 이미 등록한 프로그램은 표시하지 않습니다.",9.5f,Theme.Muted); hint.Location=new Point(24,58); hint.MaximumSize=new Size(592,0); Controls.Add(hint);
            list=new ListView {View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,Bounds=new Rectangle(24,104,592,300),BackColor=Theme.Card,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,SmallImageList=images,Font=Theme.Font(10,FontStyle.Regular),ShowItemToolTips=true};
            list.Columns.Add("프로그램",250); list.Columns.Add("창 제목",320);
            list.SelectedIndexChanged+=delegate { add.Enabled=Chosen()!=null; };
            list.DoubleClick+=delegate { Accept(); };
            Controls.Add(list);
            var reload=Theme.Button("새로고침",false); reload.Location=new Point(24,420); reload.Click+=delegate { Fill(); }; Controls.Add(reload);
            add=Theme.Button("추가",true); add.Location=new Point(392,420); add.Enabled=false; add.Click+=delegate { Accept(); }; Controls.Add(add);
            var cancel=Theme.Button("취소",false); cancel.Location=new Point(508,420); cancel.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            CancelButton=cancel;
            Load+=delegate { float f=DeviceDpi/96f; list.Columns[0].Width=(int)(300*f); list.Columns[1].Width=(int)(270*f); Fill(); };
            FormClosed+=delegate { images.Dispose(); };
            Theme.Finish(this);
        }
        void Fill() {
            list.BeginUpdate(); list.Items.Clear(); images.Images.Clear();
            foreach(var app in WindowTools.Applications().Where(a=>!registered.Contains(a.Exe))) {
                images.Images.Add(WindowTools.IconFor(app.Path));
                var item=new ListViewItem(new[]{WindowTools.ProgramName(app.Path,app.Exe)+"  ("+app.Exe+")",app.Title},images.Images.Count-1) {Tag=app,ToolTipText=app.Path.Length>0?app.Path:app.Exe};
                list.Items.Add(item);
            }
            if(list.Items.Count==0) list.Items.Add(new ListViewItem(new[]{"표시할 프로그램이 없습니다. 게임을 실행한 뒤 새로고침을 누르세요.",""}));
            list.EndUpdate(); add.Enabled=false;
        }
        AppWindow Chosen() { return list.SelectedItems.Count==0?null:list.SelectedItems[0].Tag as AppWindow; }
        void Accept() { var app=Chosen(); if(app==null) return; Result=app; DialogResult=DialogResult.OK; Close(); }
    }
    // Choose the name, the monitors to turn on and the primary monitor of a display preset.
    internal class PresetDialog:Form {
        readonly TextBox name;
        readonly List<CheckBox> checks=new List<CheckBox>();
        readonly List<RadioButton> primaries=new List<RadioButton>();
        readonly List<MonitorInfo> monitors;
        readonly Button save;
        public string ResultName, ResultPrimary;
        public List<string> ResultChecked;
        public PresetDialog(List<MonitorInfo> monitors,Func<MonitorInfo,string> display,string title,string initialName,ICollection<string> initialChecked,string initialPrimary) {
            this.monitors=monitors;
            Theme.SetupForm(this); Text="화면 구성 즐겨찾기"; ClientSize=new Size(580,290+monitors.Count*44); FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
            var titleLabel=Theme.Label(title,15,Theme.Text); titleLabel.Location=new Point(24,20); Controls.Add(titleLabel);
            var hint=Theme.Label("켤 모니터와 주 모니터를 고르세요. 지금 켜져 있는 모니터는 현재 위치 그대로, 꺼져 있는 모니터는 오른쪽에 붙여 저장합니다.",9.5f,Theme.Muted); hint.Location=new Point(24,58); hint.MaximumSize=new Size(530,0); Controls.Add(hint);
            var nameLabel=Theme.Label("이름",10,Theme.Text); nameLabel.Location=new Point(24,118); Controls.Add(nameLabel);
            name=new TextBox {Location=new Point(84,113),Width=260,BackColor=Theme.Card,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,Font=Theme.Font(11,FontStyle.Regular),MaxLength=24,Text=initialName}; Controls.Add(name);
            var example=Theme.Label("예: 작업용, 게임용, TV용",9,Theme.Muted); example.Location=new Point(356,118); Controls.Add(example);
            int y=168;
            foreach(var m in monitors) {
                var check=new CheckBox {Text=m.Number+"번 · "+display(m)+(m.Active&&!m.Bounds.IsEmpty?"  ("+m.Bounds.Width+" × "+m.Bounds.Height+")":"  (지금 꺼짐)"),Location=new Point(24,y),AutoSize=true,ForeColor=Theme.Text,Checked=initialChecked.Contains(m.Id)};
                var primary=new RadioButton {Text="주 모니터",Location=new Point(440,y),AutoSize=true,ForeColor=Theme.Text,Checked=m.Id==initialPrimary};
                check.CheckedChanged+=delegate { Sync(); }; primary.CheckedChanged+=delegate { Sync(); };
                checks.Add(check); primaries.Add(primary); Controls.Add(check); Controls.Add(primary); y+=44;
            }
            name.TextChanged+=delegate { Sync(); };
            save=Theme.Button("저장",true); save.Location=new Point(326,y+36); save.Click+=delegate { Accept(); }; Controls.Add(save);
            var cancel=Theme.Button("취소",false); cancel.Location=new Point(442,y+36); cancel.Click+=delegate { DialogResult=DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            AcceptButton=save; CancelButton=cancel;
            Sync();
            Theme.Finish(this);
        }
        // The primary must be one of the checked monitors; saving needs a name and at least one monitor.
        void Sync() {
            for(int i=0;i<checks.Count;i++) { primaries[i].Enabled=checks[i].Checked; if(!checks[i].Checked && primaries[i].Checked) primaries[i].Checked=false; }
            if(!primaries.Any(r=>r.Checked)) { int first=checks.FindIndex(c=>c.Checked); if(first>=0) primaries[first].Checked=true; }
            save.Enabled=name.Text.Trim().Length>0 && checks.Any(c=>c.Checked);
        }
        void Accept() {
            ResultName=name.Text.Trim();
            ResultChecked=monitors.Where((m,i)=>checks[i].Checked).Select(m=>m.Id).ToList();
            int p=primaries.FindIndex(r=>r.Checked); ResultPrimary=p>=0?monitors[p].Id:ResultChecked.FirstOrDefault();
            DialogResult=DialogResult.OK; Close();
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
            Theme.Finish(this);
        }
    }
}
