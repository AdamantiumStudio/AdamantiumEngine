using Adamantium.ECS.Components;
using Adamantium.MVVM;

namespace Adamantium.EngineTests;

/// <summary>A component with settings no scene can write beside a plain field.</summary>
[InspectorComponent("Test")]
public sealed partial class Barge : Component
{
    [Bindable] private double _mass = 1;

    private CargoSettings _cargo;

    public Barge()
    {
        Cargo = new CargoSettings();
    }

    public CargoSettings Cargo
    {
        get => _cargo;
        set => SetSettings(ref _cargo, value);
    }
}
