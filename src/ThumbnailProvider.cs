using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace CadPreview
{
    [ComImport, Guid("e357fccd-a995-4576-b01f-234630154e96"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IThumbnailProvider
    {
        void GetThumbnail(uint cx, out IntPtr hBitmap, out int bitmapType);
    }

    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInitializeWithStream
    {
        void Initialize(IStream stream, uint grfMode);
    }

    // Windows Explorer thumbnail handler for DXF and IGES files.
    // Explorer shows the same picture in the preview pane (Alt+P).
    [ComVisible(true), Guid("5D2A7B6E-3F41-4C8B-9E57-A1C0D4F2B683"), ClassInterface(ClassInterfaceType.None)]
    public class ThumbnailProvider : IThumbnailProvider, IInitializeWithStream
    {
        byte[] data;
        string name;

        public void Initialize(IStream stream, uint grfMode)
        {
            System.Runtime.InteropServices.ComTypes.STATSTG st;
            stream.Stat(out st, 0);
            name = st.pwcsName;
            if (st.cbSize > 96L * 1024 * 1024) throw new InvalidOperationException("file too large");
            using (MemoryStream ms = new MemoryStream((int)Math.Max(0, st.cbSize)))
            {
                byte[] buf = new byte[1 << 16];
                IntPtr pcb = Marshal.AllocCoTaskMem(4);
                try
                {
                    while (true)
                    {
                        Marshal.WriteInt32(pcb, 0);
                        stream.Read(buf, buf.Length, pcb);
                        int got = Marshal.ReadInt32(pcb);
                        if (got <= 0) break;
                        ms.Write(buf, 0, got);
                    }
                }
                finally { Marshal.FreeCoTaskMem(pcb); }
                data = ms.ToArray();
            }
            Marshal.ReleaseComObject(stream);
        }

        public void GetThumbnail(uint cx, out IntPtr hBitmap, out int bitmapType)
        {
            if (data == null) throw new InvalidOperationException();
            using (Bitmap bmp = CadRender.Render(data, name, (int)cx))
            {
                hBitmap = bmp.GetHbitmap(Color.White);
            }
            bitmapType = 1;     // WTSAT_RGB
        }
    }
}
