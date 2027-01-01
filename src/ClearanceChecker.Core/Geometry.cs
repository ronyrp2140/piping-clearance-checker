using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ClearanceChecker.Core
{
    public readonly struct V
    {
        public readonly double X, Y, Z;
        public V(double x, double y, double z) { Check.Finite(x); Check.Finite(y); Check.Finite(z); X=x; Y=y; Z=z; }
        public static V operator +(V a,V b) => new V(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b) => new V(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,double b) => new V(a.X*b,a.Y*b,a.Z*b);
        public double Dot(V b) => X*b.X+Y*b.Y+Z*b.Z;
        public V Cross(V b) => new V(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        public double Norm2 => Dot(this);
        public double Axis(int axis) => axis==0 ? X : axis==1 ? Y : Z;
        public static V Transform(V p, Array matrix, double scale)
        {
            int k=matrix.GetLowerBound(0); var m=Enumerable.Range(k,16).Select(i=>Convert.ToDouble(matrix.GetValue(i))).ToArray();
            double w=m[3]*p.X+m[7]*p.Y+m[11]*p.Z+m[15];
            if (Math.Abs(w)<1e-15) throw new ArgumentException("Invalid fragment transform.");
            return new V((m[0]*p.X+m[4]*p.Y+m[8]*p.Z+m[12])*scale/w,(m[1]*p.X+m[5]*p.Y+m[9]*p.Z+m[13])*scale/w,(m[2]*p.X+m[6]*p.Y+m[10]*p.Z+m[14])*scale/w);
        }
    }
    public readonly struct Box
    {
        public readonly V Min, Max;
        public Box(V min,V max) { if(min.X>max.X||min.Y>max.Y||min.Z>max.Z) throw new ArgumentException("Inverted box."); Min=min; Max=max; }
        public static Box Union(Box a,Box b) => new Box(new V(Math.Min(a.Min.X,b.Min.X),Math.Min(a.Min.Y,b.Min.Y),Math.Min(a.Min.Z,b.Min.Z)),new V(Math.Max(a.Max.X,b.Max.X),Math.Max(a.Max.Y,b.Max.Y),Math.Max(a.Max.Z,b.Max.Z)));
        public double Distance(Box b)
        {
            double x=Math.Max(0,Math.Max(Min.X-b.Max.X,b.Min.X-Max.X)), y=Math.Max(0,Math.Max(Min.Y-b.Max.Y,b.Min.Y-Max.Y)), z=Math.Max(0,Math.Max(Min.Z-b.Max.Z,b.Min.Z-Max.Z));
            return Math.Sqrt(x*x+y*y+z*z);
        }
        public V Center => Min+(Max-Min)*0.5;
        public bool Contains(V p,double epsilon) => p.X>=Min.X-epsilon&&p.X<=Max.X+epsilon&&p.Y>=Min.Y-epsilon&&p.Y<=Max.Y+epsilon&&p.Z>=Min.Z-epsilon&&p.Z<=Max.Z+epsilon;
    }
    public readonly struct Tri
    {
        public readonly V A,B,C;
        public Tri(V a,V b,V c) { A=a; B=b; C=c; }
        public Box Bounds => Box.Union(new Box(A,A),Box.Union(new Box(B,B),new Box(C,C)));
    }
    public static class Distance
    {
        public static double PointSegment(V p,V a,V b)
        { V d=b-a; double l=d.Norm2; return (p-(a+d*(l==0 ? 0 : Math.Max(0,Math.Min(1,(p-a).Dot(d)/l))))).Norm2; }
        public static double Segments(V a,V b,V c,V d)
        {
            V u=b-a,v=d-c,w=a-c; double aa=u.Norm2,bb=u.Dot(v),cc=v.Norm2,dd=u.Dot(w),ee=v.Dot(w);
            if(aa<1e-30) return PointSegment(a,c,d); if(cc<1e-30) return PointSegment(c,a,b);
            double det=aa*cc-bb*bb, s=det>1e-15*aa*cc ? Math.Max(0,Math.Min(1,(bb*ee-cc*dd)/det)) : 0;
            double t=(bb*s+ee)/cc;
            if(t<0) {t=0; s=Math.Max(0,Math.Min(1,-dd/aa));} else if(t>1) {t=1; s=Math.Max(0,Math.Min(1,(bb-dd)/aa));}
            return (w+u*s-v*t).Norm2;
        }
        private static bool Interior(V p,Tri t)
        {
            V a=t.B-t.A,b=t.C-t.A,c=p-t.A; double aa=a.Dot(a),ab=a.Dot(b),bb=b.Dot(b),ac=a.Dot(c),bc=b.Dot(c),den=aa*bb-ab*ab;
            if(den<=1e-24*aa*bb) return false;
            double u=(bb*ac-ab*bc)/den,v=(aa*bc-ab*ac)/den;
            return u>=-1e-12 && v>=-1e-12 && u+v<=1+1e-12;
        }
        public static double PointTriangle(V p,Tri t)
        {
            V n=(t.B-t.A).Cross(t.C-t.A); double nn=n.Norm2;
            if(nn>0) { double d=(p-t.A).Dot(n); V q=p-n*(d/nn); if(Interior(q,t)) return d*d/nn; }
            return Math.Min(PointSegment(p,t.A,t.B),Math.Min(PointSegment(p,t.B,t.C),PointSegment(p,t.C,t.A)));
        }
        private static bool Pierce(V a,V b,Tri t)
        {
            V n=(t.B-t.A).Cross(t.C-t.A); double den=(b-a).Dot(n);
            if(Math.Abs(den)<1e-30) return false;
            double u=(t.A-a).Dot(n)/den; return u>=0&&u<=1&&Interior(a+(b-a)*u,t);
        }
        public static double Triangles(Tri a,Tri b)
        {
            V[] x={a.A,a.B,a.C},y={b.A,b.B,b.C}; double best=double.PositiveInfinity;
            for(int i=0;i<3;i++)
            {
                if(Pierce(x[i],x[(i+1)%3],b)||Pierce(y[i],y[(i+1)%3],a)) return 0;
                best=Math.Min(best,Math.Min(PointTriangle(x[i],b),PointTriangle(y[i],a)));
                for(int j=0;j<3;j++) best=Math.Min(best,Segments(x[i],x[(i+1)%3],y[j],y[(j+1)%3]));
            }
            return Math.Sqrt(Math.Max(0,best));
        }
    }
    /// <summary>Balanced bounding-volume tree. Querying never expands geometry into grid cells.</summary>
    public sealed class SpatialIndex
    {
        private sealed class Node { public Box Bounds; public Node Left,Right; public int[] Indices; }
        private readonly Node root;
        public SpatialIndex(IReadOnlyList<Box> boxes) { root=Build(boxes,Enumerable.Range(0,boxes.Count).ToArray()); }
        private static Node Build(IReadOnlyList<Box> boxes,int[] ids)
        {
            if(ids.Length==0) return null;
            Box bounds=boxes[ids[0]]; foreach(int i in ids.Skip(1)) bounds=Box.Union(bounds,boxes[i]);
            var node=new Node{Bounds=bounds}; if(ids.Length<=8) {node.Indices=ids; return node;}
            V span=bounds.Max-bounds.Min; int axis=span.X>=span.Y&&span.X>=span.Z ? 0 : span.Y>=span.Z ? 1 : 2;
            Array.Sort(ids,(a,b)=>{int c=boxes[a].Center.Axis(axis).CompareTo(boxes[b].Center.Axis(axis)); return c!=0 ? c : a.CompareTo(b);});
            int mid=ids.Length/2; node.Left=Build(boxes,ids.Take(mid).ToArray()); node.Right=Build(boxes,ids.Skip(mid).ToArray()); return node;
        }
        public IEnumerable<int> Query(Box bounds,double radius) { Check.Nonnegative(radius); return Query(root,bounds,radius); }
        private static IEnumerable<int> Query(Node node,Box bounds,double radius)
        {
            if(node==null||node.Bounds.Distance(bounds)>radius) yield break;
            if(node.Indices!=null) { foreach(int i in node.Indices) yield return i; }
            else {foreach(int i in Query(node.Left,bounds,radius)) yield return i; foreach(int i in Query(node.Right,bounds,radius)) yield return i;}
        }
    }
    public sealed class Mesh
    {
        private readonly Tri[] triangles;
        private readonly SpatialIndex index;
        private readonly Lazy<V[]> representatives;
        public bool ClosedSolid {get;}
        public int Count => triangles.Length;
        public Mesh(IEnumerable<Tri> triangles,bool closedSolid=false)
        {
            this.triangles=triangles.ToArray(); ClosedSolid=closedSolid; index=new SpatialIndex(this.triangles.Select(t=>t.Bounds).ToArray());representatives=new Lazy<V[]>(ShellRepresentatives,true);
        }
        private V[] ShellRepresentatives()
        {
            var parent=Enumerable.Range(0,Count).ToArray();var vertices=new Dictionary<V,int>();
            int Root(int i){while(parent[i]!=i){parent[i]=parent[parent[i]];i=parent[i];}return i;}
            for(int i=0;i<Count;i++)foreach(var vertex in new[]{triangles[i].A,triangles[i].B,triangles[i].C}){if(vertices.TryGetValue(vertex,out int j))parent[Root(i)]=Root(j);else vertices.Add(vertex,i);}
            return Enumerable.Range(0,Count).GroupBy(Root).Select(g=>triangles[g.First()].A).ToArray();
        }
        private bool Contains(V origin,CancellationToken token)
        {
            V direction=new V(1,.3713906763541037,.6947465906068658);var intersections=new List<double>();
            foreach(var t in triangles)
            {
                token.ThrowIfCancellationRequested();V e1=t.B-t.A,e2=t.C-t.A,p=direction.Cross(e2);double det=e1.Dot(p);if(Math.Abs(det)<1e-25)continue;
                V offset=origin-t.A;double u=offset.Dot(p)/det;if(u<0||u>1)continue;V q=offset.Cross(e1);double v=direction.Dot(q)/det;if(v<0||u+v>1)continue;
                double distance=e2.Dot(q)/det;if(distance>1e-10)intersections.Add(distance);
            }
            intersections.Sort();int count=0;double previous=double.NegativeInfinity;
            foreach(double distance in intersections)if(distance-previous>1e-9*Math.Max(1,Math.Abs(distance))){count++;previous=distance;}
            return count%2==1;
        }
        public double DistanceTo(Mesh other,CancellationToken token)
        {
            if(Count==0||other.Count==0) throw new InvalidOperationException("Missing triangles.");
            double best=Distance.Triangles(triangles[0],other.triangles[0]);
            foreach(Tri tri in triangles)
            {
                token.ThrowIfCancellationRequested();
                foreach(int j in other.index.Query(tri.Bounds,best)) { best=Math.Min(best,Distance.Triangles(tri,other.triangles[j])); if(best<=1e-12) return 0; }
            }
            if((ClosedSolid&&other.representatives.Value.Any(p=>Contains(p,token)))||(other.ClosedSolid&&representatives.Value.Any(p=>other.Contains(p,token))))return 0;
            return best;
        }
    }
    public static class Check
    {
        public static void Finite(double n) { if(double.IsNaN(n)||double.IsInfinity(n)) throw new ArgumentException("A finite number is required."); }
        public static void Nonnegative(double n) { Finite(n); if(n<0) throw new ArgumentException("Negative distance is not allowed."); }
    }
}
