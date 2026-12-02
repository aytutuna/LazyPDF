namespace LazyPDF.Core;

// What a file carries besides what it shows: attachments, comments, entered form data,
// descriptive metadata, application data, web capture data and file names. Each method counts
// what it finds and, when asked, takes it out.
internal static class SanitizeData
{
    private const int MaxParents = 64;

    // Annotations that are the reader's own marks; links, widgets and media belong to the page.
    private static readonly HashSet<string> NotComments = ["Link", "Widget", "Screen", "Movie", "3D", "RichMedia", "PrinterMark", "TrapNet", "Watermark", "FileAttachment"];

    /// <summary>The page's content streams, decoded and joined with a newline; unlike <see cref="PdfPage.Contents"/> a stream that cannot be read is an error and not left out.</summary>
    internal static byte[] ReadContents(PdfDocument document, PdfPage page)
    {
        var output = new MemoryStream();
        var contents = document.Resolve(page.Dictionary["Contents"]);
        bool first = true;
        // As in PdfPage.Contents: the parts together may not pass this, however often a stream is named.
        long room = 256L << 20;
        foreach (var item in contents is PdfArray list ? list.Items : [contents ?? PdfNull.Instance])
        {
            if (document.Resolve(item) is not PdfStream stream) continue;
            byte[] part;
            try
            {
                part = document.Data(stream, room);
                room = Math.Max(0, room - part.Length - 1);
            }
            catch (PdfReadException)
            {
                throw PdfReadException.Damaged("A content stream of a page could not be read, so nothing was removed.");
            }
            if (!first) output.WriteByte((byte)'\n');
            first = false;
            output.Write(part);
        }
        return output.ToArray();
    }

    public static int EmbeddedFiles(PdfDocument document, bool remove)
    {
        int listed = PdfAttachments.List(document).Count;
        var all = PdfGraph.AllDictionaries(document);
        int specs = all.Count(d => d.ContainsKey("EF") || d.ContainsKey("RF"));
        if (remove)
        {
            document.Dict(document.Catalog, "Names")?.Remove("EmbeddedFiles");
            RemoveAnnotations(document, a => document.Name(a, "Subtype") == "FileAttachment");
            foreach (var dictionary in all)
            {
                dictionary.Remove("EF");
                dictionary.Remove("RF");
                dictionary.Remove("AF");
                if (ReferenceEquals(dictionary, document.Catalog)) dictionary.Remove("Collection");
            }
        }
        return Math.Max(listed, specs);
    }

    public static int Comments(PdfDocument document, bool remove)
    {
        int found = 0;
        foreach (var page in document.Pages)
        {
            if (document.Array(page.Dictionary, "Annots") is not { } annots) continue;
            foreach (var item in annots.Items)
            {
                if (document.Resolve(item) is PdfDictionary a && IsComment(document, a) && document.Name(a, "Subtype") != "Popup") found++;
            }
        }
        if (remove) RemoveAnnotations(document, a => IsComment(document, a));
        return found;
    }

    private static bool IsComment(PdfDocument document, PdfDictionary annotation) =>
        document.Name(annotation, "Subtype") is { } type && !NotComments.Contains(type);

    // The structure tree names annotations too (OBJR), and the rewrite keeps whatever is reachable.
    internal static void RemoveAnnotations(PdfDocument document, Func<PdfDictionary, bool> remove)
    {
        var gone = new HashSet<int>();
        foreach (var page in document.Pages)
        {
            if (document.Array(page.Dictionary, "Annots") is not { } annots) continue;
            annots.Items.RemoveAll(item =>
            {
                if (document.Resolve(item) is not PdfDictionary a || !remove(a)) return false;
                if (item is PdfReference reference) gone.Add(reference.Number);
                return true;
            });
            if (annots.Items.Count == 0) page.Dictionary.Remove("Annots");
        }
        PdfGraph.Detach(document, gone);
        if (gone.Count > 0) DropEmptyObjectRefs(document);
    }

    // Detach takes the /Obj out of an OBJR but leaves the dictionary, which is invalid without it (14.7.4.3).
    private static void DropEmptyObjectRefs(PdfDocument document)
    {
        bool Empty(PdfObject? item) => document.Resolve(item) is PdfDictionary d && document.Name(d, "Type") == "OBJR" && !d.ContainsKey("Obj");
        foreach (var element in PdfGraph.AllDictionaries(document))
        {
            if (element["K"] is not { } kids) continue;
            if (document.Resolve(kids) is PdfArray list)
            {
                list.Items.RemoveAll(Empty);
                if (list.Items.Count == 0) element.Remove("K");
            }
            else if (Empty(kids)) element.Remove("K");
        }
    }

    public static int FormData(PdfDocument document, bool remove)
    {
        var form = PdfForm.Read(document);
        var entered = form.Fields.Where(f => f.Kind is not (FieldKind.Signature or FieldKind.PushButton) && !string.IsNullOrEmpty(f.Value) && f.Value != "Off").ToList();
        if (!remove) return entered.Count;
        foreach (var field in form.Fields)
        {
            field.Dictionary.Remove("DV");
            foreach (var widget in field.Widgets) widget.Dictionary.Remove("DV");
            foreach (var parent in Parents(document, field.Dictionary)) parent.Remove("DV");
        }
        form.Refresh();
        try
        {
            form.Reset();
        }
        catch (Exception e) when (e is PdfReadException or InvalidOperationException)
        {
            foreach (var field in entered) Blank(document, field.Dictionary);
        }
        // Reset and Blank work down from the field; a value a parent passes on to its kids is only reachable from here.
        foreach (var field in form.Fields)
        {
            foreach (var parent in Parents(document, field.Dictionary)) parent.Remove("V");
        }
        document.Dict(document.Catalog, "AcroForm")?.Remove("XFA");
        return entered.Count;
    }

    private static IEnumerable<PdfDictionary> Parents(PdfDocument document, PdfDictionary node)
    {
        var up = document.Dict(node, "Parent");
        for (int depth = 0; up is not null && depth < MaxParents; depth++, up = document.Dict(up, "Parent")) yield return up;
    }

    // The value also sits in the appearance, the rich text and the selected state or index of a widget, which may be a kid of the field.
    internal static void Blank(PdfDocument document, PdfDictionary field, int depth = 0)
    {
        field.Remove("V");
        field.Remove("RV");
        field.Remove("AP");
        field.Remove("AS");
        field.Remove("I");
        if (depth >= 8 || document.Array(field, "Kids") is not { } kids) return;
        foreach (var kid in kids.Items)
        {
            if (document.Resolve(kid) is PdfDictionary widget && !widget.ContainsKey("T")) Blank(document, widget, depth + 1);
        }
    }

    public static int Metadata(PdfDocument document, bool remove)
    {
        int count = document.Trailer.ContainsKey("Info") ? 1 : 0;
        foreach (var dictionary in PdfGraph.AllDictionaries(document))
        {
            foreach (string key in new[] { "Metadata", "LastModified" })
            {
                if (!dictionary.ContainsKey(key)) continue;
                count++;
                if (remove) dictionary.Remove(key);
            }
        }
        if (remove) document.Trailer.Remove("Info");
        return count;
    }

    public static int PieceInfo(PdfDocument document, bool remove)
    {
        int count = 0;
        foreach (var dictionary in PdfGraph.AllDictionaries(document))
        {
            if (!dictionary.ContainsKey("PieceInfo")) continue;
            count++;
            if (remove) dictionary.Remove("PieceInfo");
        }
        return count;
    }

    public static int Thumbnails(PdfDocument document, bool remove)
    {
        int count = document.Pages.Count(p => p.Dictionary.ContainsKey("Thumb"));
        if (remove) OptimizeStrip.Thumbnails(document);
        return count;
    }

    // Web capture keeps its own indexes of pages and addresses.
    public static int SearchIndexes(PdfDocument document, bool remove)
    {
        int count = 0;
        void Take(PdfDictionary? owner, string key)
        {
            if (owner is null || !owner.ContainsKey(key)) return;
            count++;
            if (remove) owner.Remove(key);
        }
        Take(document.Catalog, "SpiderInfo");
        var names = document.Dict(document.Catalog, "Names");
        Take(names, "IDS");
        Take(names, "URLS");
        foreach (var page in document.Pages)
        {
            if (page.Dictionary["ID"] is PdfString) Take(page.Dictionary, "ID");
        }
        return count;
    }

    /// <summary>Cuts file specifications down to a bare file name and drops their platform variants.</summary>
    public static int FilePaths(PdfDocument document, bool remove)
    {
        int count = 0;
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        void Visit(PdfDictionary? spec, bool window = false)
        {
            // A file specification may hold another as its /F (7.11.3).
            for (; spec is not null && seen.Add(spec); spec = document.Dict(spec, "F"), window = false)
            {
                bool changed = Cut(document, spec, remove);
                // The parameter string of a Launch commonly carries a path (12.6.4.5).
                if (window)
                {
                    foreach (string key in new[] { "D", "P" })
                    {
                        if (!spec.ContainsKey(key)) continue;
                        changed = true;
                        if (remove) spec.Remove(key);
                    }
                }
                if (changed) count++;
            }
        }
        foreach (var dictionary in PdfGraph.AllDictionaries(document))
        {
            bool launch = SanitizeActions.Kind(document, dictionary) == "Launch";
            if (launch || document.Name(dictionary, "Type") == "Filespec" || dictionary.ContainsKey("EF") || dictionary.ContainsKey("RF")) Visit(dictionary);
            if (launch) Visit(document.Dict(dictionary, "Win"), window: true);
            if (document.Dict(dictionary, "OPI") is not { } opi) continue;
            Visit(document.Dict(opi, "1.3"));
            Visit(document.Dict(opi, "2.0"));
        }
        return count;
    }

    // A web address is not a path on this machine, but a file: address is one (7.11.5).
    private static bool IsAddress(string text, bool declared)
    {
        if (text.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return false;
        int colon = text.IndexOf(':');
        return declared || (colon > 1 && char.IsAsciiLetter(text[0]) && text[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'));
    }

    private static bool Cut(PdfDocument document, PdfDictionary spec, bool remove)
    {
        bool changed = false;
        bool url = document.Name(spec, "FS") == "URL";
        foreach (string key in new[] { "F", "UF" })
        {
            if (document.Resolve(spec[key]) is not PdfString text) continue;
            string shown = PdfText.Decode(text.Bytes);
            if (IsAddress(shown, url)) continue;
            int cut = shown.LastIndexOfAny(['/', '\\']);
            if (cut < 0) continue;
            changed = true;
            if (remove) text.Bytes = PdfText.Encode(shown[(cut + 1)..]);
        }
        foreach (string key in new[] { "DOS", "Mac", "Unix" })
        {
            if (!spec.ContainsKey(key)) continue;
            changed = true;
            if (remove) spec.Remove(key);
        }
        return changed;
    }
}
