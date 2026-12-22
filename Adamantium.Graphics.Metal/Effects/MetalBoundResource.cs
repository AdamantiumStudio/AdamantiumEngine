using Adamantium.Metal;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>What one element of an effect's parameter is bound to; for a sampler state its sampler too.</summary>
internal readonly record struct MetalBoundResource(object Resource, ResourceID Sampler, bool IsLeftUnbound);
