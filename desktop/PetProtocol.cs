using System;
using System.Web.Script.Serialization;

internal sealed class PetRequest
{
    public string type {get;set;}
    public string session {get;set;}
    public string nickname {get;set;}
    public string pose {get;set;}
    public string text {get;set;}
    public string source {get;set;}
    public int seconds {get;set;}
    public bool? visible {get;set;}
    public bool panel {get;set;}
    public bool enabled {get;set;}
}

internal sealed class PetReply
{
    public bool ok {get;set;}
    public bool visible {get;set;}
    public string action {get;set;}
    public int x {get;set;}
    public int y {get;set;}
    public int width {get;set;}
    public int height {get;set;}
#if CHECK_PREVIEW
    public bool rendered {get;set;}
    public string pose {get;set;}
    public string text {get;set;}
    public int process {get;set;}
    public bool connected {get;set;}
    public bool accepts {get;set;}
#endif
}

internal static class PetProtocol
{
    internal static string Encode(object obj)
    {
        return new JavaScriptSerializer {MaxJsonLength=16384, RecursionLimit=6}.Serialize(obj);
    }
    internal static T Decode<T>(string data) where T:class
    {
        if(String.IsNullOrEmpty(data) || data.Length>16384)return null;
        try {return new JavaScriptSerializer {MaxJsonLength=16384,RecursionLimit=6}.Deserialize<T>(data);}
        catch {return null;}
    }
    internal static string Clean(string text,int limit)
    {
        if(String.IsNullOrEmpty(text))return "";
        string clean=text.Replace("\r"," ").Replace("\n"," ").Replace("\t"," ").Replace("\0","").Trim();
        if(clean.Length<=limit)return clean;
        int chars=Char.IsHighSurrogate(clean[limit-2])?limit-2:limit-1;
        return clean.Substring(0,chars)+"…";
    }
    internal static bool ValidPose(string pose)
    {
        return pose=="idle" || pose=="wave" || pose=="sleep" || pose=="ring";
    }
    internal static PetReply Exchange(PetRequest request,int timeoutMs)
    {
        return Decode<PetReply>(PetWire.Send(Encode(request),timeoutMs));
    }
}
