namespace LazyPDF.Core;

// Layers that are off in the default view. Their content is cut out of the streams, found by the marked content
// (/OC BDC ... EMC) and the /OC of images and forms, and then the groups themselves are removed from the file. Content is
// found by parsing every stream that holds content (pages, forms, patterns, glyph procedures) against its own
// resources, so nothing depends on what an interpreter reached. A stream that cannot be read stops the clean up with an
// exception before anything is changed: a group is never taken out of a file that still draws on it.
internal sealed class SanitizeLayers(PdfDocument document)
{
    private LayerVisibility _visibility = null!;

    // Operation ranges to cut, by the page or form they belong to: (first operation, last operation or -1 for "the matching EMC").
    private readonly Dictionary<object, List<(int From, int To)>> _cuts = new(ReferenceEqualityComparer.Instance);

    private HashSet<string> _anywhereProperty = [];
    private HashSet<string> _anywhereXObject = [];

    private bool Hidden(PdfObject? entry) => document.Resolve(entry) is PdfDictionary group && _visibility.IsHidden(group);

    private bool HiddenXObject(PdfObject? entry) => document.Resolve(entry) is PdfStream form && Hidden(form.Dictionary["OC"]);

    // Whether the property list or the picture a name stands for in the stream's own resources is on a hidden layer; a stream with
    // no resources runs in its caller's, so the name counts when it means a hidden layer anywhere.
    private bool NameHidden(PdfDictionary? resources, string category, string name)
    {
        if (resources is null) return (category == "Properties" ? _anywhereProperty : _anywhereXObject).Contains(name);
        var table = document.Dict(resources, category);
        if (table is null || !table.ContainsKey(name)) return false;
        return category == "Properties" ? Hidden(table[name]) : HiddenXObject(table[name]);
    }

    private List<(int From, int To)> Find(byte[] data, PdfDictionary? resources)
    {
        var operations = ContentParser.Parse(data);
        var found = new List<(int, int)>();
        for (int i = 0; i < operations.Count; i++)
        {
            var op = operations[i];
            if (op.Operator == "BDC" && op.Operands is [PdfName { Value: "OC" }, PdfName property, ..] && NameHidden(resources, "Properties", property.Value))
            {
                found.Add((i, -1));
                int depth = 0;
                // What is inside goes with it; the next operation to look at follows it.
                for (; i < operations.Count; i++)
                {
                    if (operations[i].Operator is "BMC" or "BDC") depth++;
                    else if (operations[i].Operator == "EMC" && --depth == 0) break;
                }
            }
            else if (op.Operator == "Do" && op.Operands is [PdfName xobject, ..] && NameHidden(resources, "XObject", xobject.Value))
            {
                found.Add((i, i));
            }
        }
        return found;
    }

    /// <summary>Returns the number of hidden layers; with <paramref name="remove"/> their content and the groups go.</summary>
    public int Run(bool remove)
    {
        var hiddenLayers = PdfLayers.Read(document).Layers.Where(l => !l.IsOn).ToList();
        if (hiddenLayers.Count == 0 || !remove) return hiddenLayers.Count;
        _visibility = new LayerVisibility(document);

        var glyphProcs = new HashSet<PdfStream>(ReferenceEqualityComparer.Instance);
        foreach (var dictionary in PdfGraph.AllDictionaries(document))
        {
            if (document.Dict(dictionary, "Properties") is { } properties)
            {
                foreach (var (name, entry) in properties.Entries)
                {
                    if (Hidden(entry)) _anywhereProperty.Add(name);
                }
            }
            if (document.Dict(dictionary, "XObject") is { } xobjects)
            {
                foreach (var (name, entry) in xobjects.Entries)
                {
                    if (HiddenXObject(entry)) _anywhereXObject.Add(name);
                }
            }
            foreach (var (_, proc) in document.Dict(dictionary, "CharProcs")?.Entries ?? [])
            {
                if (document.Resolve(proc) is PdfStream glyph) glyphProcs.Add(glyph);
            }
        }

        // Every cut is worked out before anything is written, so that a stream that fails leaves the file as it was.
        foreach (var page in document.Pages)
        {
            var ranges = Find(page.Contents(), page.Resources);
            if (ranges.Count > 0) _cuts[page.Dictionary] = ranges;
        }
        foreach (var (_, value) in PdfGraph.Objects(document))
        {
            if (value is not PdfStream stream || !(OptimizeWalk.IsForm(document, stream) || glyphProcs.Contains(stream))) continue;
            byte[] data;
            try
            {
                data = document.Data(stream);
            }
            catch (PdfReadException)
            {
                throw PdfReadException.Damaged("A form, pattern or glyph procedure could not be read, so the hidden layers' content could not be cut out; nothing was removed.");
            }
            var ranges = Find(data, document.Dict(stream.Dictionary, "Resources"));
            if (ranges.Count > 0) _cuts[stream] = ranges;
        }
        foreach (var (owner, ranges) in _cuts)
        {
            if (owner is PdfDictionary pageDictionary) CutPage(document.Pages.First(p => ReferenceEquals(p.Dictionary, pageDictionary)), ranges);
            else CutForm((PdfStream)owner, ranges);
        }
        // The forms and pictures whose Do went are still named in the resources.
        if (_cuts.Count > 0) new OptimizeResources(document).Run();
        // An annotation draws on a hidden layer itself or through one of its appearances.
        SanitizeData.RemoveAnnotations(document, a => Hidden(a["OC"]) || AppearanceHidden(a));
        var numbers = hiddenLayers.Select(l => l.Reference.Number).ToHashSet();
        PdfGraph.Detach(document, numbers);
        if (document.Dict(document.Catalog, "OCProperties") is { } properties2 && (document.Array(properties2, "OCGs")?.Items.Count ?? 0) == 0)
        {
            document.Catalog.Remove("OCProperties");
        }
        return hiddenLayers.Count;
    }

    private bool AppearanceHidden(PdfDictionary annotation)
    {
        if (document.Dict(annotation, "AP") is not { } ap) return false;
        foreach (string key in new[] { "N", "D", "R" })
        {
            switch (document.Resolve(ap[key]))
            {
                case PdfStream: 
                    if (HiddenXObject(ap[key])) return true;
                    break;
                case PdfDictionary states:
                    if (states.Entries.Any(e => HiddenXObject(e.Value))) return true;
                    break;
            }
        }
        return false;
    }

    private void CutPage(PdfPage page, List<(int From, int To)> ranges)
    {
        byte[] data = page.Contents();
        var stream = new PdfStream(new PdfDictionary(), []);
        PdfGraph.SetData(stream, Remove(data, ranges));
        page.Dictionary["Contents"] = document.Add(stream);
    }

    private void CutForm(PdfStream form, List<(int From, int To)> ranges)
    {
        PdfGraph.SetData(form, Remove(document.Data(form), ranges));
    }

    private static byte[] Remove(byte[] data, List<(int From, int To)> ranges)
    {
        var operations = ContentParser.Parse(data);
        var cut = new List<(int Start, int End)>();
        foreach (var (from, to) in ranges)
        {
            if (from < 0 || from >= operations.Count) continue;
            int last = to;
            if (to < 0)
            {
                int depth = 0;
                last = operations.Count - 1;
                for (int i = from; i < operations.Count; i++)
                {
                    if (operations[i].Operator is "BMC" or "BDC") depth++;
                    else if (operations[i].Operator == "EMC" && --depth == 0)
                    {
                        last = i;
                        break;
                    }
                }
            }
            cut.Add((operations[from].Start, operations[last].End));
        }
        cut.Sort();
        var output = new MemoryStream();
        int position = 0;
        foreach (var (start, end) in cut)
        {
            if (end <= position) continue;
            if (start > position) output.Write(data, position, start - position);
            position = end;
        }
        output.Write(data, position, data.Length - position);
        return output.ToArray();
    }
}
