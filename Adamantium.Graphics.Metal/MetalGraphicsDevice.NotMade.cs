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

    private static NotSupportedException NoRecordings() =>
        new("The Metal back end records no draws; SupportsRecordedCommands says so.");
}
