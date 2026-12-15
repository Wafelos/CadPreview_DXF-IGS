using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CadPreview
{
    // A filled piece of a face: closed loops (even-odd) that lie (nearly) in one plane.
    public class Frag
    {
        public V3[][] Loops;
        public V3[] Ring;       // points used to compute the plane
    }

    public class IgesModel
    {
        string[] pl;                    // parameter section lines (first 64 columns)
        int[] deType, dePd, deCnt, deXf, deUse;
        double[][] cache;
        int count;

        public string Units = "";
        public List<V3[]> Edges = new List<V3[]>();
        public List<Frag> Frags = new List<Frag>();
        public int FacesTotal, FacesFilled, FacesMismatch;
        public double MaxMismatch;

        const double TwoPi = Math.PI * 2;

        // ---------------------------------------------------------------- loading
        public static IgesModel Load(byte[] data)
        {
            IgesModel m = new IgesModel();
            Encoding enc = Encoding.GetEncoding(28591);
            List<string> d = new List<string>(), p = new List<string>();
            StringBuilder g = new StringBuilder();
            int pos = 0, n = data.Length;
            while (pos < n)
            {
                int e = pos;
                while (e < n && data[e] != 10 && data[e] != 13) e++;
                int len = e - pos;
                if (len >= 73)
                {
                    byte sec = data[pos + 72];
                    if (sec == (byte)'D') d.Add(enc.GetString(data, pos, 72));
                    else if (sec == (byte)'P') p.Add(enc.GetString(data, pos, 64));
                    else if (sec == (byte)'G') g.Append(enc.GetString(data, pos, 72));
                }
                pos = e;
                while (pos < n && (data[pos] == 10 || data[pos] == 13)) pos++;
            }
            m.pl = p.ToArray();
            m.count = d.Count / 2;
            m.deType = new int[m.count]; m.dePd = new int[m.count]; m.deCnt = new int[m.count];
            m.deXf = new int[m.count]; m.deUse = new int[m.count];
            m.cache = new double[m.count][];
            for (int i = 0; i < m.count; i++)
            {
                string a = d[2 * i], b = d[2 * i + 1];
                m.deType[i] = Fld(a, 0); m.dePd[i] = Fld(a, 1); m.deXf[i] = Fld(a, 6);
                int use; int.TryParse(a.Substring(68, 2).Trim(), out use); m.deUse[i] = use;
                m.deCnt[i] = Fld(b, 3);
            }
            try
            {
                double[] gp = ParseText(g.ToString());
                if (gp.Length > 13)
                {
                    int uf = (int)gp[13];
                    m.Units = uf == 2 ? "мм" : uf == 1 ? "in" : uf == 6 ? "м" : uf == 10 ? "см" : "";
                }
            }
            catch { }
            m.Build();
            return m;
        }

        static int Fld(string s, int i)
        {
            int v; int.TryParse(s.Substring(i * 8, 8).Trim(), out v); return v;
        }

        static double Num(string t)
        {
            if (t.Length == 0) return 0;
            double v;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            t = t.Replace('D', 'E').Replace('d', 'E');
            double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            return v;
        }

        static double[] ParseText(string s)
        {
            List<double> r = new List<double>();
            int i = 0, n = s.Length;
            while (i < n)
            {
                while (i < n && s[i] == ' ') i++;
                int st = i, j = i;
                while (j < n && s[j] >= '0' && s[j] <= '9') j++;
                if (j > i && j < n && s[j] == 'H')
                {
                    int cnt = int.Parse(s.Substring(i, j - i));
                    i = j + 1 + cnt;
                    r.Add(0);
                    while (i < n && s[i] != ',' && s[i] != ';') i++;
                }
                else
                {
                    while (i < n && s[i] != ',' && s[i] != ';') i++;
                    r.Add(Num(s.Substring(st, i - st).Trim()));
                }
                if (i >= n || s[i] == ';') break;
                i++;
            }
            return r.ToArray();
        }

        int Idx(int ptr)
        {
            if (ptr <= 0) return -1;
            int k = (ptr - 1) / 2;
            return k < count ? k : -1;
        }

        double[] Prm(int k)
        {
            double[] c = cache[k];
            if (c != null) return c;
            StringBuilder sb = new StringBuilder();
            int st = dePd[k] - 1;
            for (int i = 0; i < deCnt[k] && st + i < pl.Length && st + i >= 0; i++) sb.Append(pl[st + i]);
            c = ParseText(sb.ToString());
            cache[k] = c;
            return c;
        }

        V3 Xf(int k, V3 p)
        {
            int m = Idx(deXf[k]);
            if (m < 0 || deType[m] != 124) return p;
            double[] a = Prm(m);
            return new V3(a[1] * p.X + a[2] * p.Y + a[3] * p.Z + a[4],
                          a[5] * p.X + a[6] * p.Y + a[7] * p.Z + a[8],
                          a[9] * p.X + a[10] * p.Y + a[11] * p.Z + a[12]);
        }

        // ---------------------------------------------------------------- curves
        NurbsCurve GetCurve(int k)
        {
            double[] a = Prm(k);
            int K = (int)a[1], M = (int)a[2];
            NurbsCurve c = new NurbsCurve();
            c.Degree = M;
            int nk = K + M + 2, i0 = 7;
            c.Knots = new double[nk];
            Array.Copy(a, i0, c.Knots, 0, nk);
            i0 += nk;
            double[] w = new double[K + 1];
            bool rational = false;
            for (int i = 0; i <= K; i++) { w[i] = a[i0 + i]; if (Math.Abs(w[i] - w[0]) > 1e-12) rational = true; }
            c.W = rational ? w : null;
            i0 += K + 1;
            c.Ctrl = new V3[K + 1];
            for (int i = 0; i <= K; i++) c.Ctrl[i] = new V3(a[i0 + 3 * i], a[i0 + 3 * i + 1], a[i0 + 3 * i + 2]);
            i0 += 3 * (K + 1);
            c.T0 = a[i0]; c.T1 = a[i0 + 1];
            return c;
        }

        static List<V3> Join(List<List<V3>> pieces)
        {
            List<List<V3>> ps = new List<List<V3>>();
            foreach (List<V3> p in pieces) if (p != null && p.Count > 0) ps.Add(p);
            List<V3> res = new List<V3>();
            if (ps.Count == 0) return res;
            if (ps.Count > 1)
            {
                List<V3> a = ps[0], b = ps[1];
                V3 a0 = a[0], a1 = a[a.Count - 1], b0 = b[0], b1 = b[b.Count - 1];
                double dEnd = Math.Min(V3.Dist(a1, b0), V3.Dist(a1, b1));
                double dStart = Math.Min(V3.Dist(a0, b0), V3.Dist(a0, b1));
                if (dStart < dEnd) a.Reverse();
            }
            res.AddRange(ps[0]);
            for (int i = 1; i < ps.Count; i++)
            {
                List<V3> p = ps[i];
                V3 last = res[res.Count - 1];
                if (V3.Dist(last, p[p.Count - 1]) < V3.Dist(last, p[0])) p.Reverse();
                int s = V3.Dist(last, p[0]) < 1e-9 ? 1 : 0;
                for (int j = s; j < p.Count; j++) res.Add(p[j]);
            }
            return res;
        }

        List<V3> SampleCurve(int ptr, int depth)
        {
            List<V3> res = new List<V3>();
            int k = Idx(ptr);
            if (k < 0 || depth > 8) return res;
            double[] a = Prm(k);
            switch (deType[k])
            {
                case 110:
                    res.Add(Xf(k, new V3(a[1], a[2], a[3])));
                    res.Add(Xf(k, new V3(a[4], a[5], a[6])));
                    break;
                case 100:
                    {
                        double zt = a[1], cx = a[2], cy = a[3];
                        double r = Math.Sqrt((a[4] - cx) * (a[4] - cx) + (a[5] - cy) * (a[5] - cy));
                        double a0 = Math.Atan2(a[5] - cy, a[4] - cx), a1 = Math.Atan2(a[7] - cy, a[6] - cx);
                        if (a1 <= a0 + 1e-9) a1 += TwoPi;
                        int n = Math.Max(2, (int)Math.Ceiling((a1 - a0) / (Math.PI / 24)));
                        for (int i = 0; i <= n; i++)
                        {
                            double t = a0 + (a1 - a0) * i / n;
                            res.Add(Xf(k, new V3(cx + r * Math.Cos(t), cy + r * Math.Sin(t), zt)));
                        }
                    }
                    break;
                case 126:
                    {
                        NurbsCurve c = GetCurve(k);
                        foreach (V3 p in c.Sample()) res.Add(Xf(k, p));
                    }
                    break;
                case 102:
                    {
                        int n = (int)a[1];
                        List<List<V3>> pieces = new List<List<V3>>();
                        for (int i = 0; i < n; i++) pieces.Add(SampleCurve((int)a[2 + i], depth + 1));
                        res = Join(pieces);
                    }
                    break;
            }
            return res;
        }

        // point of a curve at its own parameter (used for generatrices of revolution surfaces)
        V3 EvalCurve(int ptr, double t)
        {
            int k = Idx(ptr);
            double[] a = Prm(k);
            switch (deType[k])
            {
                case 110:
                    return Xf(k, new V3(a[1] + (a[4] - a[1]) * t, a[2] + (a[5] - a[2]) * t, a[3] + (a[6] - a[3]) * t));
                case 100:
                    {
                        double cx = a[2], cy = a[3];
                        double r = Math.Sqrt((a[4] - cx) * (a[4] - cx) + (a[5] - cy) * (a[5] - cy));
                        return Xf(k, new V3(cx + r * Math.Cos(t), cy + r * Math.Sin(t), a[1]));
                    }
                case 126:
                    return Xf(k, GetCurve(k).Eval(t));
            }
            throw new NotSupportedException();
        }

        // ---------------------------------------------------------------- surfaces
        abstract class Surf
        {
            public abstract V3 Eval(double u, double v);
            public double U0, U1, V0, V1;       // natural domain
            public bool Swap;
            public abstract void Grid(double umin, double umax, double vmin, double vmax, out int nu, out int nv);
        }

        class SplineSurf : Surf
        {
            public IgesModel M; public int K; public NurbsSurface S;
            public override V3 Eval(double u, double v) { return M.Xf(K, S.Eval(u, v)); }
            static int Cells(double[] knots, int deg, double a, double b)
            {
                int spans = Math.Max(1, Nurbs.Breaks(knots, a, b).Count - 1);
                return Math.Min(40, spans * (deg > 1 ? 4 : 2));
            }
            public override void Grid(double umin, double umax, double vmin, double vmax, out int nu, out int nv)
            {
                nu = Cells(S.KU, S.M1, umin, umax);
                nv = Cells(S.KV, S.M2, vmin, vmax);
            }
        }

        class RevSurf : Surf
        {
            public IgesModel M; public int K; public int Gen; public V3 P1, Axis; public int GenType;
            public override V3 Eval(double u, double v)
            {
                double t = Swap ? v : u, th = Swap ? u : v;
                V3 g = M.EvalCurve(Gen, t);
                V3 w = g - P1;
                double c = Math.Cos(th), s = Math.Sin(th);
                V3 r = w * c + V3.Cross(Axis, w) * s + Axis * (V3.Dot(Axis, w) * (1 - c));
                return M.Xf(K, r + P1);
            }
            public override void Grid(double umin, double umax, double vmin, double vmax, out int nu, out int nv)
            {
                double dth = Swap ? umax - umin : vmax - vmin;
                double dt = Swap ? vmax - vmin : umax - umin;
                int nth = Math.Max(1, Math.Min(72, (int)Math.Ceiling(dth / (Math.PI / 18) - 1e-6)));
                int nt = 1;
                if (GenType == 100) nt = Math.Max(1, Math.Min(72, (int)Math.Ceiling(dt / (Math.PI / 18) - 1e-6)));
                else if (GenType != 110) nt = 12;
                if (Swap) { nu = nth; nv = nt; } else { nu = nt; nv = nth; }
            }
        }

        NurbsSurface GetSurface(int k)
        {
            double[] a = Prm(k);
            NurbsSurface s = new NurbsSurface();
            s.K1 = (int)a[1]; s.K2 = (int)a[2]; s.M1 = (int)a[3]; s.M2 = (int)a[4];
            int i0 = 10, nu = s.K1 + s.M1 + 2, nv = s.K2 + s.M2 + 2, np = (s.K1 + 1) * (s.K2 + 1);
            s.KU = new double[nu]; Array.Copy(a, i0, s.KU, 0, nu); i0 += nu;
            s.KV = new double[nv]; Array.Copy(a, i0, s.KV, 0, nv); i0 += nv;
            double[] w = new double[np]; bool rational = false;
            for (int i = 0; i < np; i++) { w[i] = a[i0 + i]; if (Math.Abs(w[i] - w[0]) > 1e-12) rational = true; }
            s.W = rational ? w : null; i0 += np;
            s.P = new V3[np];
            for (int i = 0; i < np; i++) s.P[i] = new V3(a[i0 + 3 * i], a[i0 + 3 * i + 1], a[i0 + 3 * i + 2]);
            i0 += 3 * np;
            s.U0 = a[i0]; s.U1 = a[i0 + 1]; s.V0 = a[i0 + 2]; s.V1 = a[i0 + 3];
            return s;
        }

        Surf MakeSurf(int k, out bool planar)
        {
            planar = false;
            if (k < 0) return null;
            if (deType[k] == 108) { planar = true; return null; }
            if (deType[k] == 128)
            {
                SplineSurf s = new SplineSurf();
                s.M = this; s.K = k; s.S = GetSurface(k);
                s.U0 = s.S.U0; s.U1 = s.S.U1; s.V0 = s.S.V0; s.V1 = s.S.V1;
                planar = s.S.IsPlanar();
                return s;
            }
            if (deType[k] == 120)
            {
                double[] a = Prm(k);
                int lk = Idx((int)a[1]);
                if (lk < 0 || deType[lk] != 110) return null;
                double[] l = Prm(lk);
                RevSurf s = new RevSurf();
                s.M = this; s.K = k; s.Gen = (int)a[2];
                int gk = Idx(s.Gen);
                if (gk < 0) return null;
                s.GenType = deType[gk];
                V3 p1 = Xf(lk, new V3(l[1], l[2], l[3])), p2 = Xf(lk, new V3(l[4], l[5], l[6]));
                s.P1 = p1; s.Axis = (p2 - p1).Unit();
                if (s.GenType == 110) { s.U0 = 0; s.U1 = 1; }
                else if (s.GenType == 100)
                {
                    double[] g = Prm(gk);
                    double a0 = Math.Atan2(g[5] - g[3], g[4] - g[2]), a1 = Math.Atan2(g[7] - g[3], g[6] - g[2]);
                    if (a0 < 0) a0 += TwoPi;
                    if (a1 <= a0 + 1e-9) a1 += TwoPi;
                    s.U0 = a0; s.U1 = a1;
                }
                else if (s.GenType == 126) { NurbsCurve c = GetCurve(gk); s.U0 = c.T0; s.U1 = c.T1; }
                else return null;
                s.V0 = a[3]; s.V1 = a[4];
                return s;
            }
            return null;
        }

        // ---------------------------------------------------------------- faces
        static double DistToPolyline(V3 p, List<V3> c)
        {
            double best = double.MaxValue;
            for (int i = 0; i + 1 < c.Count; i++)
            {
                V3 a = c[i], d = c[i + 1] - a;
                double l2 = V3.Dot(d, d);
                double t = l2 > 0 ? V3.Dot(p - a, d) / l2 : 0;
                if (t < 0) t = 0; else if (t > 1) t = 1;
                double dist = V3.Dist(p, a + d * t);
                if (dist < best) best = dist;
            }
            if (c.Count == 1) best = V3.Dist(p, c[0]);
            return best;
        }

        static double Mismatch(Surf s, List<V3> uv, List<V3> c3)
        {
            double worst = 0;
            int step = Math.Max(1, uv.Count / 7);
            for (int i = 0; i < uv.Count; i += step)
            {
                double d = DistToPolyline(s.Eval(uv[i].X, uv[i].Y), c3);
                if (d > worst) worst = d;
            }
            return worst;
        }

        static List<V3> ClipAxis(List<V3> poly, bool xAxis, double lim, bool keepGreater)
        {
            List<V3> res = new List<V3>();
            int n = poly.Count;
            if (n == 0) return res;
            V3 prev = poly[n - 1];
            double pv = xAxis ? prev.X : prev.Y;
            bool pin = keepGreater ? pv >= lim : pv <= lim;
            for (int i = 0; i < n; i++)
            {
                V3 cur = poly[i];
                double cv = xAxis ? cur.X : cur.Y;
                bool cin = keepGreater ? cv >= lim : cv <= lim;
                if (cin != pin)
                {
                    double t = (lim - pv) / (cv - pv);
                    V3 q = prev + (cur - prev) * t;
                    if (xAxis) q.X = lim; else q.Y = lim;
                    res.Add(q);
                }
                if (cin) res.Add(cur);
                prev = cur; pv = cv; pin = cin;
            }
            return res;
        }

        void AddEdge(List<V3> c)
        {
            if (c != null && c.Count >= 2) Edges.Add(c.ToArray());
        }

        void BuildFace(int k, double tol)
        {
            double[] a = Prm(k);
            int sk = Idx((int)a[1]);
            int n1 = (int)a[2], n2 = (int)a[3], pto = (int)a[4];
            List<int> bnd = new List<int>();
            if (pto != 0) bnd.Add(pto);
            for (int i = 0; i < n2; i++) bnd.Add((int)a[5 + i]);

            bool planar; Surf s = null;
            try { s = MakeSurf(sk, out planar); } catch { planar = false; s = null; }

            List<List<V3>> c3 = new List<List<V3>>(), uv = new List<List<V3>>();
            foreach (int b in bnd)
            {
                int bk = Idx(b);
                if (bk < 0 || deType[bk] != 142) { c3.Add(null); uv.Add(null); continue; }
                double[] pb = Prm(bk);
                List<V3> c = null, p = null;
                try { if ((int)pb[4] != 0) c = SampleCurve((int)pb[4], 0); } catch { c = null; }
                try { if ((int)pb[3] != 0) p = SampleCurve((int)pb[3], 0); } catch { p = null; }
                if (c != null && c.Count < 2) c = null;
                if (p != null && p.Count < 3) p = null;
                c3.Add(c); uv.Add(p);
            }
            FacesTotal++;

            // choose the parameter order of a revolution surface by comparing with the 3D curve
            bool uvOk = s != null;
            if (s != null)
            {
                for (int i = 0; i < bnd.Count; i++)
                {
                    if (c3[i] == null || uv[i] == null) continue;
                    double e1 = double.MaxValue, e2 = double.MaxValue;
                    try { s.Swap = false; e1 = Mismatch(s, uv[i], c3[i]); } catch { }
                    if (s is RevSurf) { try { s.Swap = true; e2 = Mismatch(s, uv[i], c3[i]); } catch { } }
                    s.Swap = e2 < e1;
                    double e = Math.Min(e1, e2);
                    if (e > MaxMismatch && e < double.MaxValue) MaxMismatch = e;
                    if (e > tol) { uvOk = false; FacesMismatch++; }
                    break;
                }
            }

            // edges
            for (int i = 0; i < bnd.Count; i++)
            {
                if (c3[i] != null) AddEdge(c3[i]);
                else if (uv[i] != null && uvOk)
                {
                    List<V3> m = new List<V3>();
                    try { foreach (V3 q in uv[i]) m.Add(s.Eval(q.X, q.Y)); AddEdge(m); c3[i] = m; } catch { }
                }
            }

            bool natural = n1 == 0 || pto == 0;

            if (planar)
            {
                List<V3[]> loops = new List<V3[]>();
                for (int i = 0; i < bnd.Count; i++) if (c3[i] != null && c3[i].Count >= 3) loops.Add(c3[i].ToArray());
                if (natural && s != null)
                    loops.Add(new V3[] { s.Eval(s.U0, s.V0), s.Eval(s.U1, s.V0), s.Eval(s.U1, s.V1), s.Eval(s.U0, s.V1) });
                if (loops.Count == 0) return;
                Frag f = new Frag();
                f.Loops = loops.ToArray();
                f.Ring = loops[0];
                double best = -1;
                foreach (V3[] l in loops)
                {
                    double d = 0;
                    for (int i = 1; i < l.Length; i++) d = Math.Max(d, V3.Dist(l[0], l[i]));
                    if (d > best) { best = d; f.Ring = l; }
                }
                Frags.Add(f);
                FacesFilled++;
                return;
            }

            if (s == null || !uvOk) return;
            List<List<V3>> lp = new List<List<V3>>();
            for (int i = 0; i < bnd.Count; i++)
            {
                if (uv[i] == null) { if (i == 0 && !natural) return; continue; }
                lp.Add(uv[i]);
            }
            if (natural)
            {
                List<V3> r = new List<V3>();
                double u0 = s.U0, u1 = s.U1, v0 = s.V0, v1 = s.V1;
                if (s.Swap) { u0 = s.V0; u1 = s.V1; v0 = s.U0; v1 = s.U1; }
                r.Add(new V3(u0, v0, 0)); r.Add(new V3(u1, v0, 0)); r.Add(new V3(u1, v1, 0)); r.Add(new V3(u0, v1, 0));
                lp.Add(r);
            }
            if (lp.Count == 0) return;
            double umin = double.MaxValue, umax = double.MinValue, vmin = double.MaxValue, vmax = double.MinValue;
            foreach (List<V3> l in lp)
                foreach (V3 q in l)
                {
                    if (q.X < umin) umin = q.X; if (q.X > umax) umax = q.X;
                    if (q.Y < vmin) vmin = q.Y; if (q.Y > vmax) vmax = q.Y;
                }
            if (!(umax > umin) || !(vmax > vmin)) return;
            int nu, nv;
            s.Grid(umin, umax, vmin, vmax, out nu, out nv);
            bool any = false;
            for (int i = 0; i < nu; i++)
            {
                double ua = umin + (umax - umin) * i / nu, ub = umin + (umax - umin) * (i + 1) / nu;
                List<List<V3>> strip = new List<List<V3>>();
                foreach (List<V3> l in lp)
                {
                    List<V3> c = nu == 1 ? l : ClipAxis(ClipAxis(l, true, ua, true), true, ub, false);
                    if (c.Count >= 3) strip.Add(c);
                }
                if (strip.Count == 0) continue;
                for (int j = 0; j < nv; j++)
                {
                    double va = vmin + (vmax - vmin) * j / nv, vb = vmin + (vmax - vmin) * (j + 1) / nv;
                    List<V3[]> cell = new List<V3[]>();
                    foreach (List<V3> l in strip)
                    {
                        List<V3> c = nv == 1 ? l : ClipAxis(ClipAxis(l, false, va, true), false, vb, false);
                        if (c.Count < 3) continue;
                        V3[] m = new V3[c.Count];
                        for (int q = 0; q < m.Length; q++) m[q] = s.Eval(c[q].X, c[q].Y);
                        cell.Add(m);
                    }
                    if (cell.Count == 0) continue;
                    Frag f = new Frag();
                    f.Loops = cell.ToArray();
                    f.Ring = new V3[] { s.Eval(ua, va), s.Eval(ub, va), s.Eval(ub, vb), s.Eval(ua, vb) };
                    Frags.Add(f);
                    any = true;
                }
            }
            if (any) FacesFilled++;
        }

        void Build()
        {
            // rough model size for tolerances: from line entities and spline control points
            double mn = double.MaxValue, mx = double.MinValue;
            int seen = 0;
            for (int k = 0; k < count && seen < 2000; k++)
            {
                if (deType[k] != 110 || deUse[k] == 5) continue;
                try
                {
                    double[] a = Prm(k);
                    for (int i = 1; i <= 6; i++) { if (a[i] < mn) mn = a[i]; if (a[i] > mx) mx = a[i]; }
                    seen++;
                }
                catch { }
            }
            double tol = seen > 0 ? Math.Max(1e-3, (mx - mn) * 0.01) : 1.0;

            for (int k = 0; k < count; k++)
            {
                if (deType[k] != 144) continue;
                try { BuildFace(k, tol); } catch { }
            }

            if (Edges.Count == 0)
            {
                // wireframe fallback: every model-space curve that is not a helper of a surface
                HashSet<int> skip = new HashSet<int>();
                for (int k = 0; k < count; k++)
                {
                    if (deType[k] != 120) continue;
                    try { double[] a = Prm(k); skip.Add(Idx((int)a[1])); skip.Add(Idx((int)a[2])); } catch { }
                }
                for (int k = 0; k < count; k++)
                {
                    int t = deType[k];
                    if ((t != 110 && t != 100 && t != 126) || deUse[k] == 5 || skip.Contains(k)) continue;
                    try { AddEdge(SampleCurve(2 * k + 1, 0)); } catch { }
                }
            }
        }
    }
}
