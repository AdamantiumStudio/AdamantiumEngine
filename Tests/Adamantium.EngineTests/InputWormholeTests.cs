using System.Linq;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

[TestFixture]
public class InputWormholeTests
{
    [Test]
    public void AClickWithinOneFrame_IsPressedAndReleased()
    {
        var output = new TestOutput();

        output.Button(MouseButton.Left, InputType.Down);
        output.Button(MouseButton.Left, InputType.Up);
        output.Frame();

        Assert.That(output.Input.IsMouseButtonPressed(MouseButton.Left), Is.True);
        Assert.That(output.Input.IsMouseButtonReleased(MouseButton.Left), Is.True);
        Assert.That(output.Input.IsMouseButtonDown(MouseButton.Left), Is.False);
    }

    // Where the wheel was turned, not where the pointer has got to by the frame: a gesture made inside the application
    // never moves the system cursor, and a hand may have moved on.
    [Test]
    public void AWheelTurn_KeepsWhereItWasTurned_ForItsFrame()
    {
        var output = new TestOutput { Pointer = new Vector2F(700, 500) };

        output.Wheel(120, new Vector2F(100, 50));
        output.Wheel(120, new Vector2F(110, 60));
        output.Frame();

        Assert.Multiple(() =>
        {
            Assert.That(output.Input.WheelPosition, Is.EqualTo(new Vector2F(110, 60)), "the last turn's place");
            Assert.That(output.Input.RelativePosition, Is.EqualTo(new Vector2F(700, 500)), "the pointer, where it is now");
        });

        output.Frame();
        Assert.That(output.Input.WheelPosition, Is.Null, "no turn this frame");
    }

    [Test]
    public void AWheelTurnThatSaysNoPlace_LeavesThePointerToGoBy()
    {
        var output = new TestOutput();

        output.Wheel(120);
        output.Frame();

        Assert.That(output.Input.WheelPosition, Is.Null);
    }

    [Test]
    public void GesturesOfAFrame_AddUp_AndAreGoneTheNextFrame()
    {
        var output = new TestOutput();

        output.Gesture(new Vector2F(5, 1), 2, 10);
        output.Gesture(new Vector2F(3, 2), 0.5f, -4);
        output.Gesture(new Vector2F(0, 0), 4, 0);
        output.Frame();

        Assert.Multiple(() =>
        {
            Assert.That(output.Input.GesturePan, Is.EqualTo(new Vector2F(8, 3)));
            Assert.That(output.Input.GesturePinch, Is.EqualTo(2f), "x2, x0.5, x4: two doublings");
            Assert.That(output.Input.GestureRotation, Is.EqualTo(6f));
        });

        output.Frame();
        Assert.That((output.Input.GesturePan, output.Input.GesturePinch, output.Input.GestureRotation),
            Is.EqualTo((Vector2F.Zero, 0f, 0f)));
    }

    [Test]
    public void Gestures_AreNotTaken_WhileThePointerIsOff()
    {
        var output = new TestOutput();
        output.Input.IsMouseEnabled = false;

        output.Gesture(new Vector2F(5, 1), 2, 10);
        output.Frame();

        Assert.That((output.Input.GesturePan, output.Input.GesturePinch, output.Input.GestureRotation),
            Is.EqualTo((Vector2F.Zero, 0f, 0f)));
    }

    [TestCase(false, true, ExpectedResult = true)]
    [TestCase(true, true, ExpectedResult = false)]
    [TestCase(false, false, ExpectedResult = false)]
    [TestCase(true, false, ExpectedResult = false)]
    [TestCase(null, true, ExpectedResult = true)]
    public bool TheKeyboard_IsTakenWhileOnAndTheSimulationRuns(bool? paused, bool keyboardEnabled)
    {
        var universe = paused == null ? null : new TestUniverse { IsSimulationPaused = paused.Value };
        var input = new InputWormhole(new TestOutput(), new GamepadHub(new NoGamepadBackend(), null), universe)
        {
            IsKeyboardEnabled = keyboardEnabled
        };

        return input.TakesKeyboard;
    }

    [Test]
    public void AKeyTappedWithinOneFrame_IsPressedAndReleased()
    {
        var output = new TestOutput();

        output.Key(Keys.W, InputType.Down);
        output.Key(Keys.W, InputType.Up);
        output.Frame();

        Assert.That(output.Input.IsKeyPressed(Keys.W), Is.True);
        Assert.That(output.Input.IsKeyReleased(Keys.W), Is.True);
        Assert.That(output.Input.IsKeyDown(Keys.W), Is.False);
    }

    [Test]
    public void AKeyHeld_WhenTheOutputLosesTheKeyboard_IsReleasedOnce()
    {
        var output = new TestOutput();
        output.Key(Keys.W, InputType.Down);
        output.Frame();

        output.KeyboardFocused = false;
        output.Frame();

        Assert.That(output.Input.IsKeyDown(Keys.W), Is.False);
        Assert.That(output.Input.IsKeyReleased(Keys.W), Is.True);

        output.Frame();

        Assert.That(output.Input.IsKeyReleased(Keys.W), Is.False);
    }

    [Test]
    public void AButtonHeld_WhenThePointerLeavesTheOutput_IsReleased()
    {
        var output = new TestOutput();
        output.Button(MouseButton.Left, InputType.Down);
        output.Frame();

        output.PointerOver = false;
        output.Frame();

        Assert.That(output.Input.IsMouseButtonDown(MouseButton.Left), Is.False);
        Assert.That(output.Input.IsMouseButtonReleased(MouseButton.Left), Is.True);
    }

    [Test]
    public void AButtonHeld_WhileTheOutputHoldsThePointer_StaysDownWherever()
    {
        var output = new TestOutput();
        output.Button(MouseButton.Left, InputType.Down);
        output.Frame();
        output.Input.HoldPointer(true);

        output.PointerOver = false;
        output.Frame();

        Assert.That(output.Input.IsMouseButtonDown(MouseButton.Left), Is.True);
    }

    [Test]
    public void APressWithoutAButton_IsIgnored()
    {
        var output = new TestOutput();

        output.Button(MouseButton.None, InputType.Down);

        Assert.DoesNotThrow(() => output.Frame());
    }

    [Test]
    public void AKeyReleasedWhileTheKeyboardIsOff_IsNotDownWhenItComesBack()
    {
        var output = new TestOutput();
        output.Key(Keys.W, InputType.Down);
        output.Frame();

        output.Input.IsKeyboardEnabled = false;
        output.Key(Keys.W, InputType.Up);
        output.Frame();
        output.Input.IsKeyboardEnabled = true;

        Assert.That(output.Input.IsKeyDown(Keys.W), Is.False);
    }

    [Test]
    public void EitherShift_IsShift()
    {
        var output = new TestOutput();

        output.Key(Keys.RightShift, InputType.Down);
        output.Frame();

        Assert.That(output.Input.IsKeyDown(Keys.Shift), Is.True);
        Assert.That(output.Input.IsKeyPressed(Keys.Shift), Is.True);
        Assert.That(output.Input.IsKeyDown(Keys.Control), Is.False);

        output.Key(Keys.RightShift, InputType.Up);
        output.Frame();

        Assert.That(output.Input.IsKeyDown(Keys.Shift), Is.False);
        Assert.That(output.Input.IsKeyReleased(Keys.Shift), Is.True);
    }

    [Test]
    public void KeyValues_AreUsbHidUsages()
    {
        Assert.That((uint)Keys.A, Is.EqualTo(0x0007_0004u));
        Assert.That((uint)Keys.W, Is.EqualTo(0x0007_001Au));
        Assert.That((uint)Keys.Enter, Is.EqualTo(0x0007_0028u));
        Assert.That((uint)Keys.NumPadEnter, Is.EqualTo(0x0007_0058u));
        Assert.That((uint)Keys.LeftShift, Is.EqualTo(0x0007_00E1u));
        Assert.That((uint)Keys.VolumeUp, Is.EqualTo(0x000C_00E9u));
    }

    [Test]
    public void TypedText_ArrivesInOrderForOneFrame()
    {
        var output = new TestOutput();

        output.Type("П");
        output.Type("ри");
        output.Frame();
        Assert.That(output.Input.Text, Is.EqualTo("При"));

        output.Frame();
        Assert.That(output.Input.Text, Is.Empty);
    }

    [Test]
    public void TypedText_IsEmpty_WhileTheKeyboardIsOff()
    {
        var output = new TestOutput();
        output.Input.IsKeyboardEnabled = false;

        output.Type("w");
        output.Frame();

        Assert.That(output.Input.Text, Is.Empty);
    }

    [Test]
    public void Gamepads_ReachOnlyTheOutputThatHasTheKeyboard()
    {
        var backend = new FakeGamepadBackend();
        backend.Connected.Add(new FakeGamepad { State = { Buttons = GamepadButton.A } });
        var output = new TestOutput(backend);

        output.Frame();
        Assert.That(output.Input.IsGamepadButtonDown(0, GamepadButton.A), Is.True);

        output.KeyboardFocused = false;
        output.Frame();
        Assert.That(output.Input.IsGamepadButtonDown(0, GamepadButton.A), Is.False);
    }

    // A UI shown in the universe reads them in order, each where it happened: a press, a drag and a release over a
    // control are a drag, not a click where the pointer is by the frame.
    [Test]
    public void ThePointersEvents_ComeInOrder_EachWhereItHappened()
    {
        var output = new TestOutput { Pointer = new Vector2F(700, 500) };
        MouseInput[] sent =
        [
            new() { InputType = InputType.Move, Position = new Vector2F(10, 10), Timestamp = 1 },
            new()
            {
                InputType = InputType.Down, Button = MouseButton.Left, Position = new Vector2F(10, 10),
                Modifiers = ModifierKeys.Shift, Timestamp = 2
            },
            new() { InputType = InputType.Move, Position = new Vector2F(30, 10), Timestamp = 3 },
            new() { InputType = InputType.Up, Button = MouseButton.Left, Position = new Vector2F(30, 10), Timestamp = 4 },
            new() { InputType = InputType.Leave, Timestamp = 5 }
        ];

        foreach (var input in sent)
        {
            output.Point(input);
        }

        output.Frame();

        Assert.That(output.Input.PointerEvents, Is.EqualTo(sent));
    }

    [Test]
    public void ThePointersEvents_LastOnlyTheirFrame()
    {
        var output = new TestOutput();
        output.Point(new MouseInput { InputType = InputType.Move, Position = new Vector2F(1, 2) });
        output.Frame();

        output.Frame();

        Assert.That(output.Input.PointerEvents, Is.Empty);
    }

    // A fast mouse sends hundreds of moves between two frames: of those in a row only where the last went is kept.
    [Test]
    public void MovesInARow_ComeAsTheLast()
    {
        var output = new TestOutput();
        output.Point(new MouseInput { InputType = InputType.Move, Position = new Vector2F(1, 1), Timestamp = 1 });
        output.Point(new MouseInput { InputType = InputType.Move, Position = new Vector2F(2, 2), Timestamp = 2 });
        output.Point(new MouseInput { InputType = InputType.Down, Button = MouseButton.Left, Timestamp = 3 });
        output.Point(new MouseInput { InputType = InputType.Move, Position = new Vector2F(3, 3), Timestamp = 4 });
        output.Point(new MouseInput { InputType = InputType.Move, Position = new Vector2F(4, 4), Timestamp = 5 });
        output.Frame();

        Assert.That(output.Input.PointerEvents.Select(input => input.Timestamp), Is.EqualTo(new uint[] { 2, 3, 5 }));
    }

    // Mouse-look's relative motion has no place: it is RawMouseDelta, not an event of the pointer.
    [Test]
    public void ThePointersEvents_LeaveOutRelativeMotion()
    {
        var output = new TestOutput();
        output.Move(5, 5);
        output.Frame();

        Assert.Multiple(() =>
        {
            Assert.That(output.Input.PointerEvents, Is.Empty);
            Assert.That(output.Input.RawMouseDelta, Is.EqualTo(new Vector2F(5, 5)));
        });
    }

    // A button let go because the pointer is gone is let go in the events too: a UI reading them would hold it for ever.
    [Test]
    public void AButtonLetGoAsThePointerIsGone_IsReleasedInTheEvents()
    {
        var output = new TestOutput();
        output.Point(new MouseInput { InputType = InputType.Down, Button = MouseButton.Right, Position = new Vector2F(1, 2) });
        output.PointerOver = false;
        output.Frame();

        Assert.That(output.Input.PointerEvents.Select(input => (input.InputType, input.Button)),
            Is.EqualTo(new[] { (InputType.Down, MouseButton.Right), (InputType.Up, MouseButton.Right) }));
    }

    [Test]
    public void ThePointersEvents_AreEmpty_WhileThePointerIsOff()
    {
        var output = new TestOutput();
        output.Input.IsMouseEnabled = false;
        output.Point(new MouseInput { InputType = InputType.Move, Position = new Vector2F(1, 2) });
        output.Frame();

        Assert.That(output.Input.PointerEvents, Is.Empty);
    }

    // What is shown over the scene has the pointer: the game reads no press nor motion, while the events and where the
    // pointer is stay for what took it. The wheel and the fingers' gestures are not the pointer's to take: a zoom goes on.
    [Test]
    public void APointerTaken_ReadsAsNothing_ButKeepsItsEvents_ForItsFrame()
    {
        var output = new TestOutput { Pointer = new Vector2F(5, 6) };
        output.Point(new MouseInput { InputType = InputType.Down, Button = MouseButton.Left, ClickCount = 1, Position = new Vector2F(5, 6) });
        output.Wheel(120, new Vector2F(5, 6));
        output.Move(3, 4);
        output.Gesture(new Vector2F(1, 1), 2, 10);
        output.Frame();

        output.Input.TakePointer();

        Assert.Multiple(() =>
        {
            Assert.That(output.Input.IsPointerTaken, Is.True);
            Assert.That(output.Input.IsMouseButtonPressed(MouseButton.Left), Is.False);
            Assert.That(output.Input.IsMouseButtonDown(MouseButton.Left), Is.False);
            Assert.That(output.Input.MouseClickCount(MouseButton.Left), Is.Zero);
            Assert.That(output.Input.RawMouseDelta, Is.EqualTo(Vector2F.Zero));
            Assert.That(output.Input.MouseWheelDelta, Is.EqualTo(120), "the wheel is taken apart");
            Assert.That(output.Input.GesturePan, Is.EqualTo(new Vector2F(1, 1)), "gestures are never taken");
            Assert.That(output.Input.PointerEvents.Select(input => input.InputType),
                Is.EqualTo(new[] { InputType.Down, InputType.Wheel }), "the events stay for what took it");
            Assert.That(output.Input.AbsolutePosition, Is.EqualTo(new Vector2F(5, 6)));
        });

        output.Frame();
        Assert.Multiple(() =>
        {
            Assert.That(output.Input.IsPointerTaken, Is.False, "the next frame begins with it free");
            Assert.That(output.Input.IsMouseButtonDown(MouseButton.Left), Is.True, "the button still held");
        });
    }

    // A list over the scene scrolled with the wheel: the wheel reads as nothing for its frame, the rest as it is.
    [Test]
    public void AWheelTaken_ReadsAsNothing_ForItsFrame_AndTheRestStays()
    {
        var output = new TestOutput { Pointer = new Vector2F(5, 6) };
        output.Point(new MouseInput { InputType = InputType.Down, Button = MouseButton.Left, ClickCount = 1, Position = new Vector2F(5, 6) });
        output.Wheel(120, new Vector2F(5, 6));
        output.Frame();

        output.Input.TakeWheel();
        var takenDelta = output.Input.MouseWheelDelta;
        var takenPosition = output.Input.WheelPosition;
        var pressed = output.Input.IsMouseButtonPressed(MouseButton.Left);
        output.Wheel(120, new Vector2F(5, 6));
        output.Frame();

        Assert.Multiple(() =>
        {
            Assert.That(takenDelta, Is.Zero);
            Assert.That(takenPosition, Is.Null);
            Assert.That(pressed, Is.True, "the press is not the wheel's");
            Assert.That(output.Input.MouseWheelDelta, Is.EqualTo(120), "the next frame begins with it free");
        });
    }

    // Typed "a", then Backspace, in one frame: a field reading the events has them in that order.
    [Test]
    public void KeysAndText_ComeInOrder_ForOneFrame()
    {
        var output = new TestOutput();
        output.Key(Keys.A, InputType.Down);
        output.Type("a");
        output.Key(Keys.A, InputType.Up);
        output.Key(Keys.Back, InputType.Down);
        output.Frame();

        var events = output.Input.KeyboardEvents.ToArray();
        output.Frame();

        Assert.Multiple(() =>
        {
            Assert.That(events.Select(input => input.InputType),
                Is.EqualTo(new[] { InputType.Down, InputType.Text, InputType.Up, InputType.Down }));
            Assert.That(events[1].Text, Is.EqualTo("a"));
            Assert.That(events[3].Key, Is.EqualTo(Keys.Back));
            Assert.That(output.Input.KeyboardEvents, Is.Empty, "the next frame has its own");
        });
    }

    // An input method composes "ni", then commits "你": the composition comes among the events in order, for a field
    // to show, while the game's text is only what was committed.
    [Test]
    public void AComposition_ComesInOrderWithTheText_AndIsNoTextItself()
    {
        var output = new TestOutput();
        output.Compose(InputType.CompositionStarted, "", 0);
        output.Compose(InputType.CompositionChanged, "ni", 2);
        output.Compose(InputType.CompositionEnded, "", 0);
        output.Type("你");
        output.Frame();

        var events = output.Input.KeyboardEvents.ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(events.Select(input => input.InputType), Is.EqualTo(new[]
            {
                InputType.CompositionStarted, InputType.CompositionChanged, InputType.CompositionEnded, InputType.Text
            }));
            Assert.That(events[1].Text, Is.EqualTo("ni"));
            Assert.That(events[1].CursorPosition, Is.EqualTo(2));
            Assert.That(output.Input.Text, Is.EqualTo("你"));
        });
    }

    // A field over the scene has the focus: the game reads no key nor text, while the events stay for the field.
    [Test]
    public void AKeyboardTaken_ReadsAsNothing_ButKeepsItsEvents_ForItsFrame()
    {
        var output = new TestOutput();
        output.Key(Keys.W, InputType.Down);
        output.Type("w");
        output.Frame();

        output.Input.TakeKeyboard();
        var down = output.Input.IsKeyDown(Keys.W);
        var pressed = output.Input.IsKeyPressed(Keys.W);
        var text = output.Input.Text;
        var events = output.Input.KeyboardEvents.Count;
        output.Frame();

        Assert.Multiple(() =>
        {
            Assert.That(down || pressed, Is.False);
            Assert.That(text, Is.Empty);
            Assert.That(events, Is.EqualTo(2), "the events stay for what took it");
            Assert.That(output.Input.IsKeyboardTaken, Is.False, "the next frame begins with it free");
            Assert.That(output.Input.IsKeyDown(Keys.W), Is.True, "the key still held");
        });
    }

    [Test]
    public void AKeyLetGoAsTheOutputLosesTheKeyboard_IsReleasedInTheEvents()
    {
        var output = new TestOutput();
        output.Key(Keys.W, InputType.Down);
        output.KeyboardFocused = false;
        output.Frame();

        Assert.That(output.Input.KeyboardEvents.Select(input => (input.InputType, input.Key)),
            Is.EqualTo(new[] { (InputType.Down, Keys.W), (InputType.Up, Keys.W) }));
    }

    [Test]
    public void InputsWithTheSameFields_AreEqual()
    {
        var key = new KeyboardInput { Key = Keys.W, InputType = InputType.Down };
        var click = new MouseInput { Button = MouseButton.Left, InputType = InputType.Down, ClickCount = 2 };

        Assert.That(key.Equals((object)new KeyboardInput { Key = Keys.W, InputType = InputType.Down }), Is.True);
        Assert.That(click.Equals((object)new MouseInput { Button = MouseButton.Left, InputType = InputType.Down, ClickCount = 2 }), Is.True);
        Assert.That(click.Equals((object)new MouseInput { Button = MouseButton.Left, InputType = InputType.Down, ClickCount = 1 }), Is.False);
    }
}
