using System.Xml.Serialization;
using Adamantium.ECS.Components;

namespace Adamantium.EngineTests;

public sealed class NozzleSettings : ComponentSettings
{
    private double _width = 1;

    [XmlAttribute]
    public double Width
    {
        get => _width;
        set => SetProperty(ref _width, value);
    }
}
