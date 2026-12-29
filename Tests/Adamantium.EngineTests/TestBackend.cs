using Adamantium.Graphics.Core;

namespace Adamantium.EngineTests;

/// <summary>A back end that runs or not as told, counting the factories it makes.</summary>
internal sealed class TestBackend(string name, bool runsOnThisPlatform) : IGraphicsBackend
{
    public string Name { get; } = name;

    public bool RunsOnThisPlatform { get; } = runsOnThisPlatform;

    public int FactoriesMade { get; private set; }

    public IGraphicsDeviceFactory CreateDeviceFactory()
    {
        FactoriesMade++;
        return new DevicelessFactory();
    }
}
