using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

// A separate, non-activating window keeps just the task strip above Explorer.
// Never hide the system taskbar or change the monitor work area.
internal sealed class DockWindow : Form {
    const int WS_EX_TOOLWINDOW=0x80, WS_EX_NOACTIVATE=0x08000000;
    const int SWP_NOSIZE=1, SWP_NOMOVE=2, SWP_NOACTIVATE=16;
    const uint GA_ROOT=2, DWMWA_CLOAKED=14;
    static readonly IntPtr HWND_TOPMOST=new IntPtr(-1);
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { internal int left,top,right,bottom; }
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flag);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder text,int length);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,uint key,out int value,int size);

    internal readonly WebView2 Browser;
    internal bool Ready;
    internal string ActiveId;
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {
        get{
            var cp=base.CreateParams;
            cp.ExStyle|=WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE;
            return cp;
        }
    }
    internal DockWindow(Screen monitor){
        Text="SHIFT! · 任务栏";
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;
        BackColor=Color.FromArgb(12,11,16);
        TopMost=true;
        Bounds=Strip(monitor);
        Browser=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=BackColor};
        Controls.Add(Browser);
    }
    internal static Rectangle Strip(Screen screen){
        var b=screen.Bounds;
        int height=b.Bottom-screen.WorkingArea.Bottom;
        // Auto-hide or a side taskbar can leave no bottom reservation.
        if(height<8)height=Math.Max(32,Math.Min(64,b.Height/22));
        return new Rectangle(b.Left,b.Bottom-height,b.Width,height);
    }
    static string ClassOf(IntPtr h){
        var text=new StringBuilder(96);
        GetClassName(h,text,text.Capacity);
        return text.ToString();
    }
    internal static bool ShouldYield(IntPtr owner,IntPtr foreground,Rectangle screen){
        int cloak;
        if(DwmGetWindowAttribute(owner,DWMWA_CLOAKED,out cloak,4)==0&&cloak!=0)return true;
        if(foreground==IntPtr.Zero||foreground==owner||IsIconic(foreground)||IsZoomed(foreground))return false;
        Rect frame;
        if(!GetWindowRect(foreground,out frame)||frame.left>screen.Left||frame.right<screen.Right||
            frame.top>screen.Top||frame.bottom<screen.Bottom)return false;
        string name=ClassOf(foreground);
        return name!="Progman"&&name!="WorkerW"&&name!="Shell_TrayWnd"&&name!="Shell_SecondaryTrayWnd";
    }
    internal void Present(Screen screen){
        var strip=Strip(screen);
        if(Bounds!=strip)Bounds=strip;
        bool raise=!Visible;
        if(raise)Show();
        else{
            // Explorer can raise its own band after the foreground changes.
            // Leave all other popups, menus and accessibility tools alone.
            var hit=GetAncestor(WindowFromPoint(new Point(strip.Left+strip.Width/2,strip.Bottom-3)),GA_ROOT);
            if(hit==Handle)return;
            string name=ClassOf(hit);
            raise=name=="Shell_TrayWnd"||name=="Shell_SecondaryTrayWnd";
        }
        if(raise)SetWindowPos(Handle,HWND_TOPMOST,0,0,0,0,SWP_NOACTIVATE|SWP_NOMOVE|SWP_NOSIZE);
    }
}
