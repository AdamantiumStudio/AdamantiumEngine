using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What a submit signals once its work is done: a timeline semaphore set to <see cref="Value"/>, or a binary one
/// (value 0).</summary>
internal readonly record struct SemaphoreSignal(Semaphore Semaphore, ulong Value);
