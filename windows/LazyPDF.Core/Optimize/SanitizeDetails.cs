using System.Text;

namespace LazyPDF.Core;

// What a file says about itself in words: bookmark titles, alternative text, tooltips and choice lists, page labels and the
// names of layers. Each function counts what it finds and, when asked, makes it empty or generic so that the file still works:
// a bookmark keeps its place in the tree and loses its title, alt text goes, a choice list keeps only what the field now holds,
// page numbering falls back to the plain one, and a layer is called "Layer 1", "Layer 2" and so on.
internal static class SanitizeDetails
{
    private const int MaxOutline = 1_000_000;
    private const int MaxDepth = 16;

    public static int OutlineTitles(PdfDocument document, bool remove)
    {
        int count = 0;
        if (document.Dict(document.Catalog, "Outlines") is not { } root) return 0;
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance) { root };
        var pending = new Stack<PdfDictionary>();
        if (document.Dict(root, "First") is { } first && seen.Add(first)) pending.Push(first);
        while (pending.Count > 0 && seen.Count <= MaxOutline)
        {
            var item = pending.Pop();
            if (document.Resolve(item["Title"]) is PdfString { Bytes.Length: > 0 })
            {
                count++;
                if (remove) item["Title"] = new PdfString([], false);
            }
            foreach (string key in new[] { "Next", "First" })
            {
                if (document.Dict(item, key) is { } next && seen.Add(next)) pending.Push(next);
            }
        }
        return count;
    }

    /// <summary>Takes /Alt and /ActualText out of every dictionary, and out of the property lists written inside content streams.</summary>
    public static int AltText(PdfDocument document, bool remove)
    {
        int count = 0;
        foreach (var dictionary in PdfGraph.AllDictionaries(document))
        {
            foreach (string key in new[] { "Alt", "ActualText" })
            {
                if (!dictionary.ContainsKey(key)) continue;
                count++;
                if (remove) dictionary.Remove(key);
            }
        }
        foreach (var page in document.Pages)
        {
            byte[] data;
            try
            {
                data = SanitizeData.ReadContents(document, page);
            }
            catch (PdfReadException) when (!remove)
            {
                continue;
            }
            if (Rewrite(data) is not { } rebuilt) continue;
            count += rebuilt.Count;
            if (!remove) continue;
            var stream = new PdfStream(new PdfDictionary(), []);
            PdfGraph.SetData(stream, rebuilt.Data);
            page.Dictionary["Contents"] = document.Add(stream);
        }
        foreach (var (_, value) in PdfGraph.Objects(document))
        {
            if (value is not PdfStream form || !OptimizeWalk.IsForm(document, form)) continue;
            byte[] data;
            try
            {
                data = document.Data(form);
            }
            catch (PdfReadException)
            {
                // Counting goes on without a form it cannot read; taking text out does not.
                if (!remove) continue;
                throw PdfReadException.Damaged("A form could not be read, so its alternative text could not be removed; nothing was removed.");
            }
            if (Rewrite(data) is not { } rebuilt) continue;
            count += rebuilt.Count;
            if (remove) PdfGraph.SetData(form, rebuilt.Data);
        }
        return count;
    }

    private static (byte[] Data, int Count)? Rewrite(byte[] data)
    {
        if (data.AsSpan().IndexOf("Alt"u8) < 0 && data.AsSpan().IndexOf("ActualText"u8) < 0) return null;
        var operations = ContentParser.Parse(data);
        var output = new MemoryStream();
        int position = 0, count = 0;
        foreach (var op in operations)
        {
            if (op.Operator is not ("BDC" or "DP") || op.Operands is not [PdfName tag, PdfDictionary properties]) continue;
            int found = new[] { "Alt", "ActualText" }.Count(properties.ContainsKey);
            if (found == 0) continue;
            count += found;
            var kept = new PdfDictionary();
            foreach (var (key, value) in properties.Entries)
            {
                if (key is not ("Alt" or "ActualText")) kept[key] = value;
            }
            var text = new StringBuilder();
            tag.WriteTo(text);
            text.Append(' ');
            kept.WriteTo(text);
            text.Append(' ').Append(op.Operator);
            output.Write(data, position, op.Start - position);
            output.Write(Encoding.Latin1.GetBytes(text.ToString()));
            position = op.End;
        }
        if (count == 0) return null;
        output.Write(data, position, data.Length - position);
        return (output.ToArray(), count);
    }

    /// <summary>Takes /TU (tooltips) out of every field, and the choices of a choice field that it does not hold now.</summary>
    // Returns what the file holds and how much of it went. With the form data going too, a list cut to the held value would give
    // that value away as its only entry, so lists stay whole (the full list tells nothing) and only their selection marks go.
    public static (int Found, int Removed) FormHints(PdfDocument document, bool remove, bool formDataGoes)
    {
        int count = 0, gone = 0;
        foreach (var field in PdfGraph.AllDictionaries(document))
        {
            if (field.ContainsKey("TU"))
            {
                count++;
                if (remove)
                {
                    gone++;
                    field.Remove("TU");
                }
            }
            if (!field.ContainsKey("Opt") || Inherited(document, field, "FT") is not PdfName { Value: "Ch" }) continue;
            if (document.Array(field, "Opt") is not { } options) continue;
            if (formDataGoes && remove)
            {
                field.Remove("I");
                field.Remove("TI");
            }
            var held = Held(document, field);
            var kept = options.Items.Where(o => held.Contains(Export(document, o))).ToList();
            if (kept.Count == options.Items.Count) continue;
            count++;
            if (!remove || formDataGoes) continue;
            gone++;
            // What the field shows now stays in the list; the indices of the selected entries and the top entry no longer mean anything.
            if (kept.Count == 0) field.Remove("Opt");
            else field["Opt"] = new PdfArray(kept);
            field.Remove("I");
            field.Remove("TI");
            // The old look of a list box still draws the entries that went.
            DropAppearances(document, field, 0);
        }
        return (count, gone);
    }

    private static void DropAppearances(PdfDocument document, PdfDictionary field, int depth)
    {
        field.Remove("AP");
        if (depth >= MaxDepth) return;
        foreach (var kid in document.Array(field, "Kids")?.Items ?? [])
        {
            if (document.Resolve(kid) is PdfDictionary widget) DropAppearances(document, widget, depth + 1);
        }
    }

    private static PdfObject? Inherited(PdfDocument document, PdfDictionary field, string key)
    {
        var node = field;
        for (int depth = 0; node is not null && depth < MaxDepth; depth++, node = document.Dict(node, "Parent"))
        {
            if (document.Resolve(node[key]) is { } value) return value;
        }
        return null;
    }

    // The values the field holds: its /V, or the one of the parent it takes it from.
    private static HashSet<string> Held(PdfDocument document, PdfDictionary field)
    {
        var held = new HashSet<string>(StringComparer.Ordinal);
        void Add(PdfObject? value)
        {
            switch (document.Resolve(value))
            {
                case PdfString s: held.Add(PdfText.Decode(s.Bytes)); break;
                case PdfName n: held.Add(n.Value); break;
            }
        }
        if (Inherited(document, field, "V") is PdfArray array)
        {
            foreach (var item in array.Items) Add(item);
        }
        else
        {
            Add(Inherited(document, field, "V"));
        }
        return held;
    }

    // The value an entry of /Opt stands for: the string, or the first of a pair of strings.
    private static string Export(PdfDocument document, PdfObject entry) => document.Resolve(entry) switch
    {
        PdfString s => PdfText.Decode(s.Bytes),
        PdfArray { Items.Count: > 0 } pair when document.Resolve(pair.Items[0]) is PdfString first => PdfText.Decode(first.Bytes),
        _ => "\0",
    };

    public static int PageLabels(PdfDocument document, bool remove)
    {
        if (!document.Catalog.ContainsKey("PageLabels")) return 0;
        if (remove) document.Catalog.Remove("PageLabels");
        return 1;
    }

    /// <summary>Calls every layer "Layer 1", "Layer 2" and so on in the order of /OCGs, takes the user names and creators out of their /Usage, and the names, creators and group labels out of the configurations.</summary>
    public static int LayerNames(PdfDocument document, bool remove)
    {
        int count = 0;
        if (document.Dict(document.Catalog, "OCProperties") is not { } properties) return 0;
        int number = 0;
        foreach (var item in document.Array(properties, "OCGs")?.Items ?? [])
        {
            if (document.Resolve(item) is not PdfDictionary group) continue;
            string generic = "Layer " + ++number;
            // The names a layer carries in its usage: who it is for and who made it.
            if (document.Dict(group, "Usage") is { } usage)
            {
                foreach (var (part, key) in new[] { ("User", "Name"), ("CreatorInfo", "Creator") })
                {
                    if (document.Dict(usage, part) is not { } details || !details.ContainsKey(key)) continue;
                    count++;
                    if (remove) details.Remove(key);
                }
            }
            if (document.Resolve(group["Name"]) is PdfString current && PdfText.Decode(current.Bytes) == generic) continue;
            count++;
            if (remove) group["Name"] = PdfText.ToObject(generic);
        }
        var configurations = new List<PdfDictionary>();
        if (document.Dict(properties, "D") is { } main) configurations.Add(main);
        foreach (var item in document.Array(properties, "Configs")?.Items ?? [])
        {
            if (document.Resolve(item) is PdfDictionary configuration) configurations.Add(configuration);
        }
        foreach (var configuration in configurations)
        {
            foreach (string key in new[] { "Name", "Creator" })
            {
                if (!configuration.ContainsKey(key)) continue;
                count++;
                if (remove) configuration.Remove(key);
            }
            if (document.Array(configuration, "Order") is { } order) count += Labels(order, remove, 0);
        }
        return count;
    }

    // The strings in an /Order array are labels of groups of layers.
    private static int Labels(PdfArray order, bool remove, int depth)
    {
        int count = 0;
        if (depth > MaxDepth) return 0;
        foreach (var item in order.Items.ToList())
        {
            if (item is PdfString)
            {
                count++;
                if (remove) order.Items.Remove(item);
            }
            else if (item is PdfArray inner)
            {
                count += Labels(inner, remove, depth + 1);
            }
        }
        return count;
    }
}
