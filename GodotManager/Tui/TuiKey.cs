namespace GodotManager.Tui;

internal enum KeyCode
{
    Char,
    Up,
    Down,
    Left,
    Right,
    PageUp,
    PageDown,
    Home,
    End,
    Enter,
    Escape,
    Tab,
    BackTab,
    Backspace,
    F1,
    F2,
    F3,
    Quit
}

internal readonly record struct TuiKey(KeyCode Code, char Char = '\0')
{
    public static implicit operator TuiKey(char c) => new(KeyCode.Char, c);
    public static implicit operator TuiKey(KeyCode code) => new(code);

    public bool Is(char c) => Code == KeyCode.Char && Char == c;
    public bool IsUp => Code == KeyCode.Up || Is('k');
    public bool IsDown => Code == KeyCode.Down || Is('j');
}
