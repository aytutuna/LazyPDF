using System.Security.Cryptography;
using System.Text;
using LazyPDF.Core;

namespace LazyPDF.Core.Tests;

// The corpus of the optimize golden: small files built here, each run through the three presets, and what the engine
// reads back from the result. Read by the Rust port (LazyKit testdata/pdf/optimize). Run with LAZYPDF_WRITE_GOLDEN=1 to
// write the files and the output again; the font is Carlito (OFL), kept beside the files.
internal static class OptimizeCorpusGolden
{
    private static readonly string[] Categories = ["Font", "XObject", "ExtGState", "ColorSpace", "Pattern", "Shading", "Properties"];

    public static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "Tests", "Fixtures", "golden", "optimize", "corpus"));

    private static string Dictionary(int w, int h, string space, int bpc = 8, string extra = "") =>
        $"/Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace {space} /BitsPerComponent {bpc} /Filter /FlateDecode {extra}";

    private static byte[] Lcg(int length, int seed)
    {
        var data = new byte[length];
        uint state = (uint)seed;
        for (int i = 0; i < length; i++)
        {
            state = state * 1664525 + 1013904223;
            data[i] = (byte)(state >> 24);
        }
        return data;
    }

    private static byte[] Blocks(int width, int height, int block)
    {
        var data = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++) data[y * width + x] = ((x / block + y / block) & 1) == 0 ? (byte)255 : (byte)(x / block % 3 == 0 ? 0 : 6);
        }
        return data;
    }

    public static IReadOnlyList<(string Name, byte[] File)> Cases()
    {
        var cases = new List<(string, byte[])>();

        var rgb = OptimizeKit.Gradient(400, 300, 3);
        var gray = Blocks(300, 300, 20);
        var index = new byte[256 * 128];
        for (int i = 0; i < index.Length; i++) index[i] = (byte)(((i % 256) / 16 << 4) | (i / 256 % 16));
        var palette = string.Concat(Enumerable.Range(0, 16).Select(i => $"{i * 16:X2}{255 - i * 16:X2}{i * 8:X2}"));
        var wide = Lcg(200 * 200 * 2, 7);
        cases.Add(("images", OptimizeKit.Build(
            "q 100 0 0 75 10 10 cm /Im0 Do Q q 100 0 0 100 10 100 cm /Im1 Do Q q 50 0 0 50 120 10 cm /Im2 Do Q q 100 0 0 75 10 10 cm /Im3 Do Q q 100 0 0 75 120 100 cm /Im4 Do Q q 50 0 0 50 120 160 cm /Im5 Do Q q 90 0 0 90 0 0 cm /Fm0 Do Q",
            "/XObject <</Im0 5 0 R /Im1 6 0 R /Im2 7 0 R /Im3 8 0 R /Im4 10 0 R /Im5 11 0 R /Im6 12 0 R /Fm0 13 0 R>>",
            pdf =>
            {
                pdf.Stream(5, Dictionary(400, 300, "/DeviceRGB"), TestPdf.Deflate(rgb));
                pdf.Stream(6, Dictionary(300, 300, "/DeviceGray"), TestPdf.Deflate(gray));
                pdf.Stream(7, Dictionary(256, 128, $"[/Indexed /DeviceRGB 15 <{palette}>]", 4), TestPdf.Deflate(index));
                pdf.Stream(8, Dictionary(400, 300, "/DeviceRGB", extra: "/SMask 9 0 R"), TestPdf.Deflate(rgb));
                pdf.Stream(9, Dictionary(400, 300, "/DeviceGray"), TestPdf.Deflate(OptimizeKit.Gradient(400, 300, 1)));
                pdf.Stream(10, Dictionary(400, 300, "/DeviceRGB"), TestPdf.Deflate(rgb));
                pdf.Stream(11, Dictionary(200, 200, "/DeviceGray", 16), TestPdf.Deflate(wide));
                pdf.Stream(12, Dictionary(400, 300, "/DeviceRGB"), TestPdf.Deflate(rgb));
                pdf.Stream(13, "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources <</XObject <</Im0 14 0 R>>>>", "q 100 0 0 100 0 0 cm /Im0 Do Q");
                pdf.Stream(14, Dictionary(300, 300, "/DeviceRGB"), TestPdf.Deflate(OptimizeKit.Gradient(300, 300, 3)));
            })));

        byte[] carlito = File.ReadAllBytes(Path.Combine(Folder(), "Carlito-Regular.ttf"));
        var tt = TrueTypeFont.TryParse(carlito)!;
        string widths = string.Join(' ', Enumerable.Range(32, 95).Select(c => tt.GetAdvance(tt.GlyphForCodePoint(c)) * 1000 / tt.UnitsPerEm));
        string descriptor = $"<</Type /FontDescriptor /FontName /Carlito /Flags 32 /FontBBox [-200 -300 1200 1000] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 7 0 R>>";
        void SimpleFont(TestPdf pdf)
        {
            pdf.Obj(5, $"<</Type /Font /Subtype /TrueType /BaseFont /Carlito /FirstChar 32 /LastChar 126 /Widths [{widths}] /FontDescriptor 6 0 R /Encoding /WinAnsiEncoding>>");
            pdf.Obj(6, descriptor);
            pdf.Stream(7, $"/Filter /FlateDecode /Length1 {carlito.Length}", TestPdf.Deflate(carlito));
        }
        cases.Add(("font-simple", OptimizeKit.Build("BT /F1 18 Tf 10 100 Td (Hello World) Tj ET", "/Font <</F1 5 0 R>>", SimpleFont)));
        cases.Add(("font-unused", OptimizeKit.Build("BT /F1 18 Tf 10 100 Td (Hello) Tj ET", "/Font <</F1 5 0 R /F2 8 0 R>>", pdf =>
        {
            SimpleFont(pdf);
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
        })));
        string cids = string.Concat("Hello".Select(c => tt.GlyphForCodePoint(c).ToString("X4")));
        cases.Add(("font-composite", OptimizeKit.Build($"BT /F1 18 Tf 10 100 Td <{cids}> Tj ET", "/Font <</F1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /Font /Subtype /Type0 /BaseFont /Carlito /Encoding /Identity-H /DescendantFonts [8 0 R]>>");
            pdf.Obj(8, "<</Type /Font /Subtype /CIDFontType2 /BaseFont /Carlito /CIDSystemInfo <</Registry (Adobe) /Ordering (Identity) /Supplement 0>> /FontDescriptor 6 0 R /CIDToGIDMap /Identity /DW 600>>");
            pdf.Obj(6, descriptor);
            pdf.Stream(7, $"/Filter /FlateDecode /Length1 {carlito.Length}", TestPdf.Deflate(carlito));
        })));
        // The same font listed under the form's /DR as well: the program must stay whole.
        cases.Add(("font-form-dr", OptimizeKit.Build("BT /F1 18 Tf 10 100 Td (Hello) Tj ET", "/Font <</F1 5 0 R>>", SimpleFont, catalogExtra: "/AcroForm <</Fields [] /DR <</Font <</F1 5 0 R>>>>>>")));

        var text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("BT /F1 12 Tf 10 100 Td (Streams of every kind) Tj ET\n", 40)));
        cases.Add(("streams", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Visible) Tj ET", "/Font <</F1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(6, "/Filter /FlateDecode", TestPdf.Deflate(text));
            pdf.Stream(7, "/Filter /ASCIIHexDecode", string.Concat(text.Select(b => b.ToString("X2"))) + ">");
            pdf.Stream(8, "/Filter [/ASCIIHexDecode /FlateDecode]", string.Concat(TestPdf.Deflate(text).Select(b => b.ToString("X2"))) + ">");
            pdf.Stream(9, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", TestPdf.Deflate(text));
            pdf.Obj(10, "<</Type /Annot /Subtype /Stamp /Rect [0 0 10 10] /AP <</N 6 0 R>>>>");
            pdf.Obj(11, "<</Type /Annot /Subtype /Stamp /Rect [0 0 10 10] /AP <</N 7 0 R>>>>");
            pdf.Obj(13, "<</Type /Annot /Subtype /Stamp /Rect [0 0 10 10] /AP <</N 8 0 R>>>>");
            pdf.Obj(14, "<</Type /Annot /Subtype /Stamp /Rect [0 0 10 10] /AP <</N 9 0 R>>>>");
        }, pageExtra: "/Annots [10 0 R 11 0 R 13 0 R 14 0 R]", catalogExtra: "/Metadata 9 0 R")));

        cases.Add(("resources", OptimizeKit.Build(
            "BT /F1 12 Tf 10 100 Td (Used) Tj ET /GS1 gs /Cs1 cs 1 g /Im1 Do",
            "/Font <</F1 5 0 R /F9 5 0 R>> /ExtGState <</GS1 8 0 R /GS2 8 0 R>> /ColorSpace <</Cs1 [/CalGray <</WhitePoint [0.95 1 1.09]>>] /Cs2 /DeviceRGB /DefaultRGB /DeviceRGB>> /XObject <</Im1 6 0 R /Im2 6 0 R>> /Pattern <</P1 9 0 R>> /Properties <</MC0 8 0 R>>",
            pdf =>
            {
                pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(6, Dictionary(2, 2, "/DeviceGray"), TestPdf.Deflate([1, 2, 3, 4]));
                pdf.Obj(8, "<</Type /ExtGState /CA 0.5>>");
                pdf.Obj(9, "<</PatternType 2 /Shading <</ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 1 1] /Function <</FunctionType 2 /Domain [0 1] /N 1>>>>>>");
            })));
        cases.Add(("duplicates", OptimizeKit.Build(
            "BT /F1 12 Tf 10 100 Td (A) Tj /F2 12 Tf (B) Tj ET q 20 0 0 20 0 0 cm /Im1 Do /Im2 Do Q",
            "/Font <</F1 5 0 R /F2 6 0 R>> /XObject <</Im1 7 0 R /Im2 8 0 R>>",
            pdf =>
            {
                pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica /FirstChar 0 /LastChar 1 /Widths [500 500]>>");
                pdf.Obj(6, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica /FirstChar 0 /LastChar 1 /Widths [500 500]>>");
                pdf.Stream(7, Dictionary(2, 2, "/DeviceGray"), TestPdf.Deflate([9, 8, 7, 6]));
                pdf.Stream(8, Dictionary(2, 2, "/DeviceGray"), TestPdf.Deflate([9, 8, 7, 6]));
            })));
        cases.Add(("strip", OptimizeKit.Build(
            "BT /F1 12 Tf 10 100 Td (Strip) Tj ET q 20 0 0 20 0 0 cm /Im1 Do Q",
            "/Font <</F1 5 0 R>> /XObject <</Im1 6 0 R>>",
            pdf =>
            {
                pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(6, Dictionary(2, 2, "/DeviceGray", extra: "/ACME_Tag (x) /GTS_Keep (y) /LastModified (D:20260101000000Z) /PieceInfo <</App <</Data (p)>>>>"), TestPdf.Deflate([1, 2, 3, 4]));
                pdf.Obj(7, "<</Type /XObject /Subtype /Image>>");
            }, pageExtra: "/Thumb 6 0 R /PieceInfo <</App <</Data (q)>>>> /ACME_Page (z) /LastModified (D:20260101000000Z)", catalogExtra: "/PieceInfo <</App <</Data (r)>>>> /Co_Private (z) /LastModified (D:20260101000000Z)")));

        void Helvetica(TestPdf pdf, int number = 5) => pdf.Obj(number, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
        // Two pages that inherit one resource dictionary from the page tree: each keeps what the other uses.
        {
            var pdf = new TestPdf();
            pdf.Obj(1, "<</Type /Catalog /Pages 2 0 R>>");
            pdf.Obj(2, "<</Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] /Resources <</Font <</F1 5 0 R /F2 6 0 R /F3 7 0 R>> /XObject <</Im1 8 0 R /Im2 8 0 R>>>>>>");
            pdf.Obj(3, "<</Type /Page /Parent 2 0 R /Contents 9 0 R>>");
            pdf.Obj(4, "<</Type /Page /Parent 2 0 R /Contents 10 0 R>>");
            Helvetica(pdf);
            pdf.Obj(6, "<</Type /Font /Subtype /Type1 /BaseFont /Courier>>");
            pdf.Obj(7, "<</Type /Font /Subtype /Type1 /BaseFont /Times-Roman>>");
            pdf.Stream(8, Dictionary(2, 2, "/DeviceGray"), TestPdf.Deflate([1, 2, 3, 4]));
            pdf.Stream(9, "", "BT /F1 12 Tf 10 100 Td (One) Tj ET q 10 0 0 10 0 0 cm /Im1 Do Q");
            pdf.Stream(10, "", "BT /F2 12 Tf 10 100 Td (Two) Tj ET");
            cases.Add(("inherited", pdf.Finish()));
        }
        // The form's default resources share the page's font table.
        cases.Add(("dr-shared", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Hi) Tj ET", "/Font 8 0 R", pdf =>
        {
            Helvetica(pdf);
            pdf.Obj(6, "<</Type /Font /Subtype /Type1 /BaseFont /Courier>>");
            pdf.Obj(8, "<</F1 5 0 R /Helv 6 0 R>>");
        }, catalogExtra: "/AcroForm <</Fields [] /DR <</Font 8 0 R>> /DA (/Helv 0 Tf 0 g)>>")));
        cases.Add(("appearance-bare", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Hi) Tj ET", "/Font <</F1 5 0 R>>", pdf =>
        {
            Helvetica(pdf);
            pdf.Obj(6, "<</Type /Annot /Subtype /Stamp /Rect [0 0 50 20] /AP <</N 7 0 R>>>>");
            pdf.Stream(7, "/BBox [0 0 50 20] /Resources <</Font <</F1 5 0 R /F2 5 0 R>>>>", "BT /F1 9 Tf 2 2 Td (x) Tj ET");
        }, pageExtra: "/Annots [6 0 R]")));
        // A Type 3 font runs its glyphs in resources of its own.
        cases.Add(("type3", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (a) Tj ET", "/Font <</F1 5 0 R /F2 6 0 R>> /ExtGState <</G1 8 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [0.1 0 0 0.1 0 0] /CharProcs <</a 7 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10] /Resources <</XObject <</Im1 9 0 R /Im2 9 0 R>>>>>>");
            Helvetica(pdf, 6);
            pdf.Stream(7, "", "10 0 0 0 10 10 d1 q 10 0 0 10 0 0 cm /Im1 Do Q");
            pdf.Obj(8, "<</Type /ExtGState /CA 0.5>>");
            pdf.Stream(9, Dictionary(300, 300, "/DeviceGray"), TestPdf.Deflate(Blocks(300, 300, 20)));
        })));
        // Three pages, a picture shared between two at different sizes (the larger use decides) and one used once.
        {
            var pdf = new TestPdf();
            pdf.Obj(1, "<</Type /Catalog /Pages 2 0 R>>");
            pdf.Obj(2, "<</Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 200 200]>>");
            pdf.Obj(3, "<</Type /Page /Parent 2 0 R /Contents 6 0 R /Resources <</XObject <</Im1 9 0 R>> /Font <</F1 8 0 R>>>>>>");
            pdf.Obj(4, "<</Type /Page /Parent 2 0 R /Contents 7 0 R /Resources <</XObject <</Im1 9 0 R /Im2 10 0 R>> /Font <</F1 8 0 R /F2 8 0 R>>>>>>");
            pdf.Obj(5, "<</Type /Page /Parent 2 0 R /Contents [11 0 R 12 0 R] /Resources <</XObject <</Im2 10 0 R>>>>>>");
            pdf.Stream(6, "", "q 100 0 0 100 0 0 cm /Im1 Do Q BT /F1 12 Tf 10 100 Td (A) Tj ET");
            pdf.Stream(7, "", "q 50 0 0 50 0 0 cm /Im1 Do Q q 200 0 0 150 0 0 cm /Im2 Do Q BT /F2 12 Tf 10 100 Td (B) Tj ET");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, Dictionary(400, 400, "/DeviceRGB"), TestPdf.Deflate(OptimizeKit.Gradient(400, 400, 3)));
            pdf.Stream(10, Dictionary(300, 300, "/DeviceRGB"), TestPdf.Deflate(OptimizeKit.Gradient(300, 300, 3)));
            pdf.Stream(11, "", "q 100 0 0 100 0 0 cm");
            pdf.Stream(12, "", "/Im2 Do Q");
            cases.Add(("multipage", pdf.Finish()));
        }
        return cases;
    }

    private static IEnumerable<KeyValuePair<string, PdfObject>> Sorted(PdfDictionary? table) =>
        table is null ? [] : table.Entries.OrderBy(e => e.Key, StringComparer.Ordinal);

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()[..16];

    private static string Spell(PdfDocument d, PdfObject? value) => d.Resolve(value) switch
    {
        PdfName name => name.Value,
        PdfArray array => "[" + string.Join(" ", array.Items.Select(i => Spell(d, i))) + "]",
        PdfNumber n => n.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        null => "-",
        _ => "?",
    };

    private static string ImageFacts(PdfDocument d, PdfStream s)
    {
        string data;
        try
        {
            data = Sha(d.Data(s));
        }
        catch (PdfReadException)
        {
            data = "unreadable";
        }
        var dict = s.Dictionary;
        return $"{d.Integer(dict, "Width")}x{d.Integer(dict, "Height")} bpc{d.Integer(dict, "BitsPerComponent")} {Spell(d, dict["ColorSpace"]).Split(' ')[0]} {Spell(d, dict["Filter"])} {data}";
    }

    private static byte[] Contents(PdfDocument d, PdfPage page)
    {
        var all = new List<byte>();
        var contents = d.Resolve(page.Dictionary["Contents"]);
        foreach (var item in contents is PdfArray list ? list.Items : [contents ?? PdfNull.Instance])
        {
            if (d.Resolve(item) is not PdfStream part) continue;
            all.AddRange(d.Data(part));
            all.Add((byte)'\n');
        }
        return [.. all];
    }

    public static IEnumerable<string> Facts(byte[] file)
    {
        using var d = PdfDocument.Open(file);
        yield return $"pages {d.Pages.Count}";
        for (int index = 0; index < d.Pages.Count; index++)
        {
            string at = $"p{index} ";
            var page = d.Pages[index];
            var resources = page.Resources;
            yield return $"{at}contents {Sha(Contents(d, page))}";
            foreach (string category in Categories)
            {
                var table = d.Dict(resources, category);
                if (table is null || table.Count == 0) continue;
                yield return $"{at}res {category} {string.Join(",", table.Entries.Select(e => e.Key).Order(StringComparer.Ordinal))}";
            }
            foreach (var (name, value) in Sorted(d.Dict(resources, "XObject")))
            {
                if (d.Resolve(value) is not PdfStream stream) continue;
                if (d.Name(stream.Dictionary, "Subtype") == "Image")
                {
                    yield return $"{at}image {name} {ImageFacts(d, stream)}";
                    if (d.Resolve(stream.Dictionary["SMask"]) is PdfStream mask) yield return $"{at}mask {name} {ImageFacts(d, mask)}";
                }
                else
                {
                    yield return $"{at}form {name} {Sha(d.Data(stream))}";
                    foreach (var (inner, innerValue) in Sorted(d.Dict(d.Dict(stream.Dictionary, "Resources"), "XObject")))
                    {
                        if (d.Resolve(innerValue) is PdfStream image) yield return $"{at}formimage {inner} {ImageFacts(d, image)}";
                    }
                }
            }
            foreach (var (name, value) in Sorted(d.Dict(resources, "Font")))
            {
                if (d.Resolve(value) is not PdfDictionary font) continue;
                var holder = d.Name(font, "Subtype") == "Type0" ? d.Resolve(d.Array(font, "DescendantFonts")?.Items.FirstOrDefault()) as PdfDictionary : font;
                var program = d.Stream(d.Dict(holder, "FontDescriptor"), "FontFile2");
                string detail = "";
                if (program is not null)
                {
                    var bytes = d.Data(program);
                    detail = $" program {bytes.Length} {Sha(bytes)} length1 {d.Integer(program.Dictionary, "Length1")}";
                }
                if (d.Name(font, "Subtype") == "Type3")
                {
                    var own = d.Dict(font, "Resources");
                    detail = $" type3 {string.Join(",", Sorted(d.Dict(own, "XObject")).Select(e => e.Key))}";
                }
                yield return $"{at}font {name} {d.Name(font, "BaseFont")}{detail}";
            }
            yield return $"{at}page Thumb={page.Dictionary.ContainsKey("Thumb")} PieceInfo={page.Dictionary.ContainsKey("PieceInfo")} Private={page.Dictionary.Entries.Count(e => e.Key.StartsWith("ACME_"))}";
            foreach (var item in d.Array(page.Dictionary, "Annots")?.Items ?? [])
            {
                if (d.Resolve(item) is not PdfDictionary annotation) continue;
                string appearance = "-";
                if (d.Resolve(d.Dict(annotation, "AP")?["N"]) is PdfStream form)
                    appearance = $"{Spell(d, form.Dictionary["Filter"])} Font={Names(d, d.Dict(form.Dictionary, "Resources"), "Font")}";
                yield return $"{at}annot {appearance}";
            }
        }
        yield return $"catalog PieceInfo={d.Catalog.ContainsKey("PieceInfo")} Private={d.Catalog.Entries.Count(e => e.Key.StartsWith("Co_"))} LastModified={d.Catalog.ContainsKey("LastModified")}";
        var form2 = d.Dict(d.Catalog, "AcroForm");
        if (form2 is not null) yield return $"dr Font={Names(d, d.Dict(form2, "DR"), "Font")}";
        int streams = 0;
        foreach (int number in d.ObjectNumbers)
        {
            if (d.Get(number) is PdfStream stream && d.Name(stream.Dictionary, "Type") is not ("XRef" or "ObjStm") && !stream.Dictionary.ContainsKey("Width")) streams++;
        }
        yield return $"objects {streams}";
    }

    private static string Names(PdfDocument d, PdfDictionary? resources, string category) =>
        string.Join(",", Sorted(d.Dict(resources, category)).Select(e => e.Key));

    private static string AppearanceFilter(PdfDocument d, PdfDictionary annotation) =>
        d.Resolve(d.Dict(annotation, "AP")?["N"]) is PdfStream s ? Spell(d, s.Dictionary["Filter"]) : "-";

    public static string Run()
    {
        var output = new StringBuilder();
        foreach (var (name, file) in Cases())
        {
            foreach (var preset in new[] { OptimizePreset.Small, OptimizePreset.Balanced, OptimizePreset.HighQuality })
            {
                using var document = PdfDocument.Open(file);
                var result = new PdfOptimizer(document).Run(OptimizeOptions.For(preset));
                output.Append("> ").Append(name).Append(' ').Append(preset).Append('\n');
                output.Append("< steps ").Append(string.Join(" ", result.Steps.Select(s => $"{s.Kind}={s.Count}"))).Append('\n');
                output.Append("< notes ").Append(result.Notes.Count).Append('\n');
                output.Append("< smaller ").Append(result.SizeAfter < result.SizeBefore).Append('\n');
                foreach (string fact in Facts(result.Bytes)) output.Append("< ").Append(fact).Append('\n');
            }
        }
        return output.ToString();
    }
}
