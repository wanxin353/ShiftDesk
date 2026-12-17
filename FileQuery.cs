using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class FileQuery {
    internal const int PageSize=60;
    internal sealed class Row {
        public string id,name,parent;
        public bool folder;
        internal string Path {get{return parent+name;}}
    }
    internal sealed class Results {
        internal readonly List<Row> Rows=new List<Row>();
        internal int Total,Page;
    }
    struct Hit {internal FileIndex.Folder Parent;internal int Index;}
    readonly List<string> words=new List<string>(),paths=new List<string>();
    readonly List<string> extensions=new List<string>();
    readonly uint mask;
    readonly bool fast;
    readonly string[] upperWords;
    readonly string drive;
    readonly string suffix;
    readonly int kind;
    const StringComparison IC=StringComparison.OrdinalIgnoreCase;
    internal FileQuery(string text,string filter,string disk){
        kind=filter=="folder"?2:filter=="file"?1:0;
        drive=disk;
        foreach(Match m in Regex.Matches(text,"\"[^\"]*\"|[^\\s\"]+")){
            string t=m.Value.Trim('"').Replace('/','\\');
            if(t.Length==0)continue;
            if(t.StartsWith("ext:",IC)){
                foreach(var x in t.Substring(4).Split(';',',')){
                    string value=x.TrimStart('*','.');
                    if(value.Length>0)extensions.Add("."+value.ToUpperInvariant());
                }
                continue;
            }
            if(t.StartsWith("file:",IC)){kind=1;t=t.Substring(5);}
            if(t.StartsWith("folder:",IC)){kind=2;t=t.Substring(7);}
            if(t.Length==0||t=="*")continue;
            if(t.Length>2&&t.StartsWith("*.",StringComparison.Ordinal)&&t.IndexOf('*',1)<0&&t.IndexOf('?')<0&&t.IndexOf('\\')<0&&suffix==null){
                suffix=t.Substring(1).ToUpperInvariant();mask|=FileIndex.Item.Mask(t);continue;
            }
            if(t.IndexOf('\\')>=0||(t.Length>=2&&t[1]==':'))paths.Add(t);
            else{words.Add(t);mask|=FileIndex.Item.Mask(t);}
        }
        if(extensions.Count>0)mask|=FileIndex.Item.Mask(".");
        upperWords=words.Select(w=>w.ToUpperInvariant()).ToArray();
        fast=words.All(w=>w.All(c=>c<128&&c!='*'&&c!='?'))&&
            (suffix==null||suffix.All(c=>c<128))&&extensions.All(s=>s.All(c=>c<128));
    }
    static bool Ends(string name,string suffix){
        int start=name.Length-suffix.Length;
        if(start<0)return false;
        for(int i=suffix.Length-1;i>=0;i--){
            char c=name[start+i];
            if(c>='a'&&c<='z')c=(char)(c-32);
            else if(c>127)c=char.ToUpperInvariant(c);
            if(c!=suffix[i])return false;
        }
        return true;
    }
    // Glob matching is iterative. User input is never executed as a regex.
    static bool MatchName(string name,string word){
        if(word.IndexOf('*')<0&&word.IndexOf('?')<0)return name.IndexOf(word,IC)>=0;
        int i=0,j=0,star=-1,retry=0;
        while(i<name.Length){
            if(j<word.Length&&word[j]=='*'){star=j++;retry=i;}
            else if(j<word.Length&&(word[j]=='?'||char.ToUpperInvariant(word[j])==char.ToUpperInvariant(name[i]))){i++;j++;}
            else if(star>=0){i=++retry;j=star+1;}
            else return false;
        }
        while(j<word.Length&&word[j]=='*')j++;
        return j==word.Length;
    }
    int Score(ref FileIndex.Cursor entry){
        if((entry.Bits&mask)!=mask)return -1;
        if(kind!=0&&(kind==2)!=entry.IsDir)return -1;
        if(suffix==null&&extensions.Count==0&&words.Count==0)return 0;
        if(fast&&entry.Ascii){
            if(suffix!=null&&!entry.EndsWith(suffix))return -1;
            if(extensions.Count>0){
                if(entry.IsDir)return -1;
                bool ok=false;
                foreach(string ext in extensions)if(entry.EndsWith(ext)){ok=true;break;}
                if(!ok)return -1;
            }
            int rank=0;
            for(int i=0;i<upperWords.Length;i++){
                int pos=entry.Find(upperWords[i]);
                if(pos<0)return -1;
                if(i==0)rank=pos>0?2:entry.AtExtension(upperWords[i].Length)?0:1;
            }
            return rank;
        }
        string name=entry.Name;
        if(suffix!=null&&!Ends(name,suffix))return -1;
        if(extensions.Count>0){
            if(entry.IsDir)return -1;
            bool matches=false;
            foreach(string ext in extensions)if(Ends(name,ext)){matches=true;break;}
            if(!matches)return -1;
        }
        for(int i=0;i<words.Count;i++)if(!MatchName(name,words[i]))return -1;
        if(words.Count==0)return 0;
        var first=words[0];
        if(!name.StartsWith(first,IC))return 2;
        return name.Length==first.Length||name[first.Length]=='.'?0:1;
    }
    // Pages never retain an unbounded list of hits. On deep pages we
    // count ranks first, then collect only the requested 60 entries.
    void Scan(FileIndex.Folder[] snapshot,CancellationToken cancel,int[] counts,
              List<Hit>[] hits,int limit,int[] skip){
        foreach(var folder in snapshot){
            cancel.ThrowIfCancellationRequested();
            string parent=null;
            if(drive.Length>0){
                if(char.ToUpperInvariant(folder.Key.Drive)!=char.ToUpperInvariant(drive[0]))continue;
                if(drive.Length>3&&!(parent=folder.Path).StartsWith(drive,IC))continue;
            }
            bool partial=false,ignore=false;
            if(paths.Count>0){
                parent=parent??folder.Path;
                foreach(var path in paths){
                    bool wild=path.IndexOf('*')>=0||path.IndexOf('?')>=0;
                    if(!wild&&parent.IndexOf(path,IC)>=0)continue;
                    int cut=path.LastIndexOf('\\');
                    if(!wild&&(cut<0||!parent.EndsWith(path.Substring(0,cut+1),IC))){ignore=true;break;}
                    partial=true;
                }
            }
            if(ignore)continue;
            var entry=folder.Entries();
            int counter=0;
            while(entry.MoveNext()){
                if((++counter&1023)==0)cancel.ThrowIfCancellationRequested();
                int rank=Score(ref entry);
                if(rank<0)continue;
                if(partial){
                    string fullPath=parent+entry.Name;
                    bool pass=true;
                    foreach(string pat in paths)if(!MatchName(fullPath,pat)){pass=false;break;}
                    if(!pass)continue;
                }
                counts[rank]++;
                if(skip!=null&&counts[rank]<=skip[rank])continue;
                if(hits[rank].Count<limit)hits[rank].Add(new Hit{Parent=folder,Index=entry.Record});
            }
        }
    }
    internal Results Search(FileIndex.Folder[] snapshot,int page,CancellationToken cancel){
        page=Math.Max(0,page);
        var result=new Results();
        var hits=new[]{new List<Hit>(),new List<Hit>(),new List<Hit>()};
        int[] counts=new int[3];
        const int quickPages=8;
        Scan(snapshot,cancel,counts,hits,(Math.Min(page,quickPages-1)+1)*PageSize,null);
        result.Total=counts.Sum();
        result.Page=Math.Min(page,Math.Max(0,(result.Total-1)/PageSize));
        int offset=result.Page*PageSize;
        if(result.Page>=quickPages){
            var skip=new int[3];
            for(int i=0;i<3;i++){
                skip[i]=Math.Min(counts[i],offset);
                offset-=skip[i];hits[i].Clear();
            }
            Scan(snapshot,cancel,new int[3],hits,PageSize,skip);
        }
        foreach(var list in hits){
            if(offset>=list.Count){offset-=list.Count;continue;}
            for(int n=offset;n<list.Count&&result.Rows.Count<PageSize;n++){
                var hit=list[n];
                var entry=hit.Parent.Entries(hit.Index);
                if(entry.MoveNext())result.Rows.Add(new Row{id=Guid.NewGuid().ToString("N"),name=entry.Name,parent=hit.Parent.Path,folder=entry.IsDir});
            }
            offset=0;
        }
        return result;
    }
}
