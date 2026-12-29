using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// One instance per rule. Poll and Dispose may come from different threads.
internal sealed class PetAppSensor : IDisposable
{
    private static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;
    private readonly object gate=new object();
    private bool disposed,known,running;
    private int missing;
    private string kind,path,label;
    private FolderEvents folder;

    private delegate bool EnumWindow(IntPtr hwnd,IntPtr unused);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow visit,IntPtr unused);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int id);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(
        IntPtr process,uint flags,StringBuilder image,ref int capacity);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    internal static string ImagePath(int pid)
    {
        IntPtr handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if(handle==IntPtr.Zero)return null;
        try {
            int capacity=32768;
            var image=new StringBuilder(capacity);
            return QueryFullProcessImageName(handle,0,image,ref capacity)?image.ToString():null;
        } finally {CloseHandle(handle);}
    }
    private static string FriendlyName(string exe)
    {
        try {
            string name=FileVersionInfo.GetVersionInfo(exe).FileDescription;
            if(!String.IsNullOrWhiteSpace(name))return name.Replace('\r',' ').Replace('\n',' ').Trim();
        } catch(IOException){} catch(UnauthorizedAccessException){} catch(System.ComponentModel.Win32Exception){}
        return Path.GetFileNameWithoutExtension(exe);
    }
    private static bool Local(string target)
    {
        return target!=null && target.Length>=3 && Char.IsLetter(target[0]) && target[1]==':' &&
            (target[2]=='\\'||target[2]=='/');
    }
    internal static List<KeyValuePair<string,string>> ListPrograms()
    {
        // Don't request window titles or command lines. Several windows can share a single EXE.
        var ids=new HashSet<int>();
        int self;
        using(var process=Process.GetCurrentProcess())self=process.Id;
        EnumWindows(delegate(IntPtr hwnd,IntPtr unused) {
            int id;
            if(IsWindowVisible(hwnd)&&GetWindowThreadProcessId(hwnd,out id)!=0&&id>0&&id!=self)
                ids.Add(id);
            return true;
        },IntPtr.Zero);
        var names=new HashSet<string>(Paths);
        var result=new List<KeyValuePair<string,string>>();
        foreach(int id in ids) {
            string exe=ImagePath(id);
            if(Local(exe)&&exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&names.Add(exe))
                result.Add(new KeyValuePair<string,string>(exe,FriendlyName(exe)));
        }
        result.Sort(delegate(KeyValuePair<string,string> a,KeyValuePair<string,string> b){
            int byName=StringComparer.CurrentCultureIgnoreCase.Compare(a.Value,b.Value);
            return byName==0?Paths.Compare(a.Key,b.Key):byName;
        });
        return result;
    }
    private static bool? IsRunning(string target)
    {
        int session;
        using(var self=Process.GetCurrentProcess())session=self.SessionId;
        var candidates=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(target));
        bool uncertain=false;
        try {
            foreach(var proc in candidates) {
                try {
                    if(proc.SessionId!=session)continue;
                    string exe=ImagePath(proc.Id);
                    if(exe==null)uncertain=true;
                    else if(Paths.Equals(target,exe))return true;
                } catch(InvalidOperationException){uncertain=true;}
                  catch(System.ComponentModel.Win32Exception){uncertain=true;}
            }
        } finally {foreach(var proc in candidates)proc.Dispose();}
        return uncertain?(bool?)null:false;
    }
    private string ProgramEvent(out string status)
    {
        bool? observed=IsRunning(path);
        if(!observed.HasValue) {
            missing=0;status="暂时无法确认状态";return null;
        }
        bool now=observed.Value;
        // A restart, a transient query failure or one child exiting isn't a complete exit.
        if(known&&running&&!now&&++missing<2){status="正在确认退出";return null;}
        missing=0;
        bool fire=known&&now!=running&&(now==(kind=="start"));
        known=true;running=now;
        status=running?"运行中":File.Exists(path)?"等待启动":"找不到程序";
        return fire?(label??(label=FriendlyName(path))):null;
    }
    private void Reset()
    {
        if(folder!=null){folder.Dispose();folder=null;}
        label=path=kind=null;known=running=false;missing=0;
    }
    internal string Poll(string eventKind,string target,out string status)
    {
        lock(gate) {
            if(disposed){status="监视已停止";return null;}
            try {
                if(!Local(target)||(eventKind!="file"&&eventKind!="start"&&eventKind!="exit")||
                    (eventKind!="file"&&!target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))){
                    Reset();status="请重新选择目标";return null;
                }
                string full=Path.GetFullPath(target);
                if(kind!=eventKind||!Paths.Equals(path,full)){Reset();kind=eventKind;path=full;}
                if(kind!="file")return ProgramEvent(out status);
                if(!Directory.Exists(path)){Reset();status="找不到文件夹";return null;}
                if(folder!=null&&folder.Lost){Reset();status="正在重新连接";return null;}
                if(folder==null)folder=new FolderEvents(path);
                return folder.Next(out status);
            } catch(Exception e) {
                if(!(e is IOException||e is ArgumentException||e is UnauthorizedAccessException||
                     e is System.ComponentModel.Win32Exception||e is NotSupportedException||
                     e is InvalidOperationException||e is System.Security.SecurityException))throw;
                if(eventKind=="file")Reset();
                missing=0;status="暂时无法访问";return null;
            }
        }
    }
    public void Dispose(){lock(gate){disposed=true;Reset();}}

    // Listen for names only. No recursive scan or initial enumeration of the user's old files.
    private sealed class FolderEvents : IDisposable
    {
        private sealed class Pending
        {
            internal long length=-1,modified,since;
        }
        private static readonly HashSet<string> Partial=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".crdownload",".part",".partial",".tmp",".temp",".download",".opdownload",".td",".aria2",
            ".bc!",".xltd",".downloading",".filepart",".swp",".bak",".lnk"
        };
        private static readonly string[] Sidecars={".part",".crdownload",".aria2",".download",".partial",".td"};
        private readonly FileSystemWatcher watcher;
        private readonly object sync=new object();
        private readonly Dictionary<string,Pending> items=new Dictionary<string,Pending>(Paths);
        private volatile bool lost;
        private bool closed,overflow;
        internal bool Lost {get{return lost;}}
        internal FolderEvents(string path)
        {
            watcher=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName,IncludeSubdirectories=false};
            try {
                watcher.Created+=delegate(object sender,FileSystemEventArgs e){Record(null,e.FullPath);};
                watcher.Deleted+=delegate(object sender,FileSystemEventArgs e){Record(e.FullPath,null);};
                watcher.Renamed+=delegate(object sender,RenamedEventArgs e){Record(e.OldFullPath,e.FullPath);};
                watcher.Error+=delegate{lost=true;};
                watcher.EnableRaisingEvents=true;
            } catch {watcher.Dispose();throw;}
        }
        private static bool Temporary(string file)
        {
            string name=Path.GetFileName(file);
            return String.IsNullOrEmpty(name)||name[0]=='.'||name[0]=='~'||
                Paths.Equals(name,"desktop.ini")||Paths.Equals(name,"Thumbs.db")||
                Partial.Contains(Path.GetExtension(name));
        }
        private static bool DownloadInProgress(string file)
        {
            // Some downloaders reserve the final filename immediately and write somewhere else.
            foreach(string suffix in Sidecars)if(File.Exists(file+suffix))return true;
            return false;
        }
        private void Record(string oldFile,string newFile)
        {
            lock(sync) {
                if(closed)return;
                // A simple rename of an old document isn't an export. Renaming a download's
                // temporary file, or a file just created during monitoring, is a candidate.
                if(oldFile!=null&&!items.Remove(oldFile)&&!Temporary(oldFile))return;
                if(newFile==null||Temporary(newFile))return;
                if(items.Count>=512){overflow=true;return;}
                items[newFile]=new Pending();
            }
        }
        internal string Next(out string status)
        {
            List<KeyValuePair<string,Pending>> snapshot;
            lock(sync) {
                snapshot=new List<KeyValuePair<string,Pending>>(items);
                status=overflow?"文件过多，部分略过":items.Count==0?"监视中":"等待写入完成";
                overflow=false;
            }
            foreach(var entry in snapshot) {
                bool ready=false;
                try {
                    var f=new FileInfo(entry.Key);
                    if(f.Exists&&(f.Attributes&(FileAttributes.Directory|FileAttributes.Hidden|FileAttributes.System|
                        FileAttributes.ReparsePoint|FileAttributes.Offline))==0) {
                        Pending p=entry.Value;
                        long now=Stopwatch.GetTimestamp();
                        if(p.length!=f.Length||p.modified!=f.LastWriteTimeUtc.Ticks) {
                            p.length=f.Length;p.modified=f.LastWriteTimeUtc.Ticks;p.since=now;
                            continue;
                        }
                        if(now-p.since<2*Stopwatch.Frequency||DownloadInProgress(entry.Key))continue;
                        // Check sharing without reading the file. An active writer blocks this open.
                        using(var stream=new FileStream(entry.Key,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                            if(stream.Length!=p.length)continue;
                        }
                        ready=true;
                    }
                } catch(PathTooLongException){}
                  catch(FileNotFoundException){}
                  catch(DirectoryNotFoundException){}
                  catch(IOException){continue;}
                  catch(UnauthorizedAccessException){}
                  catch(System.Security.SecurityException){}
                lock(sync) {
                    Pending current;
                    if(!items.TryGetValue(entry.Key,out current)||current!=entry.Value)continue;
                    items.Remove(entry.Key);
                    if(ready){status="监视中";return Path.GetFileName(entry.Key);}
                }
            }
            return null;
        }
        public void Dispose()
        {
            lock(sync){closed=true;items.Clear();}
            watcher.Dispose();
        }
    }
}
