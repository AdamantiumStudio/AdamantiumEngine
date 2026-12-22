using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>What one element of an effect's parameter is bound to; for a sampler state its sampler too.</summary>
internal readonly record struct WebGpuBoundResource(object Resource, GpuSampler Sampler, bool IsLeftUnbound);
