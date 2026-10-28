using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonitorLock {
    internal sealed class Hotkeys:IDisposable {
        readonly HashSet<int> raw=new HashSet<int>();
        readonly HashSet<int> suppressed=new HashSet<int>();
        readonly HashSet<string> latched=new HashSet<string>();
        readonly HashSet<int> recording=new HashSet<int>();
        Native.HookProc callback;
        IntPtr hook;
        bool capturing, freshRecording=true;
        public List<Binding> Bindings=new List<Binding>();
        public Action<string,bool> Fired;
        public Action<int[]> Recorded;
        public static readonly int[] Emergency={17,18,19};
        public void Install() {
            callback=Callback;
            hook=Native.SetWindowsHookEx(13,callback,Native.GetModuleHandle(null),0);
            if(hook==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(),"전역 단축키 감지를 시작하지 못했습니다.");
        }
        public static int Normalize(int vk) {
            if(vk==160 || vk==161) return 16;
            if(vk==162 || vk==163) return 17;
            if(vk==164 || vk==165) return 18;
            return vk;
        }
        public static string KeyName(int key) {
            if(key==16) return "Shift"; if(key==17) return "Ctrl"; if(key==18) return "Alt";
            if(key==19) return "Pause"; if(key==32) return "Space";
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
        public void StartCapture() { capturing=true; recording.Clear(); freshRecording=true; Reset(); }
        public void StopCapture() { capturing=false; recording.Clear(); Reset(); }
        public void Reset() { raw.Clear(); suppressed.Clear(); latched.Clear(); }
        public void Reconcile() {
            if(capturing) return;
            // Suppressed keys may never update Windows' asynchronous state. Their hook key-up is authoritative.
            foreach(int k in raw.Where(k=>!suppressed.Contains(k)).ToArray()) if((Native.GetAsyncKeyState(k)&0x8000)==0) Feed(k,false);
        }
        IntPtr Callback(int code,IntPtr wp,IntPtr lp) {
            if(code<0) return Native.CallNextHookEx(hook,code,wp,lp);
            try {
                int msg=wp.ToInt32();
                if(msg==0x100 || msg==0x104 || msg==0x101 || msg==0x105) {
                    var data=(Native.KeyboardData)Marshal.PtrToStructure(lp,typeof(Native.KeyboardData));
                    if(Feed((int)data.Vk,msg==0x100 || msg==0x104)) return new IntPtr(1);
                }
            } catch(Exception e) { Storage.Log("Keyboard: "+e); }
            return Native.CallNextHookEx(hook,code,wp,lp);
        }
        // Separate from the native callback so matching can be exercised without sending system input.
        public bool Feed(int key,bool down) {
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
        public void Dispose() { if(hook!=IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook=IntPtr.Zero; } }
    }
}
