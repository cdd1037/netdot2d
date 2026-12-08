namespace Godot;

public sealed record FileDialogRequest(string Title,string InitialDirectory,bool ChooseDirectory,bool Multiple,
    IReadOnlyList<(string Label,string Pattern)> Filters);
public sealed record FileDialogResult(string[] Paths,string? Error=null);

public class FileDialog:Window
{
    public enum FileModeEnum { OpenFile,OpenFiles,OpenDir,OpenAny,SaveFile }
    public enum AccessEnum { Resources,Userdata,Filesystem }
    public FileModeEnum FileMode {get;set;}
    public AccessEnum Access {get;set;}
    public bool UseNativeDialog {get;set;}
    public string[] Filters {get;set;}=[];
    public string CurrentDir {get;set;}="";
    public override string Title {get;set;}="";
    public event Action<string>? FileSelected,DirSelected;
    public event Action<string[]>? FilesSelected;
    public event Action? Canceled;
    private bool _pending;
    private int _request;

    public void PopupCenteredRatio(float ratio=.8f)=>PopupCentered();
    public override void PopupCentered(Vector2I minSize=default)
    {
        if(_pending)return;
        var tree=GetTree()??throw new InvalidOperationException("FileDialog must be in the scene tree");
        if(Access!=AccessEnum.Filesystem||!UseNativeDialog||FileMode is not (FileModeEnum.OpenFile or FileModeEnum.OpenFiles or FileModeEnum.OpenDir))
            throw new NotSupportedException("only native open file/folder dialogs in filesystem scope are supported");
        var mode=FileMode;
        var filters=mode==FileModeEnum.OpenDir?[]:Filters.Select(ParseFilter).ToArray();
        int request=++_request;
        _pending=true;
        void Finish(FileDialogResult result)
        {
            if(!_pending||request!=_request||GetTree()!=tree||IsQueuedForDeletion())return;
            _pending=false;
            if(result.Error is {} error)GD.PushWarning(error);
            if(result.Paths.Length==0){Canceled?.Invoke();return;}
            switch(mode)
            {
                case FileModeEnum.OpenDir:DirSelected?.Invoke(result.Paths[0]);break;
                case FileModeEnum.OpenFiles:FilesSelected?.Invoke(result.Paths);break;
                default:FileSelected?.Invoke(result.Paths[0]);break;
            }
        }
        var options=new FileDialogRequest(Title,CurrentDir,mode==FileModeEnum.OpenDir,mode==FileModeEnum.OpenFiles,filters);
        if(tree.ShowNativeFileDialog?.Invoke(options,Finish)!=true)
            tree.Defer(()=>Finish(new([],"Native file dialog unavailable or already in use.")));
    }
    private static (string Label,string Pattern) ParseFilter(string text)
    {
        var parts=text.Split(';',3, StringSplitOptions.TrimEntries);
        string labels=parts.Length>=2&&parts[1].Length!=0?parts[1]:parts[0];
        var globs=parts[0].Split(',',StringSplitOptions.TrimEntries);
        if(globs.Length==1&&globs[0] is "*" or "*.*")return(labels,"*");
        if(globs.Any(g=>!g.StartsWith("*.",StringComparison.Ordinal)||g.Length<3||
            g[2..].Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not ('.' or '_' or '-'))))
            throw new NotSupportedException("unsupported native file filter "+parts[0]);
        return(labels,string.Join(';',globs.Select(g=>g[2..])));
    }
    public override void _ExitTree(){_pending=false;_request++;}
}
