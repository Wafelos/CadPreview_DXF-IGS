using System;
using System.Collections.Generic;

namespace CadPreview
{
    public struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V3 operator *(V3 a, double s) { return new V3(a.X * s, a.Y * s, a.Z * s); }
        public static double Dot(V3 a, V3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public static V3 Cross(V3 a, V3 b)
        {
            return new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }
        public double Len { get { return Math.Sqrt(X * X + Y * Y + Z * Z); } }
        public V3 Unit()
        {
            double l = Len;
            return l > 1e-300 ? new V3(X / l, Y / l, Z / l) : new V3(0, 0, 0);
        }
        public static double Dist(V3 a, V3 b) { return (a - b).Len; }
    }

    public static class Nurbs
    {
        public static int FindSpan(int n, int p, double u, double[] U)
        {
            if (u >= U[n + 1]) return n;
            if (u <= U[p]) return p;
            int low = p, high = n + 1, mid = (low + high) / 2, guard = 0;
            while ((u < U[mid] || u >= U[mid + 1]) && guard++ < 64)
            {
                if (u < U[mid]) high = mid; else low = mid;
                mid = (low + high) / 2;
            }
            return mid;
        }

        public static void Basis(int span, double u, int p, double[] U, double[] N)
        {
            double[] left = new double[p + 1], right = new double[p + 1];
            N[0] = 1.0;
            for (int j = 1; j <= p; j++)
            {
                left[j] = u - U[span + 1 - j];
                right[j] = U[span + j] - u;
                double saved = 0;
                for (int r = 0; r < j; r++)
                {
                    double den = right[r + 1] + left[j - r];
                    double temp = den != 0 ? N[r] / den : 0;
                    N[r] = saved + right[r + 1] * temp;
                    saved = left[j - r] * temp;
                }
                N[j] = saved;
            }
        }

        // distinct parameter breakpoints of the knot vector inside [t0,t1]
        public static List<double> Breaks(double[] U, double t0, double t1)
        {
            List<double> b = new List<double>();
            b.Add(t0);
            for (int i = 0; i < U.Length; i++)
            {
                double k = U[i];
                if (k > b[b.Count - 1] + 1e-12 && k < t1 - 1e-12) b.Add(k);
            }
            if (t1 > b[b.Count - 1]) b.Add(t1);
            return b;
        }
    }

    public class NurbsCurve
    {
        public int Degree;
        public double[] Knots;
        public V3[] Ctrl;
        public double[] W;      // may be null
        public double T0, T1;

        public V3 Eval(double t)
        {
            int n = Ctrl.Length - 1, p = Degree;
            if (t < Knots[p]) t = Knots[p];
            if (t > Knots[n + 1]) t = Knots[n + 1];
            int span = Nurbs.FindSpan(n, p, t, Knots);
            double[] N = new double[p + 1];
            Nurbs.Basis(span, t, p, Knots, N);
            double x = 0, y = 0, z = 0, w = 0;
            for (int i = 0; i <= p; i++)
            {
                int k = span - p + i;
                double wi = W != null ? W[k] * N[i] : N[i];
                x += Ctrl[k].X * wi; y += Ctrl[k].Y * wi; z += Ctrl[k].Z * wi; w += wi;
            }
            if (w == 0) return Ctrl[Math.Max(0, Math.Min(n, span))];
            return new V3(x / w, y / w, z / w);
        }

        public List<V3> Sample()
        {
            List<V3> pts = new List<V3>();
            List<double> br = Nurbs.Breaks(Knots, T0, T1);
            int spans = br.Count - 1;
            if (spans < 1) { pts.Add(Eval(T0)); return pts; }
            int per = Degree <= 1 ? 1 : Math.Max(2, Math.Min(12, 600 / spans));
            pts.Add(Eval(br[0]));
            for (int s = 0; s < spans; s++)
                for (int i = 1; i <= per; i++)
                    pts.Add(Eval(br[s] + (br[s + 1] - br[s]) * i / per));
            return pts;
        }
    }

    public class NurbsSurface
    {
        public int K1, K2, M1, M2;
        public double[] KU, KV;
        public double[] W;      // (K1+1)*(K2+1), i fastest; may be null
        public V3[] P;
        public double U0, U1, V0, V1;

        public V3 Eval(double u, double v)
        {
            if (u < KU[M1]) u = KU[M1];
            if (u > KU[K1 + 1]) u = KU[K1 + 1];
            if (v < KV[M2]) v = KV[M2];
            if (v > KV[K2 + 1]) v = KV[K2 + 1];
            int su = Nurbs.FindSpan(K1, M1, u, KU), sv = Nurbs.FindSpan(K2, M2, v, KV);
            double[] Nu = new double[M1 + 1], Nv = new double[M2 + 1];
            Nurbs.Basis(su, u, M1, KU, Nu);
            Nurbs.Basis(sv, v, M2, KV, Nv);
            double x = 0, y = 0, z = 0, w = 0;
            int stride = K1 + 1;
            for (int j = 0; j <= M2; j++)
            {
                int row = (sv - M2 + j) * stride;
                for (int i = 0; i <= M1; i++)
                {
                    int k = row + su - M1 + i;
                    double b = Nu[i] * Nv[j];
                    if (W != null) b *= W[k];
                    x += P[k].X * b; y += P[k].Y * b; z += P[k].Z * b; w += b;
                }
            }
            if (w == 0) return P[0];
            return new V3(x / w, y / w, z / w);
        }

        public bool IsPlanar()
        {
            // find three non-collinear control points, then test the rest
            V3 a = P[0]; V3 n = new V3(0, 0, 0); double scale = 0;
            for (int i = 1; i < P.Length; i++) scale = Math.Max(scale, V3.Dist(a, P[i]));
            if (scale == 0) return true;
            double best = 0;
            V3 b = P[P.Length - 1];
            for (int i = 1; i < P.Length; i++)
            {
                V3 c = V3.Cross(b - a, P[i] - a);
                if (c.Len > best) { best = c.Len; n = c; }
            }
            if (best < 1e-12 * scale * scale) return true;
            n = n.Unit();
            for (int i = 0; i < P.Length; i++)
                if (Math.Abs(V3.Dot(P[i] - a, n)) > 1e-6 * scale + 1e-9) return false;
            return true;
        }
    }
}
