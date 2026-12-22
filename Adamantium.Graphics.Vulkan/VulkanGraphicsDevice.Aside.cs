using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Effects;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

internal partial class VulkanGraphicsDevice
{
    // An aside compute's own constants, each pool kept until the work it went with is done.
    private const ulong AsideConstantsPage = 128 * 1024;

    private readonly List<(CommandBuffer Buffer, ulong Done)> _asideBuffers = new();
    private readonly List<(DynamicBufferPool Pool, ulong Done)> _asideConstantPools = new();
    private Semaphore _asideTimeline;
    private ulong _asideSubmitted;
    // While an aside compute records: the command buffer and the constants its effects and dispatches go to.
    private CommandBuffer _asideCommands;
    private DynamicBufferPool _asideConstants;

    /// <summary>Records work on the graphics card that belongs to no frame - effects applied, dispatches, barriers - into
    /// a command buffer of its own and submits it at once, any time on the thread that records for this device: a
    /// world's generation, worked out whether any output draws or not. Gives the value the device's aside timeline
    /// reaches once the work is done (<see cref="IsAsideDone"/>). Nothing drawn: no frame, no targets.</summary>
    public ulong SubmitCompute(Action record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (_asideCommands != null)
            throw new InvalidOperationException("An aside compute is already being recorded.");

        var constants = TakeAsideConstants();
        Result result;
        try
        {
            result = SubmitAside(buffer =>
            {
                _asideCommands = buffer;
                _asideConstants = constants;
                try
                {
                    // A command buffer of its own binds the descriptors, and knows nothing bound before.
                    ForgetCommandState();
                    DescriptorManager.BindTo(this);
                    record();
                }
                finally
                {
                    _asideCommands = null;
                    _asideConstants = null;
                    // The frame's command buffer binds again what it needs: the state known was the aside one's.
                    ForgetCommandState();
                }
            }, null, 0, 0, null);
        }
        catch
        {
            // A recording that threw submitted nothing: its constants are free again.
            _asideConstantPools.Add((constants, 0));
            throw;
        }

        if (result != Result.Success)
        {
            _asideConstantPools.Add((constants, 0));
            var message = $"The aside compute could not be submitted: {result}";
            throw result == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new InvalidOperationException(message);
        }

        _asideConstantPools.Add((constants, _asideSubmitted));
        return _asideSubmitted;
    }

    /// <summary>Whether the card is done with the aside work that gave <paramref name="value"/>: finished it, or is lost and never will.</summary>
    public bool IsAsideDone(ulong value)
    {
        if (_asideTimeline == null)
            return true;

        MainDevice.Observe(LogicalDevice.GetSemaphoreCounterValue(_asideTimeline, out var done));
        return MainDevice.IsLost || done >= value;
    }

    // A constants pool whose work is done, emptied, or a new one.
    private DynamicBufferPool TakeAsideConstants()
    {
        if (_asideTimeline != null)
        {
            LogicalDevice.GetSemaphoreCounterValue(_asideTimeline, out var done);
            for (var i = 0; i < _asideConstantPools.Count; i++)
            {
                if (_asideConstantPools[i].Done <= done)
                {
                    var free = _asideConstantPools[i].Pool;
                    _asideConstantPools.RemoveAt(i);
                    free.Reset();
                    return free;
                }
            }
        }

        return new DynamicBufferPool(this, AsideConstantsPage);
    }

    public Result SubmitAside(Action<CommandBuffer> record, Semaphore wait, PipelineStageFlagBits2 waitStage, ulong waitValue,
        IReadOnlyList<SemaphoreSignal> signals) =>
        SubmitAside(record, wait == null ? [] : [new SemaphoreWait(wait, waitValue, waitStage)], signals);

    public Result SubmitAside(Action<CommandBuffer> record, IReadOnlyList<SemaphoreWait> waits,
        IReadOnlyList<SemaphoreSignal> signals)
    {
        RefuseWhileIssuingAside(nameof(SubmitAside));

        var buffer = TakeAsideBuffer();
        buffer.ResetCommandBuffer(0);
        buffer.BeginCommandBuffer(new CommandBufferBeginInfo { Flags = CommandBufferUsageFlagBits.OneTimeSubmitBit });
        try
        {
            record(buffer);
        }
        catch
        {
            // Never submitted: free for the next, which resets it however far it was recorded.
            _asideBuffers.Add((buffer, 0));
            throw;
        }

        buffer.EndCommandBuffer();

        _asideSubmitted++;
        var waitInfos = new SemaphoreSubmitInfo[waits?.Count ?? 0];
        for (var i = 0; i < waitInfos.Length; i++)
        {
            var wait = waits[i];
            waitInfos[i] = new SemaphoreSubmitInfo
            {
                Semaphore = wait.Semaphore, Value = wait.Value, StageMask = (ulong)wait.Stage
            };
        }

        var signalInfos = new SemaphoreSubmitInfo[1 + (signals?.Count ?? 0)];
        signalInfos[0] = new SemaphoreSubmitInfo
        {
            Semaphore = _asideTimeline, Value = _asideSubmitted, StageMask = (ulong)PipelineStageFlagBits2.AllCommandsBit
        };
        for (var i = 1; i < signalInfos.Length; i++)
        {
            var signal = signals[i - 1];
            signalInfos[i] = new SemaphoreSubmitInfo
            {
                Semaphore = signal.Semaphore, Value = signal.Value, StageMask = (ulong)PipelineStageFlagBits2.AllCommandsBit
            };
        }

        var submit = new SubmitInfo2
        {
            WaitSemaphoreInfoCount = (uint)waitInfos.Length,
            PWaitSemaphoreInfos = waitInfos,
            CommandBufferInfoCount = 1,
            PCommandBufferInfos = new[] { new CommandBufferSubmitInfo { CommandBuffer = buffer } },
            SignalSemaphoreInfoCount = (uint)signalInfos.Length,
            PSignalSemaphoreInfos = signalInfos
        };

        Result result;
        lock (GraphicsQueueLock)
        {
            result = GraphicsQueue.QueueSubmit2(1, submit, null);
        }

        MainDevice.Observe(result);
        if (result != Result.Success)
        {
            _asideSubmitted--;
            _asideBuffers.Add((buffer, 0));
            return result;
        }

        _asideBuffers.Add((buffer, _asideSubmitted));
        return result;
    }

    private CommandBuffer TakeAsideBuffer()
    {
        if (_asideTimeline == null)
        {
            _asideTimeline = CreateTimelineSemaphore();
        }

        LogicalDevice.GetSemaphoreCounterValue(_asideTimeline, out var done);
        for (var i = 0; i < _asideBuffers.Count; i++)
        {
            if (_asideBuffers[i].Done <= done)
            {
                var free = _asideBuffers[i].Buffer;
                _asideBuffers.RemoveAt(i);
                return free;
            }
        }

        var allocation = new CommandBufferAllocateInfo
        {
            CommandPool = GraphicsCommandPool, Level = CommandBufferLevel.Primary, CommandBufferCount = 1
        };
        return LogicalDevice.AllocateCommandBuffers(allocation)[0];
    }

    private void FreeAsideBuffers()
    {
        if (_asideTimeline != null)
        {
            var wait = new SemaphoreWaitInfo
            {
                SemaphoreCount = 1,
                PSemaphores = new[] { _asideTimeline },
                PValues = new[] { _asideSubmitted }
            };
            MainDevice.Observe(LogicalDevice.WaitSemaphores(wait, ulong.MaxValue));
        }

        foreach (var (buffer, _) in _asideBuffers)
        {
            LogicalDevice.FreeCommandBuffers(GraphicsCommandPool, 1, buffer);
        }

        _asideBuffers.Clear();
        foreach (var (pool, _) in _asideConstantPools)
        {
            pool.Dispose();
        }

        _asideConstantPools.Clear();
        if (_asideTimeline != null)
        {
            LogicalDevice.DestroySemaphore(_asideTimeline);
            _asideTimeline = null;
        }
    }
}
