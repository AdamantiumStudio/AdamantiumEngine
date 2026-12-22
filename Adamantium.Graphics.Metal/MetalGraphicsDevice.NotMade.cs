using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalGraphicsDevice
{
    public bool SupportsRecordedCommands => false;

    public IRecordedCommands BeginRecording(IRecordedCommands into) => throw NoRecordings();

    public ulong EndRecording() => throw NoRecordings();

    public void ExecuteRecorded(IRecordedCommands commands) => throw NoRecordings();

    public void BeginFingerprint() => throw NoRecordings();

    public ulong EndFingerprint() => throw NoRecordings();

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) =>
        throw new NotSupportedException("The Metal back end runs no mesh shaders yet.");

    private static NotSupportedException NoRecordings() =>
        new("The Metal back end records no draws; SupportsRecordedCommands says so.");
}
