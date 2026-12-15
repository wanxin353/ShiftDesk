using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Folder=System.Environment.SpecialFolder;

internal class Entry {
    public string id,name,kind,source;
    [ScriptIgnore] public string path;
    public bool custom;
}
internal class Catalog {
    public readonly Dictionary<string,Entry> Items = new Dictionary<string,Entry>();
    readonly HashSet<string> apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> selection=new List<string>();
    static readonly string Prefs=Path.Combine(Boot.Root,"items.txt");
    public static string Special(Folder f){return Environment.GetFolderPath(f);}
    public static bool Allowed(string value, bool folder){
        if(String.IsNullOrWhiteSpace(value) || !Regex.IsMatch(value,@"^[a-zA-Z]:[\\/]") || value.IndexOfAny(new[]{'\r','\n','"','\0'})>=0)return false;
        if(folder)return Directory.Exists(value);
        var ext=Path.GetExtension(value).ToLowerInvariant();
        return (ext==".lnk" || ext==".exe") && File.Exists(value);
    }
    public Entry Add(string path,bool folder,string source,string title=null,bool custom=false) {
        try {
            if(!Allowed(path,folder))return null;
            path=Path.GetFullPath(path);
            if(String.Equals(path,System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))return null;
            if(path.Length>3)path=path.TrimEnd('\\');
            string id=Boot.Digest(Encoding.UTF8.GetBytes(path.ToUpperInvariant())).Substring(0,24);
            if(Items.ContainsKey(id))return Items[id];
            string name=title??(folder?Path.GetFileName(path):Path.GetFileNameWithoutExtension(path));
            name=Regex.Replace(name,@"\s*[-–]\s*(快捷方式|Shortcut)$","",RegexOptions.IgnoreCase).Trim();
            if(name.Length==0)name=path;
            if(!folder&&!custom){
                if(Regex.IsMatch(name,@"(^卸载|^删除|uninstall|remove |^安装|readme|^update |^帮助|^修复|license agreement)", RegexOptions.IgnoreCase)) return null;
                if(!apps.Add(name))return null;
            }
            var item=new Entry{id=id,name=name,kind=folder?"dir":"app",path=path,source=source,custom=custom};
            Items.Add(id,item);
            return item;
        } catch(Exception){return null;}
    }
    public Entry Remember(string path,bool folder){
        var item=Add(path,folder,"手动添加",null,true);
        if(item!=null && item.custom && !selection.Contains(path)){
            selection.Add(path); Save();
        }
        return item;
    }
    public void Forget(Entry item){
        if(!item.custom)return;
        selection.RemoveAll(s=>String.Equals(item.path,s,StringComparison.OrdinalIgnoreCase));
        Save(); Items.Remove(item.id);
    }
    void Save(){
        var tmp=Prefs+".new";
        File.WriteAllLines(tmp,selection,Encoding.UTF8);
        if(File.Exists(Prefs))File.Replace(tmp,Prefs,null);else File.Move(tmp,Prefs);
    }
    void Packages(){
        try{
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic folder=shell.NameSpace("shell:AppsFolder");
            foreach(dynamic file in folder.Items()){
                string key=file.Path;
                string name=file.Name;
                if(String.IsNullOrWhiteSpace(name)||String.IsNullOrEmpty(key)||
                    !Regex.IsMatch(key,@"^[a-zA-Z0-9.\-_]+![a-zA-Z0-9.\-_]+$")||!apps.Add(name))continue;
                string id=Boot.Digest(Encoding.UTF8.GetBytes("shell:"+key)).Substring(0,24);
                Items[id]=new Entry{id=id,name=name,kind="app",path="shell:AppsFolder\\"+key,source="Windows 应用"};
            }
        }catch(Exception){/* Shell integration is optional. */}
    }
    void Scan(string dir,bool desktop,int depth){
        if(depth>6||String.IsNullOrEmpty(dir)||!Directory.Exists(dir))return;
        try{
            foreach(var f in Directory.GetFiles(dir,"*.lnk")){
                if((File.GetAttributes(f)&FileAttributes.Hidden)==0)Add(f,false,desktop?"桌面":"开始菜单");
            }
            if(desktop) foreach(var f in Directory.GetFiles(dir,"*.exe")){
                if((File.GetAttributes(f)&FileAttributes.Hidden)==0)Add(f,false,"桌面");
            }
            foreach(var f in Directory.GetDirectories(dir)){
                var flags=File.GetAttributes(f);
                if((flags&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0)continue;
                if(desktop)Add(f,true,"桌面");
                else Scan(f,false,depth+1);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static Catalog Scan(){
        var list=new Catalog();
        var desktop=Special(Folder.DesktopDirectory);
        var profile=Special(Folder.UserProfile);
        list.Add(desktop,true,"系统目录","桌面");
        list.Add(Special(Folder.MyDocuments),true,"系统目录","文档");
        string downloads=Path.Combine(profile,"Downloads");
        using(var folders=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders")){
            if(folders!=null)downloads=folders.GetValue("{374DE290-123F-4565-9164-39C4925E467B}",downloads).ToString();
        }
        list.Add(downloads,true,"系统目录","下载");
        list.Add(Special(Folder.MyPictures),true,"系统目录","图片");
        list.Add(Special(Folder.MyMusic),true,"系统目录","音乐");
        list.Add(Special(Folder.MyVideos),true,"系统目录","视频");
        list.Add(profile,true,"系统目录","个人文件夹");
        list.Add(Path.Combine(desktop,"esp32s3","机械臂"),true,"esp32s3","机械臂 · ESP32");
        list.Scan(desktop,true,0);
        list.Scan(Special(Folder.CommonDesktopDirectory),true,0);
        list.Scan(Special(Folder.Programs),false,0);
        list.Scan(Special(Folder.CommonPrograms),false,0);
        list.Add(Path.Combine(Special(Folder.Windows),"explorer.exe"),false,"Windows","文件资源管理器");
        list.Add(Path.Combine(Special(Folder.System),"notepad.exe"),false,"Windows","记事本");
        list.Add(Path.Combine(Special(Folder.System),"calc.exe"),false,"Windows","计算器");
        list.Packages();
        if(File.Exists(Prefs))foreach(var s in File.ReadAllLines(Prefs,Encoding.UTF8)){
            try{if(list.Add(s,Directory.Exists(s),"手动添加",null,true)!=null)list.selection.Add(s);}catch(Exception){}
        }
        return list;
    }
    public static void Launch(Entry item){
        if(item.path.StartsWith("shell:AppsFolder\\",StringComparison.Ordinal)){
            using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Special(Folder.Windows),"explorer.exe"),item.path){UseShellExecute=true})){}
            return;
        }
        if(!Allowed(item.path,item.kind=="dir"))throw new FileNotFoundException();
        var start = new ProcessStartInfo{FileName=item.path,UseShellExecute=true};
        if(item.kind=="app"&&Path.GetExtension(item.path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            start.WorkingDirectory=Path.GetDirectoryName(item.path);
        using(var p=Process.Start(start)){}
    }
}
