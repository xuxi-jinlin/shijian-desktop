using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Foundation;
using Windows.Storage.Streams;

// Only the system picker supplies a source in the shipping application.
internal sealed class PetCapture : IDisposable
{
    [ComImport,Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface WithWindow { void Initialize(IntPtr hwnd); }
    [DllImport("d3d11.dll",ExactSpelling=true)]
    private static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,uint flags,
        IntPtr levels,uint count,uint version,out IntPtr device,out uint level,out IntPtr context);
    [DllImport("d3d11.dll",ExactSpelling=true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr device,out IntPtr result);

    private static IDirect3DDevice Device(){
        IntPtr dev=IntPtr.Zero,context=IntPtr.Zero,dxgi=IntPtr.Zero,result=IntPtr.Zero;
        try{
            uint level;
            int hr=D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out dev,out level,out context);
            if(hr<0)Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,32,IntPtr.Zero,0,7,out dev,out level,out context));
            var iid=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dev,ref iid,out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out result));
            return (IDirect3DDevice)Marshal.GetObjectForIUnknown(result);
        }finally{
            foreach(var p in new[]{result,dxgi,context,dev})if(p!=IntPtr.Zero)Marshal.Release(p);
        }
    }
    private static async Task<T> Read<T>(IAsyncOperation<T> operation){
        try{
            while(operation.Status==AsyncStatus.Started)await Task.Delay(20);
            if(operation.Status==AsyncStatus.Canceled)return default(T);
            return operation.GetResults();
        }finally{operation.Close();}
    }
    internal static async Task<GraphicsCaptureItem> Choose(IntPtr owner){
        if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException();
        var picker=new GraphicsCapturePicker();
        ((WithWindow)(object)picker).Initialize(owner);
        return await Read(picker.PickSingleItemAsync());
    }
#if CHECK_PREVIEW
    internal static void CheckDevice(IntPtr owner){
        if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("Graphics capture is unsupported");
        var picker=new GraphicsCapturePicker();
        ((WithWindow)(object)picker).Initialize(owner);
        var testSize=new SizeInt32{Width=160,Height=90};
        using(var graphics=Device())
        using(var frames=Direct3D11CaptureFramePool.CreateFreeThreaded(graphics,Format,2,testSize)){
            var bytes=new byte[160*90*4];
            for(int i=0;i<bytes.Length;i+=4){bytes[i]=220;bytes[i+1]=90;bytes[i+2]=30;bytes[i+3]=255;}
            using(var writer=new DataWriter()){
                writer.WriteBytes(bytes);
                using(var source=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,160,90,BitmapAlphaMode.Ignore))
                using(var scaled=Reduce(source)){
                    if(scaled.GetPixel(30,30).B!=220)throw new Exception("BGRA conversion failed");
                }
            }
        }
    }
#endif
    private IDirect3DDevice device;
    private Direct3D11CaptureFramePool pool;
    private GraphicsCaptureSession session;
    private readonly GraphicsCaptureItem item;
    private SizeInt32 size;
    private volatile bool closed;
    internal bool Closed {get{return closed;}}
    private const DirectXPixelFormat Format=DirectXPixelFormat.B8G8R8A8UIntNormalized;
    internal PetCapture(GraphicsCaptureItem selected){
        item=selected;
        try{
            device=Device();size=item.Size;
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,Format,2,size);
            item.Closed+=OnClosed;
            session=pool.CreateCaptureSession(item);
            session.StartCapture();
        }catch{Dispose();throw;}
    }
    private void OnClosed(GraphicsCaptureItem sender,object args){closed=true;}
    internal async Task<Bitmap> Sample(){
        if(closed||pool==null)return null;
        // A pool can hold old frames during long quiet intervals. Free a slot
        // and give a playing video a chance to deliver the current scene.
        var frame=pool.TryGetNextFrame();
        if(frame==null)return null;
        var newer=pool.TryGetNextFrame();
        if(newer!=null){frame.Dispose();frame=newer;}
        using(frame){
            await Task.Delay(75);
            if(closed||pool==null)return null;
            using(var recent=pool.TryGetNextFrame()){
                var newest=recent??frame;
                var current=newest.ContentSize;
                if(current.Width<2||current.Height<2)return null;
                if(current.Width==size.Width&&current.Height==size.Height){
                    using(var bmp=await Read(SoftwareBitmap.CreateCopyFromSurfaceAsync(newest.Surface))){
                        if(closed||bmp.PixelWidth<2||bmp.PixelHeight<2)return null;
                        return await Task.Run(()=>Reduce(bmp));
                    }
                }
                size=current;
            }
        }
        if(!closed&&pool!=null)pool.Recreate(device,Format,2,size);
        return null;
    }
    private static Bitmap Reduce(SoftwareBitmap source){
        int w=source.PixelWidth,h=source.PixelHeight;
        if((long)w*h>36000000)throw new NotSupportedException();
        byte[] bytes=new byte[checked(w*h*4)];
        var buffer=new Windows.Storage.Streams.Buffer((uint)bytes.Length);
        source.CopyToBuffer(buffer);
        using(var reader=DataReader.FromBuffer(buffer))reader.ReadBytes(bytes);
        double factor=Math.Min(1,Math.Min(768.0/w,540.0/h));
        var scaled=new Bitmap(Math.Max(1,(int)(w*factor)),Math.Max(1,(int)(h*factor)),PixelFormat.Format32bppArgb);
        var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
        try{
            using(var src=new Bitmap(w,h,w*4,PixelFormat.Format32bppRgb,pin.AddrOfPinnedObject()))
            using(var g=Graphics.FromImage(scaled))g.DrawImage(src,0,0,scaled.Width,scaled.Height);
            return scaled;
        }catch{scaled.Dispose();throw;}
        finally{pin.Free();}
    }
    internal static async Task<string> Event(Bitmap image,bool game){
        try{
            var engine=OcrEngine.TryCreateFromUserProfileLanguages();
            if(engine==null)return "";
            var rect=new Rectangle(0,0,image.Width,image.Height);
            var bits=image.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            byte[] data=new byte[image.Width*image.Height*4];
            try{Marshal.Copy(bits.Scan0,data,0,data.Length);}finally{image.UnlockBits(bits);}
            using(var writer=new DataWriter()){
                writer.WriteBytes(data);
                using(var bitmap=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,image.Width,image.Height,BitmapAlphaMode.Ignore)){
                    var result=await Read(engine.RecognizeAsync(bitmap));
                    foreach(var line in result.Lines){
                        var cue=PetScene.Keyword(line.Text,game);
                        if(cue.Length>0)return cue;
                    }
                }
            }
        }catch(Exception){} // Vision still works without the optional OCR language pack.
        return "";
    }
    public void Dispose(){
        closed=true;
        try{item.Closed-=OnClosed;}catch(Exception){}
        if(session!=null){try{session.Dispose();}catch(Exception){}session=null;}
        if(pool!=null){try{pool.Dispose();}catch(Exception){}pool=null;}
        if(device!=null){try{device.Dispose();}catch(Exception){}device=null;}
    }
}
