using System.Collections.Generic;
using System.Linq;
using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Printing;

/// <summary>What is printed and how: the dialog's choices. Some are the platform's own and work everywhere - which pages,
/// the paper's way up, the scale, pages to a sheet; the rest are the printer's, and mean something only where its
/// <see cref="PrinterCapabilities"/> offer them.</summary>
public sealed record PrintSettings
{
    /// <summary>How many pages a sheet may hold.</summary>
    public static IReadOnlyList<int> PagesPerSheetChoices { get; } = [1, 2, 4, 6, 9, 16];

    /// <summary>How fine pictures of what is not vector are made for a PDF file, as offered.</summary>
    public static IReadOnlyList<int> RasterChoices { get; } = [150, 300, 600];

    /// <summary>The raster resolution a PDF file gets unless another is chosen, and a printer that names none.</summary>
    public const int DefaultRasterDotsPerInch = 300;

    /// <summary>The finest raster made for a printer. A shadow or a glow shows nothing more past it, and each doubling
    /// takes four times the memory - a 1200 dpi printer gets 600 dpi pictures.</summary>
    public const int FinestPrinterRaster = 600;

    /// <summary>The most copies sent of a job to a printer that makes none itself, each copy its sheets again.</summary>
    public const int MostCopies = 999;

    public Printer Printer { get; init; } = Printer.Pdf;

    public PageRange Range { get; init; } = PageRange.All;

    /// <summary>Which way up: the document's own, or every sheet one way.</summary>
    public PrintOrientation Orientation { get; init; }

    /// <summary>The way up of the sheet a document is laid out on: standing up unless every sheet lies across.</summary>
    public PageOrientation SheetOrientation =>
        Orientation == PrintOrientation.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait;

    public PaperSize Paper { get; init; } = PaperSize.A4;

    /// <summary>The paper's blank edges; never narrower than the printer reaches.</summary>
    public PrintMargins Margins { get; init; }

    /// <summary>Each side's margin for <see cref="PrintMargins.Custom"/>, in DIPs, the way the sheet is printed.</summary>
    public Thickness CustomMargins { get; init; } = MarginsOf(PrintMargins.Normal).Value;

    public PrintScaling Scaling { get; init; }

    /// <summary>The scale for <see cref="PrintScaling.Custom"/>, in percent: 10 to 400.</summary>
    public double ScalePercent { get; init; } = 100;

    /// <summary>How many pages each sheet holds, one of <see cref="PagesPerSheetChoices"/>.</summary>
    public int PagesPerSheet { get; init; } = 1;

    public int Copies { get; init; } = 1;

    /// <summary>Whether copies come in order - all of the first, then all of the second.</summary>
    public bool Collate { get; init; } = true;

    public DuplexMode Duplex { get; init; }

    public PrintColorMode Color { get; init; }

    public PrintQuality Quality { get; init; }

    /// <summary>How fine pictures of what is not vector are made in a PDF file - a shadow, a live 3D view - in dots to the
    /// inch, one of <see cref="RasterChoices"/>. A printer makes them at its own <see cref="Quality"/>.</summary>
    public int RasterDotsPerInch { get; init; } = DefaultRasterDotsPerInch;

    public string Tray { get; init; }

    public string MediaType { get; init; }

    /// <summary>What the printer driver's own window was left with - its settings beyond the dialog's, as the system
    /// keeps them; null for the driver's defaults. Belongs to <see cref="Printer"/>: another printer starts without.
    /// </summary>
    public object DriverSettings { get; init; }

    /// <summary>The margins <see cref="Margins"/> chose, in DIPs; null for the document's own.</summary>
    public Thickness? PaperMargins => Margins == PrintMargins.Custom ? CustomMargins : MarginsOf(Margins);

    /// <summary>The margins <paramref name="margins"/> stands for, in DIPs: those of <see cref="CustomMargins"/> for
    /// <see cref="PrintMargins.Custom"/>'s default; null for the document's own.</summary>
    public static Thickness? MarginsOf(PrintMargins margins) => margins switch
    {
        PrintMargins.Normal or PrintMargins.Custom => new Thickness(20 * PaperSize.DipsPerMillimeter),
        PrintMargins.Narrow => new Thickness(12.7 * PaperSize.DipsPerMillimeter),
        PrintMargins.Wide => new Thickness(25.4 * PaperSize.DipsPerMillimeter),
        PrintMargins.None => new Thickness(0),
        _ => null,
    };

    /// <summary>These settings with each of the printer's choices one <paramref name="capabilities"/> offers - a
    /// choice it does not offer goes back to its default - and the platform's own kept in their bounds.</summary>
    public PrintSettings FitTo(PrinterCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        var papers = capabilities.Papers.Count > 0 ? capabilities.Papers : PaperSize.Standard;
        return this with
        {
            Paper = papers.FirstOrDefault(paper => paper.Name == Paper?.Name) ??
                    papers.FirstOrDefault(paper => paper.Name == capabilities.DefaultPaper?.Name) ?? papers[0],
            ScalePercent = Math.Clamp(double.IsFinite(ScalePercent) ? ScalePercent : 100, 10, 400),
            PagesPerSheet = PagesPerSheetChoices.Contains(PagesPerSheet) ? PagesPerSheet : 1,
            RasterDotsPerInch = RasterChoices.Contains(RasterDotsPerInch) ? RasterDotsPerInch : DefaultRasterDotsPerInch,
            // A printer that makes copies makes as many as it can; for one that makes none they are sent - not to a file.
            Copies = Math.Clamp(Copies, 1, Printer?.IsFile == true ? 1
                : capabilities.MakesCopies ? capabilities.MaxCopies
                : MostCopies),
            Collate = (capabilities.Collates || !capabilities.MakesCopies) && Collate,
            Duplex = capabilities.Duplex.Contains(Duplex) ? Duplex : DuplexMode.OneSided,
            Color = capabilities.Colors.Count == 0 || capabilities.Colors.Contains(Color)
                ? Color
                : capabilities.Colors[0],
            Quality = capabilities.Qualities.Contains(Quality) ? Quality : capabilities.DefaultQuality,
            Tray = capabilities.Trays.Contains(Tray) ? Tray : capabilities.Trays.FirstOrDefault(),
            MediaType = capabilities.MediaTypes.Contains(MediaType) ? MediaType : capabilities.MediaTypes.FirstOrDefault(),
        };
    }
}
