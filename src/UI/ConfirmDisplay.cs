using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MonitorLock {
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
