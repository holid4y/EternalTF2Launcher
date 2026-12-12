using Avalonia.Input;

namespace Eternal.App.ViewModels;

public static class SourceKeys
{
    public static string? FromMouse(MouseButton button) => button switch
    {
        MouseButton.Left => "mouse1",
        MouseButton.Right => "mouse2",
        MouseButton.Middle => "mouse3",
        MouseButton.XButton1 => "mouse4",
        MouseButton.XButton2 => "mouse5",
        _ => null,
    };

    public static string? FromKey(Key key) => key switch
    {
        >= Key.A and <= Key.Z => key.ToString().ToLowerInvariant(),
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        >= Key.F1 and <= Key.F12 => key.ToString().ToLowerInvariant(),
        Key.NumPad0 => "kp_ins",
        Key.NumPad1 => "kp_end",
        Key.NumPad2 => "kp_downarrow",
        Key.NumPad3 => "kp_pgdn",
        Key.NumPad4 => "kp_leftarrow",
        Key.NumPad5 => "kp_5",
        Key.NumPad6 => "kp_rightarrow",
        Key.NumPad7 => "kp_home",
        Key.NumPad8 => "kp_uparrow",
        Key.NumPad9 => "kp_pgup",
        Key.Multiply => "kp_multiply",
        Key.Add => "kp_plus",
        Key.Subtract => "kp_minus",
        Key.Divide => "kp_slash",
        Key.Decimal => "kp_del",
        Key.Enter => "enter",
        Key.Space => "space",
        Key.Back => "backspace",
        Key.Tab => "tab",
        Key.LeftShift => "shift",
        Key.RightShift => "rshift",
        Key.LeftCtrl => "ctrl",
        Key.RightCtrl => "rctrl",
        Key.LeftAlt => "alt",
        Key.RightAlt => "ralt",
        Key.Insert => "ins",
        Key.Delete => "del",
        Key.Home => "home",
        Key.End => "end",
        Key.PageUp => "pgup",
        Key.PageDown => "pgdn",
        Key.Up => "uparrow",
        Key.Down => "downarrow",
        Key.Left => "leftarrow",
        Key.Right => "rightarrow",
        Key.OemSemicolon => "semicolon",
        Key.OemQuotes => "'",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemTilde => "`",
        Key.OemBackslash or Key.OemPipe => "\\",
        _ => null,
    };
}
