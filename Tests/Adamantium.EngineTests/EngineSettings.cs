using System.Xml.Serialization;
using Adamantium.ECS.Components;

namespace Adamantium.EngineTests;

/// <summary>Settings <see cref="Ship"/> has: a value, a part of their own and a list.</summary>
public sealed class EngineSettings : ComponentSettings
{
    private double _thrust = 1;
    private NozzleSettings _nozzle;

    public EngineSettings()
    {
        Nozzle = new NozzleSettings();
        Tanks = MakeList<NozzleSettings>();
    }

    [XmlAttribute]
    public double Thrust
    {
        get => _thrust;
        set => SetProperty(ref _thrust, value);
    }

    public NozzleSettings Nozzle
    {
        get => _nozzle;
        set => SetSettings(ref _nozzle, value);
    }

    [XmlElement("Tank")]
    public ComponentSettingsList<NozzleSettings> Tanks { get; }
}
