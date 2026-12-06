namespace Adamantium.UI.Core.Printing;

/// <summary>Which way up a document is printed: as the document has it, or every sheet one way. Only the print - the
/// document itself is never changed.</summary>
public enum PrintOrientation
{
    /// <summary>The document's own - each page of its own size on the paper its own way up, as Word prints a section on
    /// its side; one laid out on the sheet, standing up. Offered only for a document that has its own
    /// (<see cref="IPrintDocument.HasOwnMargins"/>).</summary>
    Document,

    /// <summary>Every sheet standing up.</summary>
    Portrait,

    /// <summary>Every sheet lying across.</summary>
    Landscape,
}
