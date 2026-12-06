using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI.Core.Printing;

/// <summary>A document laid out on sheets as the print dialog's own options say - which pages, which way up, the scale,
/// how many pages to a sheet. The same sheets are shown in the preview and sent to the printer or the file.</summary>
public sealed class PrintSheets : IPrintDocument
{
    private readonly IPrintDocument _document;
    private readonly PrintSettings _settings;
    private readonly PrinterCapabilities _capabilities;
    private readonly int _current;
    private IReadOnlyList<int> _pages = [];
    private readonly int _copies;
    private readonly int _sidesPerSheet;
    private int _sheetsOfACopy = 1;
    private int _sentOfACopy = 1;
    private int _columns = 1;
    private int _rows = 1;
    private bool _ownSized;

    /// <param name="document">The document being printed.</param>
    /// <param name="settings">What the print dialog chose.</param>
    /// <param name="capabilities">What the printer can do.</param>
    /// <param name="current">The page shown when printing was asked for, from 0 - for
    /// <see cref="PageRange.Current"/>.</param>
    public PrintSheets(IPrintDocument document, PrintSettings settings, PrinterCapabilities capabilities,
        int current = 0)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capabilities);
        _document = document;
        _settings = settings;
        _capabilities = capabilities;
        _current = current;
        _copies = !settings.Printer.IsFile && !capabilities.MakesCopies
            ? Math.Clamp(settings.Copies, 1, PrintSettings.MostCopies)
            : 1;
        _sidesPerSheet = settings.Duplex == DuplexMode.OneSided ? 1 : 2;
        var printable = PrintableMarginsFor(settings.SheetOrientation);
        var sheet = new PrintPage(settings.Paper, settings.SheetOrientation, printable);
        Sheet = new PrintPage(settings.Paper, settings.SheetOrientation, printable)
        {
            RasterDotsPerInch = RasterOf(settings, capabilities),
            Margins = MarginsOf(document, settings, sheet),
        };
    }

    /// <summary>Whether the copies are sent from here - each its sheets again, in order or each sheet together - for a
    /// printer that makes none itself; it is then asked for one copy. Printed on both sides, each copy starts on a
    /// sheet of paper of its own.</summary>
    public bool SendsCopies => _copies > 1;

    public string Title => _document.Title;

    public bool HasOwnMargins => _document.HasOwnMargins;

    /// <summary>The sheet printed on: the chosen paper, its way up, the printer's margins and the paper's, the raster
    /// resolution.</summary>
    public PrintPage Sheet { get; }

    /// <summary>Whether each sheet is turned the way its page lies, as Word prints a section on its side: so for pages
    /// of their own size, one to a sheet, printed <see cref="PrintOrientation.Document"/>. Known once laid out.</summary>
    public bool FollowsPagesWayUp =>
        _settings.Orientation == PrintOrientation.Document && _ownSized && _columns * _rows == 1;

    /// <summary>The sheet <paramref name="index"/> is printed on: <paramref name="page"/>, or - where
    /// <see cref="FollowsPagesWayUp"/> and its page lies the other way - <see cref="Sheet"/> turned on its side, the
    /// margins chosen kept within what the turned sheet allows, at <paramref name="page"/>'s raster resolution.</summary>
    public PrintPage SheetOf(int index, PrintPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        index = OfACopy(index);
        if (!FollowsPagesWayUp || index < 0 || index >= _pages.Count || OwnSize(_pages[index]) is not { } own ||
            own.Width.Equals(own.Height) || own.Width > own.Height == Sheet.Size.Width > Sheet.Size.Height)
        {
            return page;
        }

        var orientation = Sheet.Orientation == PageOrientation.Landscape
            ? PageOrientation.Portrait
            : PageOrientation.Landscape;
        var turned = new PrintPage(Sheet.Paper, orientation, PrintableMarginsFor(orientation));
        return new PrintPage(Sheet.Paper, orientation, turned.PrintableMargins)
        {
            RasterDotsPerInch = page.RasterDotsPerInch,
            Margins = MarginsOf(_document, _settings, turned),
        };
    }

    /// <summary>Makes the document ready for <see cref="Sheet"/> - its options decide the sheet, as for
    /// <see cref="Paginate"/> - at <paramref name="page"/>'s raster resolution where one is given (a preview's, as fine
    /// as the screen shows), the sheet's otherwise. The document is told the resolution its pages are shown at: scaled
    /// up on the sheet, they want finer pictures, scaled down or several to a sheet, coarser.</summary>
    public Task PrepareAsync(PrintPage page, CancellationToken cancellation) =>
        _document.PrepareAsync(DocumentPageOf(page), cancellation);

    /// <summary>Makes the document's pages on <paramref name="pages"/> - sheets, numbered from 0 - ready to be drawn
    /// next, at the resolution <see cref="PrepareAsync"/> works out.</summary>
    public Task PreparePagesAsync(IReadOnlyList<int> pages, PrintPage page, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var perSheet = _columns * _rows;
        var held = new List<int>(pages.Count * perSheet);
        foreach (var sent in pages)
        {
            var sheet = OfACopy(sent);
            for (var slot = 0; slot < perSheet; slot++)
            {
                var at = sheet * perSheet + slot;
                if (at >= 0 && at < _pages.Count)
                {
                    held.Add(_pages[at]);
                }
            }
        }

        return _document.PreparePagesAsync(held, DocumentPageOf(page), cancellation);
    }

    // A file's raster is the one chosen for it; a printer's is its resolution, no finer than is worth making, and the
    // file's where it names none.
    private static int RasterOf(PrintSettings settings, PrinterCapabilities capabilities)
    {
        if (settings.Printer.IsFile || (settings.Quality ?? capabilities.DefaultQuality) is not { } quality)
        {
            return settings.RasterDotsPerInch;
        }

        return Math.Clamp(Math.Max(quality.DotsPerInchX, quality.DotsPerInchY), 72, PrintSettings.FinestPrinterRaster);
    }

    /// <summary>How many pages the document made, all of them - before the range picks.</summary>
    public int DocumentPages { get; private set; }

    /// <summary>The document's pages printed, numbered from 0, in order.</summary>
    public IReadOnlyList<int> Pages => _pages;

    /// <summary>Lets the document lay itself out on the sheet where that takes waiting - always on <see cref="Sheet"/>,
    /// as <see cref="Paginate"/> - before <see cref="Paginate"/> is called.</summary>
    public Task LayOutAsync(PrintPage page, CancellationToken cancellation) =>
        _document.LayOutAsync(Sheet, cancellation);

    /// <summary>Lays the document out on the sheet - always on <see cref="Sheet"/>, whatever <paramref name="page"/>
    /// says: its options decide the sheet - and returns how many sheets are sent, every copy sent from here; one at
    /// least.</summary>
    public int Paginate(PrintPage page)
    {
        DocumentPages = Math.Max(0, _document.Paginate(Sheet));
        _pages = _settings.Range.Pages(DocumentPages, _current);

        // Several to a sheet are laid out by the first page's size; each is then fitted into its cell by its own.
        var first = _pages.Count > 0 ? OwnSize(_pages[0]) : null;
        var perSheet = Math.Max(1, _settings.PagesPerSheet);
        _ownSized = first != null;
        (_columns, _rows) = Grid(perSheet, AreaOf(Sheet), first ?? Sheet.Size);
        _sheetsOfACopy = Math.Max(1, (_pages.Count + perSheet - 1) / perSheet);
        if (_copies <= 1)
        {
            return _sheetsOfACopy;
        }

        // Printed on both sides, a copy fills whole sheets of paper: one of an odd count ends on a blank back.
        _sentOfACopy = (_sheetsOfACopy + _sidesPerSheet - 1) / _sidesPerSheet * _sidesPerSheet;
        return _sentOfACopy * _copies;
    }

    // Sheet index as sent - every copy from here - as the sheet of one copy; -1 for a blank back. In order, copy after
    // copy; each sheet together, the front and back of each sheet of paper repeated as a pair.
    private int OfACopy(int index)
    {
        if (_copies <= 1)
        {
            return index;
        }

        int sheet;
        if (_settings.Collate)
        {
            sheet = index % _sentOfACopy;
        }
        else
        {
            var paper = index / (_sidesPerSheet * _copies);
            sheet = paper * _sidesPerSheet + index % _sidesPerSheet;
        }

        return sheet < _sheetsOfACopy ? sheet : -1;
    }

    /// <summary>Draws sheet <paramref name="index"/> as sent - of whichever copy: each of its pages scaled into its
    /// place, cut to it.</summary>
    public void DrawPage(int index, IDrawingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var perSheet = _columns * _rows;
        var sheet = SheetOf(index, Sheet);
        index = OfACopy(index);
        if (index < 0)
        {
            return;
        }

        for (var slot = 0; slot < perSheet; slot++)
        {
            var at = index * perSheet + slot;
            if (at >= _pages.Count)
            {
                break;
            }

            var cell = CellOf(slot, perSheet, sheet);
            var place = Place(cell, perSheet == 1, OwnSize(_pages[at]), sheet);
            session.PushGroup(new DrawingGroupOptions { Clip = new RectangleGeometry(cell) });
            _document.DrawPage(_pages[at], new TransformedDrawingSession(session, place));
            session.PopGroup();
        }
    }

    /// <summary>Where page <paramref name="slot"/> of <paramref name="sheet"/> goes: its <see cref="AreaOf"/>, or its
    /// cell of it.</summary>
    private Rect CellOf(int slot, int perSheet, PrintPage sheet)
    {
        var area = AreaOf(sheet);
        if (perSheet == 1)
        {
            return area;
        }

        var cellWidth = area.Width / _columns;
        var cellHeight = area.Height / _rows;
        return new Rect(area.X + slot % _columns * cellWidth, area.Y + slot / _columns * cellHeight, cellWidth, cellHeight);
    }

    /// <summary>What pages are laid in: the paper inside its margins for pages of their own size. Pages laid out on the
    /// sheet keep the margins inside themselves: alone, inside margins chosen - never narrower than the printer reaches -
    /// one goes on the sheet as it is; with its own margins, or several to a sheet, they are fitted to what the printer
    /// reaches.</summary>
    private Rect AreaOf(PrintPage sheet)
    {
        var size = sheet.Size;
        if (_ownSized)
        {
            return sheet.ContentArea;
        }

        if (sheet.Margins != null && Math.Max(1, _settings.PagesPerSheet) == 1)
        {
            return new Rect(0, 0, size.Width, size.Height);
        }

        var margins = sheet.PrintableMargins;
        return new Rect(margins.Left, margins.Top, Math.Max(1, size.Width - margins.Left - margins.Right),
            Math.Max(1, size.Height - margins.Top - margins.Bottom));
    }

    // The page's own size, for a document whose pages keep theirs; null for one laid out on the sheet.
    private Size<double>? OwnSize(int index) =>
        _document.PageSize(index) is { Width: > 0, Height: > 0 } own ? own : null;

    /// <summary>The matrix that puts a page into <paramref name="cell"/>: fitted, at its own size, or by the scale asked
    /// for, always upright - a page is never turned on the sheet; the sheet's way up is chosen. A page laid out on the
    /// sheet, alone at its own size or a scale of its own, keeps its place on the sheet; a page of its
    /// <paramref name="own"/> size is centred.</summary>
    private Matrix4x4F Place(Rect cell, bool alone, Size<double>? own, PrintPage sheet)
    {
        var size = own ?? sheet.Size;
        var fit = Math.Min(cell.Width / size.Width, cell.Height / size.Height);
        var asked = alone && _settings.Scaling != PrintScaling.FitToSheet;
        var requested = _settings.Scaling == PrintScaling.Custom ? Math.Clamp(_settings.ScalePercent, 10, 400) / 100 : 1;
        var scale = _settings.Scaling switch
        {
            PrintScaling.ActualSize => alone ? 1 : fit,
            PrintScaling.Custom => (alone ? 1 : fit) * requested,
            _ => fit,
        };
        double x;
        double y;
        if (asked && own == null)
        {
            x = 0;
            y = 0;
        }
        else
        {
            x = cell.X + (cell.Width - size.Width * scale) / 2;
            y = cell.Y + (cell.Height - size.Height * scale) / 2;
        }

        return Matrix4x4.CreateScale((float)scale, (float)scale, 1f) *
               Matrix4x4.CreateTranslation((float)x, (float)y, 0f);
    }

    /// <summary>The columns and rows <paramref name="count"/> pages are laid in, whichever shows them largest.</summary>
    private static (int Columns, int Rows) Grid(int count, Rect area, Size<double> page)
    {
        var best = (Columns: count, Rows: 1);
        var largest = 0.0;
        for (var columns = 1; columns <= count; columns++)
        {
            if (count % columns != 0)
            {
                continue;
            }

            var rows = count / columns;
            var scale = Math.Min(area.Width / columns / page.Width, area.Height / rows / page.Height);
            if (scale > largest + 1e-12)
            {
                largest = scale;
                best = (columns, rows);
            }
        }

        return best;
    }

    /// <summary>The margins the printer cannot reach on the paper standing upright, turned with a sheet on its side.
    /// </summary>
    private Thickness PrintableMarginsFor(PageOrientation orientation)
    {
        var upright = _capabilities.MarginsOf(_settings.Paper);
        return orientation == PageOrientation.Landscape
            ? new Thickness(upright.Bottom, upright.Left, upright.Top, upright.Right)
            : upright;
    }

    /// <summary>The sheet as the document is told of it, at the resolution its pages are shown at.</summary>
    private PrintPage DocumentPageOf(PrintPage page)
    {
        var dotsPerInch = page?.RasterDotsPerInch ?? Sheet.RasterDotsPerInch;
        if (_pages.Count > 0)
        {
            var perSheet = _columns * _rows;
            var sheet = SheetOf(0, Sheet);
            var place = Place(CellOf(0, perSheet, sheet), perSheet == 1, OwnSize(_pages[0]), sheet);
            var scale = Math.Sqrt(Math.Abs(place.M11 * place.M22 - place.M12 * place.M21));
            dotsPerInch = Math.Max(1, (int)Math.Round(dotsPerInch * scale));
        }

        return new PrintPage(Sheet.Paper, Sheet.Orientation, Sheet.PrintableMargins)
        {
            RasterDotsPerInch = dotsPerInch,
            Margins = Sheet.Margins,
        };
    }

    /// <summary>The margins chosen, kept between what the printer reaches and what leaves room on the sheet; the
    /// document's own where it has them, the normal ones where it has none.</summary>
    private static Thickness? MarginsOf(IPrintDocument document, PrintSettings settings, PrintPage sheet)
    {
        var chosen = settings.PaperMargins ??
                     (document.HasOwnMargins ? null : PrintSettings.MarginsOf(PrintMargins.Normal));
        if (chosen is not { } margins)
        {
            return null;
        }

        var least = sheet.PrintableMargins;
        var most = sheet.MaximumMargins;
        return new Thickness(Keep(margins.Left, least.Left, most.Left), Keep(margins.Top, least.Top, most.Top),
            Keep(margins.Right, least.Right, most.Right), Keep(margins.Bottom, least.Bottom, most.Bottom));
    }

    private static double Keep(double value, double least, double most) =>
        Math.Max(least, Math.Min(double.IsFinite(value) ? value : least, most));
}
