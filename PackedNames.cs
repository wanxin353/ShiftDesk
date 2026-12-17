using System;
using System.IO;
using System.Text;

internal sealed partial class FileIndex {
    // A stored directory shares its parent path, without keeping the parent's
    // file list alive. A lookup key can instead be a single complete path.
    internal sealed class DirectoryKey : IEquatable<DirectoryKey> {
        readonly DirectoryKey parent;
        readonly string segment;
        readonly int hash,length;
        internal readonly char Drive;
        internal DirectoryKey(string path,DirectoryKey prefix=null){
            hash=IgnoreCase.GetHashCode(path);length=path.Length;Drive=path[0];
            parent=prefix;
            segment=prefix==null?path:path.Substring(prefix.length);
        }
        public static implicit operator DirectoryKey(string path){return new DirectoryKey(path);}
        public override int GetHashCode(){return hash;}
        public override bool Equals(object obj){return Equals(obj as DirectoryKey);}
        public bool Equals(DirectoryKey key){
            if(ReferenceEquals(this,key))return true;
            if(key==null||hash!=key.hash||length!=key.length)return false;
            if(ReferenceEquals(parent,key.parent))return IgnoreCase.Equals(segment,key.segment);
            if(parent!=null&&key.parent!=null)return IgnoreCase.Equals(ToString(),key.ToString());
            var node=parent!=null?this:key;
            string full=parent!=null?key.segment:segment;
            for(;node!=null;node=node.parent){
                if(String.Compare(full,node.length-node.segment.Length,node.segment,0,
                    node.segment.Length,StringComparison.OrdinalIgnoreCase)!=0)return false;
            }
            return true;
        }
        public override string ToString(){
            if(parent==null)return segment;
            var text=new char[length];
            for(var node=this;node!=null;node=node.parent)
                node.segment.CopyTo(0,text,node.length-node.segment.Length,node.segment.Length);
            return new string(text);
        }
    }
    DirectoryKey KeyFor(string path){
        int end=path.LastIndexOf('\\',path.Length-2);
        Folder parent;
        if(end>=0&&folders.TryGetValue(path.Substring(0,end+1),out parent))return new DirectoryKey(path,parent.Key);
        return new DirectoryKey(path);
    }
    // Item strings live only while reading a single directory or cache block.
    internal struct Item {
        internal readonly string Name;
        internal readonly bool IsDir;
        internal Item(string name,bool dir){Name=name;IsDir=dir;}
        internal static uint Mask(string text){
            uint bits=0;
            foreach(char c in text){
                if(c=='*'||c=='?')continue;
                int key=c>127?31:c=='.'?30:(c>='A'&&c<='Z'?c+32:c)%30;
                bits|=1U<<key;
            }
            return bits;
        }
    }
    // Six bytes of metadata per entry, followed by the UTF-8 name. No string
    // or separate managed object is retained for each indexed file.
    internal struct Cursor {
        readonly byte[] data;
        int next;
        int offset,length;
        internal int Record {get{return offset-6;}}
        internal bool IsDir;
        internal uint Bits;
        internal Cursor(byte[] buffer,int start):this(){data=buffer;next=start;}
        internal bool MoveNext(){
            int p=next;
            if(p>=data.Length)return false;
            Bits=(uint)(data[p]|data[p+1]<<8|data[p+2]<<16|data[p+3]<<24);
            length=data[p+4]|(data[p+5]&127)<<8;
            IsDir=(data[p+5]&128)!=0;
            offset=p+6;next=offset+length;
            return true;
        }
        internal string Name {get{return Encoding.UTF8.GetString(data,offset,length);}}
        internal bool Ascii {get{return (Bits&0x80000000U)==0;}}
        internal bool EndsWith(string upper){
            if(length<upper.Length)return false;
            int start=offset+length-upper.Length;
            for(int i=upper.Length-1;i>=0;i--){
                int c=data[start+i];
                if(c>=97&&c<=122)c-=32;
                if(c!=upper[i])return false;
            }
            return true;
        }
        internal int Find(string upper){
            int stop=offset+length-upper.Length;
            for(int p=offset;p<=stop;p++){
                int i=0;
                for(;i<upper.Length;i++){
                    int c=data[p+i];
                    if(c>=97&&c<=122)c-=32;
                    if(c!=upper[i])break;
                }
                if(i==upper.Length)return p-offset;
            }
            return -1;
        }
        internal bool AtExtension(int index){return length==index||data[offset+index]=='.';}
        internal void Write(BinaryWriter writer){
            // Retain v1.2.0's BinaryWriter.Write(string) 7-bit length prefix.
            int left=length;
            while(left>=128){writer.Write((byte)((left&127)|128));left>>=7;}
            writer.Write((byte)left);
            writer.Write(data,offset,length);
            writer.Write(IsDir);
        }
    }
    internal sealed class Folder {
        internal readonly DirectoryKey Key;
        internal readonly long Stamp;
        internal readonly int Count;
        readonly byte[] data;
        internal string Path {get{return Key.ToString();}}
        internal Cursor Entries(int offset=0){return new Cursor(data,offset);}
        internal Folder(DirectoryKey key,Item[] items,long stamp){
            Key=key;Stamp=stamp;Count=items.Length;
            int size=checked(Count*6);
            foreach(var item in items)size=checked(size+Encoding.UTF8.GetByteCount(item.Name));
            data=new byte[size];
            int p=0;
            foreach(var item in items){
                uint mask=Item.Mask(item.Name);
                data[p++]=(byte)mask;data[p++]=(byte)(mask>>8);
                data[p++]=(byte)(mask>>16);data[p++]=(byte)(mask>>24);
                int n=Encoding.UTF8.GetBytes(item.Name,0,item.Name.Length,data,p+2);
                if(n>32767)throw new InvalidDataException();
                data[p++]=(byte)n;data[p++]=(byte)((n>>8)|(item.IsDir?128:0));
                p+=n;
            }
        }
    }
}
