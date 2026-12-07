using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace MonitorLock {
    // Runs the logic tests (--self-test). Tests are grouped by area in the other files of this folder.
    internal static partial class SelfTests {
        public static int Run(string reportPath) {
            var results=new List<string>(); int failed=0;
            Action<string,Action> test=delegate(string name,Action body) { try { body(); results.Add("PASS "+name); } catch(Exception e) { failed++; results.Add("FAIL "+name+": "+e.Message); } };
            InputAndDisplayTests(test);
            GameTests(test);
            PresetTests(test);
            BarrierTests(test);
            PackagingTests(test);
            results.Add("RESULT: "+(results.Count-failed)+" passed, "+failed+" failed");
            File.WriteAllLines(String.IsNullOrEmpty(reportPath)?Storage.FilePath("self-test.txt"):reportPath,results.ToArray()); return failed==0?0:1;
        }
        static void Assert(bool condition) { if(!condition) throw new Exception("Assertion failed"); }
        static void Assert(bool condition,string what) { if(!condition) throw new Exception("Assertion failed: "+what); }
        static bool WaitFor(Func<bool> condition) { var deadline=DateTime.UtcNow.AddSeconds(2); while(!condition()) { if(DateTime.UtcNow>deadline) return false; Thread.Sleep(20); } return true; }
        static MonitorInfo Fake(string id,int number,int x,int y,int w,int h) { return new MonitorInfo {Id=id,Key=id,Name=id,Gdi="",Number=number,Active=true,Bounds=new System.Drawing.Rectangle(x,y,w,h)}; }
    }
}
