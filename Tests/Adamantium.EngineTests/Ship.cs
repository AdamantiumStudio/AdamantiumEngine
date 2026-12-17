using Adamantium.ECS.Components;
using Adamantium.MVVM;

namespace Adamantium.EngineTests;

/// <summary>A component with settings of their own objects beside its plain fields.</summary>
[InspectorComponent("Test")]
public sealed partial class Ship : Component
{
    [Bindable] private double _mass = 1;

    private EngineSettings _engine;

    public Ship()
    {
        Engine = new EngineSettings();
    }

    public EngineSettings Engine
    {
        get => _engine;
        set => SetSettings(ref _engine, value);
    }
}
