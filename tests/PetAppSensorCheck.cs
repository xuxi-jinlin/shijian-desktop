// Compile with desktop/PetAppSensor.cs using the Framework C# compiler. No real pet, user
// applications, downloads, or settings are touched by the test.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

internal static class PetAppSensorCheck
{
    private static void Expect(bool ok,string what){if(!ok)throw new Exception(what);}
    private sealed class Child : IDisposable
    {
        private readonly EventWaitHandle signal;
        private readonly Process child;
        internal Child(string path)
        {
            string name=@"Local\SensorFixture."+Guid.NewGuid().ToString("N");
            signal=new EventWaitHandle(false,EventResetMode.ManualReset,name);
            child=Process.Start(new ProcessStartInfo(path,name){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            });
        }
        public void Dispose(){
            signal.Set();Expect(child.WaitForExit(8000),"test child exit");
            child.Dispose();signal.Dispose();
        }
    }
    private static string Tick(PetAppSensor s,string kind,string target)
    {
        string status;string result=s.Poll(kind,target,out status);
        Expect(!String.IsNullOrEmpty(status),"status");return result;
    }
    private static void CheckPrograms(string root)
    {
        string folder=Directory.CreateDirectory(Path.Combine(root,"other")).FullName;
        string exe=Path.Combine(root,"PetSensorProbe.exe"),other=Path.Combine(folder,"PetSensorProbe.exe");
        File.Copy(Assembly.GetExecutingAssembly().Location,exe);
        File.Copy(exe,other);
        using(var start=new PetAppSensor())
        using(var end=new PetAppSensor())
        using(var otherChild=new Child(other)) {
            Expect(Tick(start,"start",exe)==null,"initial sample");
            using(var first=new Child(exe)) {
                Expect(Tick(start,"start",exe)!=null,"start matching path");
                Expect(Tick(end,"exit",exe)==null,"already running baseline");
                using(var second=new Child(exe)) {
                    Expect(Tick(start,"start",exe)==null,"no duplicate start");
                    Expect(Tick(end,"exit",exe)==null,"all running");
                }
                Expect(Tick(end,"exit",exe)==null&&Tick(end,"exit",exe)==null,"one child still running");
            }
            Expect(Tick(end,"exit",exe)==null,"exit debounce");
            Expect(Tick(end,"exit",exe)!=null,"full exit, ignoring same filename elsewhere");
            Expect(Tick(end,"exit",exe)==null,"single exit");
        }
        Console.WriteLine("PASS process baseline, launch, same name different path, multi-instance, last exit, debounce");
    }
    private static void CheckFiles(string root)
    {
        string folder=Directory.CreateDirectory(Path.Combine(root,"files")).FullName;
        string nested=Directory.CreateDirectory(Path.Combine(folder,"subfolder")).FullName;
        string old=Path.Combine(folder,"old.txt"),part=Path.Combine(folder,"report.crdownload");
        string report=Path.Combine(folder,"report.txt"),held=Path.Combine(folder,"writing.txt");
        File.WriteAllText(old,"test");
        var s=new PetAppSensor();
        using(s) {
            Expect(Tick(s,"file",folder)==null,"baseline");
            File.Move(old,old+".renamed");
            File.WriteAllText(Path.Combine(nested,"nested.png"),"test");
            File.WriteAllText(Path.Combine(folder,"ignored.tmp"),"partial");
            File.WriteAllText(Path.Combine(folder,"reserved.zip"),"");
            File.WriteAllText(Path.Combine(folder,"reserved.zip.part"),"still writing");
            File.WriteAllText(part,"test");
            using(var writer=new FileStream(held,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete)){
                writer.WriteByte(1);writer.Flush();
                Thread.Sleep(250);Expect(Tick(s,"file",folder)==null,"new and partial files must wait");
                File.Move(part,report);
                Thread.Sleep(250);Expect(Tick(s,"file",folder)==null,"wait after rename");
                Thread.Sleep(1100);
                File.AppendAllText(report," more");
                Expect(Tick(s,"file",folder)==null,"growing");
                Thread.Sleep(1100);
                Expect(Tick(s,"file",folder)==null,"not yet stable, open writer still held");
                Thread.Sleep(1150);
                Expect(Tick(s,"file",folder)=="report.txt","stable rename");
                Expect(Tick(s,"file",folder)==null,"no duplicate, no temporary/nested/old files");
            }
            Expect(Tick(s,"file",folder)=="writing.txt","writer released");
            Expect(Tick(s,"file",folder)==null,"only once");
        }
        Expect(Tick(s,"file",folder)==null,"disposed");
        Console.WriteLine("PASS no historical, temporary, nested or duplicate files, rename, changing size, open writer, disposal");
    }
    private static void Main(string[] args)
    {
        if(args.Length==1) {
            using(var stop=EventWaitHandle.OpenExisting(args[0]))stop.WaitOne(15000);
            return;
        }
        string root=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "pet-sensor-fixture-"+Guid.NewGuid().ToString("N"))).FullName;
        try{CheckPrograms(root);CheckFiles(root);}
        finally{Directory.Delete(root,true);}
    }
}
