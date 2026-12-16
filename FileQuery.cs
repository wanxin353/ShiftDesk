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
    readonly ulong mask;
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
    int Score(FileIndex.Item entry){
        if((entry.Bits&mask)!=mask)return -1;
        if(kind!=0&&(kind==2)!=entry.IsDir)return -1;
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
    internal Results Search(FileIndex.Folder[] snapshot,int page,CancellationToken cancel){
        var result=new Results();
        int want=(Math.Min(1000000,Math.Max(0,page))+1)*PageSize;
        var best=new[]{new List<Hit>(),new List<Hit>(),new List<Hit>()};
        foreach(var folder in snapshot){
            cancel.ThrowIfCancellationRequested();
            if(drive.Length>0&&!folder.Path.StartsWith(drive,IC))continue;
            string partial=null;bool skip=false;
            foreach(var path in paths){
                bool wild=path.IndexOf('*')>=0||path.IndexOf('?')>=0;
                if(!wild&&folder.Path.IndexOf(path,IC)>=0)continue;
                int cut=path.LastIndexOf('\\');
                if(!wild&&(cut<0||!folder.Path.EndsWith(path.Substring(0,cut+1),IC))){skip=true;break;}
                partial=path;
            }
            if(skip)continue;
            for(int i=0;i<folder.Items.Length;i++){
                if((i&1023)==1023)cancel.ThrowIfCancellationRequested();
                int score=Score(folder.Items[i]);
                if(score<0)continue;
                if(partial!=null){
                    string fullPath=folder.Path+folder.Items[i].Name;
                    bool pass=true;
                    foreach(string pat in paths)if(!MatchName(fullPath,pat)){pass=false;break;}
                    if(!pass)continue;
                }
                result.Total++;
                if(best[score].Count<want)best[score].Add(new Hit{Parent=folder,Index=i});
            }
        }
        result.Page=Math.Max(0,Math.Min(page,(result.Total-1)/PageSize));
        int skipRows=result.Page*PageSize;
        foreach(var list in best){
            if(skipRows>=list.Count){skipRows-=list.Count;continue;}
            for(int n=skipRows;n<list.Count&&result.Rows.Count<PageSize;n++){
                var hit=list[n];
                var item=hit.Parent.Items[hit.Index];
                result.Rows.Add(new Row{id=Guid.NewGuid().ToString("N"),name=item.Name,parent=hit.Parent.Path,folder=item.IsDir});
            }
            skipRows=0;
        }
        return result;
    }
}
