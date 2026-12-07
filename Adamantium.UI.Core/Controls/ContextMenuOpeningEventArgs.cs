using System;
using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Controls;

/// <summary>A context menu about to open: against what, and at which point of it - null when the keyboard opened it.</summary>
public sealed class ContextMenuOpeningEventArgs(UIComponent target, Vector2<double>? point) : EventArgs
{
    public UIComponent Target { get; } = target;

    public Vector2<double>? Point { get; } = point;
}
