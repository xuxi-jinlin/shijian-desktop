using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading;

// Only inspects the disposable Edge fixture created by tests/tab-browser.cjs.
internal static class TabCheck
{
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor visit, IntPtr param);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr h,StringBuilder text,int n);
    private delegate bool Visitor(IntPtr h,IntPtr param);
#if TAB_DIAGNOSTICS
    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint obj,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible accessible);
    private static void Inspect(IntPtr h) {
        foreach(uint obj in new uint[]{unchecked((uint)-4),0}){
            Guid iid=typeof(Accessibility.IAccessible).GUID;
            Accessibility.IAccessible a;
            var hr=AccessibleObjectFromWindow(h,obj,ref iid,out a);
            Console.Error.WriteLine("accessible "+obj+" "+hr.ToString("X")+" "+(a==null?"null":a.get_accName(0)+" "+a.accChildCount+" "+a.get_accRole(0)));
        }
    }
#endif
    [MTAThread]
    private static void Main(string[] args)
    {
        uint test=UInt32.Parse(args[0]);
        var json=new JavaScriptSerializer();
        Console.OutputEncoding=new UTF8Encoding(false);
        IntPtr target=IntPtr.Zero;
        EnumWindows((h,p)=>{
            uint pid;GetWindowThreadProcessId(h,out pid);
            if(pid!=test)return true;
            var sb=new StringBuilder(400);
            GetWindowText(h,sb,400);
            if(!sb.ToString().Contains("SJ-Test-"))return true;
            target=h;return false;
        },IntPtr.Zero);
        if(target==IntPtr.Zero){Console.WriteLine("{\"error\":\"Test window missing\"}");return;}
        var watch=Stopwatch.StartNew();
        for(string s=Console.ReadLine();s!=null;s=Console.ReadLine())
        {
            try
            {
                watch.Restart();
#if TAB_DIAGNOSTICS
                Inspect(target);
#endif
                var items=BrowserTabs.Read(target,true);
                Console.WriteLine(json.Serialize(new {ms=watch.ElapsedMilliseconds,items=items.Select(t=>new{t.Id,t.Title,t.Selected,t.Index}).ToArray()}));
            }
            catch(Exception ex){Console.WriteLine(json.Serialize(new {error=ex.ToString()}));}
        }
    }
}
