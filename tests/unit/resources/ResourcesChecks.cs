using Godot;

internal static partial class UnitChecks
{
    private static void LocalAndNativeDialogPaths()
    {
        var launchPack=Path.Combine(Path.GetTempPath(),"slim pack","fixture");
        ProjectSettings.ConfigurePaths(launchPack,"custom/project");
        Check(ProjectSettings.GlobalizePath("res://")==launchPack&&
            ProjectSettings.GlobalizePath("res://a/../asset")==Path.Combine(launchPack,"asset")&&
            ProjectSettings.GlobalizePath("file.txt")=="file.txt","project path mapping");
        Check(Path.GetRelativePath(ProjectSettings.GlobalizePath("user://"),
            ProjectSettings.GlobalizePath("user://save/checkpoint"))==Path.Combine("save","checkpoint"),"user path mapping");
        foreach(var bad in new[]{"res://../secret","res:///outside","res://C:/outside","user://..","user://..\\outside"})
        {
            bool rejected=false;
            try { _=ProjectSettings.GlobalizePath(bad); }
            catch(ArgumentException) { rejected=true; }
            Check(rejected,$"reject cross-root path {bad}");
        }
        ProjectSettings.ConfigurePaths(launchPack,null);
        Check(Path.GetFileName(ProjectSettings.GlobalizePath("user://"))=="NetDot2D","omitted user path resets default");
        using(var tree=new SceneTree(_=>null))
        {
            var dialogOwner=new Node();tree.Start(dialogOwner);
            var picker=new FileDialog{Access=FileDialog.AccessEnum.Filesystem,FileMode=FileDialog.FileModeEnum.OpenFiles,
                UseNativeDialog=true,Filters=["*.png,*.jpg; 图片"]};
            FileDialogRequest? captured=null;
            Action<FileDialogResult>? complete=null;
            int opens=0,cancels=0;
            tree.ShowNativeFileDialog=(req,callback)=>{opens++;captured=req;complete=callback;return true;};
            picker.Canceled+=()=>cancels++;
            string[] files=[];
            picker.FilesSelected+=p=>files=p;
            dialogOwner.AddChild(picker);
            picker.Popup(new Rect2I(4,5,60,40));picker.Show();
            Check(opens==1&&captured is {Multiple:true,ChooseDirectory:false}&&captured.Filters.Single()==("图片","png;jpg"),"dialog request and deduplication");
            var late=complete!;
            dialogOwner.RemoveChild(picker);dialogOwner.AddChild(picker);picker.PopupCentered();
            late(new(["stale.png"]));
            Check(files.Length==0&&opens==2,"ignore dialog completion after detach/reattach");
            complete!(new(["甲.png","乙.jpg"]));
            Check(files.SequenceEqual(new[]{"甲.png","乙.jpg"}),"ordered multiselect");
            picker.PopupCenteredRatio();picker.Hide();complete!(new([]));
            Check(cancels==1,"cancel signal");
            picker.FileMode=FileDialog.FileModeEnum.SaveFile;
            picker.RootSubfolder=launchPack;
            picker.CurrentFile="new.sav";
            picker.CurrentDir=Path.GetDirectoryName(launchPack)!;
            string? selected=null;
            picker.FileSelected+=p=>selected=p;
            picker.PopupCentered();
            Check(captured is {Save:true}&&captured.InitialDirectory==Path.Combine(launchPack,"new.sav"),"save request carries filename within root");
            complete!(new([Path.Combine(launchPack,"..","outside.sav")]));
            Check(selected is null&&cancels==2,"reject out-of-root save target");
            picker.PopupCentered();complete!(new([Path.Combine(launchPack,"inside.sav")]));
            Check(selected==Path.Combine(launchPack,"inside.sav"),"accept in-root save target");

        }
        Console.WriteLine("PASS native file dialog filters, stale callback isolation and cancellation");
        Console.WriteLine("PASS pack and user filesystem roots, separator and traversal boundaries");
    }
}
