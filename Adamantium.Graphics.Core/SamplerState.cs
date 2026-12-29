using Adamantium.Core;

namespace Adamantium.Graphics.Core;

public class SamplerState : NamedObject
{
    public SamplerDescription Description { get; }

    private SamplerState(string name, SamplerDescription description) : base(name)
    {
        Description = description;
    }

    public static SamplerState New(string name, SamplerDescription description)
    {
        return new SamplerState(name, description);
    }
}
