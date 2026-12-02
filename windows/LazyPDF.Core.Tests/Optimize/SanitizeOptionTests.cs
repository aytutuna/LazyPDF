using LazyPDF.Core;
using Xunit;

namespace LazyPDF.Core.Tests;

// The kinds that are off unless asked for: hidden text, bookmark titles, alternative text, tooltips and choices, page labels
// and layer names.
public class SanitizeOptionTests
{
    private sealed class Spy : ContentVisitor
    {
        public readonly List<(string Text, double Left, double Bottom)> Glyphs = [];

        public override void ShowGlyph(ContentContext context, in GlyphInfo glyph) =>
            Glyphs.Add((glyph.Unicode ?? "?", Math.Round(glyph.Bounds.Left, 3), Math.Round(glyph.Bounds.Bottom, 3)));
    }

    private static List<(string Text, double Left, double Bottom)> Glyphs(byte[] file, int page = 0)
    {
        using var document = PdfDocument.Open(file);
        var spy = new Spy();
        new ContentInterpreter(document).Run(document.Pages[page], spy);
        return spy.Glyphs;
    }

    private static SanitizeResult Run(byte[] file, SanitizeOptions options)
    {
        using var document = PdfDocument.Open(file);
        return new PdfSanitizer(document).Run(options);
    }

    private static byte[] OnePage(string content, Action<TestPdf> more) =>
        OptimizeKit.Build(content, "/Font <</F1 8 0 R>> /XObject <</Im0 9 0 R /Fm0 10 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "H");
            more(pdf);
        });

    [Fact]
    public void HiddenTextGoesAndTheTextAfterItKeepsItsPlace()
    {
        byte[] file = OnePage("BT /F1 12 Tf 10 100 Td 1 g (MARKERWHITE) Tj 0 g (AFTERWHITE) Tj ET BT /F1 12 Tf 14 TL 10 60 Td 1 g (MARKERQUOTE) ' 0 g (AFTERQUOTE) Tj ET " +
            "BT /F1 12 Tf 10 30 Td 1 g [(MARKERKERN) -300 (MORE)] TJ 0 g (AFTERKERN) Tj ET", _ => { });
        var result = Run(file, new SanitizeOptions { HiddenText = true });
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERWHITE"));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERQUOTE"));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERKERN"));
        Assert.Equal(3, SanitizeKit.Count(result.Removed, SanitizeItem.HiddenText));
        var before = Glyphs(file);
        var after = Glyphs(result.Bytes);
        foreach (string word in new[] { "AFTERWHITE", "AFTERQUOTE", "AFTERKERN" })
        {
            string Take(List<(string Text, double Left, double Bottom)> glyphs)
            {
                for (int i = 0; i + word.Length <= glyphs.Count; i++)
                {
                    if (string.Concat(glyphs.Skip(i).Take(word.Length).Select(g => g.Text)) == word) return string.Join(";", glyphs.Skip(i).Take(word.Length).Select(g => $"{g.Text}{g.Left},{g.Bottom}"));
                }
                return "missing";
            }
            Assert.NotEqual("missing", Take(before));
            Assert.Equal(Take(before), Take(after));
        }
        Assert.Contains("AFTERWHITE", OptimizeKit.EngineText(result.Bytes));
    }

    [Fact]
    public void AFormDrawnTwiceKeepsTheTextAfterItsHiddenShowInPlace()
    {
        byte[] file = OptimizeKit.Build("q 1 0 0 1 10 100 cm /Fm0 Do Q q 1 0 0 1 10 40 cm /Fm0 Do Q", "/Font <</F1 8 0 R>> /XObject <</Fm0 10 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(10, "/Type /XObject /Subtype /Form /BBox [0 0 300 50] /Resources <</Font <</F1 8 0 R>>>>", "BT /F1 12 Tf 0 0 Td 1 g (MARKERFORM) Tj 0 g (AFTERFORM) Tj ET");
        });
        var result = Run(file, new SanitizeOptions { HiddenText = true });
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERFORM"));
        var before = Glyphs(file);
        var after = Glyphs(result.Bytes);
        Assert.Equal(before.Count - 2 * "MARKERFORM".Length, after.Count);
        Assert.Equal(before.Skip(10).Take(9).Select(g => g.Left), after.Take(9).Select(g => g.Left));
        Assert.Equal(before.Skip(29).Take(9).Select(g => g.Left), after.Skip(9).Take(9).Select(g => g.Left));
    }

    [Fact]
    public void ARunOfTextPastTheGlyphCapIsNotJudged()
    {
        byte[] file = OnePage("BT /F1 1 Tf 1 g 10 100 Td (" + new string('a', 100_001) + ") Tj 0 g (MARKERLATE) Tj ET", _ => { });
        var result = Run(file, new SanitizeOptions { HiddenText = true });
        Assert.Equal(0, SanitizeKit.Count(result.Removed, SanitizeItem.HiddenText));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "MARKERLATE"));
    }

    [Fact]
    public void TextThatIsOnlyPartlyHiddenOrHiddenInOnlyOnePlaceStays()
    {
        // Half of the first show is under a picture; the form is white on blank on page 1 and on black on page 2.
        var pdf = new TestPdf();
        pdf.Obj(1, "<</Type /Catalog /Pages 2 0 R>>");
        pdf.Obj(2, "<</Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200]>>");
        pdf.Obj(3, "<</Type /Page /Parent 2 0 R /Contents 10 0 R /Resources <</Font <</F1 8 0 R>> /XObject <</Fm0 12 0 R /Im0 9 0 R>>>>>>");
        pdf.Obj(4, "<</Type /Page /Parent 2 0 R /Contents 11 0 R /Resources <</Font <</F1 8 0 R>> /XObject <</Fm0 12 0 R>>>>>>");
        pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
        pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "H");
        pdf.Stream(10, "", "BT /F1 12 Tf 10 100 Td (MARKERHALFCOVER) Tj ET q 60 0 0 20 5 95 cm /Im0 Do Q q /Fm0 Do Q");
        pdf.Stream(11, "", "0 g 0 0 200 200 re f q /Fm0 Do Q");
        pdf.Stream(12, "/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources <</Font <</F1 8 0 R>>>>", "BT /F1 12 Tf 10 150 Td 1 g (MARKERFORMWHITE) Tj ET");
        var result = Run(pdf.Finish(), new SanitizeOptions { HiddenText = true });
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "MARKERHALFCOVER"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "MARKERFORMWHITE"));
        Assert.Equal(0, SanitizeKit.Count(result.Removed, SanitizeItem.HiddenText));
        Assert.Equal(2, SanitizeKit.Count(result.Kept, SanitizeItem.HiddenText));
    }

    [Fact]
    public void BookmarkTitlesBecomeEmptyAndTheTreeStays()
    {
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf =>
        {
            pdf.Obj(20, "<</Type /Outlines /First 21 0 R /Last 22 0 R /Count 3>>");
            pdf.Obj(21, "<</Title (MARKERONE) /Parent 20 0 R /Next 22 0 R /First 23 0 R /Last 23 0 R /Count 1 /Dest [3 0 R /Fit]>>");
            pdf.Obj(22, "<</Title (MARKERTWO) /Parent 20 0 R /Prev 21 0 R /Dest [3 0 R /Fit]>>");
            pdf.Obj(23, "<</Title (MARKERTHREE) /Parent 21 0 R /Dest [3 0 R /Fit]>>");
        }, catalogExtra: "/Outlines 20 0 R");
        var result = Run(file, new SanitizeOptions { OutlineTitles = true });
        Assert.Equal(3, SanitizeKit.Count(result.Removed, SanitizeItem.OutlineTitles));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKER"));
        using var after = PdfDocument.Open(result.Bytes);
        var first = after.Dict(after.Dict(after.Catalog, "Outlines"), "First")!;
        Assert.NotNull(after.Dict(first, "First"));
        Assert.NotNull(after.Dict(first, "Next"));
        Assert.Equal("", PdfText.Read(after, first, "Title"));
    }

    [Fact]
    public void AChoiceListKeepsWhatTheFieldHoldsAndTooltipsGo()
    {
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf =>
        {
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (combo) /TU (MARKERTIP) /Opt [[(a) (DISPLAYA)] [(b) (DISPLAYB)] [(c) (DISPLAYC)]] /V (b) /I [1] /TI 1 /Rect [10 150 100 170] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
        }, pageExtra: "/Annots [20 0 R]", catalogExtra: "/AcroForm <</Fields [20 0 R]>>");
        var result = Run(file, new SanitizeOptions { FormHints = true, FormData = false });
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKERTIP"));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "DISPLAYA"));
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "DISPLAYC"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "DISPLAYB"));
        using var after = PdfDocument.Open(result.Bytes);
        var field = PdfForm.Read(after).Find("combo")!;
        Assert.Equal("b", field.Value);
        Assert.Equal(["b"], field.Options.Select(o => o.Export));
    }

    [Fact]
    public void AltTextActualTextPageLabelsAndLayerNamesGo()
    {
        byte[] file = OptimizeKit.Build("/Figure <</Alt (MARKERINLINEALT) /MCID 0 /Lang (en)>> BDC BT (Figure) Tj ET EMC", "/Properties <</L1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYER)>>");
            pdf.Obj(20, "<</Type /StructTreeRoot /K 21 0 R>>");
            pdf.Obj(21, "<</Type /StructElem /S /Figure /Alt (MARKERSTRUCTALT) /ActualText (MARKERACTUAL) /K 0 /Pg 3 0 R>>");
            pdf.Obj(24, "<</Nums [0 <</S /r /P (MARKERLABEL)>>]>>");
        }, catalogExtra: "/StructTreeRoot 20 0 R /PageLabels 24 0 R /OCProperties <</OCGs [5 0 R] /D <</Order [(MARKERGROUP) [5 0 R]]>>>>");
        var result = Run(file, new SanitizeOptions { AltText = true, PageLabels = true, LayerNames = true });
        Assert.False(OptimizeKit.Everywhere(result.Bytes, "MARKER"));
        Assert.Equal(3, SanitizeKit.Count(result.Removed, SanitizeItem.AltText));
        Assert.Equal(1, SanitizeKit.Count(result.Removed, SanitizeItem.PageLabels));
        using var after = PdfDocument.Open(result.Bytes);
        Assert.Equal("Layer 1", PdfLayers.Read(after).Layers.Single().Name);
        // The marked content keeps its other entries.
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "/MCID 0"));
        Assert.True(OptimizeKit.Everywhere(result.Bytes, "/Lang (en)"));
    }

    [Fact]
    public void TheKindsAreOffByDefaultAndStillCounted()
    {
        byte[] file = OptimizeKit.Build("BT (x) Tj ET", "", pdf => pdf.Obj(24, "<</Nums [0 <</S /r>>]>>"), catalogExtra: "/PageLabels 24 0 R");
        using var document = PdfDocument.Open(file);
        Assert.Equal(1, SanitizeKit.Count(new PdfSanitizer(document).Scan(), SanitizeItem.PageLabels));
        var result = new PdfSanitizer(document).Run(new SanitizeOptions());
        Assert.Equal(1, SanitizeKit.Count(result.Kept, SanitizeItem.PageLabels));
        using var after = PdfDocument.Open(result.Bytes);
        Assert.True(after.Catalog.ContainsKey("PageLabels"));
    }
}
