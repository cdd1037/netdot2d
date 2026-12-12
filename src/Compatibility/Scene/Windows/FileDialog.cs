namespace Godot;

public sealed record FileDialogRequest(string Title,string InitialDirectory,bool ChooseDirectory,bool Multiple,
    IReadOnlyList<(string Label,string Pattern)> Filters,bool Save=false);
public sealed record FileDialogResult(string[] Paths,string? Error=null);

public class FileDialog:Window
{
    public enum FileModeEnum { OpenFile,OpenFiles,OpenDir,OpenAny,SaveFile }
    public enum AccessEnum { Resources,Userdata,Filesystem }
    private FileModeEnum _mode;
    public bool ModeOverridesTitle {get;set;}=true;
    public FileModeEnum FileMode
    {
        get=>_mode;
        set
        {
            if(_mode==value)return;
            _mode=value;
            if(ModeOverridesTitle)Title=ModeTitle(value);
        }
    }
    public AccessEnum Access {get;set;}
    public bool UseNativeDialog {get;set;}
    public string[] Filters {get;set;}=[];
    public string CurrentDir {get;set;}="";
    public string CurrentFile {get;set;}="";
    public string RootSubfolder {get;set;}="";
    public override string Title {get;set;}="Open a File";
    private static string ModeTitle(FileModeEnum mode)=>mode switch
    {
        FileModeEnum.OpenFile=>"Open a File",
        FileModeEnum.OpenFiles=>"Open File(s)",
        FileModeEnum.OpenDir=>"Open a Directory",
        FileModeEnum.OpenAny=>"Open a File or Directory",
        FileModeEnum.SaveFile=>"Save a File",
        _=>""
    };
    public event Action<string>? FileSelected,DirSelected;
    public event Action<string[]>? FilesSelected;
    public event Action? Canceled;
    private bool _pending;
    private int _request;

    public override bool Visible {get=>false;set{if(value)Show();}}
    public override void Show()=>RequestDialog();
    public override void Hide(){}
    public override void Popup(Rect2I rect=default)=>RequestDialog();
    public void PopupCenteredRatio(float ratio=.8f)=>RequestDialog();
    public override void PopupCentered(Vector2I minSize=default)=>RequestDialog();
    private void RequestDialog()
    {
        if(_pending)return;
        var tree=GetTree()??throw new InvalidOperationException("FileDialog must be in the scene tree");
        if(Access is not (AccessEnum.Filesystem or AccessEnum.Userdata)||
            FileMode is not (FileModeEnum.OpenFile or FileModeEnum.OpenFiles or FileModeEnum.OpenDir or FileModeEnum.SaveFile))
            throw new NotSupportedException("only filesystem and user data open/save file and open folder dialogs are supported");
        var mode=FileMode;
        string? userRoot=Access==AccessEnum.Userdata?ProjectSettings.GlobalizePath("user://"):null;
        string? root=userRoot is null
            ? string.IsNullOrEmpty(RootSubfolder)?null:Path.GetFullPath(RootSubfolder)
            : UserDirectory(RootSubfolder,userRoot);
        string location=userRoot is null?CurrentDir:UserDirectory(CurrentDir,userRoot);
        if(root is not null&&RelativeTo(location,root) is null)location=root;
        if(mode==FileModeEnum.SaveFile&&CurrentFile is not ("" or "." or "..")&&Path.GetFileName(CurrentFile)==CurrentFile)
            location=Path.Combine(location,CurrentFile);
        var filters=mode==FileModeEnum.OpenDir?[]:Filters.Select(ParseFilter).ToArray();
        int request=++_request;
        _pending=true;
        void Finish(FileDialogResult result)
        {
            if(!_pending||request!=_request||GetTree()!=tree||IsQueuedForDeletion())return;
            _pending=false;
            if(result.Error is {} error)GD.PushWarning(error);
            if(result.Paths.Length==0){Canceled?.Invoke();return;}
            var paths=result.Paths;
            if(root is not null&&paths.Any(path=>RelativeTo(path,root) is null))
            {
                GD.PushWarning("The selected path is outside the file dialog root");
                Canceled?.Invoke();return;
            }
            if(userRoot is not null)
            {
                var localized=new string[paths.Length];
                for(int i=0;i<paths.Length;i++)
                {
                    string relative=RelativeTo(paths[i],userRoot)!.Replace(Path.DirectorySeparatorChar,'/');
                    // Virtual paths use forward slashes and cannot represent literal backslashes or colons.
                    if(relative.Contains('\\')||relative.Contains(':'))
                    {
                        GD.PushWarning("The selected path cannot be represented as a user data path");
                        Canceled?.Invoke();return;
                    }
                    localized[i]="user://"+(relative=="."?"":relative);
                }
                paths=localized;
            }
            switch(mode)
            {
                case FileModeEnum.OpenDir:DirSelected?.Invoke(paths[0]);break;
                case FileModeEnum.OpenFiles:FilesSelected?.Invoke(paths);break;
                default:FileSelected?.Invoke(paths[0]);break;
            }
        }
        var options=new FileDialogRequest(Title,location,mode==FileModeEnum.OpenDir,mode==FileModeEnum.OpenFiles,filters,mode==FileModeEnum.SaveFile);
        if(tree.ShowNativeFileDialog?.Invoke(options,Finish)!=true)
            tree.Defer(()=>Finish(new([],"Native file dialog unavailable or already in use.")));
    }
    private static string UserDirectory(string path,string userRoot)
    {
        if(path.Length==0)return userRoot;
        try
        {
            if(Path.IsPathFullyQualified(path))return RelativeTo(path,userRoot) is null?userRoot:Path.GetFullPath(path);
            return ProjectSettings.GlobalizePath(path.StartsWith("user://",StringComparison.Ordinal)?path:"user://"+path);
        }
        catch(ArgumentException){return userRoot;}
    }
    private static string? RelativeTo(string path,string root)
    {
        if(!Path.IsPathFullyQualified(path))return null;
        try
        {
            var relative=Path.GetRelativePath(root,path);
            return Path.IsPathRooted(relative)||relative==".."||
                relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)?null:relative;
        }
        catch(ArgumentException){return null;}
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
