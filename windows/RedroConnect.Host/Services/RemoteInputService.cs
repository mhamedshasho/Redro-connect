using System.Runtime.InteropServices;

namespace RedroConnect.Host.Services;

public enum RemoteMouseButton
{
    Left,
    Right,
    Middle
}

public sealed class RemoteInputService
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint MouseMove = 0x0001;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint MouseRightDown = 0x0008;
    private const uint MouseRightUp = 0x0010;
    private const uint MouseMiddleDown = 0x0020;
    private const uint MouseMiddleUp = 0x0040;
    private const uint MouseWheel = 0x0800;
    private const uint MouseAbsolute = 0x8000;
    private const uint MouseVirtualDesk = 0x4000;
    private const uint KeyUp = 0x0002;
    private const uint KeyUnicode = 0x0004;
    private readonly Func<bool> _isControlAuthorized;
    private readonly HashSet<ushort> _pressedKeys = new();
    private readonly object _sync = new();

    public RemoteInputService(Func<bool> isControlAuthorized)
    {
        _isControlAuthorized = isControlAuthorized ?? throw new ArgumentNullException(nameof(isControlAuthorized));
    }

    public bool MovePointer(int x, int y)
    {
        EnsureAuthorized();
        if (x is < 0 or > 65535 || y is < 0 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(x));

        var input = new Input
        {
            Type = InputMouse,
            Data = new InputUnion
            {
                Mouse = new MouseInput
                {
                    Dx = x,
                    Dy = y,
                    Flags = MouseMove | MouseAbsolute | MouseVirtualDesk
                }
            }
        };
        return Send(input);
    }

    public bool SetMouseButton(RemoteMouseButton button, bool pressed)
    {
        EnsureAuthorized();
        var flags = button switch
        {
            RemoteMouseButton.Left => pressed ? MouseLeftDown : MouseLeftUp,
            RemoteMouseButton.Right => pressed ? MouseRightDown : MouseRightUp,
            RemoteMouseButton.Middle => pressed ? MouseMiddleDown : MouseMiddleUp,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };
        return Send(new Input
        {
            Type = InputMouse,
            Data = new InputUnion { Mouse = new MouseInput { Flags = flags } }
        });
    }

    public bool Scroll(int delta)
    {
        EnsureAuthorized();
        if (delta is < -1200 or > 1200)
            throw new ArgumentOutOfRangeException(nameof(delta));
        if (delta == 0)
            return true;
        return Send(new Input
        {
            Type = InputMouse,
            Data = new InputUnion { Mouse = new MouseInput { Flags = MouseWheel, MouseData = unchecked((uint)delta) } }
        });
    }

    public bool SetKey(ushort virtualKey, bool pressed)
    {
        EnsureAuthorized();
        if (virtualKey is < 0x08 or > 0xFE || virtualKey is 0x5B or 0x5C or 0x5D)
            throw new ArgumentOutOfRangeException(nameof(virtualKey));

        lock (_sync)
        {
            if (pressed)
            {
                if (!_pressedKeys.Add(virtualKey))
                    return true;
            }
            else if (!_pressedKeys.Remove(virtualKey))
            {
                return true;
            }

            var input = new Input
            {
                Type = InputKeyboard,
                Data = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        VirtualKey = virtualKey,
                        Flags = pressed ? 0 : KeyUp
                    }
                }
            };
            if (Send(input))
                return true;

            if (pressed)
                _pressedKeys.Remove(virtualKey);
            else
                _pressedKeys.Add(virtualKey);
            return false;
        }
    }

    public bool TypeText(string text)
    {
        EnsureAuthorized();
        if (text is null || text.Length > 512 || text.Any(character => char.IsControl(character) && character != (char)10 && character != (char)13 && character != (char)9))
            throw new ArgumentOutOfRangeException(nameof(text));

        var inputs = new List<Input>(text.Length * 2);
        foreach (var character in text)
        {
            if (character == (char)10 || character == (char)13 || character == (char)9)
            {
                var key = character == (char)9 ? (ushort)0x09 : (ushort)0x0D;
                inputs.Add(new Input { Type = InputKeyboard, Data = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = key } } });
                inputs.Add(new Input { Type = InputKeyboard, Data = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = key, Flags = KeyUp } } });
            }
            else
            {
                inputs.Add(new Input { Type = InputKeyboard, Data = new InputUnion { Keyboard = new KeyboardInput { ScanCode = character, Flags = KeyUnicode } } });
                inputs.Add(new Input { Type = InputKeyboard, Data = new InputUnion { Keyboard = new KeyboardInput { ScanCode = character, Flags = KeyUnicode | KeyUp } } });
            }
        }

        return inputs.Count == 0 || SendMany(inputs.ToArray());
    }

    public void ReleaseAll()
    {
        lock (_sync)
        {
            foreach (var key in _pressedKeys.ToArray())
            {
                Send(new Input
                {
                    Type = InputKeyboard,
                    Data = new InputUnion
                    {
                        Keyboard = new KeyboardInput { VirtualKey = key, Flags = KeyUp }
                    }
                });
            }
            _pressedKeys.Clear();
        }
    }

    private void EnsureAuthorized()
    {
        if (!_isControlAuthorized())
            throw new UnauthorizedAccessException("Remote input requires an active host-approved RemoteControl session.");
    }

    private static bool Send(Input input) => SendInput(1, new[] { input }, Marshal.SizeOf<Input>()) == 1;
    private static bool SendMany(Input[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint numberOfInputs, Input[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }
}
