using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Adamantium.Pdf;
using Adamantium.Pdf.Annotations;
using Adamantium.Pdf.Document;
using Adamantium.Pdf.Measurement;
using Adamantium.Pdf.Navigation;
using Adamantium.Pdf.Objects;
using Adamantium.Pdf.Writing;
using NUnit.Framework;

namespace Adamantium.PdfTests;

/// <summary>Changes written after a file's bytes: annotations added, replaced and taken off, the catalog's developer
/// extensions - each read back by opening what was written.</summary>
public class PdfIncrementalUpdateTests
{
    private const string Key = "AUUI_Mark";

    private static PdfFileBuilder Pages(string annots = "")
    {
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R " + annots + " >>");
        builder.Add(PdfFileBuilder.Stream(string.Empty, Encoding.ASCII.GetBytes("0 0 m 100 100 l S")));
        return builder;
    }

    private static PdfNewAnnotation Square(string name, string text = "a note")
    {
        var data = new PdfDictionary();
        data.Set("V", new PdfInteger(1));
        data.Set("Arrow head", new PdfName("Open#Arrow (big)"));
        data.Set("Note", PdfString.FromText("скобки ( ) и \\ обратная"));
        var appearance = new PdfContentBuilder().Opacity(0.5, 0.25).StrokeColor(1, 0, 0).LineWidth(2)
            .Dash([3, 1]).Rectangle(1, 1, 98, 48).Stroke();
        return new PdfNewAnnotation(PdfAnnotationTypes.Square, new PdfRectangle(100, 200, 200, 250))
        {
            Name = name,
            Contents = text,
            Author = "Тестер",
            Subject = "Трещина (стена)",
            Created = new DateTimeOffset(2026, 11, 8, 9, 30, 0, TimeSpan.FromHours(3)),
            Modified = new DateTimeOffset(2026, 11, 9, 20, 5, 0, TimeSpan.FromHours(3)),
            Color = [1, 0, 0],
            Opacity = 0.5,
            BorderWidth = 2,
            Dash = [3, 1],
            Measure = PdfMeasure.Scaled("1 pt = 0.5 m", "m", 0.5),
            Appearance = appearance.ToFormXObject(new PdfRectangle(0, 0, 100, 50)),
            ExtensionKey = Key,
            ExtensionData = data,
        };
    }

    private static void AssertSquare(PdfAnnotation annotation, string name, string text = "a note")
    {
        Assert.That(annotation.Subtype, Is.EqualTo(PdfAnnotationTypes.Square));
        Assert.That(annotation.Rect, Is.EqualTo(new PdfRectangle(100, 200, 200, 250)));
        Assert.That(annotation.Name, Is.EqualTo(name));
        Assert.That(annotation.Contents, Is.EqualTo(text));
        Assert.That(annotation.Author, Is.EqualTo("Тестер"));
        Assert.That(annotation.Subject, Is.EqualTo("Трещина (стена)"));
        Assert.That(annotation.Created, Is.EqualTo(new DateTimeOffset(2026, 11, 8, 9, 30, 0, TimeSpan.FromHours(3))));
        Assert.That(annotation.Modified, Is.EqualTo(new DateTimeOffset(2026, 11, 9, 20, 5, 0, TimeSpan.FromHours(3))));
        Assert.That(annotation.Flags, Is.EqualTo(4));
        Assert.That(annotation.Measure.FormatDistance(10, 0), Is.EqualTo("5.00 m"));
        var data = annotation.ExtensionData(Key);
        Assert.That(data["V"], Is.TypeOf<PdfInteger>());
        Assert.That(((PdfName)data["Arrow head"]).Value, Is.EqualTo("Open#Arrow (big)"));
        Assert.That(((PdfString)data["Note"]).ToText(), Is.EqualTo("скобки ( ) и \\ обратная"));
    }

    private static string Appearance(PdfDocument document, PdfAnnotation annotation)
    {
        var appearances = (PdfDictionary)document.Resolve(annotation.Dictionary["AP"]);
        var stream = (PdfStream)document.Resolve(appearances["N"]);
        return Encoding.ASCII.GetString(document.Decode(stream).Data.Span);
    }

    // Nothing to write after the file: no empty section either - a mark file saved with nothing changed is the same file.
    [Test]
    public void AnUpdateWithNothingInIt_WritesTheFileAsItWas()
    {
        var original = Pages().Build("/Root 1 0 R");
        var update = new PdfIncrementalUpdate(PdfDocument.Open(original));

        Assert.That(update.HasChanges, Is.False);
        Assert.That(update.Write(), Is.EqualTo(original));
    }

    // A measurement as Acrobat writes one: a dimension line by its two ends, an area by its corners, each meant as a
    // dimension and scaled - read back by the same entries.
    [Test]
    public void AMeasurementsEndsCornersAndIntent_AreReadBack()
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);
        update.AddAnnotation(document.Pages[0], new PdfNewAnnotation(PdfAnnotationTypes.Line, new PdfRectangle(0, 0, 120, 60))
        {
            Line = [10, 20, 110, 50],
            Intent = "LineDimension",
            Measure = PdfMeasure.Scaled("1 pt = 0.5 m", "m", 0.5),
        });
        update.AddAnnotation(document.Pages[0], new PdfNewAnnotation(PdfAnnotationTypes.Polygon, new PdfRectangle(0, 0, 120, 60))
        {
            Vertices = [10, 10, 100, 10, 100, 50],
            Intent = "PolygonDimension",
        });

        var annotations = PdfDocument.Open(update.Write()).Pages[0].Annotations;
        var line = annotations.Single(annotation => annotation.Subtype == PdfAnnotationTypes.Line);
        var polygon = annotations.Single(annotation => annotation.Subtype == PdfAnnotationTypes.Polygon);

        Assert.Multiple(() =>
        {
            Assert.That(line.Line, Is.EqualTo(new[] { new PdfPoint(10, 20), new PdfPoint(110, 50) }));
            Assert.That(line.Intent, Is.EqualTo("LineDimension"));
            Assert.That(line.Measure.FormatDistance(100, 0), Is.EqualTo("50.00 m"));
            Assert.That(line.Vertices, Is.Empty);
            Assert.That(polygon.Vertices, Is.EqualTo(new[] { new PdfPoint(10, 10), new PdfPoint(100, 10), new PdfPoint(100, 50) }));
            Assert.That(polygon.Intent, Is.EqualTo("PolygonDimension"));
            Assert.That(polygon.Line, Is.Empty);
        });
    }

    [Test]
    public void AnAnnotationAddedAfterATableIsReadBack()
    {
        var original = Pages().Build("/Root 1 0 R");
        var document = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        update.DeclareExtension("AUUI", "2.0", 1);
        var written = update.Write();

        Assert.That(written.AsSpan(0, original.Length).SequenceEqual(original), Is.True, "the file is preserved byte for byte");
        var tail = Encoding.Latin1.GetString(written, original.Length, written.Length - original.Length);
        Assert.That(tail, Does.Contain("\nxref\n").Or.StartWith("xref\n"), "a table, as the file had");
        var reopened = PdfDocument.Open(written);
        Assert.That(reopened.IsRepaired, Is.False);
        var annotation = reopened.Pages[0].Annotations.Single();
        AssertSquare(annotation, "mark-1");
        Assert.That(Appearance(reopened, annotation), Does.Contain("/GS0 gs").And.Contain("1 0 0 RG").And.Contain("re"));
        var extension = (PdfDictionary)reopened.Resolve(
            ((PdfDictionary)reopened.Resolve(reopened.Catalog["Extensions"]))["AUUI"]);
        Assert.That(((PdfName)extension["BaseVersion"]).Value, Is.EqualTo("2.0"));
        Assert.That(((PdfInteger)extension["ExtensionLevel"]).Value, Is.EqualTo(1));
        Assert.That(reopened.Pages[0].GetContents().ToArray(), Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m 100 100 l S")));
    }

    [Test]
    public void AFileOfCrossReferenceStreamsGetsOneAndItsPackedObjectsStayReadable()
    {
        var original = Pages().BuildWithStream("/Root 1 0 R", new HashSet<int> { 2, 3 });
        var document = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        var written = update.Write();

        var tail = Encoding.Latin1.GetString(written, original.Length, written.Length - original.Length);
        Assert.That(tail, Does.Contain("/Type /XRef").And.Not.Contain("\nxref\n"));
        var reopened = PdfDocument.Open(written);
        Assert.That(reopened.IsRepaired, Is.False);
        Assert.That(reopened.PageCount, Is.EqualTo(1));
        AssertSquare(reopened.Pages[0].Annotations.Single(), "mark-1");
    }

    // A document of its own over the same file - for another thread - opened as this one was: by the password that
    // opened it, though that was given after opening.
    [Test]
    public void AReopenedDocument_IsAnotherOne_OpenedByTheSamePassword()
    {
        var encryption = new PdfTestEncryption(4, "user", "owner");
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R >>");
        builder.Add(PdfFileBuilder.Stream(string.Empty, encryption.Encrypt(4, Encoding.ASCII.GetBytes("0 0 m S"))));
        builder.Add(encryption.Dictionary);
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R /Encrypt 5 0 R /ID " + encryption.IdArray));
        Assert.That(document.Authenticate("user"), Is.True);

        var again = document.Reopen();

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.Not.SameAs(document));
            Assert.That(again.IsAuthenticated, Is.True);
            Assert.That(again.Pages[0].GetContents().ToArray(), Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m S")));
        });
    }

    [TestCase(3)]
    [TestCase(4)]
    [TestCase(6)]
    public void AnEncryptedFilesNewObjectsAreEncryptedAsItsOthers(int revision)
    {
        var encryption = new PdfTestEncryption(revision, "user", "owner");
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R >>");
        builder.Add(PdfFileBuilder.Stream(string.Empty, encryption.Encrypt(4, Encoding.ASCII.GetBytes("0 0 m S"))));
        builder.Add(encryption.Dictionary);
        var original = builder.Build("/Root 1 0 R /Encrypt 5 0 R /ID " + encryption.IdArray);
        var document = PdfDocument.Open(original);
        Assert.That(document.Authenticate("user"), Is.True);
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1", "тайна"));
        var written = update.Write();

        var tail = Encoding.Latin1.GetString(written, original.Length, written.Length - original.Length);
        Assert.That(tail, Does.Not.Contain("a note").And.Not.Contain("re\nS"), "strings and streams are encrypted");
        var reopened = PdfDocument.Open(written);
        Assert.That(reopened.Authenticate("user"), Is.True);
        var annotation = reopened.Pages[0].Annotations.Single();
        AssertSquare(annotation, "mark-1", "тайна");
        Assert.That(Appearance(reopened, annotation), Does.Contain("1 0 0 RG"));
    }

    [Test]
    public void AnUpdateOfAnUpdateReplacesAndTakesOffWhatTheFirstWrote()
    {
        var first = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var adding = new PdfIncrementalUpdate(first);
        adding.AddAnnotation(first.Pages[0], Square("mark-1"));
        adding.AddAnnotation(first.Pages[0], Square("mark-2"));
        var second = PdfDocument.Open(adding.Write());

        var changing = new PdfIncrementalUpdate(second);
        var page = second.Pages[0];
        changing.ReplaceAnnotation(page, page.Annotations[0], Square("mark-1", "changed"));
        changing.RemoveAnnotation(page, page.Annotations[1]);
        var removedAppearance = ((PdfReference)((PdfDictionary)second.Resolve(page.Annotations[1].Dictionary["AP"]))["N"]).Id;
        var third = PdfDocument.Open(changing.Write());

        var annotation = third.Pages[0].Annotations.Single();
        AssertSquare(annotation, "mark-1", "changed");
        Assert.That(annotation.Id, Is.EqualTo(page.Annotations[0].Id), "replaced in place");
        Assert.That(third.Resolve(new PdfReference(page.Annotations[1].Id.Value)), Is.SameAs(PdfNull.Value));
        Assert.That(third.Resolve(new PdfReference(removedAppearance)), Is.SameAs(PdfNull.Value));
        Assert.That(third.IsRepaired, Is.False);
    }

    [Test]
    public void APageWhoseAnnotationsAreAnObjectOfTheirOwnKeepsItAndTheOthers()
    {
        var builder = Pages("/Annots 5 0 R");
        builder.Add("[6 0 R]");
        builder.Add("<< /Type /Annot /Subtype /Text /Rect [10 10 30 30] /Contents (theirs) >>");
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        var written = update.Write();

        var reopened = PdfDocument.Open(written);
        var annotations = reopened.Pages[0].Annotations;
        Assert.That(annotations.Select(a => a.Subtype), Is.EqualTo(new[] { "Text", "Square" }));
        Assert.That(annotations[0].Contents, Is.EqualTo("theirs"));
        Assert.That(reopened.Pages[0].Dictionary["Annots"], Is.TypeOf<PdfReference>(), "the page itself is not rewritten");
    }

    [Test]
    public void ARepairedFileGetsAWholeCrossReference()
    {
        var original = Pages().Build("/Root 1 0 R");
        var text = Encoding.Latin1.GetString(original);
        var broken = Encoding.Latin1.GetBytes(text.Replace("startxref\n" + PdfFileBuilder.StartXref(original),
            "startxref\n999999"));
        var document = PdfDocument.Open(broken);
        Assert.That(document.IsRepaired, Is.True);
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        var reopened = PdfDocument.Open(update.Write());

        Assert.That(reopened.IsRepaired, Is.False, "the new cross-reference holds every object");
        Assert.That(reopened.Pages[0].GetContents().ToArray(), Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m 100 100 l S")));
        AssertSquare(reopened.Pages[0].Annotations.Single(), "mark-1");
    }

    [Test]
    public void PagesSharingOneAnnotationArrayKeepEveryAddition()
    {
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Annots 5 0 R >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Annots 5 0 R >>");
        builder.Add("[]");
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("a1"));
        update.AddAnnotation(document.Pages[1], Square("b1"));
        update.AddAnnotation(document.Pages[0], Square("a2"));
        var reopened = PdfDocument.Open(update.Write());

        Assert.That(reopened.Pages[0].Annotations.Select(a => a.Name), Is.EqualTo(new[] { "a1", "b1", "a2" }));
        Assert.That(reopened.Pages[1].Annotations.Select(a => a.Name), Is.EqualTo(new[] { "a1", "b1", "a2" }));
    }

    [TestCase(3)]
    [TestCase(6)]
    public void AStreamOfAnEncryptedFileWrittenAgainIsNotEncryptedTwice(int revision)
    {
        var encryption = new PdfTestEncryption(revision, "user", "owner");
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R >>");
        builder.Add(PdfFileBuilder.Stream(string.Empty, encryption.Encrypt(4, Encoding.ASCII.GetBytes("0 0 m S"))));
        builder.Add(encryption.Dictionary);
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R /Encrypt 5 0 R /ID " + encryption.IdArray));
        document.Authenticate("user");
        var update = new PdfIncrementalUpdate(document);
        var contents = (PdfReference)document.Pages[0].Dictionary["Contents"];

        update.Replace(contents.Id, document.Resolve(contents));
        update.Replace(new PdfObjectId(9, 0), document.Resolve(contents));
        var reopened = PdfDocument.Open(update.Write());
        reopened.Authenticate("user");

        Assert.That(reopened.Pages[0].GetContents().ToArray(), Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m S")));
        var moved = (PdfStream)reopened.Resolve(new PdfReference(9, 0));
        Assert.That(reopened.Decode(moved).Data.ToArray(), Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m S")),
            "re-encrypted with the key of its new number");
    }

    // A stream of the file given a picture inside it is copied to write the picture apart; the copy is still the
    // file's encrypted bytes, decrypted once and encrypted with its new number.
    [TestCase(3)]
    [TestCase(6)]
    public void AnEncryptedFilesStream_GivenAPicture_IsNotEncryptedTwice(int revision)
    {
        var encryption = new PdfTestEncryption(revision, "user", "owner");
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 4 0 R >>");
        builder.Add(PdfFileBuilder.Stream(string.Empty, encryption.Encrypt(4, Encoding.ASCII.GetBytes("0 0 m S"))));
        builder.Add(encryption.Dictionary);
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R /Encrypt 5 0 R /ID " + encryption.IdArray));
        document.Authenticate("user");
        var update = new PdfIncrementalUpdate(document);
        var contents = (PdfStream)document.Resolve(document.Pages[0].Dictionary["Contents"]);
        contents.Dictionary.Set("Picture", PdfImages.FromRgba(1, 1, [1, 2, 3, 255]));

        var added = update.Add(contents);
        var reopened = PdfDocument.Open(update.Write());
        reopened.Authenticate("user");

        Assert.That(reopened.Decode((PdfStream)reopened.Resolve(added)).Data.ToArray(),
            Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m S")));
    }

    // One picture in two appearances is one object of the update.
    [Test]
    public void APictureInTwoAppearances_IsWrittenOnce()
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);
        var picture = PdfImages.FromRgba(1, 1, [1, 2, 3, 255]);
        PdfNewAnnotation Stamp(string name) =>
            new(PdfAnnotationTypes.Square, new PdfRectangle(0, 0, 10, 10))
            {
                Name = name,
                Appearance = new PdfContentBuilder().Draw(picture).ToFormXObject(new PdfRectangle(0, 0, 10, 10)),
            };

        update.AddAnnotation(document.Pages[0], Stamp("a"));
        update.AddAnnotation(document.Pages[0], Stamp("b"));
        var reopened = PdfDocument.Open(update.Write());

        var pictures = reopened.Pages[0].Annotations.Select(annotation =>
        {
            var appearance = (PdfStream)reopened.Resolve(((PdfDictionary)reopened.Resolve(annotation.Dictionary["AP"]))["N"]);
            var resources = (PdfDictionary)reopened.Resolve(appearance.Dictionary["Resources"]);
            return ((PdfReference)((PdfDictionary)resources["XObject"])["Im0"]).Id;
        }).Distinct();
        Assert.That(pictures.Count(), Is.EqualTo(1));
    }

    [Test]
    public void AReplacedObjectHoldingAStream_WritesTheStreamApart()
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);
        var page = document.Pages[0];
        var resources = new PdfDictionary();
        var pictures = new PdfDictionary();
        pictures.Set("Im0", PdfImages.FromRgba(1, 1, [1, 2, 3, 255]));
        resources.Set("XObject", pictures);
        var changed = new PdfDictionary();
        foreach (var (key, value) in page.Dictionary)
        {
            changed.Set(key, value);
        }

        changed.Set("Resources", resources);
        update.Replace(page.Id.Value, changed);
        var reopened = PdfDocument.Open(update.Write());

        Assert.That(((PdfDictionary)reopened.Pages[0].Resources["XObject"])["Im0"], Is.TypeOf<PdfReference>());
    }

    [Test]
    public void AHugeDeclaredSizeDoesNotLeadNumbersPastTheLimit()
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R /Size 2147483647"));
        var update = new PdfIncrementalUpdate(document);

        var reference = update.AddAnnotation(document.Pages[0], Square("mark-1"));

        Assert.That(reference.Id.Number, Is.LessThan(100));
        var reopened = PdfDocument.Open(update.Write());
        Assert.That(reopened.IsRepaired, Is.False);
        AssertSquare(reopened.Pages[0].Annotations.Single(), "mark-1");
    }

    [Test]
    public void AnObjectReplacedPastTheEndIsNotTakenByTheCrossReferenceStream()
    {
        var original = Pages().BuildWithStream("/Root 1 0 R");
        var document = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdate(document);
        var beyond = new PdfObjectId(40, 0);
        var value = new PdfDictionary();
        value.Set("Added", PdfBoolean.True);

        update.Replace(beyond, value);
        var reopened = PdfDocument.Open(update.Write());

        Assert.That(((PdfDictionary)reopened.Resolve(new PdfReference(beyond)))["Added"], Is.SameAs(PdfBoolean.True));
        Assert.That(PdfValues.Integer(reopened.Trailer["Size"], reopened), Is.GreaterThan(40));
        Assert.Throws<ArgumentOutOfRangeException>(() => update.Replace(new PdfObjectId(3, 100000), value));
        Assert.Throws<ArgumentOutOfRangeException>(() => update.Remove(new PdfObjectId(0, 0)));
    }

    [Test]
    public void AFileWithBytesBeforeItsHeaderKeepsCountingFromTheHeader()
    {
        var builder = Pages();
        builder.Prefix = Encoding.ASCII.GetBytes("junk before the header\n");
        var original = builder.Build("/Root 1 0 R");
        var document = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        var written = update.Write();

        var tail = Encoding.Latin1.GetString(written, original.Length, written.Length - original.Length);
        Assert.That(tail, Does.Contain("xref\n").And.Not.Contain("/Type /XRef"), "still a table");
        var startXref = PdfFileBuilder.StartXref(written);
        Assert.That(Encoding.Latin1.GetString(written, (int)startXref + builder.Prefix.Length, 4), Is.EqualTo("xref"));
        AssertSquare(PdfDocument.Open(written).Pages[0].Annotations.Single(), "mark-1");
    }

    [Test]
    public void ARepairedOldFileGetsTheVersionItsCrossReferenceStreamNeeds()
    {
        var builder = Pages();
        builder.Header = "%PDF-1.4\n";
        var original = builder.Build("/Root 1 0 R");
        var broken = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(original)
            .Replace("startxref\n" + PdfFileBuilder.StartXref(original), "startxref\n999999"));
        var document = PdfDocument.Open(broken);
        var update = new PdfIncrementalUpdate(document);

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        var reopened = PdfDocument.Open(update.Write());

        Assert.That(reopened.Version, Is.EqualTo("1.5"));
    }

    [Test]
    public void AnAppearanceAnotherAnnotationShowsTooStays()
    {
        var builder = Pages("/Annots [5 0 R 6 0 R]");
        builder.Add("<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] /AP << /N 7 0 R >> >>");
        builder.Add("<< /Type /Annot /Subtype /Square /Rect [20 0 30 10] /AP << /N 7 0 R >> >>");
        builder.Add(PdfFileBuilder.Stream("/Type /XObject /Subtype /Form /BBox [0 0 10 10]",
            Encoding.ASCII.GetBytes("0 0 10 10 re f")));
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);
        var page = document.Pages[0];

        update.RemoveAnnotation(page, page.Annotations[0]);
        var reopened = PdfDocument.Open(update.Write());

        var left = reopened.Pages[0].Annotations.Single();
        Assert.That(reopened.Resolve(((PdfDictionary)left.Dictionary["AP"])["N"]), Is.TypeOf<PdfStream>());
    }

    [Test]
    public void ATableWhoseFirstLineIsMisplacedStillReadsItsObjects()
    {
        var builder = Pages();
        var original = Encoding.Latin1.GetString(builder.Build("/Root 1 0 R"));
        var damaged = original.Replace("xref\n0 5\n0000000000 65535 f\r\n", "xref\n1 5\n0000000000 65535 f\r\n");
        Assert.That(damaged, Is.Not.EqualTo(original));

        var document = PdfDocument.Open(Encoding.Latin1.GetBytes(damaged));

        Assert.That(document.PageCount, Is.EqualTo(1));
    }

    [Test]
    public void ALockedFileIsNotUpdated()
    {
        var encryption = new PdfTestEncryption(4, "user", "owner");
        var builder = Pages();
        builder.Add(encryption.Dictionary);
        var document = PdfDocument.Open(builder.Build("/Root 1 0 R /Encrypt 5 0 R /ID " + encryption.IdArray));

        Assert.Throws<PdfException>(() => new PdfIncrementalUpdate(document));
    }

    [Test]
    public void TextStringsAreDocEncodedWhenTheyCanBeAndUnicodeOtherwise()
    {
        Assert.That(PdfTextEncoding.Encode("Café • €"), Is.EqualTo(new byte[] { 0x43, 0x61, 0x66, 0xE9, 0x20, 0x80, 0x20, 0xA0 }));
        Assert.That(PdfTextEncoding.Encode("Дом")[..2], Is.EqualTo(new byte[] { 0xFE, 0xFF }));
        foreach (var text in new[] { "Café • € ﬁ", "Дом и сад", "tab\tline\n", "", "þÿAB", "ï»¿x" })
        {
            Assert.That(PdfTextEncoding.Decode(PdfTextEncoding.Encode(text)), Is.EqualTo(text));
        }
    }

    [Test]
    public void ADateCarriesItsOffsetAndReadsBack()
    {
        var times = new[]
        {
            new DateTimeOffset(2026, 11, 9, 20, 5, 7, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromMinutes(-150)),
        };
        Assert.That(times.Select(PdfDate.Format),
            Is.EqualTo(new[] { "D:20261109200507+03'00", "D:20260102030405Z", "D:20260102030405-02'30" }));
        foreach (var time in times)
        {
            Assert.That(PdfDate.Parse(PdfDate.Format(time)), Is.EqualTo(time));
        }

        Assert.That(PdfDate.Parse("D:2026"), Is.EqualTo(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.That(PdfDate.Parse("D:20260230120000+05'30'"),
            Is.EqualTo(new DateTimeOffset(2026, 2, 28, 12, 0, 0, TimeSpan.FromMinutes(330))), "a day past the month's end");
        Assert.That(PdfDate.Parse("not a date"), Is.Null);
        Assert.That(PdfDate.Parse(""), Is.Null);
    }

    // A page turned by hand is written turned, its sheet as wide as it was tall, and what was on it stays.
    [Test]
    [TestCase(90, 90)]
    [TestCase(-90, 270)]
    [TestCase(540, 180)]
    public void APageTurnedIsReadBackTurned(int rotation, int expected)
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);

        update.RotatePage(document.Pages[0], rotation);
        var page = PdfDocument.Open(update.Write()).Pages[0];

        Assert.Multiple(() =>
        {
            Assert.That(page.Rotation, Is.EqualTo(expected));
            Assert.That(page.Width, Is.EqualTo(expected % 180 == 0 ? 600 : 800));
            Assert.That(page.GetContents().ToArray(), Is.EqualTo(Encoding.ASCII.GetBytes("0 0 m 100 100 l S")));
        });
    }

    // Turned and marked in one update, either first: the page is written once, with both.
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void APageTurnedAndAnnotatedInOneUpdateKeepsBoth(bool turnedFirst)
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);

        if (turnedFirst)
        {
            update.RotatePage(document.Pages[0], 90);
        }

        update.AddAnnotation(document.Pages[0], Square("mark-1"));
        if (!turnedFirst)
        {
            update.RotatePage(document.Pages[0], 90);
        }

        var page = PdfDocument.Open(update.Write()).Pages[0];

        Assert.That(page.Rotation, Is.EqualTo(90));
        AssertSquare(page.Annotations.Single(), "mark-1");
    }

    // A turn the page inherits is its turn: asked for again, nothing is written; another one is the page's own.
    [Test]
    public void APageAlreadyTurnedSoIsLeftAsItIs_AnotherTurnOverridesTheInheritedOne()
    {
        var builder = new PdfFileBuilder();
        builder.Add("<< /Type /Catalog /Pages 2 0 R >>");
        builder.Add("<< /Type /Pages /Kids [3 0 R] /Count 1 /Rotate 90 >>");
        builder.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] >>");
        var original = builder.Build("/Root 1 0 R");
        var document = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdate(document);

        update.RotatePage(document.Pages[0], 450);

        Assert.That(update.HasChanges, Is.False, "turned so already, through its parent");
        Assert.That(update.Write(), Is.EqualTo(original));

        update.RotatePage(document.Pages[0], 180);
        Assert.That(PdfDocument.Open(update.Write()).Pages[0].Rotation, Is.EqualTo(180));
    }

    [Test]
    public void APageIsTurnedOnlyByQuarters()
    {
        var document = PdfDocument.Open(Pages().Build("/Root 1 0 R"));
        var update = new PdfIncrementalUpdate(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => update.RotatePage(document.Pages[0], 45));
        Assert.That(update.HasChanges, Is.False);
    }

    // A file saved by an update continues the one it was saved from, and the same file opened again too; another file,
    // or the earlier one read after the later, does not.
    [Test]
    public void AFileSavedByAnUpdate_ContinuesTheOneItWasSavedFrom()
    {
        var original = Pages().Build("/Root 1 0 R");
        var document = PdfDocument.Open(original);
        var update = new PdfIncrementalUpdate(document);
        update.RotatePage(document.Pages[0], 90);
        var saved = PdfDocument.Open(update.Write());
        var other = PdfDocument.Open(Pages("/Rotate 90").Build("/Root 1 0 R"));

        Assert.Multiple(() =>
        {
            Assert.That(saved.Continues(document), Is.True);
            Assert.That(PdfDocument.Open(original).Continues(document), Is.True, "the same bytes");
            Assert.That(document.Continues(saved), Is.False, "the earlier one after the later");
            Assert.That(other.Continues(document), Is.False, "another file");
            Assert.That(saved.Continues(null), Is.False);
        });
    }
}
