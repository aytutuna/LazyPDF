using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LazyPDF.Core.Tests;

// One line of fonts-input.txt is "<op> <name>=<value>", several fields separated by tabs: fill sets the values of the test form
// set (FormFixtures.Standard), flatten sets them and then burns the form into the page. Carlito Regular (fonts/carlito) is the font
// source for every family, so text the form's Helvetica cannot show (Turkish, Greek, Cyrillic) is set in an embedded font. The
// output is every object of the file after the call, streams decoded. The subset tag and the stream lengths are left out: the
// tag is random, and a length depends on the deflate of each engine. The Rust engine in LazyKit (testdata/pdf/forms/fonts-*)
// reads the same files.
internal static class FormsFontsGolden
{
    private sealed class OneFont(byte[] data) : IFontSource
    {
        public FontFile? Find(string family, FontStyles style) => new(data);
    }

    public static byte[] Carlito() =>
        File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "..", "fonts", "carlito", "Carlito-Regular.ttf"));

    private static string ThisFile([CallerFilePath] string path = "") => path;

    public static string Run(string input, byte[] font)
    {
        var output = new StringBuilder();
        foreach (string line in input.Split('\n'))
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            int space = line.IndexOf(' ');
            string op = line[..space];
            var values = line[(space + 1)..].Split('\t').Select(p => p.Split('=', 2)).Select(p => new KeyValuePair<string, string?>(p[0], p[1])).ToList();
            output.Append("> ").Append(line).Append('\n').Append(One(op, values, font));
        }
        return output.ToString();
    }

    private static string One(string op, List<KeyValuePair<string, string?>> values, byte[] font)
    {
        var document = FormFixtures.Open();
        var form = PdfForm.Read(document, new OneFont(font));
        var output = new StringBuilder();
        try
        {
            var result = form.SetValues(values);
            output.Append($"result filled={result.Filled} undrawn={Golden.Escape(result.Undrawn)}\n");
            if (op == "flatten") output.Append($"burned {form.Flatten()}\n");
        }
        catch (InvalidOperationException e)
        {
            return $"refused {Golden.Escape(e.Message)}\n";
        }
        return output.Append(Dump(document)).Append('\n').ToString();
    }

    private static string Dump(PdfDocument document)
    {
        var sb = new StringBuilder();
        foreach (int number in document.ObjectNumbers)
        {
            string text = document.Get(number) switch
            {
                PdfStream s when s.Dictionary.ContainsKey("Length1") => "stream font program",
                PdfStream s => $"stream {s.Dictionary} | {Golden.Escape(Encoding.Latin1.GetString(document.Data(s)))}",
                null => "null",
                var value => value.ToString()!,
            };
            sb.Append(number).Append(": ").Append(text).Append('\n');
        }
        string dump = Regex.Replace(sb.ToString().TrimEnd('\n'), @"/[A-Z]{6}\+", "/AAAAAA+");
        return Regex.Replace(dump, @" ?/(Length \d+|Filter /FlateDecode)", "");
    }
}
