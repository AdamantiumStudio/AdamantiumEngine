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

    public IRayTracingGeometryImplementation CreateRayTracingGeometryImplementation() => throw NoRays();

    public IRayTracingSceneImplementation CreateRayTracingSceneImplementation() => throw NoRays();

    public IDenoiserImplementation CreateDenoiserImplementation(in DenoiserDescription description) =>
        throw new NotSupportedException("The WebGPU back end has no denoiser; SupportsDenoising says so.");

    public ulong SubmitCompute(Action record) => throw NoWorkAside();

    public bool IsAsideDone(ulong value) => true;

    public void CopyIntoTexture(IBuffer source, ITexture target) => throw NoWorkAside();

    public void CopyIntoBuffer(ITexture source, IBuffer target, uint width, uint height) =>
        throw new NotSupportedException("A browser maps no GPU memory for the processor to read.");

    private static NotSupportedException NoRecordings() =>
        new("The WebGPU back end records no draws; SupportsRecordedCommands says so.");

    private static NotSupportedException NoRays() => new("WebGPU traces no rays; IsRayTracingEnabled says so.");

    private static NotSupportedException NoWorkAside() =>
        new("The WebGPU back end dispatches within a frame alone, and copies no buffer into a texture yet.");
}
