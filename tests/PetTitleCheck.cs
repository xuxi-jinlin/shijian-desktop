using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

// Compile with CHECK_PREVIEW, the same five sources and references as the pet's
// browser/media sensors, and no running copy of the real app. No user tabs read.
internal static class PetTitleCheck
{
    private static void Assert(bool ok,string name){if(!ok)throw new Exception(name);}
    [MTAThread]
    private static void Main()
    {
        string status;
        var t1=new BrowserTab{Id="1",Index=1,Title="同名"};
        var t2=new BrowserTab{Id="2",Index=2,Title="同名"};
        var reset=new BrowserTab{Id="9",Index=1,Title="同名"};
        var state=new List<BrowserTab>{t1,t2};
        bool readingNames=true;
        using(var hidden=new Control())
        using(var s=new PetTitleSensor()){
            WindowWatcher.PreviewWindow=WindowWatcher.TestBrowser(hidden.Handle);
            BrowserTabs.Fixture=(hw,names)=>{
                Assert(names==readingNames,"unexpected title access");
                if(state==null)throw new InvalidOperationException("provider disconnected");
                return state;
            };
            var choices=PetTitleSensor.ListTargets("tab");
            Assert(choices.Count==3&&choices[0].Key!=choices[1].Key&&
                choices[0].Value!=choices[1].Value&&choices[2].Key.StartsWith("helper|"),"picker");
            readingNames=false;
            string key=choices[1].Key;
            Action quiet=()=>{string st;Assert(s.Poll("tab",key,out st)==null,"premature close");};
            quiet();
            t2.Title="重命名";quiet();
            state=new List<BrowserTab>{t1};quiet();
            state=null;quiet();
            state=new List<BrowserTab>();quiet();
            state=new List<BrowserTab>{reset};quiet();quiet();
            state=new List<BrowserTab>{t1,t2};quiet();
            state=new List<BrowserTab>{t1};quiet();
            Assert(s.Poll("tab",key,out status)!=null,"missing tab close");
            quiet();
            using(var stale=new PetTitleSensor()) {
                Assert(stale.Poll("tab",key,out status)==null&&stale.Poll("tab",key,out status)==null,"stale selection");
            }
            using(var other=new PetTitleSensor()){
                string first=choices[0].Key;
                Assert(other.Poll("tab",first,out status)==null,"unexpected baseline");
                hidden.Dispose();
                Assert(other.Poll("tab",first,out status)==null&&other.Poll("tab",first,out status)!=null,"browser exit");
            }
        }
        using(var songs=new PetTitleSensor()){
            Assert(songs.ObserveMusic("player","A","甲",out status)==null,"song baseline");
            Assert(songs.ObserveMusic("player","","",out status)==null,"blank metadata");
            Assert(songs.ObserveMusic("player","A","甲",out status)==null,"same song");
            Assert(songs.ObserveMusic("player","B","乙",out status)=="B · 乙","song change");
            Assert(songs.ObserveMusic("player","B","乙",out status)==null,"duplicate song");
            Assert(songs.ObserveMusic("player","B","丙",out status)=="B · 丙","artist change");
            Assert(PetTitleSensor.ListTargets("music").Any(x=>x.Key=="media:current"),"system media sessions");
        }
        Console.WriteLine("PASS: duplicate tabs, rename, lost provider, ID reset, native closure, stale selection, browser exit, music metadata, real Windows session API");
    }
}
