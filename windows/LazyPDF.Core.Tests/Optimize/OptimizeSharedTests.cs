using LazyPDF.Core;
using Xunit;

namespace LazyPDF.Core.Tests;

// Resources that something besides the pages names: a form's /DR shares the page's font table, an appearance has no /Subtype.
public class OptimizeSharedTests
{
    private static readonly byte[] Carlito = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "golden", "optimize", "corpus", "Carlito-Regular.ttf"));

    private static OptimizeResult Run(byte[] file, OptimizeOptions options)
    {
        using var document = PdfDocument.Open(file);
        return new PdfOptimizer(document).Run(options);
    }

    private static void SimpleFont(TestPdf pdf, int program = 7)
    {
        var tt = TrueTypeFont.TryParse(Carlito)!;
        string widths = string.Join(' ', Enumerable.Range(32, 95).Select(c => tt.GetAdvance(tt.GlyphForCodePoint(c)) * 1000 / tt.UnitsPerEm));
        pdf.Obj(5, $"<</Type /Font /Subtype /TrueType /BaseFont /Carlito /FirstChar 32 /LastChar 126 /Widths [{widths}] /FontDescriptor 6 0 R /Encoding /WinAnsiEncoding>>");
        pdf.Obj(6, $"<</Type /FontDescriptor /FontName /Carlito /Flags 32 /FontBBox [-200 -300 1200 1000] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 {program} 0 R>>");
        pdf.Stream(program, $"/Filter /FlateDecode /Length1 {Carlito.Length}", TestPdf.Deflate(Carlito));
    }

    private static string Names(PdfDocument document, PdfDictionary? resources, string category) =>
        string.Join(",", (document.Dict(resources, category)?.Entries.Select(e => e.Key) ?? []).Order(StringComparer.Ordinal));

    [Fact]
    public void FormDefaultResourcesSharingThePageFontTableKeepEveryFont()
    {
        byte[] file = OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Hi) Tj ET", "/Font 8 0 R", pdf =>
        {
            pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(6, "<</Type /Font /Subtype /Type1 /BaseFont /Courier>>");
            pdf.Obj(8, "<</F1 5 0 R /Helv 6 0 R>>");
        }, catalogExtra: "/AcroForm <</Fields [] /DR <</Font 8 0 R>> /DA (/Helv 0 Tf 0 g)>>");
        var result = Run(file, OptimizeKit.Off with { PruneResources = true });
        using var after = PdfDocument.Open(result.Bytes);
        Assert.Equal("F1,Helv", Names(after, after.Pages[0].Resources, "Font"));
    }

    [Fact]
    public void ATrueTypeProgramListedInAFormDefaultTableIsNotTrimmed()
    {
        byte[] file = OptimizeKit.Build("BT /F1 18 Tf 10 100 Td (Hello) Tj ET", "/Font 8 0 R", pdf =>
        {
            SimpleFont(pdf);
            pdf.Obj(8, "<</F1 5 0 R>>");
        }, catalogExtra: "/AcroForm <</Fields [] /DR <</Font 8 0 R>> /DA (/F1 0 Tf 0 g)>>");
        var result = Run(file, OptimizeKit.Off with { SubsetFonts = true });
        Assert.Equal(0, result.Steps.Single(s => s.Kind == OptimizeStepKind.SubsetFonts).Count);
        Assert.True(result.Notes.Count > 0);
    }

    [Fact]
    public void AnAppearanceWithABoxAndNoSubtypeIsPruned()
    {
        byte[] file = OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Hi) Tj ET", "/Font <</F1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(6, "<</Type /Annot /Subtype /Stamp /Rect [0 0 50 20] /AP <</N 7 0 R>>>>");
            pdf.Stream(7, "/BBox [0 0 50 20] /Resources <</Font <</F1 5 0 R /F2 5 0 R>>>>", "BT /F1 9 Tf 2 2 Td (x) Tj ET");
        }, pageExtra: "/Annots [6 0 R]");
        var result = Run(file, OptimizeKit.Off with { PruneResources = true });
        using var after = PdfDocument.Open(result.Bytes);
        var annotation = (PdfDictionary)after.Resolve(after.Array(after.Pages[0].Dictionary, "Annots")!.Items[0])!;
        var form = (PdfStream)after.Resolve(after.Dict(annotation, "AP")!["N"])!;
        Assert.Equal("F1", Names(after, after.Dict(form.Dictionary, "Resources"), "Font"));
    }

    [Fact]
    public void ACompositeFontWithAnUnreadableGlyphMapIsNotTrimmed()
    {
        var tt = TrueTypeFont.TryParse(Carlito)!;
        string cids = string.Concat("Hello".Select(c => tt.GlyphForCodePoint(c).ToString("X4")));
        byte[] file = OptimizeKit.Build($"BT /F1 18 Tf 10 100 Td <{cids}> Tj ET", "/Font <</F1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /Font /Subtype /Type0 /BaseFont /Carlito /Encoding /Identity-H /DescendantFonts [8 0 R]>>");
            pdf.Obj(8, "<</Type /Font /Subtype /CIDFontType2 /BaseFont /Carlito /CIDSystemInfo <</Registry (Adobe) /Ordering (Identity) /Supplement 0>> /FontDescriptor 6 0 R /CIDToGIDMap 9 0 R /DW 600>>");
            pdf.Obj(6, "<</Type /FontDescriptor /FontName /Carlito /Flags 32 /FontBBox [-200 -300 1200 1000] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 7 0 R>>");
            pdf.Stream(7, $"/Filter /FlateDecode /Length1 {Carlito.Length}", TestPdf.Deflate(Carlito));
            pdf.Stream(9, "/Filter /FlateDecode", "this is not deflate data");
        });
        var result = Run(file, OptimizeKit.Off with { SubsetFonts = true });
        Assert.Equal(0, result.Steps.Single(s => s.Kind == OptimizeStepKind.SubsetFonts).Count);
    }
}
