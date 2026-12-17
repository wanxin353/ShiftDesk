using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
internal sealed partial class Desk : Form {
    const string Origin="https://shift.local/";
    static readonly Dictionary<string,string> resources=new Dictionary<string,string>{
        {"files.js","text/javascript; charset=utf-8"},{"files.css","text/css; charset=utf-8"},
        {"taskbar.js","text/javascript; charset=utf-8"},{"taskbar.css","text/css; charset=utf-8"},
        {"dock.html","text/html; charset=utf-8"},{"index.html","text/html; charset=utf-8"},{"style.css","text/css; charset=utf-8"},
        {"cut.js","text/javascript; charset=utf-8"},{"fx.js","text/javascript; charset=utf-8"},{"app.js","text/javascript; charset=utf-8"}
    };
    readonly JavaScriptSerializer serializer=new JavaScriptSerializer{MaxJsonLength=8388608};
    WebView2 view;
    CoreWebView2 core;CoreWebView2Environment env;
    Catalog catalog;
    bool scanning=false,picking=false,full=true,closing=false;
    readonly WindowTasks windows=new WindowTasks();
    readonly Timer windowTimer=new Timer{Interval=850};
    DockWindow dock;
    const int DockIdleMs=200;
    readonly Timer dockTimer=new Timer{Interval=DockIdleMs};
    int dockTransition;
    bool ready,reading,windowError,firstSnapshot;
    int viewGeneration;
    Rectangle restore;
    int lastOpen;
    [DllImport("user32.dll")]static extern bool ReleaseCapture();
    [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    public Desk(){
        AutoScaleMode=AutoScaleMode.None;
        Text=Boot.Title;Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        BackColor=Color.FromArgb(13,13,16);
        var screen=Screen.FromPoint(Cursor.Position);
        var work=screen.WorkingArea;
        var w=(int)(work.Width*.84);var h=(int)(work.Height*.85);
        MinimumSize=new Size(Math.Min(work.Width,760),Math.Min(work.Height,510));
        restore=new Rectangle(work.X+(work.Width-w)/2,work.Y+(work.Height-h)/2,w,h);
        Bounds=screen.Bounds;
#if CHECK
        ShowInTaskbar=false;Opacity=0;Bounds=new Rectangle(0,0,1600,960);
#endif
        view=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=BackColor};
        Controls.Add(view);
        InitFiles();
        Shown+=async delegate{await StartWeb();};
        windowTimer.Tick+=delegate{PollWindows();};
        dockTimer.Tick+=delegate{
            if(dockTimer.Interval!=DockIdleMs&&unchecked((uint)(Environment.TickCount-dockTransition))>=320)
                dockTimer.Interval=DockIdleMs;
            SyncDock();
        };
        Activated+=delegate{SetMemory(core,false);PauseFiles(false);HideDock();PollWindows();};
        Deactivate+=delegate{SetMemory(core,true);PauseFiles(true);SyncDock(true);};
        Resize+=delegate{
            if(WindowState==FormWindowState.Minimized){SetMemory(core,true);PauseFiles(true);HideDock();}
        };
        FormClosing+=delegate{closing=true;windowTimer.Stop();dockTimer.Stop();};
        FormClosed+=delegate{
            if(dock!=null)dock.Dispose();
            dockTimer.Dispose();windowTimer.Dispose();windows.Clear();
        };
        FormClosed+=delegate{view.Dispose();};
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape&&!picking){
            if(!closing)BeginInvoke((Action)Close);
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
    // Keep both surfaces ready to display immediately, but let WebView2
    // shed renderer caches when a surface is hidden or in the background.
    void SetMemory(CoreWebView2 web,bool low){
        if(closing||web==null)return;
        try{
            web.MemoryUsageTargetLevel=low?CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
        }catch(NotImplementedException){} // Older runtimes
        catch(InvalidOperationException){}
        catch(COMException){}
    }
    void Configure(WebView2 browser,string page,Action<string,string> dispatch){
        var client=browser.CoreWebView2;
        var s=client.Settings;
        s.AreDevToolsEnabled=false;s.AreDefaultContextMenusEnabled=false;
        s.IsZoomControlEnabled=false;s.AreBrowserAcceleratorKeysEnabled=false;
        s.IsStatusBarEnabled=false;s.IsBuiltInErrorPageEnabled=false;
        s.IsGeneralAutofillEnabled=false;s.IsPasswordAutosaveEnabled=false;
        s.AreHostObjectsAllowed=false;s.IsWebMessageEnabled=true;
        browser.AllowExternalDrop=false;
        client.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
        client.WebResourceRequested+=Serve;
        client.NavigationStarting+=(o,e)=>e.Cancel=e.Uri!=Origin+page;
        client.NewWindowRequested+=(o,e)=>e.Handled=true;
        client.PermissionRequested+=(o,e)=>e.State=CoreWebView2PermissionState.Deny;
        client.DownloadStarting+=(o,e)=>e.Cancel=true;
        client.WebMessageReceived+=(o,e)=>{
            if(e.Source!=Origin+page||closing)return;
            try{
                var m=serializer.Deserialize<Dictionary<string,string>>(e.WebMessageAsJson);
                if(m.ContainsKey("op"))dispatch(m["op"],m.ContainsKey("id")?m["id"]:"");
            }catch(Exception){Send(new {type="error",text="未能完成操作，请重试"});}
        };
        client.Navigate(Origin+page);
    }
    async Task StartWeb(){
        try{
            env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Boot.Root,"webview"));
            if(closing)return;
            await view.EnsureCoreWebView2Async(env);
            if(closing)return;
            core=view.CoreWebView2;
            Configure(view,"index.html",Dispatch);
            view.Focus();
        }catch(Exception ex){if(!closing){Boot.Error(ex);Close();}return;}
        try{
            dock=new DockWindow(Screen.FromControl(this));
#if CHECK
            dock.Opacity=0;
#endif
            // Create the host without showing or activating it during startup.
            var handle=dock.Handle;
            await dock.Browser.EnsureCoreWebView2Async(env);
            if(closing)return;
            Configure(dock.Browser,"dock.html",DockDispatch);
            dock.Browser.CoreWebView2.ProcessFailed+=(o,e)=>{
                if(!closing&&e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited){
                    dock.Ready=false;
                    HideDock();
                    dock.Browser.Reload();
                }
            };
        }catch(Exception){
            if(closing)return;
            if(dock!=null){dock.Dispose();dock=null;}
            Send(new {type="error",text="外部任务栏加载失败，请重启 SHIFT!"});
        }
    }
    async void Serve(object sender,CoreWebView2WebResourceRequestedEventArgs e){
        var token=e.GetDeferral();
        try{
            string name=e.Request.Uri.StartsWith(Origin,StringComparison.Ordinal)?e.Request.Uri.Substring(Origin.Length):"";
            string mime="text/plain";byte[] data=null;
            if(resources.ContainsKey(name)){data=Boot.Asset(name);mime=resources[name];}
            else if(name.StartsWith("window-icon/")&&full){
                data=await windows.IconFor(name.Substring("window-icon/".Length));
                mime="image/png";
            }
            else if(name.StartsWith("icon/")&&catalog!=null){
                Entry item;
                if(catalog.Items.TryGetValue(name.Substring(5),out item)){
                    data=await Icons.Fetch(item);
                    mime="image/png";
                }
            }
            if(closing)return;
            var headers="Content-Type: "+mime+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; style-src 'self' 'unsafe-inline'; script-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            e.Response=env.CreateWebResourceResponse(new MemoryStream(data??new byte[0]),data==null?404:200,data==null?"Not found":"OK",headers);
        }catch(Exception){}finally{try{token.Complete();}catch(Exception){}}
    }
    void Send(object data){
        if(!closing&&core!=null)core.PostWebMessageAsJson(serializer.Serialize(data));
    }
    void Publish(string newId){
        Send(new {type="items",items=catalog.Items.Values.ToArray(),newId=newId});
    }
    async void Scan(){
        if(scanning)return;scanning=true;
        try{
            catalog=await Task.Run(()=>Catalog.Scan());
            if(closing)return;
            Publish(null);
#if CHECK
            File.WriteAllText(Path.Combine(Boot.Root,"items.json"),serializer.Serialize(catalog.Items.Values.ToArray()));
            await Verify();
#endif
        }catch(Exception ex){
#if CHECK
            Boot.Error(ex);Close();
#else
            Send(new{type="error",text="读取应用失败，请重新扫描。"+ex.Message});
#endif
        }finally{scanning=false;}
    }
    void Browse(bool folder){
        if(picking||scanning||catalog==null)return;
        picking=true;
        try{
            string path=null;
            if(folder){
                using(var d=new FolderBrowserDialog{ShowNewFolderButton=false,Description="选择一个本机文件夹加入当前功能页"}){
                    if(d.ShowDialog(this)==DialogResult.OK)path=d.SelectedPath;
                }
            }else{
                using(var d=new OpenFileDialog{Title="添加应用或快捷方式",Filter="Windows 应用或快捷方式|*.exe;*.lnk",CheckFileExists=true,DereferenceLinks=false,RestoreDirectory=true}){
                    if(d.ShowDialog(this)==DialogResult.OK)path=d.FileName;
                }
            }
            if(path!=null){
                Entry x=catalog.Remember(path,folder);
                if(x==null)Send(new{type="error",text="请选择本机应用、快捷方式或文件夹"});
                else Publish(x.id);
            }
        }catch(Exception){Send(new{type="error",text="无法添加，请检查文件位置和权限"});}
        finally{picking=false;view.Focus();}
    }
    void SendDock(object data){
        if(!closing&&dock!=null&&dock.Ready)
            dock.Browser.CoreWebView2.PostWebMessageAsJson(serializer.Serialize(data));
    }
    void SendBoth(object data){Send(data);SendDock(data);}
    void HideDock(){
        if(dock==null||!dock.Visible)return;
        dock.Hide();
        SetMemory(dock.Browser.CoreWebView2,true);
        dock.ActiveId=null;
        Send(new{type="detached",visible=false});
    }
    void SyncDock(bool leaving=false){
        if(closing||dock==null||!dock.Ready)return;
        var foreground=DockWindow.GetForegroundWindow();
        if(!ready||!full||picking||!Visible||WindowState==FormWindowState.Minimized||
           (!leaving&&foreground==Handle)){
            HideDock();return;
        }
        var screen=Screen.FromControl(this);
        if(DockWindow.ShouldYield(Handle,foreground,screen.Bounds)){
            HideDock();return;
        }
        // Explorer may bring its band forward just after focus changes.
        // Check on the next message and at frame intervals only during handoff.
        if(leaving){
            dockTransition=Environment.TickCount;
            dockTimer.Interval=15;
            BeginInvoke((Action)(()=>SyncDock()));
        }
        bool wasVisible=dock.Visible;
        if(!wasVisible)SetMemory(dock.Browser.CoreWebView2,false);
        dock.Present(screen);
        if(!wasVisible)Send(new{type="detached",visible=true});
        var active=windows.ActiveId(foreground);
        if(active!=dock.ActiveId){
            dock.ActiveId=active;
            SendDock(new{type="active",id=active});
        }
    }
    void DockDispatch(string op,string id){
        if(op=="ready"){
            dock.Ready=true;
            SetMemory(dock.Browser.CoreWebView2,!dock.Visible);
            SendDock(new{type="display",full=full});
            if(full)SendDock(new{type="windows",windows=windows.Snapshot()});
            SyncDock();return;
        }
        // This view can only use the running-window controls.
        if(!full||!dock.Visible||picking)return;
        if(op=="switch"){Send(new{type="dockSound"});SwitchWindow(id);return;}
        if(op=="quit"){BeginInvoke((Action)Close);return;}
        if(op=="full"){Dispatch("full","");return;}
        if(op=="home"||op=="list"||op=="files"){
            Activate();
            view.Focus();
            if(op=="list")Send(new{type="runningList"});
            else if(op=="files")Send(new{type="showFiles"});
            else Send(new{type="dockSound"});
        }
    }
    void UpdateDisplay(){
        ++viewGeneration;
        windowTimer.Stop();dockTimer.Stop();
        HideDock();
        windows.Clear();
        windowError=false;
        firstSnapshot=true;
        SendBoth(new {type="display",full=full});
        if(full){windowTimer.Start();dockTimer.Start();PollWindows();}
    }
    async void PollWindows(){
        if(!ready||!full||closing||reading||WindowState==FormWindowState.Minimized)return;
        int generation=viewGeneration;
        reading=true;
        try{
            var list=await Task.Run(()=>WindowTasks.Read());
            if(closing||generation!=viewGeneration)return;
            if(windows.Update(list)||windowError||firstSnapshot){
                firstSnapshot=false;
                SendBoth(new{type="windows",windows=windows.Snapshot()});
                windowError=false;
                SyncDock();
            }
        }catch(Exception){
            if(!closing&&generation==viewGeneration&&!windowError){
                windowError=true;
                SendBoth(new{type="windows",windows=new object[0],error=true});
            }
        }finally{reading=false;}
    }
    async void SwitchWindow(string id){
        if(!full||closing||picking)return;
        string error;
        SyncDock(true);
        try{error=await windows.SwitchTo(id);}
        catch(Exception){error="窗口暂时不可用";}
        if(closing||!full)return;
        SyncDock();
        if(error!=null){
            if(ContainsFocus)Send(new{type="error",text=error});
            else if(dock!=null&&dock.Visible)SendDock(new{type="error",text=error});
        }
        PollWindows();
    }
    void Dispatch(string op,string id){
        if(op=="ready"){ready=true;UpdateDisplay();Scan();return;}
        if(op.StartsWith("file",StringComparison.Ordinal)){FileDispatch(op,id);return;}
        if(op=="refresh"){Scan();return;}
        if(op=="switch"){SwitchWindow(id);return;}
        if(op=="quit"){BeginInvoke((Action)Close);return;}
        if(op=="min"){WindowState=FormWindowState.Minimized;return;}
        if(op=="size"||op=="full"){
            var screen=Screen.FromControl(this);
            if(op=="full"){full=!full;Bounds=full?screen.Bounds:screen.WorkingArea;}
            else if(Bounds==screen.WorkingArea&&!full){Bounds=restore;}
            else{full=false;Bounds=screen.WorkingArea;}
            UpdateDisplay();return;
        }
        if(op=="drag"&&!full&&Bounds!=Screen.FromControl(this).WorkingArea){
            ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);restore=Bounds;return;
        }
        if(op=="pick"||op=="folder"){BeginInvoke((Action)(()=>Browse(op=="folder")));return;}
        Entry item;
        if(catalog==null||!catalog.Items.TryGetValue(id,out item))return;
        if(op=="forget"&&item.custom&&!scanning){catalog.Forget(item);Publish("");return;}
        if(op!="open"&&op!="openMin")return;
        int tick=Environment.TickCount;
        if(lastOpen!=0&&unchecked((uint)(tick-lastOpen))<450)return;
        lastOpen=tick;
        try{
#if CHECK
            File.AppendAllText(Path.Combine(Boot.Root,"dispatch.txt"),item.id+" "+item.name+"\n");
#else
            Catalog.Launch(item);
#endif
            if(op=="openMin")WindowState=FormWindowState.Minimized;
            Send(new{type="opened",name=item.name});
        }catch(Exception){Send(new{type="error",text="未能打开 "+item.name+"，请检查快捷方式或重新扫描"});}
    }
#if CHECK
    async Task CheckBar(bool expected){
        string state=await core.ExecuteScriptAsync(
            "document.body.classList.contains('withTasks') && !document.getElementById('runningDock').hidden");
        if(full!=expected||state!=(expected?"true":"false"))throw new Exception("Incorrect taskbar state");
        if(dock==null||!dock.Ready||!dock.TopMost||dock.ShowInTaskbar)
            throw new Exception("Companion taskbar did not initialize");
        var other=await dock.Browser.CoreWebView2.ExecuteScriptAsync(
            "document.body.classList.contains('compact') && !document.getElementById('runningDock').hidden");
        if(other!=state||(!expected&&dock.Visible))throw new Exception("Taskbar modes out of sync");
        var screen=Screen.FromControl(this);
        var strip=DockWindow.Strip(screen);
        if(strip.Bottom!=screen.Bounds.Bottom||strip.Width!=screen.Bounds.Width||
            (screen.Bounds.Bottom-screen.WorkingArea.Bottom>=8&&strip.Top!=screen.WorkingArea.Bottom))
            throw new Exception("Taskbar outside the reserved strip");
    }
    async Task Verify(){
        await Task.Delay(1800);
        await CheckBar(true);
        await VerifyFileSearch();
        string root=Boot.Root;
        string js="JSON.stringify({title:document.title,body:document.body.innerText.slice(0,600),icons:[...document.images].map(x=>x.naturalWidth),errors:window.faults})";
        File.WriteAllText(Path.Combine(root,"report.json"),await core.ExecuteScriptAsync(js));
        using(var file=File.Create(Path.Combine(root,"screen.png")))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        await core.ExecuteScriptAsync("document.querySelector('.tile')?.click()");
        await Task.Delay(400);
        await core.ExecuteScriptAsync("document.querySelector('#settings')?.click()");
        await Task.Delay(1250);
        File.WriteAllText(Path.Combine(root,"report2.json"),await core.ExecuteScriptAsync(js));
        using(var file=File.Create(Path.Combine(root,"settings.png")))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        await core.ExecuteScriptAsync("document.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,cancelable:true}))");
        await Task.Delay(550);
        File.WriteAllText(Path.Combine(root,"state.txt"),await core.ExecuteScriptAsync("JSON.stringify([panel,document.querySelectorAll('.tile').length,window.faults])"));
        await core.ExecuteScriptAsync("document.getElementById('dockMode').click()");
        await Task.Delay(400);
        await CheckBar(false);
        await core.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown',{key:'F11',bubbles:true}))");
        await Task.Delay(400);
        await CheckBar(true);
        await core.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
        await Task.Delay(900); if(!closing){File.WriteAllText(Path.Combine(root,"esc-failed.txt"),"timeout");Close();}
    }
#endif
}
