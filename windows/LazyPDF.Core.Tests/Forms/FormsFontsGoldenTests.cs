using Xunit;

namespace LazyPDF.Core.Tests;

// Run with LAZYPDF_WRITE_GOLDEN=1 to write fonts-output.txt again. LazyKit's rust/lazy-pdf-forms/tests/embedded_fonts.rs reads
// both files, so they are copied to LazyKit's testdata/pdf/forms when they change.
public class FormsFontsGoldenTests
{
    [Fact]
    public void FormsFontsOutputIsTheGoldenFile()
    {
        Golden.Check("forms", "fonts-output.txt", FormsFontsGolden.Run(Golden.Input("forms", "fonts-input.txt"), FormsFontsGolden.Carlito()));
    }
}
