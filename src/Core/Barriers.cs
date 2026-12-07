using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MonitorLock {
    // Pure rules for no-entry monitors (v5), kept apart from Windows calls so the self test covers every layout.
    // "allowed" are the screens the cursor may use, "blocked" the screens it must not enter.
    internal static class Barrier {
        static bool Inside(IList<Rectangle> rects,Point p) { for(int i=0;i<rects.Count;i++) if(rects[i].Contains(p)) return true; return false; }
        static Rectangle Containing(IList<Rectangle> rects,Point p) { for(int i=0;i<rects.Count;i++) if(rects[i].Contains(p)) return rects[i]; return Rectangle.Empty; }
        static Point Clamp(Point p,Rectangle r) { return new Point(Math.Max(r.Left,Math.Min(r.Right-1,p.X)),Math.Max(r.Top,Math.Min(r.Bottom-1,p.Y))); }
        // Where the cursor may go when the mouse moves it from 'from' to 'to'.
        // A move that would leave the allowed screens keeps the part along the edge, so the cursor slides instead of sticking.
        public static Point Resolve(Point from,Point to,IList<Rectangle> blocked,IList<Rectangle> allowed) {
            if(blocked.Count==0 || allowed.Count==0 || Inside(allowed,to)) return to;
            // Already inside a blocked screen (it was just blocked, or a program moved the cursor there): leave it.
            if(Inside(blocked,from)) return Nearest(to,allowed);
            var home=Containing(allowed,from);
            if(home.IsEmpty) return to; // unknown position, for example during a display change: do not interfere
            // Candidates: up to the edge of the current screen, or only the horizontal / vertical part of the move
            // (which may continue onto a neighbouring allowed screen). The one that keeps the most movement wins.
            Point best=Clamp(to,home); long bestDistance=Distance(from,best);
            foreach(var c in new[]{new Point(to.X,from.Y),new Point(from.X,to.Y)}) {
                long d=Distance(from,c);
                if(d>bestDistance && Inside(allowed,c)) { best=c; bestDistance=d; }
            }
            return best;
        }
        static long Distance(Point a,Point b) { long dx=a.X-b.X, dy=a.Y-b.Y; return dx*dx+dy*dy; }
        public static Point Nearest(Point p,IList<Rectangle> allowed) {
            Point best=p; long bestDistance=long.MaxValue;
            foreach(var r in allowed) {
                var c=Clamp(p,r); long dx=c.X-p.X, dy=c.Y-p.Y, d=dx*dx+dy*dy;
                if(d<bestDistance) { bestDistance=d; best=c; }
            }
            return best;
        }
        static bool Touch(Rectangle a,Rectangle b) {
            bool sideBySide=(a.Right==b.Left || b.Right==a.Left) && Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top);
            bool stacked=(a.Bottom==b.Top || b.Bottom==a.Top) && Math.Min(a.Right,b.Right)>Math.Max(a.Left,b.Left);
            return sideBySide || stacked || a.IntersectsWith(b);
        }
        // Groups of allowed screens the cursor can move between. More than one group means a blocked screen cuts the desktop apart.
        public static List<List<int>> Islands(IList<Rectangle> allowed) {
            var groups=new List<List<int>>(); var seen=new bool[allowed.Count];
            for(int start=0;start<allowed.Count;start++) {
                if(seen[start]) continue;
                var group=new List<int>(); var queue=new Queue<int>(); queue.Enqueue(start); seen[start]=true;
                while(queue.Count>0) {
                    int i=queue.Dequeue(); group.Add(i);
                    for(int j=0;j<allowed.Count;j++) if(!seen[j] && Touch(allowed[i],allowed[j])) { seen[j]=true; queue.Enqueue(j); }
                }
                groups.Add(group);
            }
            return groups;
        }
        // Allowed screens that cannot be reached by mouse from the screen holding 'from'.
        public static List<int> Unreachable(IList<Rectangle> allowed,Point from) {
            var groups=Islands(allowed);
            if(groups.Count<2) return new List<int>();
            var home=groups.FirstOrDefault(g=>g.Any(i=>allowed[i].Contains(from)))??groups.OrderByDescending(g=>g.Count).First();
            return groups.Where(g=>g!=home).SelectMany(g=>g).OrderBy(i=>i).ToList();
        }
    }
}
