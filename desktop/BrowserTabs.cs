using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NativeUIA;

internal sealed class BrowserTab
{
    internal string Id, Title;
    internal int Index;
    internal bool Selected;
    public override string ToString() { return Title; }
}

internal static class BrowserTabs
{
    // Windows UI Automation constants. The desktop app embeds the subset of
    // COM interfaces it needs, so it doesn't install or register any DLLs.
    const int TypeId=30003, ClassId=30012, SelectedId=30079;
    const int TabItem=50019, Tab=50018, Document=50030;
#if CHECK_PREVIEW
    internal static Func<IntPtr,bool,List<BrowserTab>> Fixture;
#endif

    internal static async Task<List<BrowserTab>> ListAsync(IntPtr handle)
    {
        for(int attempt=0;attempt<3;attempt++)
        {
            var result=await Task.Run(()=>Read(handle,true));
            if(result.Count>0)return result;
            if(attempt<2)await Task.Delay(260);
        }
        return new List<BrowserTab>();
    }
    internal static Task<bool?> ExistsAsync(IntPtr handle,string id)
    {
        return Task.Run<bool?>(()=>{
            var tabs=Read(handle,false);
            if(tabs.Count==0)return null;
            return tabs.Any(tab=>String.Equals(tab.Id,id,StringComparison.Ordinal));
        });
    }

    // Only follow the native browser controls. Never descend into a webpage,
    // where ARIA tab controls would look just like browser tabs.
    internal static List<BrowserTab> Read(IntPtr handle,bool names)
    {
#if CHECK_PREVIEW
        if(Fixture!=null)return Fixture(handle,names);
#endif
        IUIAutomation client=new CUIAutomation8();
        var config=client as IUIAutomation2;
        if(config!=null){config.ConnectionTimeout=1200;config.TransactionTimeout=1200;}
        var root=client.ElementFromHandle(handle);
        var cond=client.CreateTrueCondition();
        var cache=client.CreateCacheRequest();
        cache.AddProperty(TypeId);
        cache.AddProperty(ClassId);
        var pending=new Queue<IUIAutomationElement>();
        pending.Enqueue(root);
        var result=new List<BrowserTab>();
        int visited=0;
        var time=System.Diagnostics.Stopwatch.StartNew();
        while(pending.Count!=0 && ++visited<=120 && time.ElapsedMilliseconds<2600)
        {
            var parent=pending.Dequeue();
            var children=parent.FindAllBuildCache(TreeScope.TreeScope_Children,cond,cache);
            int count=children.Length;
            for(int i=0;i<count;i++)
            {
                var el=children.GetElement(i);
                int type=el.CachedControlType;
                string cls=el.CachedClassName??"";
                if(type==TabItem)
                {
                    int[] runtime=el.GetRuntimeId();
                    if(runtime==null || runtime.Length==0) throw new InvalidOperationException();
                    string id=String.Join(".",runtime);
                    string title=names?el.CurrentName??"":"";
                    bool selected=names && Object.Equals(el.GetCurrentPropertyValueEx(SelectedId,1),true);
                    result.Add(new BrowserTab {Id=id,Title=title.Trim(),Index=result.Count+1,Selected=selected});
                    continue;
                }
                if(type==Document || cls=="Chrome_RenderWidgetHostHWND" || cls=="WebView" || type==50000 ||
                   type==50004 || type==50020 || type==50011 || type==50007 || type==50005 || type==50014)continue;
                if (type==Tab || cls=="TabStrip") {
                    // Prioritize the native tab bar over unrelated browser UI.
                    pending=new Queue<IUIAutomationElement>(new[]{el}.Concat(pending));
                } else pending.Enqueue(el);
            }
            if(result.Count!=0)break;
        }
        if(result.Select(t=>t.Id).Distinct().Count()!=result.Count)result.Clear();
        return result;
    }
}
