using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using CancelSource=System.Threading.CancellationTokenSource;

internal sealed partial class Desk {
    FileIndex fileIndex;
    FileQuery.Results currentFiles;
    FileQuery fileQuery;
    CancelSource searchCancel;
    readonly Timer fileTimer=new Timer{Interval=700};
    int fileVersion=-1,requestNumber,filePage,closedTick;
    bool filesVisible;
    string previousStatus;
    sealed class Request {
        public string text {get;set;}
        public string filter {get;set;}
        public string disk {get;set;}
        public int page {get;set;}
        public int serial {get;set;}
    }
    void InitFiles(){
        fileTimer.Tick+=delegate{
            if(filesVisible)UpdateFiles();
            else if(fileIndex!=null&&(fileIndex.Phase=="ready"||fileIndex.Phase=="error")&&
                    unchecked((uint)(Environment.TickCount-closedTick))>180000)ReleaseIndex();
        };
        FormClosing+=delegate{ReleaseIndex();fileTimer.Dispose();};
    }
    void ReleaseIndex(){
        fileTimer.Stop();
        CancelQuery();
        if(fileIndex!=null){fileIndex.Dispose();fileIndex=null;}
    }
    void CancelQuery(){
        if(searchCancel!=null){searchCancel.Cancel();searchCancel=null;}
        fileQuery=null;currentFiles=null;fileVersion=-1;
    }
    void UpdateFiles(){
        if(closing||fileIndex==null||!filesVisible)return;
        string phase=fileIndex.Phase;
        int total=fileIndex.Count;
        bool watch=fileIndex.WatchWarning,cache=fileIndex.CacheWarning;
        string status=phase+total+watch+cache+String.Join("",fileIndex.Roots);
        if(previousStatus!=status){
            previousStatus=status;
            Send(new{type="fileStatus",phase,total,watch,cache,drives=fileIndex.Roots});
        }
        if(fileQuery!=null&&searchCancel==null&&fileVersion!=fileIndex.Version)FindFiles();
    }
    async void FindFiles(){
        var query=fileQuery;
        var index=fileIndex;
        var tokenSource=new CancelSource();
        searchCancel=tokenSource;
        int version=index.Version,page=filePage;
        try{
            var result=await Task.Run(()=>query.Search(index.Snapshot(),page,tokenSource.Token));
            if(tokenSource.IsCancellationRequested||closing||!filesVisible)return;
            fileVersion=version;
            filePage=result.Page;
            currentFiles=result;
            Send(new{type="fileResults",serial=requestNumber,items=result.Rows,total=result.Total,
                page=result.Page,size=FileQuery.PageSize});
        }catch(OperationCanceledException){}
        catch(Exception){
            if(!tokenSource.IsCancellationRequested&&filesVisible&&!closing){
                fileVersion=version;
                Send(new{type="fileResults",serial=requestNumber,items=new object[0],total=0,page=0,size=FileQuery.PageSize,error=true});
            }
        }finally{
            if(searchCancel==tokenSource)searchCancel=null;
            tokenSource.Dispose();
        }
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr ILCreateFromPathW(string path);
    [DllImport("shell32.dll")] static extern void ILFree(IntPtr pidl);
    [DllImport("shell32.dll")] static extern int SHOpenFolderAndSelectItems(IntPtr pidl,uint count,IntPtr children,uint flags);
    static void RevealFile(string path){
        var pidl=ILCreateFromPathW(path);
        if(pidl==IntPtr.Zero)throw new IOException();
        try{Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(pidl,0,IntPtr.Zero,0));}
        finally{ILFree(pidl);}
    }
    void FileDispatch(string op,string id){
        if(op=="fileStart"){
            if(fileIndex==null){
#if CHECK
                var dir=Path.Combine(Boot.Root,"sample-files");
                Directory.CreateDirectory(dir);
                var data=Path.Combine(Boot.Root,"index");
                Directory.CreateDirectory(data);
                fileIndex=new FileIndex(data,dir);
#else
                fileIndex=new FileIndex(Boot.Root);
#endif
            }
            filesVisible=true;previousStatus=null;
            CancelQuery();fileTimer.Start();UpdateFiles();return;
        }
        if(!filesVisible||fileIndex==null)return;
        if(op=="fileStop"){
            filesVisible=false;closedTick=Environment.TickCount;CancelQuery();return;
        }
        if(op=="fileRefresh"){fileIndex.Refresh();return;}
        if(op=="fileQuery"){
            var r=serializer.Deserialize<Request>(id);
            if(r==null||r.text==null||r.text.Length>320)return;
            CancelQuery();
            if(String.IsNullOrWhiteSpace(r.text))return;
            requestNumber=r.serial;filePage=Math.Max(0,Math.Min(1000000,r.page));
            fileQuery=new FileQuery(r.text,r.filter,r.disk??"");
            FindFiles();return;
        }
        if(op!="fileOpen"&&op!="fileLocate"&&op!="fileCopy")return;
        // Only accept short-lived IDs from the last result page. Never
        // execute a command or a file path supplied by the web view.
        var row=currentFiles==null?null:currentFiles.Rows.FirstOrDefault(x=>x.id==id);
        if(row==null){Send(new{type="error",text="搜索结果已更新，请重新选择"});return;}
        try{
            if(!FileIndex.Exists(row.Path,row.folder)){
                Send(new{type="error",text="文件已移动、删除或暂时无法访问"});return;
            }
#if CHECK
            File.AppendAllText(Path.Combine(Boot.Root,"file-actions.txt"),op+" "+row.name+"\n");
#else
            if(op=="fileCopy")Clipboard.SetText(row.Path);
            else if(op=="fileLocate")RevealFile(row.Path);
            else Process.Start(new ProcessStartInfo(row.Path){UseShellExecute=true});
#endif
            if(op=="fileCopy")Send(new{type="fileCopied"});
        }catch(Exception){Send(new{type="error",text=op=="fileCopy"?"剪贴板暂时不可用":"操作失败，请检查文件权限和默认打开方式"});}
    }
#if CHECK
    async Task WaitFiles(string condition){
        for(int n=0;n<65;n++){
            if(await core.ExecuteScriptAsync(condition)=="true")return;
            await Task.Delay(90);
        }
        throw new Exception("File search timeout: "+condition);
    }
    async Task VerifyFileSearch(){
        await core.ExecuteScriptAsync("document.getElementById('fileLaunch').click()");
        await WaitFiles("document.querySelector('#indexState')?.textContent.includes('就绪')");
        string token="shift"+Guid.NewGuid().ToString("N").Substring(0,10);
        string dir=Path.Combine(Boot.Root,"sample-files");
        string path=Path.Combine(dir,token+"测试 A.pdf");
        string renamed=Path.Combine(dir,token+"测试 B.pdf");
        string actions=Path.Combine(Boot.Root,"file-actions.txt");
        try{
            await core.ExecuteScriptAsync("const testBox=document.getElementById('fileInput');testBox.value='"+token+" 测试 *.pdf';testBox.dispatchEvent(new Event('input'))");
            await WaitFiles("!!document.querySelector('#fileMissing')");
            File.WriteAllText(path,"");
            await WaitFiles("document.querySelector('.fileText b')?.textContent.endsWith('测试 A.pdf')");
            await core.ExecuteScriptAsync("for(const act of ['Open','Locate','Copy'])document.querySelector('[data-file='+act+']').click()");
            await Task.Delay(300);
            string data=File.ReadAllText(actions);
            foreach(var op in new[]{"fileOpen","fileLocate","fileCopy"})
                if(!data.Contains(op+" "+token))throw new Exception("Missing file action "+op);
            File.Move(path,renamed);
            await WaitFiles("document.querySelector('.fileText b')?.textContent.endsWith('测试 B.pdf')");
            File.Delete(renamed);
            await WaitFiles("!!document.querySelector('#fileMissing')");
            await core.ExecuteScriptAsync("document.dispatchEvent(new MouseEvent('contextmenu',{bubbles:true,cancelable:true}))");
            await WaitFiles("document.querySelector('#overlay').hidden && !window.faults.length");
        }finally{
            if(File.Exists(path))File.Delete(path);
            if(File.Exists(renamed))File.Delete(renamed);
        }
    }
#endif
}
