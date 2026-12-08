namespace Godot;

public enum Key:long
{
    None=0, Special=1<<22,
    Escape=Special|1,Tab=Special|2,Backtab=Special|3,Backspace=Special|4,Enter=Special|5,KpEnter=Special|6,
    Insert=Special|7,Delete=Special|8,Home=Special|13,End=Special|14,Left=Special|15,Up=Special|16,
    Right=Special|17,Down=Special|18,Pageup=Special|19,Pagedown=Special|20,Shift=Special|21,Ctrl=Special|22,
    Meta=Special|23,Alt=Special|24,Capslock=Special|25,Numlock=Special|26,Scrolllock=Special|27,
    F1=Special|28,F2,F3,F4,F5,F6,F7,F8,F9,F10,F11,F12,F13,F14,F15,F16,F17,F18,F19,F20,F21,F22,F23,F24,
    KpMultiply=Special|129,KpDivide,KpSubtract,KpPeriod,KpAdd,Kp0,Kp1,Kp2,Kp3,Kp4,Kp5,Kp6,Kp7,Kp8,Kp9,
    Space=' ',Key0='0',Key1,Key2,Key3,Key4,Key5,Key6,Key7,Key8,Key9,
    A='A',B,C,D,E,F,G,H,I,J,K,L,M,N,O,P,Q,R,S,T,U,V,W,X,Y,Z
}
public class InputEventKey:InputEventWithModifiers
{
    public Key Keycode {get;set;}
    public Key PhysicalKeycode {get;set;}
    public uint Unicode {get;set;}
    public bool Echo {get;set;}
    public override bool IsEcho()=>Echo;
}
