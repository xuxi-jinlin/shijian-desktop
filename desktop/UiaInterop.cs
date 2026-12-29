// Build-time only: import the UI Automation client type library supplied with Windows.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

internal class GenerateInterop : ITypeLibImporterNotifySink
{
    [DllImport("oleaut32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
    private static extern void LoadTypeLibEx(string path,int flags,out ITypeLib lib);
    public void ReportEvent(ImporterEventKind kind, int code, string message) {
        if(kind==ImporterEventKind.ERROR_REFTOINVALIDTYPELIB)Console.Error.WriteLine(message);
    }
    public Assembly ResolveRef(object refLib){return null;}
    public static void Main()
    {
        try {
        ITypeLib lib;
        LoadTypeLibEx(System.IO.Path.Combine(Environment.SystemDirectory,"UIAutomationCore.dll"),2,out lib);
        const string file="Interop.WindowsUIA.dll";
        var asm=new TypeLibConverter().ConvertTypeLibToAssembly(lib,System.IO.Path.GetFullPath(file),TypeLibImporterFlags.ImportAsX64,new GenerateInterop(),null,null,"NativeUIA",null);
        asm.Save(file);
        } catch(Exception e) { Console.Error.WriteLine(e.GetType().FullName+" "+e.Message); Environment.ExitCode=1; }
    }
}
