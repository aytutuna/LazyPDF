using Xunit;

namespace LazyPDF.Core.Tests;

// Mirrored by LazyKit's lazy-pdf-optimize (testdata/pdf/optimize). LAZYPDF_WRITE_GOLDEN=1 writes the corpus files and the output.
public class OptimizeCorpusGoldenTests
{
    [Fact]
    public void CorpusOutputIsTheGoldenFile()
    {
        if (Environment.GetEnvironmentVariable("LAZYPDF_WRITE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(OptimizeCorpusGolden.Folder());
            foreach (var (name, file) in OptimizeCorpusGolden.Cases()) File.WriteAllBytes(Path.Combine(OptimizeCorpusGolden.Folder(), name + ".pdf"), file);
        }
        Golden.Check("optimize", "optimize-corpus-output.txt", OptimizeCorpusGolden.Run());
    }

    [Fact]
    public void CorpusFilesAreWhatTheBuildersMake()
    {
        if (Environment.GetEnvironmentVariable("LAZYPDF_WRITE_GOLDEN") == "1") return;
        // Deflate bytes differ between .NET versions, so the files are compared by what they decode to.
        foreach (var (name, file) in OptimizeCorpusGolden.Cases())
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "golden", "optimize", "corpus", name + ".pdf");
            Assert.Equal(OptimizeCorpusGolden.Facts(File.ReadAllBytes(path)), OptimizeCorpusGolden.Facts(file));
        }
    }
}
