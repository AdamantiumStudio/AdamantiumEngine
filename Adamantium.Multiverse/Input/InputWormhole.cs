using Adamantium.Core;
using Adamantium.Mathematics;

namespace Adamantium.Multiverse.Input;

/// <summary>
/// Input of one <see cref="UniverseOutput"/>: its keyboard and pointer, fed by the output directly, plus the gamepads -
/// which only the active output reports.
/// </summary>
public class InputWormhole
{
    private readonly HashSet<Keys> downKeys = [];
    private readonly HashSet<Keys> pressedKeys = [];
    private readonly HashSet<Keys> releasedKeys = [];
    private readonly ButtonState[] mouseButtons = new ButtonState[5];
    private readonly int[] clickCounts = new int[5];

    private readonly List<KeyboardInput> keyboardEvents = [];
    private readonly List<MouseInput> pointerEvents = [];

    private readonly UniverseOutput output;
    private readonly GamepadHub gamepads;
    private readonly IUniverse universe;

    private string text = string.Empty;
    private Vector2F absolutePosition;
    private bool isPointerHeld;
    private Vector2F rawMouseDelta;
    private int mouseWheelDelta;
    private Vector2F? wheelPosition;
    private Vector2F gesturePan;
    private float gesturePinch;
    private float gestureRotation;

    public InputWormhole(UniverseOutput output, GamepadHub gamepads) : this(output, gamepads, null)
    {
    }

    public InputWormhole(UniverseOutput output, GamepadHub gamepads, IUniverse universe)
    {
        this.output = output;
        this.gamepads = gamepads;
        this.universe = universe;
    }

    internal void OnKeyboardInput(KeyboardInput e)
    {
        lock (KeyboardInputs)
        {
            KeyboardInputs.Add(e);
        }
        output.Invalidate();
    }

    internal void OnMouseInput(MouseInput e)
    {
        lock (MouseInputs)
        {
            // Of moves in a row only where the last went matters: a fast mouse sends hundreds between two frames.
            if (e.InputType == InputType.Move && MouseInputs.Count > 0 && MouseInputs[^1].InputType == InputType.Move)
            {
                MouseInputs[^1] = e;
            }
            else
            {
                MouseInputs.Add(e);
            }
        }
        output.Invalidate();
    }

    internal void OnGestureInput(GestureInput e)
    {
        lock (GestureInputs)
        {
            GestureInputs.Add(e);
        }
        output.Invalidate();
    }

    // In the keys' queue, so what was typed and what was pressed keep their order.
    internal void OnTextInput(string value) => OnKeyboardInput(new KeyboardInput { InputType = InputType.Text, Text = value });

    internal List<KeyboardInput> KeyboardInputs { get; } = [];

    internal List<MouseInput> MouseInputs { get; } = [];

    internal List<GestureInput> GestureInputs { get; } = [];

    /// <summary>
    /// Whether the output takes the keyboard. Keys are still tracked while it is off, so none sticks when it comes back.
    /// </summary>
    public bool IsKeyboardEnabled { get; set; } = true;

    /// <summary>
    /// Whether keys typed into the output go to the game now: the keyboard is on and the simulation is not paused. A host
    /// that also uses keys for its own interface asks this before keeping one from it.
    /// </summary>
    public bool TakesKeyboard => IsKeyboardEnabled && universe is not { IsSimulationPaused: true };

    /// <summary>
    /// Whether the output takes the pointer: the mouse's buttons, wheel and motion, and gestures of fingers.
    /// </summary>
    public bool IsMouseEnabled { get; set; } = true;

    /// <summary>
    /// Whether the output takes the gamepads. Even when on, only the output receiving the keyboard reports them.
    /// </summary>
    public bool IsGamepadEnabled { get; set; } = true;

    /// <summary>Whether what is shown over the scene - its controls - has the pointer this frame: the buttons, clicks
    /// and motion read as nothing, so the game, the camera and the tools leave them alone. The wheel is taken apart
    /// (<see cref="IsWheelTaken"/>); gestures of fingers are never taken. The events (<see cref="PointerEvents"/>) and
    /// where the pointer is stay as they are. Cleared as the frame's input comes in.</summary>
    public bool IsPointerTaken { get; private set; }

    /// <summary>What is shown over the scene takes the pointer for this frame (<see cref="IsPointerTaken"/>).</summary>
    public void TakePointer() => IsPointerTaken = true;

    /// <summary>Whether what is shown over the scene used this frame's wheel - a list it scrolled: the wheel reads as
    /// nothing, so the camera does not zoom with it. Cleared as the frame's input comes in.</summary>
    public bool IsWheelTaken { get; private set; }

    /// <summary>What is shown over the scene used the wheel this frame (<see cref="IsWheelTaken"/>).</summary>
    public void TakeWheel() => IsWheelTaken = true;

    // Whether the pointer's buttons and motion are read: the mouse is on and nothing over the scene took it.
    private bool ReadsPointer => IsMouseEnabled && !IsPointerTaken;

    // Whether the wheel is read: the mouse is on and nothing over the scene used it.
    private bool ReadsWheel => IsMouseEnabled && !IsWheelTaken;

    /// <summary>Whether <see cref="RelativePosition"/> can answer at all: while the surface is off screen there is no
    /// point in its coordinates to answer with.</summary>
    public bool CanLocatePointer => output.IsVisible;

    public Vector2F RawMouseDelta => ReadsPointer ? rawMouseDelta : Vector2F.Zero;

    /// <summary>
    /// The text typed into the output this frame, in the order it was typed - characters, not keys, so it follows the
    /// keyboard layout and takes what an input method composed. Empty when nothing was typed or the keyboard is off.
    /// </summary>
    public string Text => ReadsKeyboard ? text : string.Empty;

    /// <summary>The keyboard's events this frame, in the order they happened: presses, releases and text typed, each with
    /// the modifiers held and when. Empty while the keyboard is off.</summary>
    public IReadOnlyList<KeyboardInput> KeyboardEvents => IsKeyboardEnabled ? keyboardEvents : [];

    /// <summary>Whether what is shown over the scene - a field of its controls with the focus - has the keyboard this
    /// frame: the keys and the text read as nothing, so the game and the camera leave them alone. The events
    /// (<see cref="KeyboardEvents"/>) stay as they are. Cleared as the frame's input comes in.</summary>
    public bool IsKeyboardTaken { get; private set; }

    /// <summary>What is shown over the scene takes the keyboard for this frame (<see cref="IsKeyboardTaken"/>).</summary>
    public void TakeKeyboard() => IsKeyboardTaken = true;

    // Whether the keys and the text are read: the keyboard is on and nothing over the scene took it.
    private bool ReadsKeyboard => IsKeyboardEnabled && !IsKeyboardTaken;

    public bool IsKeyDown(Keys key)
    {
        return ReadsKeyboard && Holds(downKeys, key);
    }

    public bool IsKeyPressed(Keys key)
    {
        return ReadsKeyboard && Holds(pressedKeys, key);
    }

    public bool IsKeyReleased(Keys key)
    {
        return ReadsKeyboard && Holds(releasedKeys, key);
    }

    public bool IsMouseButtonDown(MouseButton button)
    {
        if (button == MouseButton.None || !ReadsPointer)
        {
            return false;
        }

        return mouseButtons[(int) button].IsDown;
    }

    public bool IsMouseButtonPressed(MouseButton button)
    {
        if (button == MouseButton.None || !ReadsPointer)
        {
            return false;
        }

        return mouseButtons[(int) button].IsPressed;
    }

    public bool IsMouseButtonReleased(MouseButton button)
    {
        if (button == MouseButton.None || !ReadsPointer)
        {
            return false;
        }

        return mouseButtons[(int)button].IsReleased;
    }

    /// <summary>
    /// How many clicks in a row the press of <paramref name="button"/> this frame makes, 2 for a double click; 0 when it
    /// was not pressed this frame.
    /// </summary>
    public int MouseClickCount(MouseButton button)
    {
        if (button == MouseButton.None || !ReadsPointer)
        {
            return 0;
        }

        return clickCounts[(int)button];
    }

    public int MouseWheelDelta => ReadsWheel ? mouseWheelDelta : 0;

    /// <summary>The pointer's events this frame, in the order they happened: presses, releases, moves, wheel turns and
    /// its leaving, each with where it happened. Moves in a row come as the last of them. Empty while the pointer is off.
    /// </summary>
    public IReadOnlyList<MouseInput> PointerEvents => IsMouseEnabled ? pointerEvents : [];

    /// <summary>Where the wheel was last turned this frame, over the surface in its pixels - where the turn happened, not
    /// where the pointer has got to since; null when it was not turned, or the host did not say where.</summary>
    public Vector2F? WheelPosition => ReadsWheel ? wheelPosition : null;

    /// <summary>How far gestures of fingers moved this frame, in the output's units.</summary>
    public Vector2F GesturePan => IsMouseEnabled ? gesturePan : Vector2F.Zero;

    /// <summary>How much gestures of fingers spread this frame, in doublings: 1 twice as far apart, -1 to half.</summary>
    public float GesturePinch => IsMouseEnabled ? gesturePinch : 0;

    /// <summary>How far gestures of fingers turned this frame, in degrees, clockwise on screen.</summary>
    public float GestureRotation => IsMouseEnabled ? gestureRotation : 0;

    public Vector2F AbsolutePosition => absolutePosition;

    public Vector2F RelativePosition => output.PointToSurface(absolutePosition);

    /// <summary>The cursor shown over this output.</summary>
    public OutputCursor Cursor
    {
        get => output.Cursor;
        set => output.Cursor = value;
    }

    /// <summary>Whether the universe holds the pointer (<see cref="HoldPointer"/>): the cursor hidden and pinned, the
    /// motion coming as <see cref="RawMouseDelta"/>.</summary>
    public bool IsPointerHeld => isPointerHeld;

    /// <summary>Holds the pointer for a drag the universe runs - turning a gizmo, say: the cursor is hidden and pinned, and
    /// the motion arrives as <see cref="RawMouseDelta"/>. Released with false, which puts the cursor back.</summary>
    public void HoldPointer(bool hold)
    {
        if (hold == isPointerHeld)
        {
            return;
        }
        isPointerHeld = hold;
        output.HoldPointer(hold, absolutePosition);
    }

    public bool IsGamepadButtonDown(int gamepadIndex, GamepadButton button)
    {
        return ReportsGamepads && gamepads.IsButtonDown(gamepadIndex, button);
    }

    public bool IsGamepadButtonPressed(int gamepadIndex, GamepadButton button)
    {
        return ReportsGamepads && gamepads.IsButtonPressed(gamepadIndex, button);
    }

    public bool IsGamepadButtonReleased(int gamepadIndex, GamepadButton button)
    {
        return ReportsGamepads && gamepads.IsButtonReleased(gamepadIndex, button);
    }

    /// <summary>State of a gamepad - empty unless this output receives the keyboard and takes gamepads.</summary>
    public GamepadState GetGamepadState(int gamepadIndex)
    {
        return ReportsGamepads ? gamepads.GetState(gamepadIndex) : default;
    }

    /// <summary>Whether the gamepads are read here: the output takes them and has the keyboard.</summary>
    internal bool ReportsGamepads => IsGamepadEnabled && output.IsKeyboardFocused;

    public void Update(AppTime time)
    {
        UpdateKeyboard();
        UpdateMouse();
        UpdateGestures();
    }

    private void UpdateGestures()
    {
        gesturePan = Vector2F.Zero;
        gesturePinch = 0;
        gestureRotation = 0;

        lock (GestureInputs)
        {
            foreach (var gesture in GestureInputs)
            {
                gesturePan += gesture.Translation;
                if (gesture.Scale > 0)
                {
                    gesturePinch += MathF.Log2(gesture.Scale);
                }

                gestureRotation += gesture.Rotation;
            }

            GestureInputs.Clear();
        }
    }

    private void UpdateKeyboard()
    {
        IsKeyboardTaken = false;
        pressedKeys.Clear();
        releasedKeys.Clear();
        keyboardEvents.Clear();
        string typed = null;
        List<string> typedMore = null;

        lock (KeyboardInputs)
        {
            foreach (var keyboardInput in KeyboardInputs)
            {
                keyboardEvents.Add(keyboardInput);
                switch (keyboardInput.InputType)
                {
                    case InputType.Text when !string.IsNullOrEmpty(keyboardInput.Text):
                        if (typed == null)
                        {
                            typed = keyboardInput.Text;
                        }
                        else
                        {
                            (typedMore ??= [typed]).Add(keyboardInput.Text);
                        }
                        break;

                    case InputType.Up:
                        if (downKeys.Remove(keyboardInput.Key))
                        {
                            releasedKeys.Add(keyboardInput.Key);
                        }
                        break;

                    case InputType.Down:
                        if (downKeys.Add(keyboardInput.Key))
                        {
                            pressedKeys.Add(keyboardInput.Key);
                        }
                        break;
                }
            }
            KeyboardInputs.Clear();
        }

        text = typedMore != null ? string.Concat(typedMore) : typed ?? string.Empty;

        // The output lost the keyboard: what was held is let go - in the events too, so what reads them sees it go up.
        if (!output.IsKeyboardFocused)
        {
            foreach (var key in downKeys)
            {
                releasedKeys.Add(key);
                keyboardEvents.Add(new KeyboardInput { Key = key, InputType = InputType.Up });
            }

            downKeys.Clear();
        }
    }

    private void UpdateMouse()
    {
        IsPointerTaken = false;
        IsWheelTaken = false;
        absolutePosition = output.PointerScreenPosition;
        mouseWheelDelta = 0;
        wheelPosition = null;
        rawMouseDelta = Vector2F.Zero;

        for (int i = 0; i < mouseButtons.Length; ++i)
        {
            mouseButtons[i].Reset();
            clickCounts[i] = 0;
        }

        pointerEvents.Clear();
        lock (MouseInputs)
        {
            foreach (var mouseInput in MouseInputs)
            {
                if (mouseInput.InputType != InputType.RawDelta)
                {
                    pointerEvents.Add(mouseInput);
                }

                switch (mouseInput.InputType)
                {
                    case InputType.Up when IsTracked(mouseInput.Button):
                        Release(ref mouseButtons[(int)mouseInput.Button]);
                        break;
                    case InputType.Down when IsTracked(mouseInput.Button):
                        Press(ref mouseButtons[(int)mouseInput.Button]);
                        clickCounts[(int)mouseInput.Button] = mouseInput.ClickCount;
                        break;
                    case InputType.Wheel:
                        mouseWheelDelta += mouseInput.WheelDelta;
                        wheelPosition = mouseInput.Position ?? wheelPosition;
                        break;
                    case InputType.RawDelta:
                        rawMouseDelta += mouseInput.Delta;
                        break;
                }
            }
            MouseInputs.Clear();
        }

        if (!output.IsPointerOver && !isPointerHeld)
        {
            for (int i = 0; i < mouseButtons.Length; ++i)
            {
                if (mouseButtons[i].IsDown)
                {
                    Release(ref mouseButtons[i]);
                    pointerEvents.Add(new MouseInput { InputType = InputType.Up, Button = (MouseButton)i });
                }
            }
        }
    }

    private static bool Holds(HashSet<Keys> keys, Keys key)
    {
        return key switch
        {
            Keys.Shift => keys.Contains(Keys.Shift) || keys.Contains(Keys.LeftShift) || keys.Contains(Keys.RightShift),
            Keys.Control => keys.Contains(Keys.Control) || keys.Contains(Keys.LeftControl) ||
                            keys.Contains(Keys.RightControl),
            Keys.Alt => keys.Contains(Keys.Alt) || keys.Contains(Keys.LeftAlt) || keys.Contains(Keys.RightAlt),
            _ => keys.Contains(key)
        };
    }

    private bool IsTracked(MouseButton button)
    {
        return button >= 0 && (int)button < mouseButtons.Length;
    }

    private static void Press(ref ButtonState state)
    {
        if (!state.IsDown)
        {
            state.IsPressed = true;
        }
        state.IsDown = true;
        state.IsReleased = false;
    }

    private static void Release(ref ButtonState state)
    {
        state.IsDown = false;
        state.IsReleased = true;
    }
}
