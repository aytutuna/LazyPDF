using Xunit;

namespace LazyPDF.Core.Tests;

// Mirrored by LazyKit's lazy-pdf-optimize (testdata/pdf/sanitize). LAZYPDF_WRITE_GOLDEN=1 writes the corpus files and the output.
public class SanitizeCorpusGoldenTests
{
    [Fact]
    public void CorpusOutputIsTheGoldenFile()
    {
        if (Environment.GetEnvironmentVariable("LAZYPDF_WRITE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(SanitizeCorpusGolden.Folder());
            foreach (var (name, file) in SanitizeCorpusGolden.Cases()) File.WriteAllBytes(Path.Combine(SanitizeCorpusGolden.Folder(), name + ".pdf"), file);
        }
        Golden.Check("sanitize", "sanitize-corpus-output.txt", SanitizeCorpusGolden.Run());
    }

    [Fact]
    public void CorpusFilesAreWhatTheBuildersMake()
    {
        if (Environment.GetEnvironmentVariable("LAZYPDF_WRITE_GOLDEN") == "1") return;
        foreach (var (name, file) in SanitizeCorpusGolden.Cases())
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "golden", "sanitize", "corpus", name + ".pdf");
            // The first file has a random id, so files are compared by what they hold.
            var markers = SanitizeCorpusGolden.MarkersOf(file).ToList();
            Assert.Equal(SanitizeCorpusGolden.Facts(File.ReadAllBytes(path), markers), SanitizeCorpusGolden.Facts(file, markers));
        }
    }
}
