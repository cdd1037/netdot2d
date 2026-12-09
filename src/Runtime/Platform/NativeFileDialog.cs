using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class NativeFileDialog(nint host,FrameContext frames)
{
    [LibraryImport("netdot2d",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int s2_open_file_dialog(nint host,delegate* unmanaged[Cdecl]<nint,nint*,int,void> callback,
        nint userdata,string title,string directory,int mode,int multiple,nint filters,int count);

    private bool _pending;
    private sealed class Pending(NativeFileDialog owner,Action<FileDialogResult> result)
    {
        public readonly NativeFileDialog Owner=owner;
        public readonly Action<FileDialogResult> Result=result;
        public nint Filters;
        public readonly List<nint> Strings=[];
        public void Allocate(IReadOnlyList<(string Label,string Pattern)> filters)
        {
            if(filters.Count==0)return;
            Filters=Marshal.AllocCoTaskMem(checked(filters.Count*2*IntPtr.Size));
            var values=(nint*)Filters;
            for(int i=0;i<filters.Count;i++)
            {
                var (label,pattern)=filters[i];
                values[i*2]=Marshal.StringToCoTaskMemUTF8(label);Strings.Add(values[i*2]);
                values[i*2+1]=Marshal.StringToCoTaskMemUTF8(pattern);Strings.Add(values[i*2+1]);
            }
        }
        public void Release()
        {
            foreach(var item in Strings)Marshal.FreeCoTaskMem(item);
            Marshal.FreeCoTaskMem(Filters);
        }
    }
    public bool Show(FileDialogRequest request,Action<FileDialogResult> finish)
    {
        if(_pending)return false;
        _pending=true;
        var pending=new Pending(this,finish);
        GCHandle pin=default;
        bool submitted=false;
        try
        {
            pending.Allocate(request.Filters);
            pin=GCHandle.Alloc(pending);
            submitted=s2_open_file_dialog(host,&Completed,GCHandle.ToIntPtr(pin),request.Title,request.InitialDirectory,
                request.Save?2:request.ChooseDirectory?1:0,request.Multiple?1:0,pending.Filters,request.Filters.Count)!=0;
            return submitted;
        }
        finally
        {
            if(!submitted)
            {
                _pending=false;
                if(pin.IsAllocated)pin.Free();
                pending.Release();
            }
        }
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static void Completed(nint ptr,nint* files,int filter)
    {
        var pin=GCHandle.FromIntPtr(ptr);
        var pending=(Pending)pin.Target!;
        FileDialogResult result;
        try
        {
            if(files==null)result=new([],"Native file dialog failed: "+Gpu.String(Gpu.s2_error()));
            else
            {
                var paths=new List<string>();
                for(int i=0;files[i]!=0;i++)
                    if(Marshal.PtrToStringUTF8(files[i]) is {Length:>0} path)paths.Add(path);
                result=new(paths.ToArray());
            }
        }
        catch(Exception error){result=new([],"Native file dialog result unavailable: "+error.Message);}
        finally{pin.Free();pending.Release();}
        pending.Owner.Post(pending.Result,result);
    }
    private void Post(Action<FileDialogResult> finish,FileDialogResult result)=>frames.Post(_=>
    {
        _pending=false;
        finish(result);
    },null);
}
