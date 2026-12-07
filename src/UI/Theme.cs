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
        public static void Fit(Control host,Control child) { float factor=Scale(host); if(Math.Abs(factor-1)>0.01f) child.Scale(new SizeF(factor,factor)); }
        // Screen scale the form was laid out at (1.5 at 150%). With MonitorLock.exe.config Windows Forms tracks the DPI per
        // monitor and DeviceDpi is right. The single exe (v6) has no config: Windows Forms then reports 96 everywhere while
        // AutoScaleMode.Dpi still lays the form out at the system DPI, so use the system DPI as well.
        public static float Scale(Control c) { return (WinFormsTracksDpi?c.DeviceDpi:SystemDpi)/96f; }
        static readonly int SystemDpi=ReadSystemDpi();
        static readonly bool WinFormsTracksDpi=SystemDpi==96 || ProbeDeviceDpi()!=96;
        static int ProbeDeviceDpi() { using(var probe=new Control()) return probe.DeviceDpi; }
        static int ReadSystemDpi() { try { using(var g=Graphics.FromHwnd(IntPtr.Zero)) return (int)Math.Round(g.DpiX); } catch { return 96; } }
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
}
