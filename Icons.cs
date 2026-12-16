using System;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
internal class Icons {
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory {
        [PreserveSig] int GetImage(Size size, uint options, out IntPtr bitmap);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DIB {
        public int type,width,height,stride;
        public ushort planes,depth;
        public IntPtr bits;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHCreateItemFromParsingName(string name,IntPtr ctx,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellItemImageFactory factory);
    [DllImport("gdi32.dll",EntryPoint="GetObjectW")]static extern int GetObject(IntPtr bm,int size,out DIB dib);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    static readonly SemaphoreSlim slots = new SemaphoreSlim(4);
    static readonly ConcurrentDictionary<string,byte[]> cache = new ConcurrentDictionary<string,byte[]>();
    public static async Task<byte[]> Fetch(Entry item) {
        byte[] hit;
        if(cache.TryGetValue(item.id,out hit))return hit;
        await slots.WaitAsync();
        try{
            var data=await Task.Run(()=>Read(item.path));
            if(data!=null)cache[item.id]=data;
            return data;
        }finally{slots.Release();}
    }
    internal static byte[] Read(string path){
        IShellItemImageFactory factory=null;
        IntPtr hb=IntPtr.Zero;
        try{
            Guid id=typeof(IShellItemImageFactory).GUID;
            if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out factory)==0 &&
                 factory.GetImage(new Size(96,96),4,out hb)==0 && hb!=IntPtr.Zero){
                DIB dib;
                if(GetObject(hb,Marshal.SizeOf(typeof(DIB)),out dib)!=0&&dib.bits!=IntPtr.Zero&&dib.depth==32&&dib.height>0){
                    using(var img=new Bitmap(dib.width,dib.height,-dib.stride,PixelFormat.Format32bppPArgb,IntPtr.Add(dib.bits,(dib.height-1)*dib.stride)))
                    using(var ms=new MemoryStream()){
                        img.Save(ms,ImageFormat.Png);return ms.ToArray();
                    }
                }
            }
            using(var icon=Icon.ExtractAssociatedIcon(path))if(icon!=null){
                using(var img=icon.ToBitmap())using(var ms=new MemoryStream()){img.Save(ms,ImageFormat.Png);return ms.ToArray();}
            }
        }catch(Exception){}finally{
            if(hb!=IntPtr.Zero) DeleteObject(hb);
            if(factory!=null)Marshal.FinalReleaseComObject(factory);
        }
        return null;
    }
}
