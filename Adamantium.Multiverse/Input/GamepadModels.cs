namespace Adamantium.Multiverse.Input;

/// <summary>Tells a gamepad's model by the numbers its maker gives it.</summary>
public static class GamepadModels
{
    private const int Microsoft = 0x045E;
    private const int Sony = 0x054C;

    /// <summary>The model of the device with these USB or Bluetooth numbers.</summary>
    public static GamepadModel Of(int vendor, int product) => (vendor, product) switch
    {
        // The Elite; the Elite Series 2 by cable, by Bluetooth and by Bluetooth Low Energy.
        (Microsoft, 0x02E3 or 0x0B00 or 0x0B05 or 0x0B22) => GamepadModel.XboxElite,
        (Microsoft, _) => GamepadModel.Xbox,
        (Sony, 0x05C4 or 0x09CC or 0x0BA0) => GamepadModel.DualShock4,
        (Sony, 0x0CE6 or 0x0DF2) => GamepadModel.DualSense,
        _ => GamepadModel.Unknown,
    };
}
