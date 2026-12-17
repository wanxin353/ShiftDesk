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
internal sealed partial class FileIndex : IDisposable {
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
    Dictionary<DirectoryKey,Folder> folders=new Dictionary<DirectoryKey,Folder>();
    readonly HashSet<string> pending=new HashSet<string>(IgnoreCase);
    readonly object gate=new object();
    readonly string cache,exclude;
    readonly string[] configured;
    readonly AutoResetEvent wake=new AutoResetEvent(false);
    readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
    volatile bool stopped,rebuild;
    bool trimOnStop;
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
    internal void Refresh(){lock(gate){if(!stopped){rebuild=true;wake.Set();}}}
    public void Dispose(){Stop(false);}
    internal void Stop(bool trim){
        lock(gate){
            if(stopped)return;
            trimOnStop=trim&&count>=100000;
            stopped=true;wake.Set();
        }
    }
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
        Folder old;
        folders.TryGetValue(path,out old);
        if(old==null&&items==null)return;
        DirectoryKey key=old==null?KeyFor(path):old.Key;
        var updated=items==null?null:new Folder(key,items,stamp);
        lock(gate){
            if(old!=null)count-=old.Count;
            if(updated==null)folders.Remove(key);
            else{folders[key]=updated;count+=updated.Count;}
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
            var cursor=old.Entries();
            while(cursor.MoveNext())if(cursor.IsDir)todo.Push(here+cursor.Name+"\\");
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
    // Keep only one small batch of full paths, and retain references to
    // cached directories rather than a second set of expanded path strings.
    sealed class ScanJob {
        internal string Path;
        internal Folder Prior;
        internal long Stamp;
        internal Item[] Items;
        internal bool Unchanged;
    }
    void Build(List<string> starts,bool validate){
        var priority=new HashSet<string>(starts,IgnoreCase);
        var stale=new HashSet<Folder>(Snapshot());
        var stack=new Stack<string>(priority.Reverse());
        var options=new ParallelOptions{MaxDegreeOfParallelism=Math.Min(16,Math.Max(2,Environment.ProcessorCount))};
        var jobs=new List<ScanJob>(1024);
        int batchSize=256;
        while(stack.Count!=0&&!stopped&&!rebuild){
            jobs.Clear();
            while(jobs.Count<batchSize&&stack.Count>0){
                string path=stack.Pop();
                if(path.Length>32000||IgnoreCase.Equals(path,exclude))continue;
                Folder old;
                folders.TryGetValue(path,out old);
                if(old!=null)stale.Remove(old);
                jobs.Add(new ScanJob{Path=path,Prior=old});
            }
            Parallel.ForEach(jobs,options,j=>{
                if(stopped||rebuild)return;
                j.Stamp=FolderStamp(j.Path);
                if(j.Stamp<0)return;
                j.Unchanged=validate&&j.Prior!=null&&j.Stamp>0&&j.Prior.Stamp==j.Stamp;
                if(!j.Unchanged)j.Items=Read(j.Path);
            });
            if(stopped||rebuild)return;
            foreach(var job in jobs){
                if(!job.Unchanged){
                    if(job.Items==null){RemoveTree(job.Path);continue;}
                    Publish(job.Path,job.Items,job.Stamp);
                    foreach(var i in job.Items)if(i.IsDir)PushChild(stack,priority,job.Path,i.Name);
                }else{
                    var cursor=job.Prior.Entries();
                    while(cursor.MoveNext())if(cursor.IsDir)PushChild(stack,priority,job.Path,cursor.Name);
                }
            }
            batchSize=2048;
            Drain();
        }
        if(stopped||rebuild)return;
        foreach(var f in stale){
            Folder current;
            if(folders.TryGetValue(f.Key,out current)&&current==f)Publish(f.Path,null);
        }
    }
    static void PushChild(Stack<string> stack,HashSet<string> priority,string path,string name){
        string child=path+name+"\\";
        if(!priority.Contains(child))stack.Push(child);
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
            if(old!=null){
                var entries=old.Entries();
                while(entries.MoveNext())if(entries.IsDir)known.Add(entries.Name);
            }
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
            if(stopped)return;
            if(pending.Count>4096){pending.Clear();partialWatch=true;}
            pending.Add(path.Substring(0,i+1));
            wake.Set();
        }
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
                        if(name.Length>255||!SimpleName(name))return;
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
                    output.Write(f.Path);output.Write(f.Stamp);output.Write(f.Count);
                    var entries=f.Entries();
                    while(entries.MoveNext())entries.Write(output);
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
        }finally{
            foreach(var w in watchers)w.Dispose();
            lock(gate){
                stopped=true;
                wake.Dispose();
                snapshot=null;
                folders=new Dictionary<DirectoryKey,Folder>();
                pending.Clear();
            }
            // An idle launcher allocates too little to trigger a collection
            // after a large index is discarded. Do this once, off the UI thread.
            if(trimOnStop)GC.Collect(2,GCCollectionMode.Forced,true,true);
        }
    }
}
