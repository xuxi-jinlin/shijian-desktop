using System;

// Isolated samples only. This test never registers a shell window or reads
// the machine's battery, input activity or running applications.
internal static class PetSystemCheck
{
    private static void Check(bool value,string reason)
    {
        if(!value)throw new Exception(reason);
    }
    private static void Main()
    {
        string s;
        using(var x=new PetSystemSensor()) {
            Check(x.Battery(20,0,0,21,out s)==null,"Above threshold");
            Check(x.Battery(20,0,2,20,out s)=="20%","Low battery threshold");
            Check(x.Battery(20,0,2,16,out s)==null,"Duplicate");
            Check(x.Battery(20,0,255,255,out s)==null,"Unknown");
            Check(x.Battery(20,0,4,5,out s)==null,"Unknown sample must not rearm");
            Check(x.Battery(20,1,0,11,out s)==null,"AC");
            Check(x.Battery(20,0,10,12,out s)==null,"Charging flag");
            Check(x.Battery(20,0,128,0,out s)==null&&s=="没有电池","Battery absent");
            Check(x.Battery(20,0,2,18,out s)=="18%","Rearm after power");
            Check(x.Battery(20,255,2,12,out s)==null,"Unknown power");
            Check(x.Usage(1,1000,20,0,out s)==null,"Initial usage");
            Check(x.Usage(1,60999,0,0,out s)==null,"Premature break");
            Check(x.Usage(1,61000,0,0,out s)=="1 分钟","Usage threshold");
            Check(x.Usage(1,61001,0,0,out s)==null,"Same period");
            Check(x.Usage(1,121000,0,1,out s)==null,"Sleep reset");
            Check(x.Usage(1,181000,0,1,out s)=="1 分钟","After sleep");
            Check(x.Usage(1,481000,300000,1,out s)==null,"Reset after idle");
            Check(x.Usage(1,481001,0,1,out s)==null,"New activity");
            Check(x.Usage(1,541001,0,1,out s)=="1 分钟","After break");
            Check(x.Usage(1,841101,10,1,out s)==null,"Input just after gap");
            Check(x.Poll("flash","",out s)==null&&s=="请重新选择程序","Missing target");
            Check(x.Poll("battery","101",out s)==null,"Invalid percentage");
        }
        using(var w=new PetFlashListener.Watch(@"D:\fixture\A.exe")) {
            w.Signal(@"D:\other\A.exe",4100);
            Check(w.Take(out s)==null,"Wrong path");
            w.Signal(@"D:\Fixture\a.exe",5000);
            Check(w.Take(out s)=="A","Flash identity");
            w.Signal(@"D:\fixture\A.exe",6000);
            w.Signal(@"D:\fixture\A.exe",13001);
            Check(w.Take(out s)==null,"Deduplicate a flash sequence");
            w.Signal(@"D:\fixture\A.exe",22000);
            Check(w.Take(out s)=="A"&&w.Take(out s)==null,"New sequence");
        }
        Console.WriteLine("PASS: battery, unplug, unknown/no battery, idle, resume, repeated breaks, flash path and deduplication.");
    }
}
