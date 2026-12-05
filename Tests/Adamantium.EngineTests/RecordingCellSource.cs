using System.Collections.Generic;
using Adamantium.Engine.Streaming;

namespace Adamantium.EngineTests;

/// <summary>A cell source for the streaming tests: it records what it is asked, and a cell is ready once the test says
/// it is made.</summary>
internal sealed class RecordingCellSource : ICellSource
{
    public HashSet<CellKey> Loading { get; } = [];

    public HashSet<CellKey> Made { get; } = [];

    public HashSet<CellKey> Shown { get; } = [];

    public List<CellKey> Asked { get; } = [];

    public List<CellKey> LetGo { get; } = [];

    public void Load(CellKey cell)
    {
        Loading.Add(cell);
        Asked.Add(cell);
    }

    public bool IsReady(CellKey cell) => Made.Contains(cell);

    public void SetShown(CellKey cell, bool shown)
    {
        if (shown)
            Shown.Add(cell);
        else
            Shown.Remove(cell);
    }

    public void Release(CellKey cell)
    {
        Loading.Remove(cell);
        Made.Remove(cell);
        LetGo.Add(cell);
    }

    /// <summary>Every cell being made, made.</summary>
    public void MakeAll()
    {
        Made.UnionWith(Loading);
    }
}
