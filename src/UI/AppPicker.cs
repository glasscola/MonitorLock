using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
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
            Load+=delegate { float f=Theme.Scale(this); list.Columns[0].Width=(int)(300*f); list.Columns[1].Width=(int)(270*f); Fill(); };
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
}
