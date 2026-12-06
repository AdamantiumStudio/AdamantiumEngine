using System.Collections.Generic;

namespace Adamantium.UI.Core.Printing;

/// <summary>A sheet of paper, standing upright: its <see cref="Name"/> as standards and printers know it (ISO 216 "A4",
/// ANSI "Letter") and its size in DIPs, 96 to the inch.</summary>
public sealed record PaperSize(string Name, double Width, double Height)
{
    /// <summary>DIPs - 96 to the inch - to a millimeter.</summary>
    public const double DipsPerMillimeter = 96 / 25.4;

    public static PaperSize A3 { get; } = Millimeters("A3", 297, 420);

    public static PaperSize A4 { get; } = Millimeters("A4", 210, 297);

    public static PaperSize A5 { get; } = Millimeters("A5", 148, 210);

    public static PaperSize B5 { get; } = Millimeters("B5", 176, 250);

    public static PaperSize Letter { get; } = new("Letter", 8.5 * 96, 11 * 96);

    public static PaperSize Legal { get; } = new("Legal", 8.5 * 96, 14 * 96);

    public static PaperSize Tabloid { get; } = new("Tabloid", 11 * 96, 17 * 96);

    /// <summary>The sizes offered where no printer says what it takes - saving to PDF.</summary>
    public static IReadOnlyList<PaperSize> Standard { get; } = [A3, A4, A5, B5, Letter, Legal, Tabloid];

    /// <summary>The width in centimeters, to a millimeter - what a print dialog says of it.</summary>
    public double WidthCentimeters => Math.Round(Width / DipsPerMillimeter) / 10;

    /// <summary>The height in centimeters, to a millimeter.</summary>
    public double HeightCentimeters => Math.Round(Height / DipsPerMillimeter) / 10;

    /// <summary>The width in inches, to a hundredth.</summary>
    public double WidthInches => Math.Round(Width / 96 * 100) / 100;

    /// <summary>The height in inches, to a hundredth.</summary>
    public double HeightInches => Math.Round(Height / 96 * 100) / 100;

    public override string ToString() => Name;

    /// <summary>A sheet of <paramref name="width"/> by <paramref name="height"/> millimeters.</summary>
    public static PaperSize Millimeters(string name, double width, double height) =>
        new(name, width * DipsPerMillimeter, height * DipsPerMillimeter);
}
