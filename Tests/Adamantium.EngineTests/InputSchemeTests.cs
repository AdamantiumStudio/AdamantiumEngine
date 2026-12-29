using System.IO;
using System.Linq;
using System.Text;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A control scheme: what a map's actions are on in place of what the code says.</summary>
[TestFixture]
public class InputSchemeTests
{
    private static readonly InputControl Shoulder = InputControl.Gamepad(GamepadButton.LeftShoulder);

    [Test]
    public void Written_ItReadsBackTheSame_APartOnNothingToo()
    {
        var map = Vehicle();
        map["Drive"].Rebind(InputBinding.Vector(InputControl.Key(Keys.W), default, InputControl.Key(Keys.A), default));
        map["Low range"].Rebind(InputBinding.Control(InputControl.Gamepad(GamepadButton.B), 1, Shoulder),
            InputBinding.Control(InputControl.Gamepad(GamepadButton.Paddle3)));
        map["Horn"].Rebind();
        using var stream = new MemoryStream();
        InputScheme.Of(map).Write(stream);
        stream.Position = 0;

        var fresh = Vehicle();
        fresh.Scheme = InputScheme.Read(stream);

        Assert.Multiple(() =>
        {
            Assert.That(fresh["Drive"].Bindings.Single().Controls,
                Is.EqualTo(new[] { InputControl.Key(Keys.W), default, InputControl.Key(Keys.A), default }));
            Assert.That(fresh["Low range"].Bindings.Select(binding => binding.Controls[0]),
                Is.EqualTo(new[] { GamepadButton.B, GamepadButton.Paddle3 }.Select(InputControl.Gamepad)));
            Assert.That(fresh["Low range"].Bindings[0].Modifiers, Is.EqualTo(new[] { Shoulder }));
            Assert.That(fresh["Horn"].Bindings, Is.Empty, "on nothing");
        });
    }

    // What the player rebound stays over any scheme; taken away, the scheme leaves the code's bindings.
    [Test]
    public void Taken_ItIsTheDefaults_AndLeavesTheRebound()
    {
        var map = Vehicle();
        map["Horn"].Rebind(InputBinding.Control(InputControl.Key(Keys.H)));
        map.Scheme = Read(
            """{ "Vehicle.Low range": [ { "control": "Key:K" } ], "Vehicle.Horn": [ { "control": "Key:J" } ] }""");
        var taken = (KeyOf(map["Low range"]), map["Low range"].IsRebound, KeyOf(map["Horn"]));
        map["Horn"].ResetBindings();
        var reset = KeyOf(map["Horn"]);
        map.Scheme = null;

        Assert.Multiple(() =>
        {
            Assert.That(taken, Is.EqualTo((Keys.K, false, Keys.H)));
            Assert.That(reset, Is.EqualTo(Keys.J), "the scheme's");
            Assert.That((KeyOf(map["Low range"]), KeyOf(map["Horn"])), Is.EqualTo((Keys.L, Keys.G)), "the code's");
        });
    }

    [TestCase("not a scheme")]
    [TestCase("""{ "Vehicle.Horn": [ null ] }""")]
    [TestCase("""{ "Vehicle.Horn": [ { "control": "Key:NoSuchKey" } ] }""")]
    public void AFileThatIsNone_IsInvalid(string text) =>
        Assert.That(() => Read(text), Throws.TypeOf<InvalidDataException>());

    [TestCase(0x045E, 0x0B22, GamepadModel.XboxElite)]
    [TestCase(0x045E, 0x0B13, GamepadModel.Xbox)]
    [TestCase(0x054C, 0x0CE6, GamepadModel.DualSense)]
    [TestCase(0x054C, 0x09CC, GamepadModel.DualShock4)]
    [TestCase(0x1234, 0x0B22, GamepadModel.Unknown)]
    public void TheMakersNumbers_TellTheModel(int vendor, int product, GamepadModel model) =>
        Assert.That(GamepadModels.Of(vendor, product), Is.EqualTo(model));

    private static InputActionMap Vehicle()
    {
        var map = new InputActionMap("Vehicle");
        map.Add("Drive", InputActionType.Vector, InputBinding.Vector(InputControl.Key(Keys.W), InputControl.Key(Keys.S),
            InputControl.Key(Keys.A), InputControl.Key(Keys.D)));
        map.Add("Low range", InputActionType.Button, InputBinding.Control(InputControl.Key(Keys.L)));
        map.Add("Horn", InputActionType.Button, InputBinding.Control(InputControl.Key(Keys.G)));
        return map;
    }

    private static InputScheme Read(string text) => InputScheme.Read(new MemoryStream(Encoding.UTF8.GetBytes(text)));

    private static Keys KeyOf(InputAction action) => (Keys)action.Bindings[0].Controls[0].Code;
}
