using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace CadPreview
{
    public static class CadRender
    {
        public static bool LooksLikeIges(byte[] d)
        {
            // fixed 80-column records, section letter 'S' in column 73 of the first line
            return d.Length > 80 && d[72] == (byte)'S' && (d[80] == 10 || d[80] == 13);
        }

        public static Bitmap Render(byte[] data, string nameHint, int size)
        {
            if (size < 16) size = 16;
            if (size > 2048) size = 2048;
            string n = nameHint == null ? "" : nameHint.ToLowerInvariant();
            bool iges;
            if (n.EndsWith(".igs") || n.EndsWith(".iges")) iges = true;
            else if (n.EndsWith(".dxf")) iges = false;
            else iges = LooksLikeIges(data);
            if (iges) return IgesRenderer.Render(IgesModel.Load(data), size);
            return DxfRenderer.Render(data, size);
        }

        public static string Fmt(double v)
        {
            return Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);
        }

        public static void Label(Bitmap bmp, string text)
        {
            int size = bmp.Width;
            if (size < 160 || string.IsNullOrEmpty(text)) return;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                float em = Math.Max(9f, size / 30f);
                using (Font f = new Font("Segoe UI", em, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    SizeF sz = g.MeasureString(text, f);
                    float x = (size - sz.Width) / 2f, y = size - sz.Height - size * 0.01f;
                    using (Brush b = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                        g.FillRectangle(b, x - 2, y, sz.Width + 4, sz.Height);
                    using (Brush b = new SolidBrush(Color.FromArgb(70, 70, 70)))
                        g.DrawString(text, f, b, x, y);
                }
            }
        }
    }

    // ======================================================================= IGES
    public static class IgesRenderer
    {
        public static Bitmap Render(IgesModel m, int size)
        {
            if (m.Edges.Count == 0 && m.Frags.Count == 0) throw new InvalidOperationException("no geometry");
            int ss = size <= 300 ? 3 : 2;
            int W = size * ss;
            V3 f = new V3(-1, -1, -1).Unit(), r = new V3(1, 0, -1).Unit();
            V3 u = V3.Cross(r, f);

            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
            V3 mn = new V3(double.MaxValue, double.MaxValue, double.MaxValue), mx = new V3(double.MinValue, double.MinValue, double.MinValue);
            List<V3[]> src = new List<V3[]>(m.Edges);
            if (src.Count == 0) foreach (Frag fr in m.Frags) src.AddRange(fr.Loops);
            foreach (V3[] e in src)
                foreach (V3 p in e)
                {
                    if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsNaN(p.Z)) continue;
                    double x = V3.Dot(p, r), y = V3.Dot(p, u);
                    if (x < x0) x0 = x; if (x > x1) x1 = x;
                    if (y < y0) y0 = y; if (y > y1) y1 = y;
                    if (p.X < mn.X) mn.X = p.X; if (p.X > mx.X) mx.X = p.X;
                    if (p.Y < mn.Y) mn.Y = p.Y; if (p.Y > mx.Y) mx.Y = p.Y;
                    if (p.Z < mn.Z) mn.Z = p.Z; if (p.Z > mx.Z) mx.Z = p.Z;
                }
            double ext = Math.Max(x1 - x0, y1 - y0);
            if (!(ext > 0)) ext = 1;
            double scale = W * 0.86 / ext;
            double cxv = (x0 + x1) / 2, cyv = (y0 + y1) / 2, half = W / 2.0;

            int[] col = new int[W * W];
            float[] zb = new float[W * W];
            int white = unchecked((int)0xFFFFFFFF);
            for (int i = 0; i < col.Length; i++) { col[i] = white; zb[i] = float.MaxValue; }

            V3 light = new V3(-0.35, 0.55, -0.76).Unit();
            List<double> xs = new List<double>();

            foreach (Frag fr in m.Frags)
            {
                // plane of the fragment in view space (Newell)
                V3[] ring = fr.Ring;
                double nx = 0, ny = 0, nz = 0, sx = 0, sy = 0, sz = 0;
                int rn = ring.Length;
                V3 pv = View(ring[rn - 1], r, u, f);
                for (int i = 0; i < rn; i++)
                {
                    V3 cv = View(ring[i], r, u, f);
                    nx += (pv.Y - cv.Y) * (pv.Z + cv.Z);
                    ny += (pv.Z - cv.Z) * (pv.X + cv.X);
                    nz += (pv.X - cv.X) * (pv.Y + cv.Y);
                    sx += cv.X; sy += cv.Y; sz += cv.Z;
                    pv = cv;
                }
                double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (!(nl > 0) || Math.Abs(nz) < 1e-7 * nl) continue;
                double A = -nx / (nz * scale), B = ny / (nz * scale);
                double pcx = (sx / rn - cxv) * scale + half, pcy = half - (sy / rn - cyv) * scale, pcz = sz / rn;
                double ux = nx / nl, uy = ny / nl, uz = nz / nl;
                if (uz > 0) { ux = -ux; uy = -uy; uz = -uz; }
                double it = 0.30 + 0.70 * Math.Max(0, ux * light.X + uy * light.Y + uz * light.Z);
                int c = unchecked((int)0xFF000000) | ((int)(186 * it + 20) << 16) | ((int)(194 * it + 20) << 8) | (int)(208 * it + 22);

                int nl2 = fr.Loops.Length;
                double[][] px = new double[nl2][], py = new double[nl2][];
                double ymin = double.MaxValue, ymax = double.MinValue;
                bool bad = false;
                for (int l = 0; l < nl2; l++)
                {
                    V3[] lp = fr.Loops[l];
                    px[l] = new double[lp.Length]; py[l] = new double[lp.Length];
                    for (int i = 0; i < lp.Length; i++)
                    {
                        double x = (V3.Dot(lp[i], r) - cxv) * scale + half, y = half - (V3.Dot(lp[i], u) - cyv) * scale;
                        if (double.IsNaN(x) || double.IsNaN(y)) { bad = true; break; }
                        px[l][i] = x; py[l][i] = y;
                        if (y < ymin) ymin = y; if (y > ymax) ymax = y;
                    }
                }
                if (bad) continue;
                int ya = Math.Max(0, (int)Math.Ceiling(ymin - 0.5)), yb = Math.Min(W - 1, (int)Math.Floor(ymax - 0.5));
                for (int y = ya; y <= yb; y++)
                {
                    double yc = y + 0.5;
                    xs.Clear();
                    for (int l = 0; l < nl2; l++)
                    {
                        double[] lx = px[l], ly = py[l];
                        int n = lx.Length;
                        double qx = lx[n - 1], qy = ly[n - 1];
                        for (int i = 0; i < n; i++)
                        {
                            double tx = lx[i], ty = ly[i];
                            if ((qy <= yc && ty > yc) || (ty <= yc && qy > yc))
                                xs.Add(qx + (yc - qy) / (ty - qy) * (tx - qx));
                            qx = tx; qy = ty;
                        }
                    }
                    if (xs.Count < 2) continue;
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        int xa = Math.Max(0, (int)Math.Ceiling(xs[k] - 0.5)), xb = Math.Min(W - 1, (int)Math.Ceiling(xs[k + 1] - 0.5) - 1);
                        double z = pcz + A * (xa + 0.5 - pcx) + B * (yc - pcy);
                        int idx = y * W + xa;
                        for (int x = xa; x <= xb; x++, idx++, z += A)
                        {
                            if (z < zb[idx]) { zb[idx] = (float)z; col[idx] = c; }
                        }
                    }
                }
            }

            // edges with depth test
            int edgeCol = unchecked((int)0xFF2A2A2A);
            double bias = 2.5 / scale;
            int th = ss;
            foreach (V3[] e in m.Edges)
            {
                for (int i = 0; i + 1 < e.Length; i++)
                {
                    V3 a = View(e[i], r, u, f), b = View(e[i + 1], r, u, f);
                    double ax = (a.X - cxv) * scale + half, ay = half - (a.Y - cyv) * scale;
                    double bx = (b.X - cxv) * scale + half, by = half - (b.Y - cyv) * scale;
                    if (double.IsNaN(ax + ay + bx + by)) continue;
                    int steps = (int)Math.Ceiling(Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)));
                    if (steps < 1) steps = 1;
                    if (steps > 4 * W) continue;
                    for (int s = 0; s <= steps; s++)
                    {
                        double t = (double)s / steps;
                        int x = (int)(ax + (bx - ax) * t - th * 0.5 + 0.5), y = (int)(ay + (by - ay) * t - th * 0.5 + 0.5);
                        float z = (float)(a.Z + (b.Z - a.Z) * t - bias);
                        for (int dy = 0; dy < th; dy++)
                        {
                            int yy = y + dy;
                            if (yy < 0 || yy >= W) continue;
                            for (int dx = 0; dx < th; dx++)
                            {
                                int xx = x + dx;
                                if (xx < 0 || xx >= W) continue;
                                int idx = yy * W + xx;
                                if (z <= zb[idx]) col[idx] = edgeCol;
                            }
                        }
                    }
                }
            }

            // box-filter downsample
            int[] o = new int[size * size];
            int div = ss * ss;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int rr = 0, gg = 0, bb = 0;
                    for (int dy = 0; dy < ss; dy++)
                    {
                        int idx = (y * ss + dy) * W + x * ss;
                        for (int dx = 0; dx < ss; dx++)
                        {
                            int c = col[idx + dx];
                            rr += (c >> 16) & 255; gg += (c >> 8) & 255; bb += c & 255;
                        }
                    }
                    o[y * size + x] = unchecked((int)0xFF000000) | ((rr / div) << 16) | ((gg / div) << 8) | (bb / div);
                }
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < size; y++)
                Marshal.Copy(o, y * size, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), size);
            bmp.UnlockBits(bd);

            double[] dims = new double[] { mx.X - mn.X, mx.Y - mn.Y, mx.Z - mn.Z };
            try
            {
                double[] ob = OrientedBox(src);
                if (ob != null && ob[0] * ob[1] * ob[2] < 0.99 * dims[0] * dims[1] * dims[2]) dims = ob;
            }
            catch { }
            Array.Sort(dims);
            string label = CadRender.Fmt(dims[2]) + " × " + CadRender.Fmt(dims[1]) + " × " + CadRender.Fmt(dims[0]);
            if (m.Units.Length > 0) label += " " + m.Units;
            CadRender.Label(bmp, label);
            return bmp;
        }

        // Size of the part measured along its own main axis (a tube that lies at an angle
        // in the model would otherwise report inflated overall dimensions).
        static double[] OrientedBox(List<V3[]> src)
        {
            List<V3> pts = new List<V3>();
            int total = 0;
            foreach (V3[] e in src) total += e.Length;
            int step = Math.Max(1, total / 20000);
            int q = 0;
            foreach (V3[] e in src)
                foreach (V3 p in e)
                    if (q++ % step == 0 && !double.IsNaN(p.X + p.Y + p.Z)) pts.Add(p);
            if (pts.Count < 4) return null;
            V3 c = new V3(0, 0, 0);
            foreach (V3 p in pts) c = c + p;
            c = c * (1.0 / pts.Count);
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (V3 p in pts)
            {
                V3 d = p - c;
                xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z;
            }
            V3 a = new V3(1, 0.7, 0.4).Unit();
            for (int i = 0; i < 60; i++)
            {
                V3 n = new V3(xx * a.X + xy * a.Y + xz * a.Z, xy * a.X + yy * a.Y + yz * a.Z, xz * a.X + yz * a.Y + zz * a.Z);
                if (n.Len < 1e-300) return null;
                a = n.Unit();
            }
            V3 h = Math.Abs(a.X) < 0.9 ? new V3(1, 0, 0) : new V3(0, 1, 0);
            V3 b0 = V3.Cross(a, h).Unit(), c0 = V3.Cross(a, b0);
            double amin = double.MaxValue, amax = double.MinValue;
            double[] pb = new double[pts.Count], pc = new double[pts.Count];
            for (int i = 0; i < pts.Count; i++)
            {
                V3 d = pts[i] - c;
                double t = V3.Dot(d, a);
                if (t < amin) amin = t; if (t > amax) amax = t;
                pb[i] = V3.Dot(d, b0); pc[i] = V3.Dot(d, c0);
            }
            double bestArea = double.MaxValue, bw = 0, bh = 0;
            for (int deg = 0; deg < 90; deg++)
            {
                double cs = Math.Cos(deg * Math.PI / 180), sn = Math.Sin(deg * Math.PI / 180);
                double u0 = double.MaxValue, u1 = double.MinValue, v0 = double.MaxValue, v1 = double.MinValue;
                for (int i = 0; i < pb.Length; i++)
                {
                    double uu = pb[i] * cs + pc[i] * sn, vv = -pb[i] * sn + pc[i] * cs;
                    if (uu < u0) u0 = uu; if (uu > u1) u1 = uu;
                    if (vv < v0) v0 = vv; if (vv > v1) v1 = vv;
                }
                double area = (u1 - u0) * (v1 - v0);
                if (area < bestArea - 1e-9) { bestArea = area; bw = u1 - u0; bh = v1 - v0; }
            }
            return new double[] { amax - amin, bw, bh };
        }

        static V3 View(V3 p, V3 r, V3 u, V3 f)
        {
            return new V3(V3.Dot(p, r), V3.Dot(p, u), V3.Dot(p, f));
        }
    }

    // ======================================================================= DXF
    public static class DxfRenderer
    {
        class Poly { public List<PointF> Pts = new List<PointF>(); public int Aci; public string Layer; }
        class Ent
        {
            public List<int> Codes = new List<int>();
            public List<string> Vals = new List<string>();
            public string Str(int code, string def)
            {
                for (int i = 0; i < Codes.Count; i++) if (Codes[i] == code) return Vals[i];
                return def;
            }
            public double Dbl(int code, double def)
            {
                string s = Str(code, null);
                return s == null ? def : Num(s);
            }
        }

        static double Num(string s)
        {
            double v;
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            return v;
        }

        static readonly Color[] Aci = new Color[] {
            Color.Black, Color.FromArgb(230, 0, 0), Color.FromArgb(200, 160, 0), Color.FromArgb(0, 160, 0),
            Color.FromArgb(0, 165, 190), Color.FromArgb(0, 0, 240), Color.FromArgb(200, 0, 200), Color.Black,
            Color.FromArgb(128, 128, 128), Color.FromArgb(165, 165, 165) };

        public static Bitmap Render(byte[] data, int size)
        {
            if (data.Length > 18 && Encoding.ASCII.GetString(data, 0, 18) == "AutoCAD Binary DXF")
                throw new NotSupportedException("binary DXF");
            string[] lines = Encoding.GetEncoding(28591).GetString(data).Split('\n');
            List<Poly> polys = new List<Poly>();
            Dictionary<string, int> layerColor = new Dictionary<string, int>();

            string section = null, type = null;
            bool wantName = false;
            Ent cur = null;
            Poly openPoly = null; bool openClosed = false; bool openFlip = false;
            List<double[]> openV = null;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int code;
                if (!int.TryParse(lines[i].Trim(), out code)) continue;
                string val = lines[i + 1].Trim();
                if (code == 0)
                {
                    // flush the finished entity
                    if (cur != null && type != null)
                    {
                        try
                        {
                            if (type == "@LAYER") layerColor[cur.Str(2, "")] = Math.Abs((int)cur.Dbl(62, 7));
                            else if (type == "POLYLINE")
                            {
                                int fl = (int)cur.Dbl(70, 0);
                                if ((fl & (16 | 64)) == 0 && cur.Dbl(67, 0) == 0)
                                {
                                    openPoly = NewPoly(cur); openClosed = (fl & 1) != 0;
                                    openFlip = cur.Dbl(230, 1) < 0; openV = new List<double[]>();
                                }
                            }
                            else if (type == "VERTEX")
                            {
                                if (openV != null) openV.Add(new double[] { cur.Dbl(10, 0), cur.Dbl(20, 0), cur.Dbl(42, 0) });
                            }
                            else if (type == "SEQEND")
                            {
                                if (openV != null && openV.Count > 1) { Bulged(openPoly, openV, openClosed, openFlip); polys.Add(openPoly); }
                                openV = null; openPoly = null;
                            }
                            else Entity(type, cur, polys);
                        }
                        catch { }
                    }
                    cur = null; type = null;
                    if (val == "SECTION") { wantName = true; }
                    else if (val == "ENDSEC") { section = null; }
                    else if (val == "EOF") break;
                    else if (section == "ENTITIES") { type = val; cur = new Ent(); }
                    else if (section == "TABLES" && val == "LAYER") { type = "@LAYER"; cur = new Ent(); }
                }
                else if (wantName && code == 2) { section = val; wantName = false; }
                else if (cur != null) { cur.Codes.Add(code); cur.Vals.Add(val); }
            }

            // extents
            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
            int npts = 0;
            foreach (Poly p in polys)
                foreach (PointF q in p.Pts)
                {
                    if (float.IsNaN(q.X) || float.IsNaN(q.Y) || float.IsInfinity(q.X) || float.IsInfinity(q.Y)) continue;
                    if (q.X < x0) x0 = q.X; if (q.X > x1) x1 = q.X;
                    if (q.Y < y0) y0 = q.Y; if (q.Y > y1) y1 = q.Y;
                    npts++;
                }
            if (npts < 2) throw new InvalidOperationException("no geometry");
            double w = x1 - x0, h = y1 - y0, ext = Math.Max(w, h);
            if (!(ext > 0)) ext = 1;
            double scale = size * 0.86 / ext;
            double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;

            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float pw = Math.Max(1f, size / 300f);
                Dictionary<int, Pen> pens = new Dictionary<int, Pen>();
                foreach (Poly p in polys)
                {
                    if (p.Pts.Count < 2) continue;
                    int aci = p.Aci;
                    if (aci == 256 || aci < 0) { if (!layerColor.TryGetValue(p.Layer ?? "", out aci)) aci = 7; }
                    Color c = aci >= 0 && aci < Aci.Length ? Aci[aci] : Color.Black;
                    Pen pen;
                    if (!pens.TryGetValue(c.ToArgb(), out pen))
                    {
                        pen = new Pen(c, pw); pen.LineJoin = LineJoin.Round;
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        pens[c.ToArgb()] = pen;
                    }
                    PointF[] pts = new PointF[p.Pts.Count];
                    bool ok = true;
                    for (int i = 0; i < pts.Length; i++)
                    {
                        float x = (float)((p.Pts[i].X - cx) * scale + size / 2.0), y = (float)(size / 2.0 - (p.Pts[i].Y - cy) * scale);
                        if (float.IsNaN(x) || float.IsNaN(y) || Math.Abs(x) > 1e6 || Math.Abs(y) > 1e6) { ok = false; break; }
                        pts[i] = new PointF(x, y);
                    }
                    if (ok) g.DrawLines(pen, pts);
                }
                foreach (Pen pen in pens.Values) pen.Dispose();
            }
            CadRender.Label(bmp, CadRender.Fmt(w) + " × " + CadRender.Fmt(h));
            return bmp;
        }

        static Poly NewPoly(Ent e)
        {
            Poly p = new Poly();
            p.Layer = e.Str(8, "0");
            p.Aci = (int)e.Dbl(62, 256);
            return p;
        }

        static void Add(Poly p, double x, double y, bool flip)
        {
            p.Pts.Add(new PointF((float)(flip ? -x : x), (float)y));
        }

        static void Arc(Poly p, double cx, double cy, double r, double a0, double a1, bool flip)
        {
            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(a1 - a0) / (Math.PI / 36)));
            for (int i = 0; i <= n; i++)
            {
                double t = a0 + (a1 - a0) * i / n;
                Add(p, cx + r * Math.Cos(t), cy + r * Math.Sin(t), flip);
            }
        }

        // polyline with bulges; v = {x, y, bulge}
        static void Bulged(Poly p, List<double[]> v, bool closed, bool flip)
        {
            int n = v.Count, segs = closed ? n : n - 1;
            Add(p, v[0][0], v[0][1], flip);
            for (int i = 0; i < segs; i++)
            {
                double[] a = v[i], b = v[(i + 1) % n];
                double bu = a[2];
                double dx = b[0] - a[0], dy = b[1] - a[1], len = Math.Sqrt(dx * dx + dy * dy);
                if (Math.Abs(bu) < 1e-9 || len < 1e-12) { Add(p, b[0], b[1], flip); continue; }
                double k = (1 - bu * bu) / (4 * bu);
                double cx = a[0] + dx / 2 - dy * k, cy = a[1] + dy / 2 + dx * k;
                double r = len * (1 + bu * bu) / (4 * Math.Abs(bu));
                double a0 = Math.Atan2(a[1] - cy, a[0] - cx), sweep = 4 * Math.Atan(bu);
                int m = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 36)));
                for (int j = 1; j <= m; j++)
                {
                    double t = a0 + sweep * j / m;
                    Add(p, cx + r * Math.Cos(t), cy + r * Math.Sin(t), flip);
                }
            }
        }

        static void Entity(string type, Ent e, List<Poly> polys)
        {
            if (e.Dbl(67, 0) != 0) return;      // paper space
            bool flip = e.Dbl(230, 1) < 0;
            const double D2R = Math.PI / 180;
            Poly p = NewPoly(e);
            switch (type)
            {
                case "LINE":
                    Add(p, e.Dbl(10, 0), e.Dbl(20, 0), false);
                    Add(p, e.Dbl(11, 0), e.Dbl(21, 0), false);
                    break;
                case "CIRCLE":
                    Arc(p, e.Dbl(10, 0), e.Dbl(20, 0), e.Dbl(40, 0), 0, Math.PI * 2, flip);
                    break;
                case "ARC":
                    {
                        double a0 = e.Dbl(50, 0) * D2R, a1 = e.Dbl(51, 360) * D2R;
                        while (a1 <= a0 + 1e-12) a1 += Math.PI * 2;
                        Arc(p, e.Dbl(10, 0), e.Dbl(20, 0), e.Dbl(40, 0), a0, a1, flip);
                    }
                    break;
                case "ELLIPSE":
                    {
                        double cx = e.Dbl(10, 0), cy = e.Dbl(20, 0), ax = e.Dbl(11, 0), ay = e.Dbl(21, 0), ratio = e.Dbl(40, 1);
                        double t0 = e.Dbl(41, 0), t1 = e.Dbl(42, Math.PI * 2);
                        while (t1 <= t0 + 1e-12) t1 += Math.PI * 2;
                        double bx = -ay * ratio, by = ax * ratio;
                        if (flip) { bx = -bx; by = -by; }
                        int n = Math.Max(8, (int)Math.Ceiling((t1 - t0) / (Math.PI / 36)));
                        for (int i = 0; i <= n; i++)
                        {
                            double t = t0 + (t1 - t0) * i / n;
                            Add(p, cx + ax * Math.Cos(t) + bx * Math.Sin(t), cy + ay * Math.Cos(t) + by * Math.Sin(t), false);
                        }
                    }
                    break;
                case "LWPOLYLINE":
                    {
                        List<double[]> v = new List<double[]>();
                        for (int i = 0; i < e.Codes.Count; i++)
                        {
                            int c = e.Codes[i];
                            if (c == 10) v.Add(new double[] { Num(e.Vals[i]), 0, 0 });
                            else if (c == 20 && v.Count > 0) v[v.Count - 1][1] = Num(e.Vals[i]);
                            else if (c == 42 && v.Count > 0) v[v.Count - 1][2] = Num(e.Vals[i]);
                        }
                        if (v.Count < 2) return;
                        Bulged(p, v, ((int)e.Dbl(70, 0) & 1) != 0, flip);
                    }
                    break;
                case "SPLINE":
                    {
                        int deg = (int)e.Dbl(71, 3);
                        List<double> knots = new List<double>(), wts = new List<double>();
                        List<V3> ctrl = new List<V3>(), fit = new List<V3>();
                        for (int i = 0; i < e.Codes.Count; i++)
                        {
                            int c = e.Codes[i]; double d = (c == 10 || c == 20 || c == 11 || c == 21 || c == 40 || c == 41) ? Num(e.Vals[i]) : 0;
                            if (c == 40) knots.Add(d);
                            else if (c == 41) wts.Add(d);
                            else if (c == 10) ctrl.Add(new V3(d, 0, 0));
                            else if (c == 20 && ctrl.Count > 0) { V3 q = ctrl[ctrl.Count - 1]; q.Y = d; ctrl[ctrl.Count - 1] = q; }
                            else if (c == 11) fit.Add(new V3(d, 0, 0));
                            else if (c == 21 && fit.Count > 0) { V3 q = fit[fit.Count - 1]; q.Y = d; fit[fit.Count - 1] = q; }
                        }
                        if (ctrl.Count > deg && knots.Count == ctrl.Count + deg + 1)
                        {
                            NurbsCurve nc = new NurbsCurve();
                            nc.Degree = deg; nc.Knots = knots.ToArray(); nc.Ctrl = ctrl.ToArray();
                            nc.W = wts.Count == ctrl.Count ? wts.ToArray() : null;
                            nc.T0 = nc.Knots[deg]; nc.T1 = nc.Knots[ctrl.Count];
                            foreach (V3 q in nc.Sample()) Add(p, q.X, q.Y, false);
                        }
                        else
                        {
                            List<V3> src = fit.Count > 1 ? fit : ctrl;
                            foreach (V3 q in src) Add(p, q.X, q.Y, false);
                        }
                    }
                    break;
                default:
                    return;
            }
            if (p.Pts.Count >= 2) polys.Add(p);
        }
    }
}
