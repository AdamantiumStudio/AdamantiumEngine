namespace Adamantium.UI.Controls.Base;

/// <summary>An element that may arrange its children on several threads at once: while it does, the size changes they
/// raise wait for it to finish, then come in the children's order.</summary>
internal interface IArrangesInParallel
{
    /// <summary>The arrange running on several threads now; null when none is.</summary>
    ParallelArrange ArrangingInParallel { get; set; }
}
