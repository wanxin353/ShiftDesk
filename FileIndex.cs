using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Per-user, name-only index. Entries in a folder share one path. Published
// folders are immutable so a search doesn't hold a lock during enumeration.
internal sealed class FileIndex : IDisposable {
    internal struct Item {
        internal readonly string Name;
        internal readonly ulong Bits;
        internal bool IsDir {get{return (Bits>>63)!=0;}}
        internal Item(string name,bool dir) {
            Name=name;Bits=Mask(name)|(dir?1UL<<63:0);
        }
        // A cheap rejection test, followed by an exact ordinal comparison.
        internal static ulong Mask(string text) {
            ulong bits=0;
            foreach(char c in text){
                if(c=='*'||c=='?')continue;
                int key=c>127?62:(c>='A'&&c<='Z'?c+32:c)%62;
                bits|=1UL<<key;
            }
            return bits;
        }
    }
    internal sealed class Folder {
        internal readonly string Path;
        internal readonly Item[] Items;
        internal readonly long Stamp;
        internal Folder(string path,Item[] items,long stamp){Path=path;Items=items;Stamp=stamp;}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct FindData {
        public uint attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME created,accessed,written;
        public uint high,low,tag,reserved;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=14)] public string alternate;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr FindFirstFileExW(string pattern,int level,out FindData data,int search,IntPtr filter,int flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool FindNextFileW(IntPtr handle,out FindData data);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern uint GetFileAttributesW(string path);
    [StructLayout(LayoutKind.Sequential)]
    struct Attributes {internal uint flags,createdLow,createdHigh,readLow,readHigh,low,high,sizeHigh,sizeLow;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool GetFileAttributesExW(string path,int level,out Attributes data);
    const uint DirectoryFlag=16,LinkFlag=1024;
    const string Prefix=@"\\?\";
    static readonly StringComparer IgnoreCase=StringComparer.OrdinalIgnoreCase;
    readonly Dictionary<string,Folder> folders=new Dictionary<string,Folder>(IgnoreCase);
    readonly HashSet<string> pending=new HashSet<string>(IgnoreCase);
    readonly object gate=new object();
    readonly string cache,exclude;
    readonly string[] configured;
    readonly AutoResetEvent wake=new AutoResetEvent(false);
    readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
    volatile bool stopped,rebuild;
    volatile string[] roots=new string[0];
    volatile string phase="starting";
    volatile bool partialWatch,cacheError;
    int count,version;
    Folder[] snapshot;

    internal FileIndex(string dataDir,params string[] testRoots){
        configured=testRoots;
        exclude=WithSlash(dataDir);
        cache=Path.Combine(dataDir,"file-names-v1.bin");
        new Thread(Run){IsBackground=true,Priority=ThreadPriority.BelowNormal,Name="ShiftDesk names"}.Start();
    }
    internal void Refresh(){rebuild=true;wake.Set();}
    public void Dispose(){stopped=true;wake.Set();}
    internal string Phase {get{return phase;}}
    internal int Count {get{lock(gate)return count;}}
    internal int Version {get{lock(gate)return version;}}
    internal string[] Roots {get{return roots;}}
    internal bool WatchWarning {get{return partialWatch;}}
    internal bool CacheWarning {get{return cacheError;}}
    internal Folder[] Snapshot(){
        lock(gate)return snapshot??(snapshot=folders.Values.ToArray());
    }
    static string WithSlash(string path){return path.EndsWith("\\",StringComparison.Ordinal)?path:path+"\\";}
    static bool Ignored(string name){
        return IgnoreCase.Equals(name,"$Recycle.Bin")||IgnoreCase.Equals(name,"System Volume Information");
    }
    internal static bool Exists(string path,bool directory){
        uint attrs=GetFileAttributesW(Prefix+path);
        return attrs!=uint.MaxValue&&((attrs&DirectoryFlag)!=0)==directory;
    }
    static long FolderStamp(string path){
        Attributes a;
        if(!GetFileAttributesExW(Prefix+path,0,out a)||(a.flags&(DirectoryFlag|LinkFlag))!=DirectoryFlag)return -1;
        return ((long)a.high<<32)|a.low;
    }
    void Publish(string path,Item[] items,long stamp=0){
        lock(gate){
            Folder old;
            if(folders.TryGetValue(path,out old)){
                if(items!=null&&old.Items.Length==items.Length){
                    int n=0;
                    while(n<items.Length&&old.Items[n].Name==items[n].Name&&old.Items[n].IsDir==items[n].IsDir)n++;
                    if(n==items.Length){
                        if(old.Stamp!=stamp){folders[path]=new Folder(path,old.Items,stamp);snapshot=null;}
                        return;
                    }
                }
                count-=old.Items.Length;
            }else if(items==null)return;
            if(items==null)folders.Remove(path);
            else{folders[path]=new Folder(path,items,stamp);count+=items.Length;}
            snapshot=null;version++;
        }
    }
    Item[] Read(string path){
        FindData data;
        var h=FindFirstFileExW(Prefix+path+"*",1,out data,0,IntPtr.Zero,0);
        if(h==new IntPtr(-1))return null;
        var result=new List<Item>();
        try{
            do{
                if(stopped||rebuild)return null;
                if(data.name=="."||data.name=="..")continue;
                bool dir=(data.attributes&DirectoryFlag)!=0;
                if(dir&&((data.attributes&LinkFlag)!=0||Ignored(data.name)||IgnoreCase.Equals(path+data.name+"\\",exclude)))continue;
                result.Add(new Item(data.name,dir));
            }while(FindNextFileW(h,out data));
        }finally{FindClose(h);}
        return result.ToArray();
    }
    // Directory events invalidate the affected parent. A directory rename
    // also drops the old subtree and scans the new one, even for bulk moves.
    void RemoveTree(string path){
        var todo=new Stack<string>();todo.Push(path);
        while(todo.Count>0&&!stopped){
            string here=todo.Pop();Folder old;
            lock(gate)if(!folders.TryGetValue(here,out old))continue;
            foreach(var i in old.Items)if(i.IsDir)todo.Push(here+i.Name+"\\");
            Publish(here,null);
        }
    }
    void Drain(){
        string[] batch;
        lock(gate){
            if(pending.Count==0)return;
            batch=pending.ToArray();pending.Clear();
        }
        UpdateDirectories(batch);
    }
    // Scan independent directories in bounded batches. The shared index has
    // one writer, so changes and snapshots can never observe partial folders.
    sealed class ScanJob {
        internal string Path;
        internal Folder Prior;
        internal long Stamp;
        internal Item[] Items;
    }
    void Build(List<string> starts,bool validate){
        var prior=Snapshot();
        var queue=new Queue<string>(starts);
        var seen=new HashSet<string>(IgnoreCase);
        int workers=Math.Min(16,Math.Max(2,Environment.ProcessorCount));
        var options=new ParallelOptions{MaxDegreeOfParallelism=workers};
        var jobs=new List<ScanJob>(4096);
        while(queue.Count!=0&&!stopped&&!rebuild){
            jobs.Clear();
            while(jobs.Count<(seen.Count<1500?512:4096)&&queue.Count>0){
                string path=queue.Dequeue();Folder old=null;
                if(!seen.Add(path)||path.Length>32000||IgnoreCase.Equals(path,exclude))continue;
                if(validate)folders.TryGetValue(path,out old);
                jobs.Add(new ScanJob{Path=path,Prior=old});
            }
            Parallel.ForEach(jobs,options,j=>{
                if(stopped||rebuild)return;
                j.Stamp=FolderStamp(j.Path);
                if(j.Stamp<0)return;
                if(j.Prior!=null&&j.Stamp>0&&j.Prior.Stamp==j.Stamp)j.Items=j.Prior.Items;
                else j.Items=Read(j.Path);
            });
            if(stopped||rebuild)return;
            foreach(var job in jobs){
                if(job.Items==null){RemoveTree(job.Path);continue;}
                if(job.Prior==null||job.Prior.Items!=job.Items)Publish(job.Path,job.Items,job.Stamp);
                foreach(var i in job.Items)if(i.IsDir)queue.Enqueue(job.Path+i.Name+"\\");
            }
            Drain();
        }
        if(stopped||rebuild)return;
        foreach(var f in prior)if(!seen.Contains(f.Path)){
            Folder current;
            if(folders.TryGetValue(f.Path,out current)&&current==f)Publish(f.Path,null);
        }
    }
    void UpdateDirectories(IEnumerable<string> starts){
        var todo=new Queue<string>(starts);
        var visited=new HashSet<string>(IgnoreCase);
        while(todo.Count>0&&!stopped&&!rebuild){
            var path=todo.Dequeue();
            if(!visited.Add(path)||path.Length>32000||IgnoreCase.Equals(path,exclude))continue;
            Folder old;
            folders.TryGetValue(path,out old);
            if(old==null&&!roots.Contains(path,IgnoreCase)){
                int slash=path.LastIndexOf('\\',path.Length-2);
                if(slash<0||!folders.ContainsKey(path.Substring(0,slash+1)))continue;
            }
            long stamp=FolderStamp(path);
            var items=stamp>=0?Read(path):null;
            if(stopped||rebuild)return;
            if(items==null){RemoveTree(path);continue;}
            var known=new HashSet<string>(StringComparer.Ordinal);
            if(old!=null)foreach(var i in old.Items)if(i.IsDir)known.Add(i.Name);
            foreach(var i in items)if(i.IsDir&&!known.Remove(i.Name))todo.Enqueue(path+i.Name+"\\");
            foreach(string removed in known)RemoveTree(path+removed+"\\");
            Publish(path,items,stamp);
        }
    }
    void Changed(string path){
        if(stopped||path.StartsWith(exclude,StringComparison.OrdinalIgnoreCase))return;
        int i=path.LastIndexOf('\\');
        if(i<0)return;
        lock(gate){
            if(pending.Count>4096){pending.Clear();partialWatch=true;}
            pending.Add(path.Substring(0,i+1));
        }
        wake.Set();
    }
    void Watch(){
        foreach(var watcher in watchers)watcher.Dispose();
        watchers.Clear();partialWatch=false;
        foreach(var root in roots){
            try{
                var w=new FileSystemWatcher(root);
                watchers.Add(w);
                w.Filter="*";w.IncludeSubdirectories=true;
                w.NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName;
                w.InternalBufferSize=65536;
                w.Created+=(s,e)=>Changed(e.FullPath);
                w.Deleted+=(s,e)=>Changed(e.FullPath);
                w.Renamed+=(s,e)=>{Changed(e.OldFullPath);Changed(e.FullPath);};
                w.Error+=(s,e)=>{partialWatch=true;};
                w.EnableRaisingEvents=true;
            }catch(Exception){partialWatch=true;}
        }
    }
    static bool SimpleName(string s){
        if(String.IsNullOrEmpty(s)||s=="."||s=="..")return false;
        foreach(char c in s){
            if(c<32||c=='"'||c=='<'||c=='>'||c==':'||c=='/'||c=='\\'||c=='|'||c=='?'||c=='*')return false;
        }
        return true;
    }
    bool Allowed(string path){
        return path.Length<32001&&path.EndsWith("\\",StringComparison.Ordinal)&&
            !path.StartsWith(exclude,StringComparison.OrdinalIgnoreCase)&&
            roots.Any(r=>path.StartsWith(r,StringComparison.OrdinalIgnoreCase))&&
            path.IndexOfAny(new[]{'/', '"','\0',':'},2)<0&&
            !path.Contains("\\..\\")&&!path.Contains("\\.\\");
    }
    void ReadCache(){
        if(!File.Exists(cache))return;
        try{
            using(var input=new BinaryReader(new FileStream(cache,FileMode.Open,FileAccess.Read,FileShare.Read,131072),Encoding.UTF8)){
                int format=input.ReadInt32();
                if(format!=0x53444632)return;
                while(!stopped&&!rebuild&&input.BaseStream.Position<input.BaseStream.Length){
                    string path=input.ReadString();
                    if(!Allowed(path))return;
                    long stamp=input.ReadInt64();
                    int length=input.ReadInt32();
                    if(length<0||length>4000000||length>input.BaseStream.Length-input.BaseStream.Position)return;
                    var items=new Item[length];
                    for(int n=0;n<length;n++){
                        string name=input.ReadString();
                        if(!SimpleName(name))return;
                        items[n]=new Item(name,input.ReadBoolean());
                    }
                    Publish(path,items,stamp);
                }
            }
        }catch(Exception){/* A live scan always follows cache load. */}
    }
    void Save(){
        if(stopped||rebuild)return;
        string tmp=cache+".tmp";
        try{
            using(var output=new BinaryWriter(new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None,131072),Encoding.UTF8)){
                output.Write(0x53444632);
                foreach(var f in Snapshot()){
                    if(stopped||rebuild)return;
                    output.Write(f.Path);output.Write(f.Stamp);output.Write(f.Items.Length);
                    foreach(var item in f.Items){output.Write(item.Name);output.Write(item.IsDir);}
                }
            }
            if(File.Exists(cache))File.Replace(tmp,cache,null);
            else File.Move(tmp,cache);
            cacheError=false;
        }catch(Exception){cacheError=true;}
    }
    void Run(){
        bool first=true;
        try{
            while(!stopped){
                try{
                    rebuild=false;phase="starting";
                    roots=configured.Length>0?configured.Select(WithSlash).ToArray():
                        DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady).Select(d=>d.Name).ToArray();
                    Watch();
                    bool validate=first;
                    if(first){phase="loading";ReadCache();first=false;}
                    phase=validate&&Count>0?"checking":"scanning";
                    var start=new List<string>();
                    if(configured.Length==0){
                        foreach(var special in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.MyDocuments,Environment.SpecialFolder.UserProfile}){
                            string p=Environment.GetFolderPath(special);
                            if(!String.IsNullOrEmpty(p)&&Allowed(WithSlash(p)))start.Add(WithSlash(p));
                        }
                    }
                    start.AddRange(roots);
                    Build(start,validate);
                    Drain();
                    phase="saving";Save();
                    phase=roots.Length==0?"error":"ready";
                    while(!stopped&&!rebuild){
                        wake.WaitOne(2000);
                        if(stopped||rebuild)break;
                        Thread.Sleep(170);
                        Drain();
                    }
                }catch(Exception){
                    phase="error";
                    while(!stopped&&!rebuild)wake.WaitOne(1000);
                }
            }
        }finally{foreach(var w in watchers)w.Dispose();}
    }
}
