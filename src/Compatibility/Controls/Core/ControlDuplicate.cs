namespace Godot;

public partial class Control
{
    /// <summary>Copy the declarative controls used as templates and drag previews. Script and event instances are not shared.</summary>
    public Control Duplicate()=>Duplicate(0);
    public Control Duplicate(int flags)
    {
        if(flags!=0)throw new NotSupportedException($"Control duplicate flags {flags}");

        var copy=GetType()==typeof(Control)?new Control():this switch
        {
            Label l when l.GetType()==typeof(Label)=>new Label
            {
                Text=l.Text,HorizontalAlignment=l.HorizontalAlignment,VerticalAlignment=l.VerticalAlignment,LabelSettings=l.LabelSettings,
                AutowrapMode=l.AutowrapMode,ClipText=l.ClipText,TextOverrunBehavior=l.TextOverrunBehavior,MaxLinesVisible=l.MaxLinesVisible
            },
            ColorRect rect when rect.GetType()==typeof(ColorRect)=>new ColorRect{Color=rect.Color},
            TextureRect t when t.GetType()==typeof(TextureRect)=>new TextureRect
                {Texture=t.Texture,ExpandMode=t.ExpandMode,StretchMode=t.StretchMode,FlipH=t.FlipH,FlipV=t.FlipV},
            HBoxContainer h when h.GetType()==typeof(HBoxContainer)=>new HBoxContainer {Alignment=h.Alignment,Separation=h.Separation,ReverseSort=h.ReverseSort},
            VBoxContainer v when v.GetType()==typeof(VBoxContainer)=>new VBoxContainer {Alignment=v.Alignment,Separation=v.Separation,ReverseSort=v.ReverseSort},
            Button b when b.GetType()==typeof(Button)=>new Button
            {
                Text=b.Text,Alignment=b.Alignment,Flat=b.Flat,ClipText=b.ClipText,TextOverrunBehavior=b.TextOverrunBehavior,
                Icon=b.Icon,IconAlignment=b.IconAlignment,ExpandIcon=b.ExpandIcon,Disabled=b.Disabled,ToggleMode=b.ToggleMode,
                ActionMode=b.ActionMode,KeepPressedOutside=b.KeepPressedOutside
            },
            _=>throw new NotSupportedException($"cannot duplicate scripted or unsupported control {GetType().Name}")
        };
        copy.Name=Name;copy.UniqueNameInOwner=UniqueNameInOwner;copy.Visible=Visible;
        copy.Anchors=(float[])Anchors.Clone();copy.Offsets=(float[])Offsets.Clone();copy.Minimum=Minimum;
        copy.SetLayoutPosition(Position);copy.SetLayoutSize(Size);copy.Scale=Scale;copy.PivotOffset=PivotOffset;copy.Rotation=Rotation;
        copy.HorizontalFlags=HorizontalFlags;copy.VerticalFlags=VerticalFlags;copy.Stretch=Stretch;
        copy.GrowHorizontal=GrowHorizontal;copy.GrowVertical=GrowVertical;copy.FocusMode=FocusMode;
        copy._focusNeighbors=_focusNeighbors is null?null:(NodePath?[])_focusNeighbors.Clone();
        copy.Theme=Theme;copy.ThemeTypeVariation=ThemeTypeVariation;copy.CaptionFont=CaptionFont;
        copy._localStyle=_localStyle is null?null:new(_localStyle);
        copy._localConstant=_localConstant is null?null:new(_localConstant);copy._localColor=_localColor is null?null:new(_localColor);
        copy._localFont=_localFont is null?null:new(_localFont);copy._localSize=_localSize is null?null:new(_localSize);
        copy.YSortEnabled=YSortEnabled;copy.ZIndex=ZIndex;copy.ZAsRelative=ZAsRelative;copy.ShowBehindParent=ShowBehindParent;copy.ProcessMode=ProcessMode;
        copy.MouseFilter=MouseFilter;copy.MouseBehaviorRecursive=MouseBehaviorRecursive;copy.MouseDefaultCursorShape=MouseDefaultCursorShape;
        copy.MouseForcePassScrollEvents=MouseForcePassScrollEvents;copy.TooltipText=TooltipText;copy.ClipContents=ClipContents;copy.ClipChildren=ClipChildren;
        copy.Material=Material;copy.UseParentMaterial=UseParentMaterial;copy.Modulate=Modulate;copy.SelfModulate=SelfModulate;
        copy.TextureFilter=TextureFilter;copy.TextureRepeat=TextureRepeat;
        if(copy is BaseButton button&&this is BaseButton basis)button.SetPressedNoSignal(basis.ButtonPressed);
        var pairs=new Dictionary<Control,Control>{{this,copy}};
        foreach(var child in GetChildren())
        {
            if(child is not Control visual)throw new NotSupportedException($"cannot duplicate non-control child {child.Name}");
            var descendant=visual.Duplicate();
            copy.AddChild(descendant);
            Collect(visual,descendant);
        }
        foreach(var (original,cloned) in pairs)
            if(original.Owner is Control originalOwner&&pairs.TryGetValue(originalOwner,out var newOwner))cloned.Owner=newOwner;
        return copy;
        void Collect(Control original,Control cloned)
        {
            pairs.Add(original,cloned);
            var originals=original.GetChildren();var clones=cloned.GetChildren();
            for(int i=0;i<originals.Count;i++)Collect((Control)originals[i],(Control)clones[i]);
        }
    }
    public void MoveToFront()=>GetParent()?.MoveChild(this,-1);
}
