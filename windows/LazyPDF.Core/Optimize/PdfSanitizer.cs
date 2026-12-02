namespace LazyPDF.Core;

/// <summary>
/// "Clean for sharing". <see cref="Scan"/> lists what the file holds; <see cref="Run"/> writes a new
/// file without the chosen kinds. The file is always rewritten, so earlier versions and
/// unreferenced objects go with it, and the document is not changed. Signatures do not survive, and
/// neither do their values, appearances, /DSS and /Perms. The output keeps the encryption of the
/// input unless <see cref="SanitizeOptions.KeepEncryption"/> is off or a handler is given.
/// </summary>
public sealed class PdfSanitizer(PdfDocument document)
{
    private static readonly SanitizeOptions Everything = new() { InvisibleText = true, HiddenText = true, OutlineTitles = true, AltText = true, FormHints = true, PageLabels = true, LayerNames = true };

    /// <summary>What was found, each with a count, in the order of <see cref="SanitizeItem"/>.</summary>
    public IReadOnlyList<SanitizeFinding> Scan()
    {
        using var working = PdfDocument.Open(document.SaveRewrite());
        var (found, _, _) = Apply(working, Everything, strict: false);
        return Findings(found);
    }

    public SanitizeResult Run(SanitizeOptions options)
    {
        using var working = PdfDocument.Open(document.SaveRewrite());
        var (found, stripped, taken) = Apply(working, options, strict: true);
        var removed = new Dictionary<SanitizeItem, int>();
        var kept = new Dictionary<SanitizeItem, int>();
        foreach (var (item, count) in found)
        {
            int gone = taken.TryGetValue(item, out int exact) ? exact : !IsRemoved(item, options) ? 0 : item == SanitizeItem.InvisibleText ? stripped : count;
            removed[item] = gone;
            kept[item] = count - gone;
        }
        var security = options.Security ?? (options.KeepEncryption ? document.Security : null);
        // The keys of the older handlers are made from the first /ID, so a handler taken over from the input keeps the id it was made with.
        bool inherited = security is not null && ReferenceEquals(security, document.Security);
        byte[]? id = inherited && security is { Revision: < 5 } ? document.FirstId : options.DocumentId ?? (inherited ? document.FirstId : null);
        byte[] bytes = working.SaveRewrite(new PdfSaveOptions(false, security, id));
        return new SanitizeResult(bytes, Findings(removed), Findings(kept), document.Length, bytes.Length);
    }

    private static List<SanitizeFinding> Findings(IReadOnlyDictionary<SanitizeItem, int> counts) =>
        [.. counts.Where(c => c.Value > 0).OrderBy(c => c.Key).Select(c => new SanitizeFinding(c.Key, c.Value))];

    private static bool IsRemoved(SanitizeItem item, SanitizeOptions o) => item switch
    {
        SanitizeItem.JavaScript => o.JavaScript,
        SanitizeItem.LaunchActions => o.LaunchActions,
        SanitizeItem.EmbeddedFiles => o.EmbeddedFiles,
        SanitizeItem.HiddenLayers => o.HiddenLayers,
        SanitizeItem.InvisibleText => o.InvisibleText,
        SanitizeItem.Comments => o.Comments,
        SanitizeItem.FormData => o.FormData,
        SanitizeItem.Metadata => o.Metadata,
        SanitizeItem.PieceInfo => o.PieceInfo,
        SanitizeItem.Thumbnails => o.Thumbnails,
        SanitizeItem.SearchIndexes => o.SearchIndexes,
        SanitizeItem.ExternalLinks => o.ExternalLinks,
        SanitizeItem.FilePaths => o.FilePaths,
        SanitizeItem.HiddenText => o.HiddenText,
        SanitizeItem.OutlineTitles => o.OutlineTitles,
        SanitizeItem.AltText => o.AltText,
        SanitizeItem.FormHints => o.FormHints,
        SanitizeItem.PageLabels => o.PageLabels,
        SanitizeItem.LayerNames => o.LayerNames,
        SanitizeItem.PreviousVersions or SanitizeItem.Signatures => true,
        _ => false,
    };

    // Counts everything and removes what the options choose; returns the counts, the number of invisible shows taken out
    // and, for the kinds of action, how many were taken (a rendition with a script goes under either option).
    private (Dictionary<SanitizeItem, int> Found, int Stripped, Dictionary<SanitizeItem, int> Taken) Apply(PdfDocument working, SanitizeOptions o, bool strict)
    {
        var found = new Dictionary<SanitizeItem, int> { [SanitizeItem.Signatures] = SanitizeSignatures.Strip(working) };
        var text = new SanitizeText(working);
        var (hidden, invisible) = text.Count();
        found[SanitizeItem.HiddenText] = hidden;
        found[SanitizeItem.InvisibleText] = invisible;
        // A scan only counts: it does not take text out, so a form it cannot read does not stop it. The hidden shows go first: they are
        // found by their place in the streams as they were.
        int hiddenRemoved = strict && o.HiddenText && hidden > 0 ? text.StripHidden() : 0;
        int stripped = strict && o.InvisibleText && invisible > 0 ? text.Strip() : 0;

        // A scan only counts: when the layers cannot be cut it still says how many there are.
        try
        {
            found[SanitizeItem.HiddenLayers] = new SanitizeLayers(working).Run(o.HiddenLayers);
        }
        catch (PdfReadException) when (!strict)
        {
            found[SanitizeItem.HiddenLayers] = new SanitizeLayers(working).Run(false);
        }
        var (actions, taken) = SanitizeActions.Run(working, o.JavaScript, o.LaunchActions, o.ExternalLinks);
        found[SanitizeItem.JavaScript] = actions.JavaScript;
        found[SanitizeItem.LaunchActions] = actions.Launch;
        found[SanitizeItem.ExternalLinks] = actions.Uri;
        found[SanitizeItem.EmbeddedFiles] = SanitizeData.EmbeddedFiles(working, o.EmbeddedFiles);
        found[SanitizeItem.Comments] = SanitizeData.Comments(working, o.Comments);
        // The choices a field holds are judged by what it holds now, so they go before form data is reset.
        int hintsFound, hintsGone;
        (hintsFound, hintsGone) = SanitizeDetails.FormHints(working, o.FormHints, o.FormData);
        found[SanitizeItem.FormHints] = hintsFound;
        found[SanitizeItem.FormData] = SanitizeData.FormData(working, o.FormData);
        found[SanitizeItem.Metadata] = SanitizeData.Metadata(working, o.Metadata);
        found[SanitizeItem.PieceInfo] = SanitizeData.PieceInfo(working, o.PieceInfo);
        found[SanitizeItem.Thumbnails] = SanitizeData.Thumbnails(working, o.Thumbnails);
        found[SanitizeItem.SearchIndexes] = SanitizeData.SearchIndexes(working, o.SearchIndexes);
        found[SanitizeItem.FilePaths] = SanitizeData.FilePaths(working, o.FilePaths);
        found[SanitizeItem.OutlineTitles] = SanitizeDetails.OutlineTitles(working, o.OutlineTitles);
        // A scan only counts: a stream it cannot read does not stop it.
        try
        {
            found[SanitizeItem.AltText] = SanitizeDetails.AltText(working, o.AltText);
        }
        catch (PdfReadException) when (!strict)
        {
            found[SanitizeItem.AltText] = 0;
        }
        found[SanitizeItem.PageLabels] = SanitizeDetails.PageLabels(working, o.PageLabels);
        found[SanitizeItem.LayerNames] = SanitizeDetails.LayerNames(working, o.LayerNames);
        found[SanitizeItem.PreviousVersions] = Math.Max(0, document.SectionOffsets.Count - (document.WasLinearized ? 2 : 1));
        var gone = new Dictionary<SanitizeItem, int>
        {
            [SanitizeItem.JavaScript] = taken.JavaScript,
            [SanitizeItem.LaunchActions] = taken.Launch,
            [SanitizeItem.ExternalLinks] = taken.Uri,
        };
        if (o.HiddenText) gone[SanitizeItem.HiddenText] = hiddenRemoved;
        if (o.FormHints) gone[SanitizeItem.FormHints] = hintsGone;
        return (found, stripped, gone);
    }
}
