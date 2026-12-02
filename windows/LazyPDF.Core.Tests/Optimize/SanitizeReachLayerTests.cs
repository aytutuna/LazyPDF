using LazyPDF.Core;
using Xunit;

namespace LazyPDF.Core.Tests;

// Hidden layers in content nobody paints, an appearance on a hidden layer, and a stream that cannot be read.
public class SanitizeReachLayerTests
{
    private const string Catalog = "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>>";

    private static byte[] Layered(string page, Action<TestPdf> more, string content = "BT /F1 12 Tf 10 100 Td (FIRSTOP) Tj ET") =>
        OptimizeKit.Build(content, "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (Hidden)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            more(pdf);
        }, pageExtra: page, catalogExtra: Catalog);

    private static SanitizeResult Run(byte[] file)
    {
        using var document = PdfDocument.Open(file);
        return new PdfSanitizer(document).Run(new SanitizeOptions());
    }

    [Fact]
    public void HiddenContentInFormsNobodyPaintsGoesToo()
    {
        byte[] file = Layered("/Annots [20 0 R]", pdf =>
        {
            pdf.Obj(20, "<</Type /Annot /Subtype /Watermark /Rect [0 0 20 20] /AP <</N 21 0 R /D 22 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 20 20]", "BT (SHOWN) Tj ET");
            pdf.Stream(22, "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources <</Properties <</L 5 0 R>>>>", "/OC /L BDC BT (MARKERPRESSED) Tj ET EMC BT (PRESSEDSHOWN) Tj ET");
            pdf.Obj(23, "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [1 0 0 1 0 0] /CharProcs <</a 24 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10] /Resources <</Properties <</L 5 0 R>>>>>>");
            pdf.Stream(24, "", "10 0 d0 /OC /L BDC 0 0 5 5 re f EMC MARKERGLYPH");
            pdf.Obj(25, "<</Type /Pages2 /X 23 0 R>>");
        });
        Assert.True(OptimizeKit.Everywhere(file, "MARKERPRESSED"));
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERPRESSED"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "PRESSEDSHOWN"));
    }

    [Fact]
    public void AnAppearanceOnAHiddenLayerTakesItsAnnotationAndLeavesThePageAlone()
    {
        byte[] file = Layered("/Annots [20 0 R 25 0 R]", pdf =>
        {
            pdf.Obj(20, "<</Type /Annot /Subtype /Watermark /Rect [0 0 20 20] /AP <</N 21 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /OC 5 0 R", "BT (MARKERAPPEARANCE) Tj ET");
            pdf.Obj(25, "<</Type /Annot /Subtype /Watermark /Rect [30 0 50 20] /AP <</N 26 0 R>>>>");
            pdf.Stream(26, "/Type /XObject /Subtype /Form /BBox [0 0 20 20]", "BT (KEPTAPPEARANCE) Tj ET");
        });
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERAPPEARANCE"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "KEPTAPPEARANCE"));
        Assert.Contains("FIRSTOP", OptimizeKit.EngineText(result.Bytes));
        using var after = PdfDocument.Open(result.Bytes);
        Assert.Single(after.Array(after.Pages[0].Dictionary, "Annots")!.Items);
    }

    [Fact]
    public void AStreamThatCannotBeReadStopsTheCleanUpAndTheScanStillCounts()
    {
        byte[] file = Layered("/Annots [20 0 R]", pdf =>
        {
            pdf.Obj(20, "<</Type /Annot /Subtype /Watermark /Rect [0 0 20 20] /AP <</N 21 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Filter /FlateDecode", "this is not deflate data");
        });
        using var document = PdfDocument.Open(file);
        Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions()));
        Assert.Equal(1, SanitizeKit.Count(new PdfSanitizer(document).Scan(), SanitizeItem.HiddenLayers));
    }

    [Fact]
    public void ADefaultValueOnAWidgetOfAFieldGoes()
    {
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf =>
        {
            pdf.Obj(20, "<</T (p) /FT /Tx /V (MARKERPARENTV) /Kids [21 0 R]>>");
            pdf.Obj(21, "<</Type /Annot /Subtype /Widget /Parent 20 0 R /Rect [10 100 150 120] /P 3 0 R /DV (MARKERKIDDV)>>");
        }, pageExtra: "/Annots [21 0 R]", catalogExtra: "/AcroForm <</Fields [20 0 R]>>");
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERKIDDV"));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERPARENTV"));
    }
}
