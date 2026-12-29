using System;
using System.Drawing;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using Entry=System.Collections.Generic.KeyValuePair<string,string>;

internal sealed class PetChat : PetDialog
{
    private readonly PetLinks links;
    private readonly string nickname;
    private readonly ComboBox service,models;
    private readonly TextBox transcript;
    private readonly TextBox input;
    private readonly Label status;
    private readonly PetButton connect,send,clear;
    private readonly List<Entry> history=new List<Entry>();
    private int Port {get{return service.SelectedIndex==0?11434:1234;}}
    internal PetChat(PetLinks manager,string name):base("和"+name+"聊天  ·  本机 AI")
    {
        nickname=name;links=manager;
        StartPosition=FormStartPosition.CenterScreen;
        service=Choose("本机 AI 服务",26,90,181);service.Items.AddRange(new object[]{"Ollama · 11434","LM Studio · 1234"});
        service.SelectedIndex=0;
        models=Choose("聊天模型",217,90,213);models.DropDownWidth=P(365);
        connect=ButtonAt("连接",442,82,116,Connect,true);
        status=Caption("先启动相应的本机模型服务，再点「连接」。",26,131,532,47,small,Muted);
        transcript=new TextBox{Multiline=true,WordWrap=true,Bounds=Box(39,196,501,171),AccessibleName="本次对话",ReadOnly=true,
            BorderStyle=BorderStyle.None,BackColor=C(0xF6F4FC),ForeColor=Ink,Font=body,ScrollBars=ScrollBars.Vertical};
        Controls.Add(transcript);
        input=Field("输入聊天内容",39,410,391);input.MaxLength=2000;
        send=ButtonAt("发送",448,399,110,Send,true);send.Enabled=false;
        clear=ButtonAt("清空对话",445,472,113,ClearChat);
        Caption("只发送你输入的对话和桌宠昵称。请选用本地推理模型。\n对话不写入小铃的本地文件，关闭窗口后清空。",26,458,411,66,small,Muted);
        service.SelectedIndexChanged+=delegate{models.Items.Clear();ClearChat();Ready(false);SetStatus("服务已切换，请重新连接。",false);};
        models.SelectedIndexChanged+=delegate{ClearChat();Ready(false);};
        input.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(send.Enabled)Send();}};
        ClearChat();
    }
    private void ClearChat(){
        history.Clear();transcript.Clear();
        Append(nickname,"你好呀，想和我聊点什么？");
    }
    private void Append(string who,string text){
        transcript.AppendText(who+"　"+text.Replace("\r\n","\n").Replace("\n","\r\n")+"\r\n\r\n");
        transcript.SelectionStart=transcript.TextLength;
        if(transcript.IsHandleCreated)transcript.ScrollToCaret();
    }
    private void Ready(bool busy){
        connect.Enabled=service.Enabled=models.Enabled=clear.Enabled=!busy;
        send.Enabled=!busy&&models.SelectedIndex>=0;
    }
    private void SetStatus(string value,bool error){status.Text=value;status.ForeColor=error?ErrorInk:Muted;}
    private async void Connect()
    {
        int port=Port;
        models.Items.Clear();Ready(true);
        SetStatus("正在查询本机模型…",false);
        try{
            var list=await Task.Run(()=>PetLocalAI.Models(port));if(IsDisposed)return;
            if(list.Length==0){SetStatus("服务已连接，但没有可用的本机模型。请先在对应软件中加载聊天模型。",true);return;}
            models.Items.AddRange(list);
            models.SelectedIndex=0;
            SetStatus("已连接，请确认上方模型在本机运行。切换服务或模型会清空这段对话。",false);
        }catch(Exception ex){if(!IsDisposed)SetStatus(ex is InvalidOperationException?ex.Message:"连接失败，请检查本机模型服务。",true);}
        finally{if(!IsDisposed)Ready(false);}
    }
    private async void Send()
    {
        if(!send.Enabled)return;
        string text=input.Text.Trim();if(text==""){SetStatus("写一句想说的话吧。",false);input.Focus();return;}
        int port=Port;string model=(string)models.SelectedItem;
        var question=new Entry("user",text);
        var context=new List<Entry>(history){question};
        Ready(true);input.Clear();Append("我",text);SetStatus("正在等"+nickname+"的回复…",false);
        try{
            var answer=await Task.Run(()=>PetLocalAI.Answer(port,model,nickname,context));
            if(IsDisposed)return;
            history.Add(question);history.Add(new Entry("assistant",answer));
            if(history.Count>12)history.RemoveRange(0,history.Count-12);
            Append(nickname,answer);
            links.Speak(nickname,answer);
            SetStatus("本次对话只使用最近的几轮内容。",false);
        }catch(Exception ex){
            if(IsDisposed)return;
            Append("提示","这条消息没有收到回复。");if(input.Text.Length==0)input.Text=text;
            SetStatus(ex is InvalidOperationException?ex.Message:"没有收到回复，请检查本机服务。",true);
        }finally{if(!IsDisposed){Ready(false);input.Focus();}}
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);Well(e.Graphics,26,182,532,200);Well(e.Graphics,26,400,411,40);
    }
}
