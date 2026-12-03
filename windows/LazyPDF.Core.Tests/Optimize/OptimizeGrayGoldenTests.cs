using Xunit;

namespace LazyPDF.Core.Tests;

// Mirrored by LazyKit's lazy-pdf-optimize (testdata/pdf/optimize). LAZYPDF_WRITE_GOLDEN=1 writes the files and the output.
public class OptimizeGrayGoldenTests
{
    [Fact]
    public void GrayOutputIsTheGoldenFile()
    {
        if (Environment.GetEnvironmentVariable("LAZYPDF_WRITE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(OptimizeGrayGolden.Folder());
            foreach (var (name, file) in OptimizeGrayGolden.Cases()) File.WriteAllBytes(Path.Combine(OptimizeGrayGolden.Folder(), name + ".pdf"), file);
        }
        Golden.Check("optimize", "optimize-gray-output.txt", OptimizeGrayGolden.Run());
    }

    [Fact]
    public void GrayFilesAreWhatTheBuildersMake()
    {
        if (Environment.GetEnvironmentVariable("LAZYPDF_WRITE_GOLDEN") == "1") return;
        // Deflate bytes differ between .NET versions, so the files are compared by what they decode to.
        foreach (var (name, file) in OptimizeGrayGolden.Cases())
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "golden", "optimize", "gray", name + ".pdf");
            Assert.Equal(OptimizeGrayGolden.Facts(File.ReadAllBytes(path)), OptimizeGrayGolden.Facts(file));
        }
    }
}
