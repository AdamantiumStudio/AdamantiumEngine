namespace Adamantium.Engine.Streaming;

/// <summary>What a streamed cell's content comes from - a generator, a file, a cache: a <see cref="CellStreamer"/> asks
/// it to make a cell, to show or hide one once made, and to let one go. Called from the streamer's thread alone.
/// </summary>
public interface ICellSource
{
    /// <summary>Starts making <paramref name="cell"/>; it stays hidden until shown.</summary>
    void Load(CellKey cell);

    /// <summary>Whether <paramref name="cell"/> is made as far as it goes and can be shown - one that failed to be made too,
    /// so nothing waits for it forever.</summary>
    bool IsReady(CellKey cell);

    /// <summary>Shows <paramref name="cell"/>, made, or hides it.</summary>
    void SetShown(CellKey cell, bool shown);

    /// <summary>Lets <paramref name="cell"/> go, made or still being made: what is worked out for it is dropped.</summary>
    void Release(CellKey cell);
}
