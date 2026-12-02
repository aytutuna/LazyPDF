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

    // The streams each resource dictionary lists, and the fonts it lists: what a stream with no resources of its own runs in.
    private readonly Dictionary<PdfObject, List<PdfDictionary>> _callers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfObject, List<PdfDictionary>> _fontCallers = new(ReferenceEqualityComparer.Instance);

    private bool Hidden(PdfObject? entry) => document.Resolve(entry) is PdfDictionary group && _visibility.IsHidden(group);

    private bool HiddenXObject(PdfObject? entry) => document.Resolve(entry) is PdfStream form && Hidden(form.Dictionary["OC"]);

    private enum Verdict { Visible, Hidden, Mixed }

    // The names that mean a hidden layer in some resource dictionary: they decide what happens to a stream nobody is known to use.
    private readonly HashSet<string> _anywhereProperty = [];
    private readonly HashSet<string> _anywhereXObject = [];

    // Whether the property list or the picture a name stands for is on a hidden layer in every resource dictionary the content runs in.
    private Verdict NameVerdict(List<PdfDictionary> contexts, string category, string name, bool unused)
    {
        // Content that runs nowhere we know of is never taken for visible: a name that is hidden anywhere stops the run.
        if (contexts.Count == 0 && unused) return (category == "Properties" ? _anywhereProperty : _anywhereXObject).Contains(name) ? Verdict.Mixed : Verdict.Visible;
        int hidden = 0, visible = 0;
        foreach (var context in contexts)
        {
            var table = document.Dict(context, category);
            bool isHidden = table is not null && table.ContainsKey(name) && (category == "Properties" ? Hidden(table[name]) : HiddenXObject(table[name]));
            if (isHidden) hidden++;
            else visible++;
        }
        return hidden == 0 ? Verdict.Visible : visible == 0 ? Verdict.Hidden : Verdict.Mixed;
    }

    private static PdfReadException Mixed() => PdfReadException.Damaged(
        "A form, pattern or glyph procedure with no resources of its own is used where the same name means a hidden layer and where it does not, so its hidden layers could not be cut out; nothing was removed.");

    private static PdfReadException NoCaller() => PdfReadException.Damaged(
        "A stream with no resources of its own that no page, form or font is known to use names a hidden layer, so its hidden layers could not be cut out; nothing was removed.");

    private List<(int From, int To)> Find(byte[] data, List<PdfDictionary> contexts, bool unused)
    {
        var operations = ContentParser.Parse(data);
        var found = new List<(int, int)>();
        for (int i = 0; i < operations.Count; i++)
        {
            var op = operations[i];
            if (op.Operator == "BDC" && op.Operands is [PdfName { Value: "OC" }, PdfName property, ..])
            {
                var verdict = NameVerdict(contexts, "Properties", property.Value, unused);
                if (verdict == Verdict.Mixed) throw contexts.Count == 0 ? NoCaller() : Mixed();
                if (verdict != Verdict.Hidden) continue;
                found.Add((i, -1));
                int depth = 0;
                // What is inside goes with it; the next operation to look at follows it.
                for (; i < operations.Count; i++)
                {
                    if (operations[i].Operator is "BMC" or "BDC") depth++;
                    else if (operations[i].Operator == "EMC" && --depth == 0) break;
                }
            }
            else if (op.Operator == "Do" && op.Operands is [PdfName xobject, ..])
            {
                var verdict = NameVerdict(contexts, "XObject", xobject.Value, unused);
                if (verdict == Verdict.Mixed) throw contexts.Count == 0 ? NoCaller() : Mixed();
                if (verdict == Verdict.Hidden) found.Add((i, i));
            }
        }
        return found;
    }

    private void Call(PdfObject? target, PdfDictionary context)
    {
        if (document.Resolve(target) is not PdfStream stream) return;
        if (!_callers.TryGetValue(stream, out var list)) _callers[stream] = list = [];
        list.Add(context);
    }

    private void Register(PdfDictionary context)
    {
        foreach (string category in new[] { "XObject", "Pattern" })
        {
            foreach (var (_, entry) in document.Dict(context, category)?.Entries ?? []) Call(entry, context);
        }
        // A soft mask's group runs in the resources of the content that sets the state, and a font a state names is used by it.
        foreach (var (_, entry) in document.Dict(context, "ExtGState")?.Entries ?? [])
        {
            if (document.Resolve(entry) is not PdfDictionary state) continue;
            if (document.Dict(state, "SMask") is { } mask) Call(mask["G"], context);
            if (document.Array(state, "Font")?.Items.FirstOrDefault() is { } stateFont && document.Resolve(stateFont) is PdfDictionary used)
            {
                if (!_fontCallers.TryGetValue(used, out var users)) _fontCallers[used] = users = [];
                users.Add(context);
            }
        }
        foreach (var (_, entry) in document.Dict(context, "Font")?.Entries ?? [])
        {
            if (document.Resolve(entry) is not PdfDictionary font) continue;
            if (!_fontCallers.TryGetValue(font, out var list)) _fontCallers[font] = list = [];
            list.Add(context);
        }
    }

    /// <summary>Returns the number of hidden layers; with <paramref name="remove"/> their content and the groups go.</summary>
    public int Run(bool remove)
    {
        var hiddenLayers = PdfLayers.Read(document).Layers.Where(l => !l.IsOn).ToList();
        if (hiddenLayers.Count == 0 || !remove) return hiddenLayers.Count;
        _visibility = new LayerVisibility(document);

        var owners = new List<PdfDictionary>();
        foreach (var page in document.Pages)
        {
            if (page.Resources is { } own) owners.Add(own);
        }
        var typeThrees = new List<PdfDictionary>();
        foreach (var (_, value) in PdfGraph.Objects(document))
        {
            if (value is PdfStream form && document.Dict(form.Dictionary, "Resources") is { } formResources) owners.Add(formResources);
        }
        foreach (var dictionary in PdfGraph.AllDictionaries(document))
        {
            if (dictionary.ContainsKey("CharProcs")) typeThrees.Add(dictionary);
        }
        foreach (var font in typeThrees)
        {
            if (document.Dict(font, "Resources") is { } fontResources) owners.Add(fontResources);
        }
        foreach (var context in owners) Register(context);
        // The appearances of an annotation run in the resources of the page that has it.
        foreach (var page in document.Pages)
        {
            if (page.Resources is not { } pageResources) continue;
            foreach (var item in document.Array(page.Dictionary, "Annots")?.Items ?? [])
            {
                // A widget's icons are drawn in the resources of the page too.
                if (document.Dict(document.Resolve(item) as PdfDictionary, "MK") is { } mark)
                {
                    foreach (string key in new[] { "I", "RI", "IX" }) Call(mark[key], pageResources);
                }
                if (document.Dict(document.Resolve(item) as PdfDictionary, "AP") is not { } ap) continue;
                foreach (var (_, value) in ap.Entries)
                {
                    if (document.Resolve(value) is PdfDictionary states) states.Entries.ToList().ForEach(e => Call(e.Value, pageResources));
                    else Call(value, pageResources);
                }
            }
        }
        foreach (var context in owners)
        {
            foreach (var (name, entry) in document.Dict(context, "Properties")?.Entries ?? [])
            {
                if (Hidden(entry)) _anywhereProperty.Add(name);
            }
            foreach (var (name, entry) in document.Dict(context, "XObject")?.Entries ?? [])
            {
                if (HiddenXObject(entry)) _anywhereXObject.Add(name);
            }
        }
        var glyphProcs = new HashSet<PdfStream>(ReferenceEqualityComparer.Instance);
        foreach (var font in typeThrees)
        {
            var contexts = document.Dict(font, "Resources") is { } fontOwn ? [fontOwn] : _fontCallers.GetValueOrDefault(font) ?? [];
            foreach (var (_, proc) in document.Dict(font, "CharProcs")?.Entries ?? [])
            {
                if (document.Resolve(proc) is not PdfStream glyph) continue;
                glyphProcs.Add(glyph);
                foreach (var context in contexts) Call(glyph, context);
            }
        }

        // Every cut is worked out before anything is written, so that a stream that fails leaves the file as it was.
        foreach (var page in document.Pages)
        {
            var ranges = Find(SanitizeData.ReadContents(document, page), page.Resources is { } own ? [own] : [], unused: false);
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
            var contexts = document.Dict(stream.Dictionary, "Resources") is { } own ? [own] : _callers.GetValueOrDefault(stream) ?? [];
            var ranges = Find(data, contexts, unused: true);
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
        SanitizeData.RemoveAnnotations(document, AnnotationGoes);
        var numbers = hiddenLayers.Select(l => l.Reference.Number).ToHashSet();
        PdfGraph.Detach(document, numbers);
        if (document.Dict(document.Catalog, "OCProperties") is { } properties2 && (document.Array(properties2, "OCGs")?.Items.Count ?? 0) == 0)
        {
            document.Catalog.Remove("OCProperties");
        }
        return hiddenLayers.Count;
    }

    // An annotation goes when it draws on a hidden layer, itself or through the appearance it shows now (/N, or the state of /N that
    // /AS names); an appearance on a hidden layer that it does not show now is only taken out of its /AP.
    private bool AnnotationGoes(PdfDictionary annotation)
    {
        if (Hidden(annotation["OC"])) return true;
        if (document.Dict(annotation, "AP") is not { } ap) return false;
        string? shown = document.Name(annotation, "AS");
        var trimmed = new PdfDictionary();
        bool changed = false;
        foreach (var (key, value) in ap.Entries)
        {
            switch (document.Resolve(value))
            {
                case PdfStream:
                    if (HiddenXObject(value))
                    {
                        if (key == "N") return true;
                        changed = true;
                    }
                    else
                    {
                        trimmed[key] = value;
                    }
                    break;
                case PdfDictionary states:
                    var kept = new PdfDictionary();
                    bool dropped = false;
                    foreach (var (state, entry) in states.Entries)
                    {
                        if (!HiddenXObject(entry))
                        {
                            kept[state] = entry;
                            continue;
                        }
                        if (key == "N" && state == shown) return true;
                        dropped = true;
                    }
                    if (!dropped) trimmed[key] = value;
                    else
                    {
                        changed = true;
                        if (kept.Count > 0 || key == "N") trimmed[key] = kept;
                    }
                    break;
                default:
                    trimmed[key] = value;
                    break;
            }
        }
        if (changed) annotation["AP"] = trimmed;
        return false;
    }

    private void CutPage(PdfPage page, List<(int From, int To)> ranges)
    {
        byte[] data = SanitizeData.ReadContents(document, page);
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
