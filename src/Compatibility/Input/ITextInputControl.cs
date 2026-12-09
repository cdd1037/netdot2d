namespace Godot;

/// <summary>Opt-in connection to the host's text input.</summary>
public interface ITextInputControl
{
    bool Editable {get;}
    void CommitText(string text);
    bool HasPreedit {get;}
    void SetPreedit(string text,int start,int length);
    Rect2 PreeditCaret();
}
