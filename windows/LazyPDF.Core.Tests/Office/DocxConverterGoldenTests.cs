using System.Text;
using Xunit;

namespace LazyPDF.Core.Tests;

// What the converter makes of each case of the DOCX reader inputs: page sizes, the text of each page with its place, font and
// size, and the content streams. Mirrored by LazyKit's lazy-pdf-office (testdata/pdf/office/docx). LAZYPDF_WRITE_GOLDEN=1
// writes the files.
public class DocxConverterGoldenTests
{
    [Theory]
    [InlineData("docx")]
    [InlineData("tables")]
    [InlineData("images")]
    public void ConvertedPagesAreTheGoldenFile(string name)
    {
        var output = new StringBuilder();
        foreach (var (caseName, package) in DocxSpec.Read(Golden.Input("office-docx", name + "-input.txt")))
        {
            output.Append("> ").Append(caseName).Append('\n');
            try
            {
                output.Append(OfficeLayoutTests.Dump(Office.DocxReader.Read(package), OfficeLayoutSpec.Fonts()));
            }
            catch (Exception e) when (e is PdfReadException or InvalidOperationException)
            {
                output.Append("error ").Append(e.GetType().Name).Append('\n');
            }
        }
        Golden.Check("office-docx", "convert-" + name + "-output.txt", output.ToString());
    }
}
