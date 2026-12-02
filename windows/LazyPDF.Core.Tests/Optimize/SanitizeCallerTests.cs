using LazyPDF.Core;
using Xunit;

namespace LazyPDF.Core.Tests;

// Names that two pages use for different things, a glyph that draws a picture by name, a push button with a hidden pressed look and
// a page content stream that cannot be read.
public class SanitizeCallerTests
{
    private const string Catalog = "/OCProperties <</OCGs [5 0 R 6 0 R] /D <</OFF [5 0 R]>>>>";
    private const string Form = "/Type /XObject /Subtype /Form /BBox [0 0 50 50]";

    private static byte[] TwoPages(string page1, string page2, string content2, Action<TestPdf> more)
    {
        var pdf = new TestPdf();
        pdf.Obj(1, $"<</Type /Catalog /Pages 2 0 R {Catalog}>>");
        pdf.Obj(2, "<</Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200]>>");
        pdf.Obj(3, $"<</Type /Page /Parent 2 0 R /Contents 10 0 R /Resources <</Properties <</oc1 5 0 R>> /XObject <</Im0 12 0 R {page1}>>>>>>");
        pdf.Obj(4, $"<</Type /Page /Parent 2 0 R /Contents 11 0 R /Resources <</Properties <</oc1 6 0 R>> /XObject <</Im0 13 0 R {page2}>>>>>>");
        pdf.Obj(5, "<</Type /OCG /Name (Hidden)>>");
        pdf.Obj(6, "<</Type /OCG /Name (Shown)>>");
        pdf.Stream(10, "", "/OC /oc1 BDC BT (MARKERPAGEONE) Tj ET EMC q 10 0 0 10 0 0 cm /Im0 Do Q");
        pdf.Stream(11, "", content2);
        pdf.Stream(12, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /OC 5 0 R", "H");
        pdf.Stream(13, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "V");
        more(pdf);
        return pdf.Finish();
    }

    private static SanitizeResult Run(byte[] file)
    {
        using var document = PdfDocument.Open(file);
        return new PdfSanitizer(document).Run(new SanitizeOptions());
    }

    [Fact]
    public void AFormWithoutResourcesFollowsThePageThatDrawsIt()
    {
        byte[] file = TwoPages("", "/Fm0 14 0 R", "q /Fm0 Do Q", pdf =>
            pdf.Stream(14, Form, "/OC /oc1 BDC BT (FORMSHOWN) Tj ET EMC q 5 0 0 5 0 0 cm /Im0 Do Q"));
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERPAGEONE"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "FORMSHOWN"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "5 0 0 5 0 0 cm /Im0 Do"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "\nstream\nV\n"));
    }

    [Fact]
    public void AFormWithoutResourcesDrawnWhereTheLayerIsHiddenIsCut()
    {
        byte[] file = TwoPages("/Fm0 14 0 R", "", "BT (PAGETWOSHOWN) Tj ET", pdf =>
        {
            pdf.Stream(14, Form, "/OC /oc1 BDC BT (MARKERFORM) Tj ET EMC BT (FORMKEPT) Tj ET");
            pdf.Stream(10, "", "q /Fm0 Do Q");
        });
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERFORM"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "FORMKEPT"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "PAGETWOSHOWN"));
    }

    [Fact]
    public void AFormWithoutResourcesDrawnWhereANameMeansBothStopsTheCleanUp()
    {
        byte[] file = TwoPages("/Fm0 14 0 R", "/Fm0 14 0 R", "q /Fm0 Do Q", pdf =>
            pdf.Stream(14, Form, "/OC /oc1 BDC BT (SHAREDFORM) Tj ET EMC"));
        using var document = PdfDocument.Open(file);
        var error = Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions()));
        Assert.Contains("the same name means a hidden layer and where it does not", error.Message);
        Assert.DoesNotContain("  ", error.Message);
    }

    [Fact]
    public void APictureDrawnByAFormWithoutResourcesIsJudgedByItsCaller()
    {
        byte[] file = TwoPages("/Fm0 14 0 R", "/Fm1 15 0 R", "q /Fm1 Do Q", pdf =>
        {
            pdf.Stream(10, "", "q /Fm0 Do Q");
            pdf.Stream(14, Form, "q 5 0 0 5 0 0 cm /Im0 Do Q BT (FORMONE) Tj ET");
            pdf.Stream(15, Form, "q 5 0 0 5 0 0 cm /Im0 Do Q BT (FORMTWO) Tj ET");
        });
        var result = Run(file);
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "FORMONE") && OptimizeKit.Everywhere(result.Bytes, "FORMTWO"));
        string text = System.Text.Encoding.Latin1.GetString(result.Bytes);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(text, "/Im0 Do").Count);
    }

    [Fact]
    public void AGlyphThatDrawsAPictureByNameFollowsThePagesThatUseTheFont()
    {
        const string font = "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [1 0 0 1 0 0] /CharProcs <</a 21 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10]>>";
        const string procedure = "10 0 d0 q 5 0 0 5 0 0 cm /Im0 Do Q MARKERGLYPH";
        byte[] only2 = TwoPages("", "/Fm9 16 0 R", "BT /F1 12 Tf (a) Tj ET", pdf =>
        {
            pdf.Obj(15, font);
            pdf.Stream(21, "", procedure);
            pdf.Stream(16, Form, "");
        });
        string text = System.Text.Encoding.Latin1.GetString(only2).Replace("/Fm9 16 0 R>>", "/Fm9 16 0 R>> /Font <</F1 15 0 R>>");
        var result = Run(System.Text.Encoding.Latin1.GetBytes(text));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "5 0 0 5 0 0 cm /Im0 Do"));
        string both = text.Replace("/Im0 12 0 R >>", "/Im0 12 0 R >> /Font <</F1 15 0 R>>").Replace("/Im0 12 0 R>>", "/Im0 12 0 R>> /Font <</F1 15 0 R>>");
        using var document = PdfDocument.Open(System.Text.Encoding.Latin1.GetBytes(both));
        Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions()));
    }

    [Fact]
    public void AButtonKeepsItsShownAppearanceWhenOnlyItsPressedOneIsHidden()
    {
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (Hidden)>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (go) /Rect [0 0 40 20] /P 3 0 R /AP <</N 21 0 R /D 22 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 40 20]", "BT (BUTTONSHOWN) Tj ET");
            pdf.Stream(22, "/Type /XObject /Subtype /Form /BBox [0 0 40 20] /OC 5 0 R", "BT (MARKERPRESSEDLOOK) Tj ET");
        }, pageExtra: "/Annots [20 0 R]", catalogExtra: "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>> /AcroForm <</Fields [20 0 R]>>");
        var result = Run(file);
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "BUTTONSHOWN"));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERPRESSEDLOOK"));
        using var after = PdfDocument.Open(result.Bytes);
        Assert.Single(after.Array(after.Pages[0].Dictionary, "Annots")!.Items);
    }

    [Fact]
    public void APageWithAContentStreamThatCannotBeReadStopsTheCleanUp()
    {
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (Hidden)>>");
            pdf.Stream(30, "/Filter /FlateDecode", "this is not deflate data");
        }, contents: "[4 0 R 30 0 R]", catalogExtra: "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>>");
        using var document = PdfDocument.Open(file);
        Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions()));
    }

    private const string Layer = "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>>";

    private static byte[] Layered(string content, string resources, Action<TestPdf> more, string pageExtra = "") =>
        OptimizeKit.Build(content, resources, pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (Hidden)>>");
            more(pdf);
        }, pageExtra: pageExtra, catalogExtra: Layer);

    [Fact]
    public void ASoftMaskGroupRunsInTheResourcesOfThePageThatSetsIt()
    {
        byte[] file = Layered("/GS0 gs 0 0 10 10 re f", "/Properties <</oc1 5 0 R>> /ExtGState <</GS0 <</Type /ExtGState /SMask <</Type /Mask /S /Luminosity /G 30 0 R>>>>>>",
            pdf => pdf.Stream(30, "/Type /XObject /Subtype /Form /BBox [0 0 50 50]", "/OC /oc1 BDC BT (MARKERSMASK) Tj ET EMC BT (SMASKKEPT) Tj ET"));
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERSMASK"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "SMASKKEPT"));
    }

    [Fact]
    public void AnIconOfAWidgetRunsInTheResourcesOfThePage()
    {
        byte[] file = Layered("BT (page) Tj ET", "/Properties <</oc1 5 0 R>>", pdf =>
        {
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (go) /Rect [0 0 40 20] /P 3 0 R /MK <</I 31 0 R>>>>");
            pdf.Stream(31, "/Type /XObject /Subtype /Form /BBox [0 0 40 20]", "/OC /oc1 BDC BT (MARKERICON) Tj ET EMC BT (ICONKEPT) Tj ET");
        }, "/Annots [20 0 R]");
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERICON"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "ICONKEPT"));
    }

    [Fact]
    public void AGlyphOfAFontNamedByAGraphicsStateRunsInTheResourcesThatListTheState()
    {
        byte[] file = Layered("/GS1 gs BT (a) Tj ET q 1 0 0 1 0 0 cm /Im0 Do Q", "/Properties <</oc1 5 0 R>> /XObject <</Im0 12 0 R>> /ExtGState <</GS1 <</Type /ExtGState /Font [16 0 R 12]>>>>", pdf =>
        {
            pdf.Obj(16, "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [1 0 0 1 0 0] /CharProcs <</a 21 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10]>>");
            pdf.Stream(21, "", "10 0 d0 q 5 0 0 5 0 0 cm /Im0 Do Q MARKERGLYPHTEXT");
            pdf.Stream(12, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /OC 5 0 R", "H");
        });
        var result = Run(file);
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "5 0 0 5 0 0 cm /Im0 Do"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "MARKERGLYPHTEXT"));
    }

    [Fact]
    public void AStreamNobodyUsesIsNeverTakenForVisible()
    {
        byte[] file = Layered("BT (page) Tj ET", "/Properties <</oc1 5 0 R>>", pdf =>
            pdf.Stream(40, "/Type /XObject /Subtype /Form /BBox [0 0 50 50]", "/OC /oc1 BDC BT (MARKERLOST) Tj ET EMC"), "/PieceInfo <</App <</Data 40 0 R>>>>");
        using var document = PdfDocument.Open(file);
        var error = Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions()));
        Assert.Contains("no page, form or font is known to use", error.Message);
        Assert.DoesNotContain("  ", error.Message);
    }

    [Fact]
    public void AScanOfAFileWithAnUnreadableFormStillCountsTheInvisibleText()
    {
        byte[] file = OptimizeKit.Build("BT 3 Tr /F1 12 Tf 10 100 Td (MARKEROCR) Tj ET q /Fm0 Do Q", "/Font <</F1 8 0 R>> /XObject <</Fm0 9 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, "/Type /XObject /Subtype /Form /BBox [0 0 50 50] /Filter /FlateDecode", "this is not deflate data");
        });
        using var document = PdfDocument.Open(file);
        Assert.Equal(1, SanitizeKit.Count(new PdfSanitizer(document).Scan(), SanitizeItem.InvisibleText));
        Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions { InvisibleText = true }));
    }

    [Fact]
    public void ContentPartsThatInflateStayUnderTheCapHoweverOftenOneIsNamed()
    {
        byte[] big = TestPdf.Deflate(new byte[90 << 20]);
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (Hidden)>>");
            pdf.Stream(30, "/Filter /FlateDecode", big);
        }, contents: "[30 0 R 30 0 R 30 0 R 30 0 R]", catalogExtra: Layer);
        using var document = PdfDocument.Open(file);
        Assert.Throws<PdfReadException>(() => new PdfSanitizer(document).Run(new SanitizeOptions()));
    }
}
