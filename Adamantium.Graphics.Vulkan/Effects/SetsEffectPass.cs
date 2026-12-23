using System;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;
using Adamantium.Vulkan.Core.Interop;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.Vulkan.Effects;

/// <summary>A pass on descriptor sets: its resources pushed on every Apply in the order the pass's data numbered them, a
/// texture array of no length read from the <see cref="DescriptorSetManager"/>'s shared set.</summary>
internal sealed class SetsEffectPass : EffectPass
{
    private const ulong WholeSize = ulong.MaxValue;

    internal SetsEffectPass(VulkanGraphicsDevice device, Logger logger, Effect effect, EffectTechnique technique,
        EffectData.Pass pass, string name)
        : base(device, logger, effect, technique, pass, name)
    {
    }

    private protected override unsafe void ApplyResources()
    {
        var hashing = graphicsDevice.IsHashing;
        var swallowing = graphicsDevice.IsSwallowing;
        var linker = (EffectResourceLinker)Effect.ResourceLinker;
        var manager = (DescriptorSetManager)graphicsDevice.DescriptorManager;
        var setsShaders = (SetsEffectPassShaders)shaders;
        var infoSize = SetsEffectPassShaders.InfoSize;
        var descriptorCount = (int)pass.DescriptorCount;
        byte* infos = stackalloc byte[descriptorCount * infoSize];

        foreach (var bound in resources)
        {
            var resource = bound.Resource;
            if (resource.Descriptor < 0)
            {
                continue;
            }

            var info = infos + resource.Descriptor * infoSize;
            var count = Math.Max(resource.Count, 1);
            switch (resource.Type)
            {
                case EffectParameterType.UniformBuffer:
                {
                    var backing = bound.ConstantBuffer.BackingBuffer;
                    if (hashing)
                    {
                        graphicsDevice.Hash((ulong)resource.Descriptor);
                        graphicsDevice.HashBytes(new ReadOnlySpan<byte>(backing.DataPointer.ToPointer(), (int)backing.Size));
                    }

                    if (swallowing)
                    {
                        break;
                    }

                    var alignment = graphicsDevice.Adapter.AdapterProperties.Limits.MinUniformBufferOffsetAlignment;
                    var (page, offset) = CurrentBufferPool.UploadRange(bound.ConstantBuffer, alignment);
                    *(VkDescriptorBufferInfo*)info = new VkDescriptorBufferInfo
                    {
                        buffer = page.GetBuffer(), offset = offset, range = backing.Size
                    };
                    break;
                }
                case EffectParameterType.Sampler:
                {
                    var samplers = linker.GetSamplers(bound.Parameter.ParameterDescription);
                    for (int element = 0; element < count; element++)
                    {
                        var sampler = element < samplers.Length ? samplers[element]?.Sampler : null;
                        if (sampler == null)
                        {
                            ReportUnbound(bound.Parameter, element < samplers.Length ? samplers[element] : null);
                            sampler = manager.FallbackSampler;
                        }

                        if (hashing)
                        {
                            graphicsDevice.Hash((ulong)sampler.NativePointer);
                        }

                        ((VkDescriptorImageInfo*)(info + element * infoSize))[0] = new VkDescriptorImageInfo
                        {
                            sampler = sampler
                        };
                    }

                    break;
                }
                case EffectParameterType.StorageBuffer:
                {
                    var buffers = linker.GetStorageBuffers(bound.Parameter.ParameterDescription);
                    for (int element = 0; element < count; element++)
                    {
                        var buffer = element < buffers.Length ? buffers[element]?.Resource : null;
                        if (buffer == null || buffer.IsRetired)
                        {
                            ReportUnbound(bound.Parameter, element < buffers.Length ? buffers[element] : null);
                            buffer = manager.FallbackBuffer;
                        }

                        var handle = buffer.GetBuffer();
                        if (hashing)
                        {
                            graphicsDevice.Hash(manager.IdentityOf(buffer));
                        }

                        ((VkDescriptorBufferInfo*)(info + element * infoSize))[0] = new VkDescriptorBufferInfo
                        {
                            buffer = handle, offset = 0, range = WholeSize
                        };
                    }

                    break;
                }
                default:
                {
                    var images = linker.GetSampledImages(bound.Parameter.ParameterDescription);
                    for (int element = 0; element < count; element++)
                    {
                        ITexture texture = element < images.Length ? images[element]?.Resource : null;
                        if (texture is null or GraphicsResource { IsRetired: true } or DisposableObject { IsDisposed: true })
                        {
                            ReportUnbound(bound.Parameter, element < images.Length ? images[element] : null);
                            texture = manager.GetFallbackTexture(resource.Type, resource.IsArrayed);
                        }

                        var view = texture.GetImageView();
                        if (hashing)
                        {
                            graphicsDevice.Hash(manager.IdentityOf(texture));
                        }

                        ((VkDescriptorImageInfo*)(info + element * infoSize))[0] = new VkDescriptorImageInfo
                        {
                            imageView = view, imageLayout = (ImageLayout)texture.Layout
                        };
                    }

                    break;
                }
            }
        }

        var textureArrays = setsShaders.TextureArrays;
        if (hashing)
        {
            for (int i = 0; i < textureArrays.Length; i++)
            {
                graphicsDevice.Hash(textureArrays[i].Array.Generation);
            }
        }

        BindShaders();
        if (swallowing)
        {
            return;
        }

        var commands = graphicsDevice.CurrentCommandBuffer;
        if (descriptorCount > 0)
        {
            commands.PushDescriptorSetWithTemplate(setsShaders.Template, setsShaders.Layout, setsShaders.PushSet,
                (nuint)infos);
        }

        for (int i = 0; i < textureArrays.Length; i++)
        {
            commands.BindDescriptorSets(setsShaders.BindPoint, setsShaders.Layout, textureArrays[i].Set, 1,
                textureArrays[i].Array.Set, 0, ReadOnlySpan<uint>.Empty);
        }
    }
}
