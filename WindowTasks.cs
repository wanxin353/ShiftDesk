using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Only the current in-memory list can be activated. No window handles, paths
// or command lines are accepted from the web view.
internal sealed class WindowTasks {
    const int GWL_EXSTYLE=-20, WS_EX_TOOLWINDOW=0x80, WS_EX_APPWINDOW=0x40000, WS_EX_NOACTIVATE=0x08000000;
    const uint GW_OWNER=4, DWMWA_CLOAKED=14, WM_GETICON=0x7f, SMTO_ABORTIFHUNG=2;
    const int SW_RESTORE=9;
    static readonly uint Self=(uint)Process.GetCurrentProcess().Id;
    static readonly SemaphoreSlim IconSlots=new SemaphoreSlim(4);
    delegate bool Callback(IntPtr w, IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback fn, IntPtr arg);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint code);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr w);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder s,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder s,int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,uint key,out int value,int size);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w,int mode);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr w,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeout(
        IntPtr w,uint msg,IntPtr param,IntPtr value,uint flags,uint ms,out IntPtr result);

    internal sealed class Window {
        internal IntPtr handle;
        internal uint pid,thread;
        internal string id,title;
        internal bool minimized;
        internal Task<byte[]> image;
        internal bool Valid(){
            uint owner;
            return GetWindowThreadProcessId(handle,out owner)==thread && owner==pid &&
                   pid!=Self && Visible(handle);
        }
    }

    static bool Visible(IntPtr w){
        int cloak;
        return IsWindowVisible(w) && (DwmGetWindowAttribute(w,DWMWA_CLOAKED,out cloak,4)!=0 || cloak==0);
    }
    // GetWindowText reads the caption of a foreign top-level window. Do not
    // walk child controls or query titles of this process from a worker.
    internal static List<Window> Read(){
        var result=new List<Window>();
        var desktop=GetShellWindow();
        var text=new StringBuilder(1024);
        bool ok=EnumWindows(delegate(IntPtr w, IntPtr unused){
            uint pid;
            uint thread=GetWindowThreadProcessId(w,out pid);
            if(thread==0||pid==Self||w==desktop||!Visible(w))return true;
            int ex=GetWindowLong(w,GWL_EXSTYLE);
            if((ex&WS_EX_APPWINDOW)==0 &&
                ((ex&(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE))!=0||GetWindow(w,GW_OWNER)!=IntPtr.Zero))return true;
            GetClassName(w,text,text.Capacity);
            switch(text.ToString()){
                case "Progman": case "WorkerW": case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd": case "Windows.UI.Core.CoreWindow": return true;
            }
            if(GetWindowText(w,text,text.Capacity)==0)return true;
            string title=text.ToString().Trim();
            if(title.Length!=0)result.Add(new Window{handle=w,pid=pid,thread=thread,
                title=title,minimized=IsIconic(w)});
            return true;
        },IntPtr.Zero);
        if(!ok)throw new InvalidOperationException("Window enumeration failed");
        return result;
    }
    // Maintain a stable order on activation and reuse icons only for the
    // same window, thread and process. Dropped entries release their caches.
    List<Window> live=new List<Window>();
    internal bool Update(List<Window> found){
        var byHandle=found.ToDictionary(x=>x.handle);
        var next=new List<Window>();
        bool changed=found.Count!=live.Count;
        foreach(var old in live){
            Window w;
            if(!byHandle.TryGetValue(old.handle,out w)||old.thread!=w.thread||old.pid!=w.pid){
                changed=true;
                continue;
            }
            if(w.title!=old.title||w.minimized!=old.minimized)changed=true;
            old.title=w.title;
            old.minimized=w.minimized;
            next.Add(old);
            byHandle.Remove(w.handle);
        }
        foreach(var w in found)if(byHandle.ContainsKey(w.handle)){
            w.id=Guid.NewGuid().ToString("N");next.Add(w);
        }
        live=next;
        return changed;
    }
    internal string ActiveId(IntPtr handle){
        var w=live.FirstOrDefault(x=>x.handle==handle);
        return w==null?"":w.id;
    }
    internal object Snapshot(){
        return live.Select(w=>new {w.id,w.title,w.minimized}).ToArray();
    }
    internal void Clear(){live.Clear();}
    internal async Task<byte[]> IconFor(string id){
        var w=live.FirstOrDefault(x=>x.id==id);
        if(w==null)return null;
        if(w.image==null)w.image=ReadIcon(w);
        return await w.image;
    }
    static async Task<byte[]> ReadIcon(Window w){
        await IconSlots.WaitAsync();
        try{return await Task.Run(()=>EncodeIcon(w));}
        finally{IconSlots.Release();}
    }
    static byte[] EncodeIcon(Window w){
        try{
            if(!w.Valid())return null;
            IntPtr icon;
            // The icon belongs to the other process. Dispose only our copy.
            SendMessageTimeout(w.handle,WM_GETICON,(IntPtr)1,IntPtr.Zero,SMTO_ABORTIFHUNG,70,out icon);
            if(icon==IntPtr.Zero)icon=GetClassLongPtr(w.handle,-14);
            if(icon==IntPtr.Zero)icon=GetClassLongPtr(w.handle,-34);
            if(icon==IntPtr.Zero)SendMessageTimeout(w.handle,WM_GETICON,(IntPtr)2,IntPtr.Zero,SMTO_ABORTIFHUNG,70,out icon);
            if(icon!=IntPtr.Zero){
                using(var copy=(Icon)Icon.FromHandle(icon).Clone())
                using(var image=copy.ToBitmap())
                using(var buffer=new MemoryStream()){
                    image.Save(buffer,ImageFormat.Png);return buffer.ToArray();
                }
            }
        }catch(Exception){/* Some applications only have a file icon. */}
        try{
            using(var p=Process.GetProcessById((int)w.pid))
                if(w.Valid())return Icons.Read(p.MainModule.FileName);
        }catch(Exception){/* A generic glyph is shown for protected apps. */}
        return null;
    }
    internal async Task<string> SwitchTo(string id){
        var w=live.FirstOrDefault(x=>x.id==id);
        if(w==null||!w.Valid())return "窗口已关闭或已移到其他桌面";
        var target=w.handle;
        if(IsIconic(target))ShowWindowAsync(target,SW_RESTORE);
        // An owner may be disabled until the user answers a modal dialog.
        var popup=GetLastActivePopup(target);
        if(!IsWindowEnabled(target)&&popup!=target&&Visible(popup))target=popup;
        if(target!=w.handle&&IsIconic(target))ShowWindowAsync(target,SW_RESTORE);
        SetForegroundWindow(target);
        await Task.Delay(180);
        if(!w.Valid())return null;
        var fg=GetForegroundWindow();
        if((fg==target||fg==w.handle||fg==GetLastActivePopup(w.handle))&&!IsIconic(target))return null;
        // Respect Windows focus rules. Never force other apps to be topmost.
        return "未能切换窗口，请用 Alt + Tab 查看";
    }
}
