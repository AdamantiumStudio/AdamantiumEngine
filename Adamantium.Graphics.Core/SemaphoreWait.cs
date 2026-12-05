using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Core;

/// <summary>What a submit waits for: a timeline semaphore to reach <see cref="Value"/>, or a binary one (value 0) to be
/// signaled, before its work at <see cref="Stage"/>.</summary>
public readonly record struct SemaphoreWait(Semaphore Semaphore, ulong Value, PipelineStageFlagBits2 Stage);
