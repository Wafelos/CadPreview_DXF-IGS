using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace CadPreview
{
    // Console tool:  CadPreviewTest.exe <file> <out.png> [size]
    //                CadPreviewTest.exe --batch <list.txt> <outDir|-> [size]
    public static class TestProgram
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (args.Length >= 3 && args[0] == "--batch")
            {
                int size = args.Length > 3 ? int.Parse(args[3]) : 256;
                int ok = 0, fail = 0; long worst = 0; string worstName = "";
                int faces = 0, filled = 0, mism = 0;
                foreach (string f in File.ReadAllLines(args[1], System.Text.Encoding.UTF8))
                {
                    if (f.Trim().Length == 0) continue;
                    Stopwatch sw = Stopwatch.StartNew();
                    try
                    {
                        byte[] d = File.ReadAllBytes(f);
                        if (f.ToLowerInvariant().EndsWith(".dxf"))
                        {
                            using (Bitmap b = CadRender.Render(d, f, size))
                                if (args[2] != "-") b.Save(Path.Combine(args[2], ok + "_" + Path.GetFileName(f) + ".png"), ImageFormat.Png);
                        }
                        else
                        {
                            IgesModel m = IgesModel.Load(d);
                            faces += m.FacesTotal; filled += m.FacesFilled; mism += m.FacesMismatch;
                            if (m.FacesFilled < m.FacesTotal)
                                Console.WriteLine("PARTIAL " + m.FacesFilled + "/" + m.FacesTotal + " mismatch " + m.FacesMismatch + " max " + m.MaxMismatch.ToString("0.###") + "  " + f);
                            using (Bitmap b = IgesRenderer.Render(m, size))
                                if (args[2] != "-") b.Save(Path.Combine(args[2], ok + "_" + Path.GetFileName(f) + ".png"), ImageFormat.Png);
                        }
                        ok++;
                    }
                    catch (Exception ex) { fail++; Console.WriteLine("FAIL " + f + " : " + ex.GetType().Name + " " + ex.Message); }
                    if (sw.ElapsedMilliseconds > worst) { worst = sw.ElapsedMilliseconds; worstName = f; }
                }
                Console.WriteLine("ok " + ok + ", fail " + fail + ", slowest " + worst + " ms: " + worstName);
                Console.WriteLine("faces " + faces + ", filled " + filled + ", mismatch " + mism);
                return 0;
            }
            if (args.Length < 2) { Console.WriteLine("usage: CadPreviewTest <file> <out.png> [size]"); return 1; }
            int sz = args.Length > 2 ? int.Parse(args[2]) : 512;
            Stopwatch t = Stopwatch.StartNew();
            byte[] data = File.ReadAllBytes(args[0]);
            using (Bitmap bmp = CadRender.Render(data, args[0], sz)) bmp.Save(args[1], ImageFormat.Png);
            Console.WriteLine("done in " + t.ElapsedMilliseconds + " ms");
            return 0;
        }
    }
}
