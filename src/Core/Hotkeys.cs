using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    // Hooks run on a dedicated thread so a busy UI (painting, display changes) never delays system input.
    internal sealed class Hotkeys:IDisposable {
        readonly object sync=new object();
        readonly HashSet<int> raw=new HashSet<int>();
        readonly HashSet<int> suppressed=new HashSet<int>();
        readonly HashSet<string> latched=new HashSet<string>();
        readonly HashSet<int> recording=new HashSet<int>();
        Native.HookProc keyboardCallback, mouseCallback;
        IntPtr keyboardHook, mouseHook;
        Thread thread;
        uint threadId;
        volatile bool mouseWanted;
        bool capturing, freshRecording=true;
        public List<Binding> Bindings=new List<Binding>();
        public Action<string,bool> Fired;
        public Action<int[]> Recorded;
        public static readonly int[] Emergency={17,18,19};
        const uint WakeMessage=0x8001;
        public bool MouseHookActive { get { return mouseHook!=IntPtr.Zero; } }
        // No-entry monitors (v5). Replaced as whole arrays so the hook thread always reads a consistent pair.
        sealed class Walls { public Rectangle[] Blocked, Allowed; }
        volatile Walls walls=new Walls {Blocked=new Rectangle[0],Allowed=new Rectangle[0]};
        public bool BarriersActive { get { return walls.Blocked.Length>0; } }
        public void SetBarriers(IList<Rectangle> blocked,IList<Rectangle> allowed) {
            var next=new Walls {Blocked=blocked==null||allowed==null||allowed.Count==0?new Rectangle[0]:blocked.ToArray(),Allowed=allowed==null?new Rectangle[0]:allowed.ToArray()};
            var current=walls;
            if(current.Blocked.SequenceEqual(next.Blocked) && current.Allowed.SequenceEqual(next.Allowed)) return;
            walls=next; RefreshMouseNeed(true);
        }
        public bool Active { get { return keyboardHook!=IntPtr.Zero; } }
        // Win32 error of the last failed keyboard hook installation, 0 when it worked.
        public int LastError { get; private set; }
        // Self test only: the next N hook installations fail as if Windows refused them.
        internal static int FailForTest;
        // Windows can briefly refuse the hook (for example while the session is switching), so it is tried a few times.
        // Returns false instead of throwing; the caller retries later and the app keeps working without hotkeys meanwhile.
        public bool Install(int attempts=3) {
            if(Active) return true;
            var ready=new ManualResetEvent(false); bool ok=false;
            thread=new Thread(delegate() {
                try {
                    Native.Msg first; Native.PeekMessage(out first,IntPtr.Zero,0,0,0); // creates the thread message queue
                    keyboardCallback=KeyboardCallback; mouseCallback=MouseCallback;
                    for(int i=0;i<attempts && keyboardHook==IntPtr.Zero;i++) {
                        if(i>0) Thread.Sleep(300);
                        if(FailForTest>0) { FailForTest--; LastError=5; continue; }
                        keyboardHook=Native.SetWindowsHookEx(13,keyboardCallback,Native.GetModuleHandle(null),0);
                        if(keyboardHook==IntPtr.Zero) LastError=Marshal.GetLastWin32Error();
                    }
                    if(keyboardHook==IntPtr.Zero) { ready.Set(); return; }
                    LastError=0; threadId=Native.GetCurrentThreadId(); ok=true;
                    UpdateMouseHook();
                } catch(Exception e) { Storage.Log("Input thread: "+e); ready.Set(); return; }
                ready.Set();
                Native.Msg msg;
                while(Native.GetMessage(out msg,IntPtr.Zero,0,0)>0) { if(msg.Message==WakeMessage) UpdateMouseHook(); }
                if(mouseHook!=IntPtr.Zero) { Native.UnhookWindowsHookEx(mouseHook); mouseHook=IntPtr.Zero; }
                if(keyboardHook!=IntPtr.Zero) { Native.UnhookWindowsHookEx(keyboardHook); keyboardHook=IntPtr.Zero; }
            });
            thread.IsBackground=true; thread.Name="MonitorLock input"; thread.Priority=ThreadPriority.AboveNormal;
            RefreshMouseNeed(false);
            thread.Start(); ready.WaitOne();
            return ok;
        }
        public static bool IsMouse(int key) { return key==4 || key==5 || key==6; }
        public static int Normalize(int vk) {
            if(vk==160 || vk==161) return 16;
            if(vk==162 || vk==163) return 17;
            if(vk==164 || vk==165) return 18;
            return vk;
        }
        public static string KeyName(int key) {
            if(key==16) return "Shift"; if(key==17) return "Ctrl"; if(key==18) return "Alt";
            if(key==19) return "Pause"; if(key==32) return "Space";
            if(key==4) return "마우스 휠 버튼"; if(key==5) return "마우스 뒤로 버튼"; if(key==6) return "마우스 앞으로 버튼";
            if(key>=48 && key<=57) return ((char)key).ToString();
            return ((Keys)key).ToString();
        }
        public static int[] Canonical(IEnumerable<int> keys) { return keys.Select(Normalize).Distinct().OrderBy(k=>(k==17?0:k==18?1:k==16?2:k>=112&&k<=135?3:10)).ThenBy(k=>k).ToArray(); }
        public static string Text(int[] keys) { return keys==null || keys.Length==0?"미지정":String.Join(" + ",Canonical(keys).Select(KeyName).ToArray()); }
        public static bool Overlaps(int[] a,int[] b) { return a.Length>0 && b.Length>0 && (a.All(b.Contains) || b.All(a.Contains)); }
        public static string Validate(int[] keys,string action,IEnumerable<Binding> bindings) {
            if(keys.Length==0) return null;
            if(keys.Length>3) return "키는 최대 3개까지 등록할 수 있습니다.";
            if(keys.Any(k=>k==91 || k==92) || (keys.Contains(17)&&keys.Contains(18)&&keys.Contains(46))) return "Windows에서 사용하는 시스템 키 조합은 등록할 수 없습니다.";
            if(Overlaps(keys,Emergency)) return "긴급 해제 키 Ctrl + Alt + Pause와 겹칩니다.";
            var conflict=bindings.FirstOrDefault(b=>b.Action!=action && Overlaps(keys,b.Keys));
            return conflict==null?null:"다른 단축키("+Text(conflict.Keys)+")와 겹칩니다. 먼저 해당 단축키를 변경하세요.";
        }
        // The UI owns its settings list. The hook thread only ever reads this private copy.
        public void SetBindings(IEnumerable<Binding> bindings) {
            lock(sync) Bindings=bindings.Where(b=>b!=null).Select(b=>new Binding(b.Action,(b.Keys??new int[0]).ToArray())).ToList();
            RefreshMouseNeed(true);
        }
        public void StartCapture() { lock(sync) { capturing=true; recording.Clear(); freshRecording=true; ResetState(); } RefreshMouseNeed(true); }
        public void StopCapture() { lock(sync) { capturing=false; recording.Clear(); ResetState(); } RefreshMouseNeed(true); }
        public void Reset() { lock(sync) ResetState(); }
        void ResetState() { raw.Clear(); suppressed.Clear(); latched.Clear(); }
        public void Reconcile() {
            lock(sync) {
                if(capturing) return;
                // Suppressed keys may never update Windows' asynchronous state. Their hook key-up is authoritative.
                foreach(int k in raw.Where(k=>!suppressed.Contains(k)).ToArray()) if((Native.GetAsyncKeyState(k)&0x8000)==0) Feed(k,false);
            }
        }
        // The mouse hook sees every mouse movement, so it is only installed while a mouse button is bound, being recorded, or a monitor is blocked.
        void RefreshMouseNeed(bool wake) {
            lock(sync) mouseWanted=capturing || walls.Blocked.Length>0 || Bindings.Any(b=>b.Keys!=null && b.Keys.Any(IsMouse));
            if(wake && threadId!=0) Native.PostThreadMessage(threadId,WakeMessage,IntPtr.Zero,IntPtr.Zero);
        }
        void UpdateMouseHook() {
            if(mouseWanted && mouseHook==IntPtr.Zero) {
                mouseHook=Native.SetWindowsHookEx(14,mouseCallback,Native.GetModuleHandle(null),0);
                if(mouseHook==IntPtr.Zero) Storage.Log("Mouse hook: "+Marshal.GetLastWin32Error());
            } else if(!mouseWanted && mouseHook!=IntPtr.Zero) { Native.UnhookWindowsHookEx(mouseHook); mouseHook=IntPtr.Zero; }
        }
        IntPtr KeyboardCallback(int code,IntPtr wp,IntPtr lp) {
            if(code<0) return Native.CallNextHookEx(keyboardHook,code,wp,lp);
            try {
                int msg=wp.ToInt32();
                if(msg==0x100 || msg==0x104 || msg==0x101 || msg==0x105) {
                    var data=(Native.KeyboardData)Marshal.PtrToStructure(lp,typeof(Native.KeyboardData));
                    if(Feed((int)data.Vk,msg==0x100 || msg==0x104)) return new IntPtr(1);
                }
            } catch(Exception e) { Storage.Log("Keyboard: "+e); }
            return Native.CallNextHookEx(keyboardHook,code,wp,lp);
        }
        IntPtr MouseCallback(int code,IntPtr wp,IntPtr lp) {
            if(code<0) return Native.CallNextHookEx(mouseHook,code,wp,lp);
            int msg=wp.ToInt32();
            if(msg==0x200) {
                var w=walls;
                if(w.Blocked.Length>0) {
                    try {
                        var data=(Native.MouseData)Marshal.PtrToStructure(lp,typeof(Native.MouseData));
                        Native.Point now; Native.GetCursorPos(out now);
                        var to=new Point(data.Pt.X,data.Pt.Y); var from=new Point(now.X,now.Y);
                        if(!ClippedAway(w.Blocked)) {
                            var go=Barrier.Resolve(from,to,w.Blocked,w.Allowed);
                            if(go!=to) { if(go!=from) Native.SetCursorPos(go.X,go.Y); return new IntPtr(1); }
                        }
                    } catch(Exception e) { Storage.Log("Barrier: "+e); }
                }
                return Native.CallNextHookEx(mouseHook,code,wp,lp);
            }
            // Wheel passes straight through: only middle (0x207/0x208) and side buttons (0x20B/0x20C) are inspected.
            if(msg==0x207 || msg==0x208 || msg==0x20B || msg==0x20C) {
                try {
                    int key=4;
                    if(msg==0x20B || msg==0x20C) {
                        var data=(Native.MouseData)Marshal.PtrToStructure(lp,typeof(Native.MouseData));
                        int button=(int)(data.Data>>16); key=button==1?5:button==2?6:0;
                    }
                    if(key!=0 && Feed(key,msg==0x207 || msg==0x20B)) return new IntPtr(1);
                } catch(Exception e) { Storage.Log("Mouse: "+e); }
            }
            return Native.CallNextHookEx(mouseHook,code,wp,lp);
        }
        // A program (MonitorLock's own lock or a game) already confines the cursor away from every blocked screen:
        // then the hook stays out of the way, so the game keeps receiving all movement.
        static bool ClippedAway(Rectangle[] blocked) {
            Native.Rect r; if(!Native.GetClipCursor(out r)) return false;
            var clip=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
            return !blocked.Any(b=>b.IntersectsWith(clip));
        }
        // Separate from the native callback so matching can be exercised without sending system input.
        public bool Feed(int key,bool down) {
            lock(sync) {
                bool repeat=down && raw.Contains(key);
                if(down) raw.Add(key); else raw.Remove(key);
                var held=new HashSet<int>(raw.Select(Normalize));
                if(down && Emergency.All(held.Contains) && !repeat) { if(Fired!=null) Fired("emergency",true); return true; }
                if(capturing) {
                    if(down && !repeat) {
                        if(freshRecording) { recording.Clear(); freshRecording=false; }
                        recording.Add(Normalize(key)); if(Recorded!=null) Recorded(Canonical(recording));
                    }
                    if(held.Count==0) freshRecording=true;
                    return true;
                }
                bool swallow=suppressed.Contains(key);
                if(!down) suppressed.Remove(key);
                foreach(var b in Bindings) {
                    if(b.Keys==null || b.Keys.Length==0) continue;
                    bool all=b.Keys.All(held.Contains);
                    if(!all && latched.Remove(b.Action) && b.Action=="temporary" && Fired!=null) Fired(b.Action,false);
                    if(down && !repeat && all && b.Keys.Length==held.Count && !latched.Contains(b.Action)) {
                        latched.Add(b.Action); suppressed.Add(key); swallow=true;
                        if(Fired!=null) Fired(b.Action,true);
                    }
                }
                return swallow;
            }
        }
        public void Dispose() {
            if(threadId!=0) { Native.PostThreadMessage(threadId,0x12,IntPtr.Zero,IntPtr.Zero); if(thread!=null) thread.Join(1000); threadId=0; }
        }
    }
}
