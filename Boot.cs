using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
[assembly: AssemblyTitle("SHIFT!")]
[assembly: AssemblyProduct("ShiftDesk")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]
internal static class Boot {
    public const string Title = "SHIFT!  ·  桌面";
    public static readonly string Root =
#if CHECK
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"qa-data");
#else
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ShiftDesk");
#endif
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int n);
    public static byte[] Asset(string id) {
        using(var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(id)) {
            if(stream==null)throw new FileNotFoundException(id);
            using(var ms=new MemoryStream()){stream.CopyTo(ms);return ms.ToArray();}
        }
    }
    public static string Digest(byte[] data) {
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    }
    [STAThread]
    static void Main(){
        bool first;
        using(var once = new Mutex(true, "Local\\ShiftDesk_7A9DB2"
#if CHECK
        +"check"
#endif
        ,out first)){
            if(!first){
                var h=FindWindow(null,Title);
                if(h!=IntPtr.Zero){if(IsIconic(h)) ShowWindow(h,9);SetForegroundWindow(h);}
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try{
                Directory.CreateDirectory(Root);
                AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs ev){
                    string id=new AssemblyName(ev.Name).Name;
                    if(id=="Microsoft.Web.WebView2.Core"||id=="Microsoft.Web.WebView2.WinForms")
                        return Assembly.Load(Asset(id+".dll"));
                    return null;
                };
                var loader=Asset("WebView2Loader.dll");
                var dir=Path.Combine(Root,"runtime",Digest(loader).Substring(0,16));
                Directory.CreateDirectory(dir);
                var dest=Path.Combine(dir,"WebView2Loader.dll");
                if(!File.Exists(dest)||Digest(File.ReadAllBytes(dest))!=Digest(loader)) {
                    File.WriteAllBytes(dest,loader);
                }
                if(Digest(File.ReadAllBytes(dest))!=Digest(loader)) throw new IOException("运行库文件校验失败");
                Run(dir);
            }catch(Exception ex){Error(ex);}
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(string dir){
        Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(dir);
        Application.Run(new Desk());
    }
    public static void Error(Exception ex){
#if CHECK
        File.WriteAllText(Path.Combine(Root,"error.txt"),ex.ToString());
#else
        MessageBox.Show("启动失败。请检查 Microsoft Edge WebView2 运行时及本地存储空间。\n\n"+ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
#endif
    }
}
