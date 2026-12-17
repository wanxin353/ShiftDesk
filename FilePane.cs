using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using CancelSource=System.Threading.CancellationTokenSource;

internal sealed partial class Desk {
    const uint FileIdleMs=10000;
    FileIndex fileIndex;
    FileQuery.Results currentFiles;
    FileQuery fileQuery;
    CancelSource searchCancel;
    readonly Timer fileTimer=new Timer{Interval=700};
    int fileVersion=-1,requestNumber,filePage,closedTick;
    bool filesVisible,filesPaused;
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
            if(filesVisible&&!filesPaused)UpdateFiles();
            else if(fileIndex!=null&&(fileIndex.Phase=="ready"||fileIndex.Phase=="error")&&
                    unchecked((uint)(Environment.TickCount-closedTick))>=FileIdleMs)ReleaseIndex(true);
        };
        FormClosing+=delegate{ReleaseIndex();fileTimer.Dispose();};
    }
    void EnsureIndex(){
        if(fileIndex!=null)return;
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
    void PauseFiles(bool pause){
        if(closing||!filesVisible||pause==filesPaused)return;
        filesPaused=pause;
        if(pause){closedTick=Environment.TickCount;return;}
        EnsureIndex();
        previousStatus=null;
        fileTimer.Start();
        UpdateFiles();
    }
    void ReleaseIndex(bool trim=false){
        fileTimer.Stop();
        // A background search keeps only its query and one page of results.
        CancelQuery(trim&&filesVisible);
        if(fileIndex!=null){fileIndex.Stop(trim);fileIndex=null;}
    }
    void CancelQuery(bool keepPage=false){
        if(searchCancel!=null){searchCancel.Cancel();searchCancel=null;}
        if(!keepPage){fileQuery=null;currentFiles=null;}
        fileVersion=-1;
    }
    void UpdateFiles(){
        if(closing||fileIndex==null||!filesVisible)return;
        string phase=fileIndex.Phase;
        if(phase=="starting")return;
        int total=fileIndex.Count;
        bool watch=fileIndex.WatchWarning,cache=fileIndex.CacheWarning;
        string status=phase+total+watch+cache+String.Join("",fileIndex.Roots);
        if(previousStatus!=status){
            previousStatus=status;
            Send(new{type="fileStatus",phase,total,watch,cache,drives=fileIndex.Roots});
        }
        if(currentFiles!=null&&fileVersion<0&&phase=="loading")return;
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
            EnsureIndex();
            filesVisible=true;filesPaused=false;previousStatus=null;
            CancelQuery();fileTimer.Start();UpdateFiles();return;
        }
        if(!filesVisible)return;
        if(op=="fileStop"){
            filesVisible=false;closedTick=Environment.TickCount;CancelQuery();return;
        }
        if(fileIndex==null)PauseFiles(false);
        if(fileIndex==null)return;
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
    static void VerifyFilePages(){
        // Exercise the deep-page path across both exact/prefix and prefix/infix boundaries.
        var items=Enumerable.Range(0,2003).Select(i=>new FileIndex.Item(
            (i%3==0?"x-test-":i%3==1?"Test.":"TEST-")+(i%11==0?"示例":"")+i+".PDF",false)).ToArray();
        var snapshot=new[]{new FileIndex.Folder(@"C:\Sample\",items,1)};
        var expected=items.OrderBy(x=>x.Name[0]=='x'?2:x.Name[4]=='.'?0:1).Select(x=>x.Name).ToArray();
        var query=new FileQuery("test *.pdf","file","");
        foreach(int page in new[]{0,7,8,11,22,33,1000000}){
            var results=query.Search(snapshot,page,System.Threading.CancellationToken.None);
            int target=Math.Min(page,(items.Length-1)/FileQuery.PageSize);
            if(results.Total!=items.Length||results.Page!=target||
               !results.Rows.Select(r=>r.name).SequenceEqual(expected.Skip(target*FileQuery.PageSize).Take(FileQuery.PageSize)))
                throw new Exception("Incorrect file search page "+page);
        }
    }
    async Task VerifyFileSearch(){
        VerifyFilePages();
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
