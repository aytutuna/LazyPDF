using System.Security.Cryptography;
using System.Text;
using LazyPDF.Core;

namespace LazyPDF.Core.Tests;

// The gray golden: the files of the optimize corpus and a set of its own (Tests/Fixtures/golden/optimize/gray), each run with
// only the Grayscale step on, with no codec, with a codec that answers every JPEG with a gradient, and (for the JPEG 2000
// files) with one whose pixels have no alpha. What is written is the step count, the notes, what the codec was asked, and
// what the result holds: the content of every page and form as text and every picture with its decoded samples. Read by the
// Rust port (LazyKit testdata/pdf/optimize). Run with LAZYPDF_WRITE_GOLDEN=1 to write the files and the output again.
internal static class OptimizeGrayGolden
{
    private const string Lab = "/L [/Lab <</WhitePoint [0.95 1 1.09]>>]";
    private const string Rgb = "/Cs0 [/ICCBased 6 0 R]";
    private const string FormEntries = "/Type /XObject /Subtype /Form /BBox [0 0 100 100]";
    private const string Image = "/Type /XObject /Subtype /Image /Width 8 /Height 8 /BitsPerComponent 8 /Filter /FlateDecode";

    public static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "Tests", "Fixtures", "golden", "optimize", "gray"));

    private static byte[] Pages(string contentsA, string contentsB, string resourcesA, string resourcesB, Action<TestPdf> more)
    {
        var pdf = new TestPdf();
        pdf.Obj(1, "<</Type /Catalog /Pages 2 0 R>>");
        pdf.Obj(2, "<</Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200]>>");
        pdf.Obj(3, $"<</Type /Page /Parent 2 0 R /Contents {contentsA} /Resources {resourcesA}>>");
        pdf.Obj(4, $"<</Type /Page /Parent 2 0 R /Contents {contentsB} /Resources {resourcesB}>>");
        more(pdf);
        return pdf.Finish();
    }

    private static byte[] Jpeg(string space, byte[]? data = null, string extra = "", string filter = "DCTDecode") =>
        OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
            pdf.Stream(5, $"/Type /XObject /Subtype /Image /Width 16 /Height 16 /ColorSpace {space} {extra} /BitsPerComponent 8 /Filter /{filter}", data ?? OptimizeKit.TinyJpeg));

    private static byte[] Marked(byte[] jpeg) => [.. jpeg[..2], 0xFF, 0xEE, 0, 14, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, 2, .. jpeg[2..]];

    private const string SpotSpace = "[/Separation /Spot /DeviceRGB <</FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [1 0 0] /N 1>>]";

    public static IReadOnlyList<(string Name, byte[] File)> Cases()
    {
        var cases = new List<(string, byte[])>();
        void Add(string name, byte[] file) => cases.Add((name, file));
        var rgb8 = OptimizeKit.Gradient(8, 8, 3);

        Add("colours", OptimizeKit.Build(
            "1 0 0 rg 0 0 50 50 re f 0 0 1 RG 0.2 0.4 0.6 0.1 k 0 0 20 20 re B /Cs0 cs 0.5 0.25 0.75 sc 0 0 9 9 re f /DeviceCMYK cs 0.1 0.2 0.3 0.4 sc 0 0 5 5 re f",
            "/ColorSpace <</Cs0 [/ICCBased 5 0 R]>>", pdf => pdf.Stream(5, "/N 3", "profile")));
        Add("clamped", OptimizeKit.Build("2 -1 0.5 rg 0 0 5 5 re f 1.5 1.5 1.5 1.5 K 0 0 5 5 re S 0.5 g 0.25 G"));
        Add("stray-restore", OptimizeKit.Build("Q Q q 1 0 0 rg Q 0 1 0 rg 0 0 5 5 re f"));
        Add("form-operands", OptimizeKit.Build("q 1 0 0 rg /Fm0 Do Q", "/XObject <</Fm0 5 0 R>>", pdf =>
            pdf.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 100 100]", "0 1 0 sc 0 0 10 10 re f 0 0 0 1 k 0 0 5 5 re f")));
        Add("shading-spot", OptimizeKit.Build("/Sh0 sh /Sp0 cs 1 scn 0 0 10 10 re f",
            "/Shading <</Sh0 << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function <</FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1>>>>>> " +
            "/ColorSpace <</Sp0 " + SpotSpace + ">>"));
        Add("pattern-space", OptimizeKit.Build("/Pattern cs /P1 scn 0 0 5 5 re f /Cs1 cs 0.5 0.5 0.5 sc 0 0 5 5 re f",
            "/Pattern <</P1 5 0 R>> /ColorSpace <</Cs1 [/Pattern /DeviceRGB]>>", pdf =>
                pdf.Stream(5, "/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 5 5] /XStep 5 /YStep 5", "1 0 0 rg 0 0 5 5 re f")));
        Add("red-words", OptimizeKit.Build("1 0 0 rg BT /F1 12 Tf 10 100 Td (red words) Tj ET", "/Font <</F1 5 0 R>>", pdf =>
            pdf.Obj(5, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>")));
        Add("inline-image", OptimizeKit.Build("q 10 0 0 10 0 0 cm BI /W 2 /H 2 /CS /RGB /BPC 8 ID abcdefghijkl EI Q q 10 0 0 10 0 0 cm BI /W 2 /H 2 /CS /G /BPC 8 ID abcd EI Q"));

        Add("image-smask", OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, Image + " /ColorSpace /DeviceRGB /SMask 6 0 R", TestPdf.Deflate(rgb8));
            pdf.Stream(6, Image + " /ColorSpace /DeviceGray", TestPdf.Deflate(OptimizeKit.Gradient(8, 8, 1)));
        }));
        Add("indexed-matte", OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, Image + " /ColorSpace [/Indexed /DeviceRGB 1 <FFFFFF000000>] /SMask 6 0 R", TestPdf.Deflate(new byte[64]));
            pdf.Stream(6, Image + " /ColorSpace /DeviceGray /Matte [1]", TestPdf.Deflate(OptimizeKit.Gradient(8, 8, 1)));
        }));
        Add("rgb-matte", OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, Image + " /ColorSpace /DeviceRGB /SMask 6 0 R", TestPdf.Deflate(rgb8));
            pdf.Stream(6, Image + " /ColorSpace /DeviceGray /Matte [0.2 0.4 0.6]", TestPdf.Deflate(OptimizeKit.Gradient(8, 8, 1)));
        }));
        const string maskedImage = "/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask 7 0 R ";
        Add("shared-matte", OptimizeKit.Build("q 50 0 0 50 0 0 cm /Im0 Do /Im1 Do Q", "/XObject <</Im0 5 0 R /Im1 6 0 R>>", pdf =>
        {
            pdf.Stream(5, maskedImage + "/Filter /FlateDecode", TestPdf.Deflate(rgb8));
            pdf.Stream(6, maskedImage.Replace("8 /Height 8", "16 /Height 16") + "/Filter /DCTDecode", OptimizeKit.TinyJpeg);
            pdf.Stream(7, Image + " /ColorSpace /DeviceGray /Matte [1 0 0]", TestPdf.Deflate(OptimizeKit.Gradient(8, 8, 1)));
        }));

        // Pictures of every kind of space and depth, each of a size of its own.
        Add("images-mixed", OptimizeKit.Build("q 10 0 0 10 0 0 cm /Im0 Do /Im1 Do /Im2 Do /Im3 Do /Im4 Do /Im5 Do /Im6 Do /Im7 Do /Im8 Do /Im9 Do Q",
            "/XObject <</Im0 5 0 R /Im1 6 0 R /Im2 7 0 R /Im3 8 0 R /Im4 9 0 R /Im5 10 0 R /Im6 11 0 R /Im7 12 0 R /Im8 13 0 R /Im9 14 0 R>>", pdf =>
            {
                string D(int w, int h, string space, int bpc = 8, string extra = "") => $"/Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace {space} /BitsPerComponent {bpc} /Filter /FlateDecode {extra}";
                pdf.Stream(5, D(4, 4, "/DeviceCMYK"), TestPdf.Deflate(OptimizeKit.Gradient(4, 4, 4)));
                pdf.Stream(6, D(8, 4, "[/Indexed /DeviceRGB 15 <" + string.Concat(Enumerable.Range(0, 16).Select(i => $"{i * 16:X2}{255 - i * 16:X2}{i * 8:X2}")) + ">]", 4), TestPdf.Deflate(OptimizeKit.Noise(16, 3)));
                pdf.Stream(7, D(5, 5, "[/ICCBased 15 0 R]"), TestPdf.Deflate(OptimizeKit.Gradient(5, 5, 3)));
                pdf.Stream(8, D(3, 3, "/DeviceRGB", 16), TestPdf.Deflate(OptimizeKit.Noise(3 * 3 * 3 * 2, 5)));
                pdf.Stream(9, D(6, 2, "/DeviceRGB", 8, "/Decode [1 0 1 0 1 0]"), TestPdf.Deflate(OptimizeKit.Gradient(6, 2, 3)));
                pdf.Stream(10, D(7, 3, "/DeviceRGB", 8, "/Mask [0 10 0 10 0 10]"), TestPdf.Deflate(OptimizeKit.Gradient(7, 3, 3)));
                pdf.Stream(11, D(4, 2, SpotSpace), TestPdf.Deflate(OptimizeKit.Noise(8, 9)));
                pdf.Stream(12, D(2, 2, "[/Lab <</WhitePoint [0.95 1 1.09]>>]"), TestPdf.Deflate(OptimizeKit.Noise(12, 11)));
                pdf.Stream(13, D(8, 2, "/DeviceRGB", 2), TestPdf.Deflate(OptimizeKit.Noise(12, 13)));
                pdf.Stream(14, "/Type /XObject /Subtype /Image /Width 9 /Height 9 /ImageMask true /BitsPerComponent 1 /Filter /FlateDecode", TestPdf.Deflate(OptimizeKit.Noise(18, 15)));
                pdf.Stream(15, "/N 3", "profile");
            }));

        // JPEG and JPEG 2000 through the codec.
        Add("jpeg-rgb", Jpeg("/DeviceRGB"));
        Add("jpeg-icc", OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, "/Type /XObject /Subtype /Image /Width 16 /Height 16 /ColorSpace [/ICCBased 6 0 R] /BitsPerComponent 8 /Filter /DCTDecode", OptimizeKit.TinyJpeg);
            pdf.Stream(6, "/N 3", "profile");
        }));
        Add("jpeg-gray", Jpeg("/DeviceGray"));
        Add("jpeg-decode", Jpeg("/DeviceRGB", extra: "/Decode [1 0 1 0 1 0]"));
        Add("jpeg-indexed", Jpeg("[/Indexed /DeviceRGB 1 <000000FFFFFF>]"));
        Add("jpeg-separation", Jpeg(SpotSpace));
        Add("jpeg-lab", Jpeg("[/Lab <</WhitePoint [0.95 1 1.09]>>]"));
        Add("jpeg-cmyk-marked", Jpeg("/DeviceCMYK", Marked(OptimizeKit.TinyJpeg)));
        Add("jpeg-cmyk-plain", Jpeg("/DeviceCMYK"));
        Add("jpeg-cmyk-inverted", Jpeg("/DeviceCMYK", Marked(OptimizeKit.TinyJpeg), "/Decode [1 0 1 0 1 0 1 0]"));
        Add("jpeg-cmyk-plain-inverted", Jpeg("/DeviceCMYK", extra: "/Decode [1 0 1 0 1 0 1 0]"));
        Add("jpeg-cmyk-odd-decode", Jpeg("/DeviceCMYK", extra: "/Decode [0 0.5 0 1 0 1 0 1]"));
        var zeroHeight = (byte[])OptimizeKit.TinyJpeg.Clone();
        int at = zeroHeight.AsSpan().IndexOf(new byte[] { 0xFF, 0xC0 });
        zeroHeight[at + 5] = 0;
        zeroHeight[at + 6] = 0;
        Add("jpeg-zero-height", Jpeg("/DeviceRGB", zeroHeight));
        Add("jpeg-mask-array", Jpeg("/DeviceRGB", extra: "/Mask [0 10 0 10 0 10]"));
        Add("jpeg-smask-matte", OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, "/Type /XObject /Subtype /Image /Width 16 /Height 16 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /SMask 6 0 R", OptimizeKit.TinyJpeg);
            pdf.Stream(6, Image + " /ColorSpace /DeviceGray /Matte [0.5 0.25 1]", TestPdf.Deflate(OptimizeKit.Gradient(8, 8, 1)));
        }));
        Add("jpx-plain", Jpeg("/DeviceRGB", filter: "JPXDecode"));
        Add("jpx-no-space", OptimizeKit.Build("q 80 0 0 80 0 0 cm /Im0 Do Q", "/XObject <</Im0 5 0 R>>", pdf =>
            pdf.Stream(5, "/Type /XObject /Subtype /Image /Width 16 /Height 16 /BitsPerComponent 8 /Filter /JPXDecode", OptimizeKit.TinyJpeg)));
        Add("jpx-indexed", Jpeg("[/Indexed /DeviceRGB 1 <000000FFFFFF>]", filter: "JPXDecode"));
        Add("jpx-smaskindata-0", Jpeg("/DeviceRGB", extra: "/SMaskInData 0", filter: "JPXDecode"));
        Add("jpx-smaskindata-1", Jpeg("/DeviceRGB", extra: "/SMaskInData 1", filter: "JPXDecode"));
        Add("jpx-smaskindata-2", Jpeg("/DeviceRGB", extra: "/SMaskInData 2", filter: "JPXDecode"));
        Add("jpx-smaskindata-minus", Jpeg("/DeviceRGB", extra: "/SMaskInData -1", filter: "JPXDecode"));

        // Where the colour operators get their space, and how a form is told it.
        Add("form-lab-inherited", OptimizeKit.Build("/L cs /Fm0 Do", "/ColorSpace <<" + Lab + ">> /XObject <</Fm0 5 0 R>>", pdf =>
            pdf.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 100 100]", "50 20 30 sc 0 0 5 5 re f")));
        Add("form-every-inherited", OptimizeKit.Build("/Fm0 Do", "/XObject <</Fm0 5 0 R>>", pdf =>
            pdf.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 100 100]", "1 0 0 sc 0 0 5 5 re f 0 1 0 sc 5 5 5 5 re f")));
        Add("form-unknown-space", OptimizeKit.Build("/Fm0 Do", "/XObject <</Fm0 5 0 R>>", pdf =>
            pdf.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 100 100]", "/Cs1 cs 1 0 0 sc 0 0 5 5 re f")));
        Add("rgb-and-lab-form", OptimizeKit.Build("/Cs0 cs /Fm0 Do", "/ColorSpace <<" + Lab + " " + Rgb + ">> /XObject <</Fm0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f");
            pdf.Stream(6, "/N 3", "profile");
        }));
        Add("straddle", OptimizeKit.Build("/DeviceRGB cs 1 0 0", contents: "[4 0 R 5 0 R]", more: pdf => pdf.Stream(5, "", "sc 0 0 5 5 re f")));
        Add("spot-stroke", OptimizeKit.Build("/Sp CS 1 SCN /Cs0 cs 1 0 0 sc /Fm0 Do",
            "/ColorSpace <</Sp " + SpotSpace + " " + Rgb + ">> /XObject <</Fm0 5 0 R>>", pdf =>
            {
                pdf.Stream(5, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f");
                pdf.Stream(6, "/N 3", "profile");
            }));
        Add("lab-stroke", OptimizeKit.Build("/L CS /Cs0 cs /Fm0 Do", "/ColorSpace <<" + Lab + " " + Rgb + ">> /XObject <</Fm0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, FormEntries, "0.2 0.4 0.6 sc 0.2 0.4 0.6 SC 0 0 5 5 re B");
            pdf.Stream(6, "/N 3", "profile");
        }));
        Add("rg-then-sc", OptimizeKit.Build("1 0 0 rg 0 0 5 5 re f 0 1 0 sc 5 5 5 5 re f", "/ColorSpace <<" + Lab + ">>"));
        Add("rg-then-form", OptimizeKit.Build("1 0 0 rg /Fm0 Do", "/ColorSpace <<" + Lab + ">> /XObject <</Fm0 5 0 R>>", pdf =>
            pdf.Stream(5, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f")));
        Add("form-in-form", OptimizeKit.Build("/Cs0 cs /Fm0 Do", "/ColorSpace <<" + Lab + " " + Rgb + ">> /XObject <</Fm0 5 0 R>>", pdf =>
        {
            pdf.Stream(5, FormEntries + " /Resources <</XObject <</Fm1 7 0 R>>>>", "/Fm1 Do");
            pdf.Stream(6, "/N 3", "profile");
            pdf.Stream(7, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f");
        }));
        Add("form-sets-own-space", OptimizeKit.Build("/Fm0 Do", "/ColorSpace <<" + Lab + ">> /XObject <</Fm0 7 0 R>>", pdf =>
        {
            pdf.Stream(5, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f");
            pdf.Stream(6, "/N 3", "profile");
            pdf.Stream(7, FormEntries + " /Resources <</ColorSpace <</Cs1 [/ICCBased 6 0 R]>> /XObject <</Fm1 5 0 R>>>>", "/Cs1 cs /Fm1 Do");
        }));
        const string twoPageResources = "<</ColorSpace <<" + Lab + " " + Rgb + ">> /XObject <</Fm0 5 0 R>>>>";
        Add("form-under-lab-and-rgb", Pages("20 0 R", "21 0 R", twoPageResources, twoPageResources, pdf =>
        {
            pdf.Stream(5, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f");
            pdf.Stream(6, "/N 3", "profile");
            pdf.Stream(20, "", "/L cs /Fm0 Do");
            pdf.Stream(21, "", "/Cs0 cs /Fm0 Do");
        }));
        Add("lab-caller-through-form", Pages("20 0 R", "21 0 R", twoPageResources, twoPageResources, pdf =>
        {
            pdf.Stream(5, FormEntries + " /Resources <</XObject <</Fm1 7 0 R>>>>", "/Fm1 Do");
            pdf.Stream(6, "/N 3", "profile");
            pdf.Stream(7, FormEntries, "0.2 0.4 0.6 sc 0 0 5 5 re f");
            pdf.Stream(20, "", "/L cs /Fm0 Do");
            pdf.Stream(21, "", "/Cs0 cs /Fm0 Do");
        }));
        Add("shared-stream", Pages("[20 0 R 21 0 R]", "[20 0 R 22 0 R]", "12 0 R", "12 0 R", pdf =>
        {
            pdf.Obj(12, "<</ColorSpace <<" + Rgb + ">>>>");
            pdf.Stream(6, "/N 3", "profile");
            pdf.Stream(20, "", "/Cs0 cs");
            pdf.Stream(21, "", "0.2 0.4 0.6 sc 0 0 5 5 re f");
            pdf.Stream(22, "", "0.3 0.2 0.1 sc 0 0 5 5 re f");
        }));
        Add("shared-stream-different-spaces", Pages("20 0 R", "20 0 R", "<</ColorSpace <<" + Rgb + ">>>>",
            "<</ColorSpace <<" + Rgb.Replace("[/ICCBased 6 0 R]", "[/Lab <</WhitePoint [0.95 1 1.09]>>]") + ">>>>", pdf =>
            {
                pdf.Stream(6, "/N 3", "profile");
                pdf.Stream(20, "", "/Cs0 cs 0.2 0.4 0.6 sc 0 0 5 5 re f");
            }));
        Add("shared-stream-left-alone", Pages("[20 0 R 22 0 R]", "[21 0 R 22 0 R]", "12 0 R", "12 0 R", pdf =>
        {
            pdf.Obj(12, "<</ColorSpace <<" + Rgb + ">>>>");
            pdf.Stream(6, "/N 3", "profile");
            pdf.Stream(20, "", "/Cs0 cs");
            pdf.Stream(21, "", "0 g");
            pdf.Stream(22, "", "0.2 0.4 0.6 sc 0 0 5 5 re f");
        }));
        return cases;
    }

    private enum Mode { None, Fake, Alpha0 }

    /// <summary>Answers every JPEG with a gradient of the size its header gives, as the engine's own tests do, and writes down what it is given to encode.</summary>
    private sealed class Codec(byte alpha) : IImageCodec
    {
        public int Decodes { get; private set; }
        public List<string> Encoded { get; } = [];

        public PdfRgbaImage? Decode(byte[] data, string codec, int components = 0)
        {
            Decodes++;
            int at = data.AsSpan().IndexOf(new byte[] { 0xFF, 0xC0 });
            if (at < 0) return null;
            int height = data[at + 5] << 8 | data[at + 6], width = data[at + 7] << 8 | data[at + 8];
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int o = (y * width + x) * 4;
                    (rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]) = ((byte)(x * 255 / Math.Max(1, width - 1)), (byte)(y * 255 / Math.Max(1, height - 1)), 128, alpha);
                }
            }
            return new PdfRgbaImage(width, height, rgba);
        }

        public IReadOnlyList<PdfRgbaImage>? DecodeFile(byte[] file) => null;

        public byte[] EncodeJpeg(PdfRgbaImage image, int quality)
        {
            Encoded.Add($"{image.Width}x{image.Height} q{quality} {Sha(image.Rgba)}");
            var data = new byte[24 + image.Width * image.Height * quality / 100];
            (data[0], data[1]) = (0xFF, 0xD8);
            (data[^2], data[^1]) = (0xFF, 0xD9);
            return data;
        }
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()[..16];

    private static string Spell(PdfDocument d, PdfObject? value) => d.Resolve(value) switch
    {
        PdfName name => name.Value,
        PdfArray array => "[" + string.Join(" ", array.Items.Select(i => Spell(d, i))) + "]",
        PdfNumber n => n.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        null => "-",
        _ => "?",
    };

    // The samples of a picture the way a page would read them; a coded one is judged by what is stored, since the codec's own bytes
    // are not the point.
    private static string ImageFacts(PdfDocument d, PdfStream s)
    {
        var dict = s.Dictionary;
        string filter = Spell(d, dict["Filter"]);
        string data;
        try
        {
            data = Sha(filter.Contains("DCTDecode") || filter.Contains("JPXDecode") ? d.RawData(s) : d.Data(s));
        }
        catch (PdfReadException)
        {
            data = "unreadable";
        }
        string matte = d.Array(dict, "Matte") is { } m ? " matte " + Spell(d, m) : "";
        string keys = string.Join(",", dict.Entries.Select(e => e.Key).Where(k => k != "Length").Order(StringComparer.Ordinal));
        return $"image {d.Integer(dict, "Width")}x{d.Integer(dict, "Height")} bpc{d.Integer(dict, "BitsPerComponent")} {Spell(d, dict["ColorSpace"])} {filter} {data} keys {keys}{matte}";
    }

    public static IEnumerable<string> Facts(byte[] file)
    {
        using var d = PdfDocument.Open(file);
        yield return $"pages {d.Pages.Count}";
        for (int index = 0; index < d.Pages.Count; index++) yield return $"p{index} contents {Golden.Escape(d.Pages[index].Contents())}";
        var found = new List<string>();
        foreach (int number in d.ObjectNumbers)
        {
            if (d.Get(number) is not PdfStream stream) continue;
            string kind = d.Name(stream.Dictionary, "Subtype") ?? "";
            if (kind == "Image") found.Add(ImageFacts(d, stream));
            else if (kind == "Form")
            {
                string text;
                try
                {
                    text = Golden.Escape(d.Data(stream));
                }
                catch (PdfReadException)
                {
                    text = "unreadable";
                }
                found.Add("form " + text);
            }
        }
        foreach (string line in found.Order(StringComparer.Ordinal)) yield return line;
    }

    private static string NoteName(string note) =>
        note == OptimizeText.LeftColor ? "LeftColor" : note == OptimizeText.NeedsCodec ? "NeedsCodec" : note;

    public static string Run()
    {
        var output = new StringBuilder();
        var files = new List<(string Name, byte[] File)>();
        foreach (var (name, file) in OptimizeCorpusGolden.Cases()) files.Add(("corpus-" + name, file));
        files.AddRange(Cases());
        foreach (var (name, file) in files)
        {
            foreach (var mode in new[] { Mode.None, Mode.Fake, Mode.Alpha0 })
            {
                if (mode == Mode.Alpha0 && !name.StartsWith("jpx", StringComparison.Ordinal)) continue;
                var codec = mode == Mode.None ? null : new Codec(mode == Mode.Fake ? (byte)255 : (byte)0);
                using var document = PdfDocument.Open(file);
                var result = new PdfOptimizer(document, codec).Run(OptimizeKit.Off with { Grayscale = true });
                output.Append("> ").Append(name).Append(' ').Append(mode.ToString().ToLowerInvariant()).Append('\n');
                output.Append("< steps Grayscale=").Append(result.Steps.Single(s => s.Kind == OptimizeStepKind.Grayscale).Count).Append('\n');
                output.Append("< notes ").Append(result.Notes.Count == 0 ? "-" : string.Join(",", result.Notes.Select(NoteName))).Append('\n');
                if (codec is not null)
                {
                    output.Append("< decodes ").Append(codec.Decodes).Append('\n');
                    foreach (string encoded in codec.Encoded) output.Append("< encoded ").Append(encoded).Append('\n');
                }
                foreach (string fact in Facts(result.Bytes)) output.Append("< ").Append(fact).Append('\n');
            }
        }
        return output.ToString();
    }
}
