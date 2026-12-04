using System.Text;
using LazyPDF.Core.Office;
using Xunit;

namespace LazyPDF.Core.Tests;

// What the converter makes of each case of the PPTX inputs: the pages with the place of every box, and the content streams.
// Mirrored by LazyKit's lazy-pdf-office (testdata/pdf/office/pptx). LAZYPDF_WRITE_GOLDEN=1 writes the files.
public class PptxConverterGoldenTests
{
    [Theory]
    [InlineData("pptx")]
    [InlineData("shapes")]
    [InlineData("rtl")]
    public void ConvertedPagesAreTheGoldenFile(string name)
    {
        var fonts = name == "rtl" ? OfficeRtlTests.ScriptFonts() : OfficeLayoutSpec.Fonts();
        var output = new StringBuilder();
        foreach (var (caseName, package) in PptxSpec.Read(Golden.Input("office-pptx", name + "-input.txt")))
        {
            output.Append("> ").Append(caseName).Append('\n');
            try
            {
                var layout = PptxLayout.Run(PptxReader.Read(package), new LayoutFonts(fonts));
                var contents = new List<byte[]>();
                OfficePdfWriter.Create(layout, fonts, contents: contents);
                output.Append(PptxSpec.Dump(layout, contents));
            }
            catch (Exception e) when (e is PdfReadException or InvalidOperationException)
            {
                output.Append("error ").Append(e.GetType().Name).Append('\n');
            }
        }
        Golden.Check("office-pptx", "convert-" + name + "-output.txt", output.ToString());
    }
}
