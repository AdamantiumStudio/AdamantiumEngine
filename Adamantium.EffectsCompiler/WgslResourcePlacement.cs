using System.Collections.Generic;
using System.Linq;

namespace Adamantium.EffectsCompiler;

/// <summary>Numbers the resources of WGSL, told by the SPIR-V of the same source: a texture with a sampler of its own is
/// two resources there, so it takes the binding after it too and what follows it in the group moves on by one.</summary>
internal static class WgslResourcePlacement
{
    /// <summary>Splits such textures in every shader of the effect, and moves the bindings on.</summary>
    public static void Place(EffectData data)
    {
        var pairs = data.Shaders.SelectMany(shader => shader.WgslResources).Where(IsPair)
            .Select(resource => (resource.Group, resource.Binding)).Distinct().ToList();
        foreach (var shader in data.Shaders)
        {
            shader.WgslResources = shader.WgslResources.SelectMany(resource => Place(resource, pairs)).ToList();
        }
    }

    private static bool IsPair(EffectData.WgslResource resource) =>
        resource.Type == EffectParameterType.TextureWithSampler;

    private static IEnumerable<EffectData.WgslResource> Place(EffectData.WgslResource resource,
        List<(uint Group, uint Binding)> pairs)
    {
        var isPair = IsPair(resource);
        resource.Binding += (uint)pairs.Count(pair => pair.Group == resource.Group && pair.Binding < resource.Binding);
        if (!isPair)
        {
            yield return resource;
            yield break;
        }

        resource.Type = EffectParameterType.SampledImage2D;
        yield return resource;
        yield return new EffectData.WgslResource
        {
            Name = resource.Name, Type = EffectParameterType.Sampler, Group = resource.Group,
            Binding = resource.Binding + 1
        };
    }
}
