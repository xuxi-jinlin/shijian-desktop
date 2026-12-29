using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class LinkCheck
{
    [STAThread]
    public static void Main()
    {
        using(var link = new BrowserLink())
        using(var watcher=new WindowWatcher())
        {
            Console.WriteLine(link.StartLocal());
            if(!link.WaitAsync().Result) {Console.WriteLine("cancel");return;}
            bool end=false, lost=false;
            watcher.TrackLink(link,()=>end=true,disconnected=>lost=disconnected);
            Console.WriteLine("watching");
            DateTime deadline=DateTime.UtcNow.AddSeconds(40);
            while(!end && !lost && DateTime.UtcNow<deadline)
            {
                Application.DoEvents();
                Thread.Sleep(25);
            }
            Console.WriteLine(end?"ended":lost?"lost":"timeout");
        }
    }
}
