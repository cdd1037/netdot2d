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
            Check(picker.Title=="Save a File","file mode supplies the default title");
            picker.ModeOverridesTitle=false;
            picker.Title="保存进度";
            picker.FileMode=FileDialog.FileModeEnum.OpenDir;
            picker.FileMode=FileDialog.FileModeEnum.SaveFile;
            picker.RootSubfolder=launchPack;
            picker.CurrentFile="new.sav";
            picker.CurrentDir=Path.GetDirectoryName(launchPack)!;
            string? selected=null;
            picker.FileSelected+=p=>selected=p;
            picker.PopupCentered();
            Check(captured is {Save:true,Title:"保存进度"}&&captured.InitialDirectory==Path.Combine(launchPack,"new.sav"),
                "save request preserves explicit title when the mode is not allowed to override it");
            complete!(new([Path.Combine(launchPack,"..","outside.sav")]));
            Check(selected is null&&cancels==2,"reject out-of-root save target");
            picker.PopupCentered();complete!(new([Path.Combine(launchPack,"inside.sav")]));
            Check(selected==Path.Combine(launchPack,"inside.sav"),"accept in-root save target");

            picker.Access=FileDialog.AccessEnum.Userdata;
            picker.RootSubfolder="";
            picker.CurrentDir="user://saves";
            const string saveName="瓦岗军帐夜话・第01回合.wgb";
            picker.CurrentFile=saveName;
            var userRoot=ProjectSettings.GlobalizePath("user://");
            var saveDir=Path.Combine(userRoot,"saves");
            var saveFile=Path.Combine(saveDir,picker.CurrentFile);
            picker.PopupCentered();
            Check(captured is {Save:true}&&captured.InitialDirectory==saveFile,"user save sends an absolute path to the native picker");
            complete!(new([saveFile]));
            Check(selected=="user://saves/"+picker.CurrentFile&&ProjectSettings.GlobalizePath(selected)==saveFile,
                "native picker returns a round-trippable user path for Unicode save names");
            picker.PopupCentered();
            complete!(new([]));
            Check(cancels==3,"cancel user save without selecting another file");

            picker.RootSubfolder="saves";
            picker.CurrentDir="user://../outside";
            picker.CurrentFile="..";
            picker.PopupCentered();
            Check(captured!.InitialDirectory==saveDir,"invalid start path and filename cannot escape the configured subfolder");
            complete!(new([Path.Combine(userRoot,"saves-extra","outside.wgb")]));
            Check(cancels==4,"reject same-prefix paths outside the user dialog root");

            picker.FileMode=FileDialog.FileModeEnum.OpenFiles;
            picker.CurrentDir=saveDir;
            picker.PopupCentered();
            Check(captured is {Multiple:true}&&captured.InitialDirectory==saveDir,"accept an absolute start directory inside user data");
            complete!(new([saveFile,Path.Combine(saveDir,"第二个.wgb")]));
            Check(files.SequenceEqual(new[]{"user://saves/"+saveName,"user://saves/第二个.wgb"}),
                "localize every selected user path in order");
            picker.PopupCentered();
            complete!(new([saveFile,Path.Combine(userRoot,"outside.wgb")]));
            Check(cancels==5,"reject the complete selection if one result leaves the root");

            picker.FileMode=FileDialog.FileModeEnum.OpenDir;
            picker.RootSubfolder="";
            picker.CurrentDir="";
            string? selectedDirectory=null;
            picker.DirSelected+=p=>selectedDirectory=p;
            picker.PopupCentered();
            Check(captured is {ChooseDirectory:true}&&captured.InitialDirectory==userRoot,"empty user path opens the project data directory");
            complete!(new([userRoot]));
            Check(selectedDirectory=="user://","selecting the project data directory returns the virtual root");

        }
        Console.WriteLine("PASS native file dialog filters, stale callback isolation and cancellation");
        Console.WriteLine("PASS pack and user filesystem roots, separator and traversal boundaries");
    }
}
