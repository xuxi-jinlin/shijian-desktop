#if !CHECK_LOCAL_AI
#error Compile this test with /define:CHECK_LOCAL_AI to omit network transport.
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

internal static class PetLocalAICheck
{
    private static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    private static Stream Reply(string json){return new MemoryStream(Encoding.UTF8.GetBytes(json));}
    private static void Fails(Action action,string fragment)
    {
        try{action();}
        catch(InvalidOperationException e){
            Check(e.Message.Contains(fragment)&&!e.Message.Contains("SECRET"),"Unexpected message: "+e.Message);return;
        }
        throw new Exception("Expected rejection: "+fragment);
    }
    private static int calls;
    private static void Inspect(HttpWebRequest req,string endpoint,string method,int wait)
    {
        calls++;
        Check(req.RequestUri.AbsoluteUri==endpoint&&req.Method==method,"fixed endpoint");
        Check(!req.AllowAutoRedirect&&req.Proxy==null&&req.Credentials==null&&req.CookieContainer==null,
            "no redirects, proxies, credentials or cookies");
        Check(req.Timeout==wait&&req.ReadWriteTimeout==wait,"timeout");
    }
    private static void Main()
    {
        PetLocalAI.Stub=delegate(HttpWebRequest http,byte[] bytes){
            Inspect(http,"http://127.0.0.1:11434/v1/models","GET",5000);
            Check(bytes==null,"no body for model discovery");
            return Reply(@"{""data"":[{""id"":""local:1b""},{""id"":""local:1b""},{""id"":""v3-cloud:latest""},{""id"":""q:cloud""},{""id"":""remote/test""},{""id"":""https://remote""},{""id"":""openai/gpt-oss-20b""},{}]}");
        };
        string[] models=PetLocalAI.Models(11434);
        Check(models.Length==2&&models[0]=="local:1b"&&models[1]=="openai/gpt-oss-20b","model filtering");
        var h=new List<KeyValuePair<string,string>>();
        for(int i=0;i<17;i++)h.Add(new KeyValuePair<string,string>(i%2==0?"user":"assistant","话题"+i));
        Fails(()=>PetLocalAI.Models(4567),"本机");
        Fails(()=>PetLocalAI.Answer(11434,"test-CLOUD:latest","小铃",h),"云端");
        Check(calls==1,"invalid ports and cloud labels rejected before transport");
        PetLocalAI.Stub=delegate(HttpWebRequest http,byte[] bytes){
            Inspect(http,"http://127.0.0.1:1234/v1/chat/completions","POST",90000);
            var data=(IDictionary<string,object>)new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(bytes));
            Check(data.Count==3&&(string)data["model"]=="model"&&!(bool)data["stream"],"minimal request");
            var rows=(IList)data["messages"];
            Check(rows.Count==12,"short recent context");
            var first=(IDictionary<string,object>)rows[0];
            var last=(IDictionary<string,object>)rows[rows.Count-1];
            Check((string)first["role"]=="system"&&((string)first["content"]).Contains("小铃"),"persona");
            Check((string)last["role"]=="user"&&(string)last["content"]=="话题16","context");
            return Reply(@"{""choices"":[{""message"":{""content"":""  你好！ "",""tool_calls"":[{""argument"":""ignore""}]}}]}");
        };
        Check(PetLocalAI.Answer(1234,"model","小铃",h)=="你好！","reply");
        Check(calls==2,"exactly one call each");
        PetLocalAI.Stub=delegate(HttpWebRequest http,byte[] bytes){
            Inspect(http,"http://127.0.0.1:11434/v1/chat/completions","POST",30000);
            var body=Encoding.UTF8.GetString(bytes);
            Check(body.Contains("image_url")&&body.Contains("data:image/jpeg;base64,")&&!body.Contains("话题"),"isolated image request");
            return Reply(@"{""choices"":[{""message"":{""content"":""这一幕真漂亮！""}}]}");
        };
        var image=new byte[]{255,216,255,217};
        Check(PetLocalAI.Look(11434,"local-vision",false,image,System.Threading.CancellationToken.None)=="这一幕真漂亮！","vision");
        Fails(()=>PetLocalAI.Look(11434,"test:cloud",false,image,System.Threading.CancellationToken.None),"本机");
        try{PetLocalAI.Look(11434,"local-vision",true,image,new System.Threading.CancellationToken(true));throw new Exception("Ignored cancellation");}
        catch(OperationCanceledException){}
        Check(calls==3,"No canceled or remote request");
        var bad=new List<KeyValuePair<string,string>>{new KeyValuePair<string,string>("user",new string('A',2001))};
        Fails(()=>PetLocalAI.Answer(1234,"test","小铃",bad),"2000");
        PetLocalAI.Stub=(r,b)=>Reply(@"{""choices"":[]}");
        Fails(()=>PetLocalAI.Answer(11434,"model","小铃",h),"文字回复");
        PetLocalAI.Stub=(r,b)=>Reply("SECRET {");
        Fails(()=>PetLocalAI.Models(1234),"无法读取");
        PetLocalAI.Stub=(r,b)=>Reply(new string('a',256*1024+1));
        Fails(()=>PetLocalAI.Models(1234),"太长");
        PetLocalAI.Stub=delegate{throw new WebException("SECRET",WebExceptionStatus.Timeout);};
        Fails(()=>PetLocalAI.Models(1234),"超时");
        PetLocalAI.Stub=delegate{throw new WebException("SECRET",WebExceptionStatus.ConnectFailure);};
        Fails(()=>PetLocalAI.Models(11434),"Ollama");
        Console.WriteLine("PASS loopback transports (mock only), model filters, context, text-only response, limits, sanitized errors");
    }
}
