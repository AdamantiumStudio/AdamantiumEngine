using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    public bool SupportsRecordedCommands => false;

    public IRecordedCommands BeginRecording(IRecordedCommands into) => throw NoRecordings();

    public ulong EndRecording() => throw NoRecordings();

    public void ExecuteRecorded(IRecordedCommands commands) => throw NoRecordings();

    public void BeginFingerprint() => throw NoRecordings();

    public ulong EndFingerprint() => throw NoRecordings();

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) =>
        throw new NotSupportedException("WebGPU has no mesh shaders.");

    public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) => throw NoCompute();

    public ulong SubmitCompute(Action record) => throw NoCompute();

    public bool IsAsideDone(ulong value) => true;

    public void CopyIntoTexture(IBuffer source, ITexture target) => throw NoCompute();

    public void CopyIntoBuffer(ITexture source, IBuffer target, uint width, uint height) =>
        throw new NotSupportedException("A browser maps no GPU memory for the processor to read.");

    private static NotSupportedException NoRecordings() =>
        new("The WebGPU back end records no draws; SupportsRecordedCommands says so.");

    private static NotSupportedException NoCompute() => new("The WebGPU back end runs no compute shaders yet.");
}
