using Godot;

internal static partial class UnitChecks
{
    private static void CameraTransforms(ActionState state)
    {
        var affine=new Transform2D(.8f,new Vector2(-2,3),.25f,new Vector2(12,14));
        var pivot=new Node2D{Transform=affine};
        var child=new Node2D{Position=new(4,-3),Rotation=-.5f};
        pivot.AddChild(child);
        var checkPoint=new Vector2(0.75f,-6.25f);
        Near(pivot.ToGlobal(checkPoint),affine*checkPoint,"affine setter with skew and reflection");
        Near(child.ToGlobal(checkPoint),affine*(child.Transform*checkPoint),"affine composition");
        Near(child.ToLocal(child.ToGlobal(checkPoint)),checkPoint,"affine inverse");
        child.GlobalPosition=new(26,101);
        Near(child.GlobalPosition,new(26,101),"global position setter");
        using(var tree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var old=new Node2D();
            var camera=new Camera2D{Position=new(30,40),Zoom=new(2,3)};
            old.AddChild(camera);tree.Start(old);
            Check(camera.IsCurrent(),"scene camera installed");
            Near(tree.CanvasTransform*camera.GlobalPosition,new(160,100),"center camera map");
            var incoming=new Node2D();
            var next=new Camera2D{Position=new(-5,0)};
            incoming.AddChild(next);
            tree.ChangeSceneToPacked(new PackedScene(()=>incoming));
            Check(!camera.IsCurrent()&&tree.CanvasTransform==Transform2D.Identity,"camera cleared on scene detach");
            tree.Flush();
            Check(next.IsCurrent()&&camera.IsFreed,"new scene camera installed");
            tree.ViewportSize=new(448,264);
            Near(tree.CanvasTransform*next.GlobalPosition,new(224,132),"viewport resize recenter");
        }
        Console.WriteLine("PASS affine composition/inverse, camera handoff at scene changes, and viewport recenter");
        using(var tree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var camera=new Camera2D{Position=new(100,100),Zoom=new(2,2),LimitLeft=0,LimitTop=0,
                LimitRight=240,LimitBottom=200,LimitSmoothed=true,PositionSmoothingEnabled=true,
                PositionSmoothingSpeed=6,ProcessCallback=Camera2D.Camera2DProcessCallback.Physics};
            tree.Start(camera);
            var frames=new FrameLoop(60);
            camera.Position=new(400,160);
            Near(camera.GetTargetPosition(),new(160,150),"soft limits constrain target");
            frames.Tick(tree.Root,state,1d/120);
            Near(camera.GetScreenCenterPosition(),new(100,100),"idle does not advance fixed smoothing");
            frames.Tick(tree.Root,state,1d/120);
            Near(camera.GetScreenCenterPosition(),new(106,105),"one fixed smoothing step");
            camera.ForceUpdateScroll();
            _=tree.CanvasTransform;
            Near(camera.GetScreenCenterPosition(),new(106,105),"view reads do not double-step smoothing");
            camera.ResetSmoothing();
            Near(camera.GetScreenCenterPosition(),new(160,150),"reset jumps to bounded target");
            camera.ProcessCallback=Camera2D.Camera2DProcessCallback.Idle;
            camera.Position=new(80,50);
            frames.Tick(tree.Root,state,1d/120);
            Near(camera.GetScreenCenterPosition(),new(156,145),"idle smoothing uses render delta");
            camera.Offset=new(3,-4);
            camera.PositionSmoothingEnabled=false;
            camera.LimitSmoothed=false;
            camera.LimitRight=100;
            Near(camera.GetScreenCenterPosition(),new(53,46),"undersized limits center view before applying offset");
        }
        Console.WriteLine("PASS camera limits, offset, fixed/idle smoothing and reset");
    }

    private sealed class StrokeProbe:Node2D
    {
        public override void _Draw()
        {
            DrawRect(new(2,3,10,9),Colors.White,false);
            DrawLine(new(4,5),new(14,6),Colors.White,-2);
            DrawPolyline([new(4,5),new(4,5),new(14,6),new(12,9)],Colors.White);
            DrawLine(new(4,5),new(14,5),Colors.White,2);
        }
    }
    private static void RoundedStyleMeshes()
    {
        var style=new StyleBoxFlat {BorderWidthLeft=1,BorderWidthRight=1,
            BorderWidthTop=1,BorderWidthBottom=1, BgColor=Colors.Red};
        Check(!style.HasRoundedMesh,"square style preserves the quad path");
        style.SetCornerRadiusAll(3);
        var size=new Vector2(46,46);
        var one=style.GetRoundedMesh(size,1);
        var high=style.GetRoundedMesh(size,2);
        Check(one.Vertices.Length>0&&one.Vertices.Length%3==0&&ReferenceEquals(one,style.GetRoundedMesh(size,1)),
            "first draw caches valid triangles and subsequent tiles share them");
        Check(one.Vertices.Min(v=>v.Point.X)==-.5f&&high.Vertices.Min(v=>v.Point.X)==-.25f&&
            one.Vertices.Any(v=>v.Coverage==0),"AA fringe stays one output pixel wide");
        var snapshot=style.SnapshotRounded();
        style.BgColor=Colors.Blue;
        Check(snapshot.BgColor==Colors.Red&&ReferenceEquals(one,style.GetRoundedMesh(size,1))&&
            style.SnapshotRounded().BgColor==Colors.Blue,"recording preserves colors independently of cached geometry");
        style.AntiAliasing=false;style.CornerDetail=1;
        var hard=style.GetRoundedMesh(size,1);
        Check(hard.Vertices.Length<one.Vertices.Length&&hard.Vertices.All(v=>v.Coverage==1),
            "authored bevel detail and disabling AA change geometry");
        Console.WriteLine("PASS rounded style geometry, physical-pixel feather, shape cache and authored controls");
    }
    private static void ThinCanvasStrokes()
    {
        var stroke=new StrokeProbe();
        var list=stroke.DrawList();
        Check(list.Count==4&&list[0].ThinStroke&&list[1].ThinStroke&&list[2].ThinStroke&&!list[3].ThinStroke,
            "only negative-width outlines and lines use GPU line strips");
        var corners=list[0].Geometry!.Select(v=>v.Point);
        Check(corners.SequenceEqual(new Vector2[]{new(2,3),new(12,3),new(12,12),new(2,12),new(2,3)})&&
            list[1].Geometry!.Length==2&&list[2].Geometry!.Length==3&&list[3].Rect.Size==new Vector2(10,2),
            "closed outlines, zero-length segments and positive-width quads");
        Console.WriteLine("PASS one-pixel line strips and width-based canvas strokes");
    }
    private static void ImagesAndRetainedDraw()
    {
        using(var img=Image.CreateFromData(3,2,false,Image.Format.Rgba8,[40,50,60,200,40,50,60,200,40,50,60,200,
            40,50,60,200,40,50,60,200,40,50,60,200]))
        {
            img.Resize(13,17,Image.Interpolation.Lanczos);
            Check(img.GetData().Chunk(4).All(p=>p.SequenceEqual(new byte[]{40,50,60,200})),"Lanczos preserves constant color and alpha");
            img.Resize(1,1,Image.Interpolation.Lanczos);
            Check(img.GetData().SequenceEqual(new byte[]{40,50,60,200}),"downscale maintains pixel layout");
        }
        using(var spriteSheet=new Texture2D("sheet",96,44))
        {
            var sheet=new Sprite2D {Texture=spriteSheet,Hframes=3,Vframes=2,Frame=4};
            Check(sheet.GetFrameRegion()==new Rect2(32,22,32,22),"sprite sheet frame uses correct row and column");
        }
        Console.WriteLine("PASS scoped image resize and sprite sheet rectangles");
        var cachedCanvas=new RedrawProbe();
        Check(cachedCanvas.DrawList().Count==1&&cachedCanvas.DrawList().Count==1&&cachedCanvas.Draws==1,"retained draw tape is reused");
        cachedCanvas.QueueRedraw();
        Check(cachedCanvas.DrawList().Count==1&&cachedCanvas.Draws==2,"redraw replaces rather than appends");
        using(var empty=new Image())
        using(var l8=Image.CreateFromData(1,1,false,Image.Format.L8,[85]))
        using(var rgb=Image.CreateFromData(1,1,false,Image.Format.Rgb8,[80,45,60]))
        using(var tex=new ImageTexture())
        {
            Check(tex.GetImage() is null&&tex.GetSize()==Vector2.Zero,"new texture has no allocation");
            try{tex.Update(l8);throw new Exception("Update unexpectedly initialized a texture");}
            catch(InvalidOperationException){}
            tex.SetImage(l8);
            Check(tex.Revision==1&&tex.AllocationRevision==1&&tex.GetFormat()==Image.Format.L8&&
                tex.Pixels.SequenceEqual(new byte[]{85,85,85,255}),"SetImage initializes L8 content");
            try{tex.Update(rgb);throw new Exception("Update unexpectedly changed format");}
            catch(ArgumentException){}
            Check(tex.Revision==1&&tex.AllocationRevision==1&&tex.GetFormat()==Image.Format.L8,
                "rejected format update leaves texture intact");
            tex.SetImage(rgb);
            Check(tex.Revision==2&&tex.AllocationRevision==2&&tex.GetFormat()==Image.Format.Rgb8&&
                tex.Pixels.SequenceEqual(new byte[]{80,45,60,255}),"same-size SetImage can replace format");
            byte[] frame=[1,2,3];
            rgb.SetData(1,1,false,Image.Format.Rgb8,frame);
            frame[0]=99;
            tex.Update(rgb);
            Check(tex.Revision==3&&tex.AllocationRevision==2&&tex.Pixels.SequenceEqual(new byte[]{1,2,3,255}),
                "same-format Update advances the pixel revision without replacing the allocation");
            using var larger=Image.CreateEmpty(3,2,false,Image.Format.Rgb8);
            try{tex.Update(larger);throw new Exception("Update unexpectedly changed dimensions");}
            catch(ArgumentException){}
            try{tex.SetImage(empty);throw new Exception("SetImage unexpectedly accepted an empty image");}
            catch(ArgumentException){}
            Check(tex.GetSize()==new Vector2(1,1)&&tex.Revision==3&&tex.AllocationRevision==2,
                "size and empty-image errors leave texture intact");
            var control=new TextureRect{Texture=tex,ExpandMode=TextureRect.ExpandModeEnum.KeepSize};
            var layout=Control.LayoutRevision;
            tex.SetImage(larger);
            Check(ReferenceEquals(control.Texture,tex)&&tex.GetSize()==new Vector2(3,2)&&
                tex.Pixels.Length==24&&tex.Revision==4&&tex.AllocationRevision==3&&Control.LayoutRevision>layout,
                "SetImage replaces dimensions on the same texture and invalidates layout");
            tex.SetImage(larger);
            Check(tex.AllocationRevision==4,"explicit SetImage replaces the allocation even with identical metadata");
        }
        Console.WriteLine("PASS retained draw invalidation and raw texture formats");
    }

    private static void AtlasRegions()
    {
        var atlasOwner=new Node();
        var atlasNode=new Node();
        using(var scene=new SceneTree(_=>null))
        {
            atlasOwner.AddChild(atlasNode);scene.Start(atlasOwner);
            int exited=0;atlasNode.TreeExiting+=()=>exited++;
            atlasOwner.RemoveChild(atlasNode);atlasNode.Free();
            Check(exited==1&&!GodotObject.IsInstanceValid(atlasNode),"tree exit signal and freed state");
        }
        using(var physical=new Texture2D("test",20,10))
        using(var atlas=new AtlasTexture{Atlas=physical,Region=new(5,0,8,10),FilterClip=true})
        using(var view=new AtlasTexture{Atlas=atlas,Region=new(2,0,4,10)})
        {
            Check(TextureRegions.Resolve(view,new(0,0,60,10),new Rect2(-1,0,6,10),false,out var img,out var dst,out var src,out bool clip)
                &&img==physical&&dst==new Rect2(10,0,40,10)&&src==new Rect2(7,0,4,10)&&clip,"nested partial source and retained clip");
        }
        Console.WriteLine("PASS tree-exiting/free and nested atlas geometry");
    }

    private static void ShaderParameters()
    {
        {
            const string path="res://vision.gdshader";
            var shader=new Shader(path,"abc",["gain"],[.4f]);
            using var shaderTree=new SceneTree(_=>null,loadShader:name=>name==path?shader:null);
            var first=new ShaderMaterial {Shader=GD.Load<Shader>(path)};
            var second=new ShaderMaterial {Shader=shader};
            first.SetShaderParameter("gain",.25f);
            Check(first.GetShaderParameter("gain").AsDouble()==.25f&&second.GetShaderParameter("gain").AsDouble()==.4f&&
                ReferenceEquals(first.Shader,second.Shader)&&GD.Load<Shader>("res://other.gdshader")==null,"named shader identity and isolated materials");
            bool rejected=false;
            try{first.SetShaderParameter("gain","not a number");}
            catch(ArgumentException){rejected=true;}
            Check(rejected,"reject unsupported uniform value type");
            first.Shader=null;
            Check(first.GetShaderParameter("gain").VariantType==Variant.Type.Nil,"clearing material restores default program");
        }
        Console.WriteLine("PASS named shader identity, typed float uniforms and per-material state");
        {
            var typed=new Shader("res://typed.gdshader","typed",["gain"],[.5f],["offset","channels","tint","weights"],
                ["vec2","vec3","color","vec4"],[1,2,0,0,.1f,.2f,.3f,0,0,0,0,1,2,3,4,5]);
            var a=new ShaderMaterial{Shader=typed};var b=new ShaderMaterial{Shader=typed};
            a.SetShaderParameter("offset",new Vector2(-3,19));
            a.SetShaderParameter("channels",new Vector3(1,2,3));
            a.SetShaderParameter("tint",new Color(.5f,.25f,.75f));
            a.SetShaderParameter("weights",new Vector4(5,4,3,2));
            Check(a.VectorValues[..16].SequenceEqual(new float[]{-3,19,0,0,1,2,3,0,.5f,.25f,.75f,1,5,4,3,2})&&
                b.GetShaderParameter("offset").AsVector2()==new Vector2(1,2)&&
                b.GetShaderParameter("weights").AsVector4()==new Vector4(2,3,4,5),"typed uniforms use padded slots and independent defaults");
            var before=a.GetShaderParameter("tint").AsColor();
            try{a.SetShaderParameter("tint",new Vector3(1,2,3));throw new InvalidOperationException("wrong uniform rank accepted");}
            catch(ArgumentException){}
            Check(a.GetShaderParameter("tint").AsColor()==before,"bad uniform assignment is atomic");
            a.Shader=null;a.Shader=typed;
            Check(a.GetShaderParameter("offset").AsVector2()==new Vector2(1,2),"switching shader resets vectors");
        }
        Console.WriteLine("PASS vec2/vec3/vec4 and source_color defaults, padding and write isolation");
    }
}
