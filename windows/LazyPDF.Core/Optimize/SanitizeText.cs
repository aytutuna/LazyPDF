namespace LazyPDF.Core;

// Text a reader cannot see: white on a page that is blank under it, covered by a picture painted
// later, fully transparent, too small to read or outside the page or the clip (reported only), and text in render mode 3, which may be an OCR layer and goes
// only on request.
internal sealed class SanitizeText(PdfDocument document)
{
    private const int MaxGlyphs = 100_000;
    private const int MaxPaints = 20_000;
    private const byte Light = 247;
    private const double Legible = 1;

    private readonly record struct Glyph(object Run, PdfRect Bounds, bool White, bool Unseen, int Mode, int Order, double Advance, double Scale, bool Vertical, int Element, int Offset, bool PlainWhite);

    private readonly record struct Paint(PdfRect Bounds, bool Light, bool Image, int Order);

    // Everything that puts ink on the page, for the judging that removal depends on: what a picture covers (only a picture that
    // is fully opaque, upright and not clipped by anything but a rectangle covers anything) and what a light glyph could be seen against.
    private readonly record struct Solid(PdfRect Bounds, bool Light, int Order, PdfRect? Cover);

    private static readonly HashSet<string> PlainSpaces = ["DeviceGray", "DeviceRGB", "DeviceCMYK", "CalGray", "CalRGB", "ICCBased"];

    private static bool PlainLight(PdfColor color)
    {
        var rgb = color.Rgb;
        return PlainSpaces.Contains(color.Space.Family) && rgb.R >= Light && rgb.G >= Light && rgb.B >= Light;
    }

    private sealed class Scan : ContentVisitor
    {
        public readonly List<Glyph> Glyphs = [];
        public readonly List<Paint> Paints = [];
        public readonly List<Solid> Solids = [];

        /// <summary>Set when a cap was reached, so that the lists are not the whole page.</summary>
        public bool Capped;

        /// <summary>The first glyph in a clipping render mode: what it clips is not known, so no picture after it counts as covering.</summary>
        public int? ClipText;

        private int _order;

        public override void ShowGlyph(ContentContext context, in GlyphInfo glyph)
        {
            if (Glyphs.Count >= MaxGlyphs)
            {
                Capped = true;
                return;
            }
            var state = context.State;
            int paint = state.RenderMode & 3;
            var color = paint == 1 ? state.StrokeColor : state.FillColor;
            var rgb = color.Rgb;
            bool white = rgb.R >= Light && rgb.G >= Light && rgb.B >= Light;
            double alpha = paint == 1 ? state.StrokeAlpha : paint == 2 ? Math.Max(state.FillAlpha, state.StrokeAlpha) : state.FillAlpha;
            var box = glyph.Bounds;
            var clip = state.Clip;
            bool unseen = alpha <= 0 || Math.Max(box.Width, box.Height) < Legible || clip.IsEmpty
                || box.Right < clip.Left || box.Left > clip.Right || box.Top < clip.Bottom || box.Bottom > clip.Top;
            if (state.RenderMode >= 4) ClipText ??= _order;
            Glyphs.Add(new Glyph((context.Forms.Count == 0 ? null : context.Forms[^1], context.OperatorIndex), box, white, unseen, state.RenderMode, _order++,
                glyph.Advance, state.FontSize * state.HorizontalScale, glyph.Font.IsVertical, glyph.Element, glyph.Offset, white && PlainSpaces.Contains(color.Space.Family)));
        }

        public override void PaintPath(ContentContext context, PathInfo path)
        {
            if (!path.Fill && !path.Stroke) return;
            int order = _order++;
            if (path.Fill)
            {
                if (Paints.Count < MaxPaints)
                {
                    var rgb = context.State.FillColor.Rgb;
                    Paints.Add(new Paint(path.Bounds, rgb.R >= Light && rgb.G >= Light && rgb.B >= Light, false, order));
                }
                else
                {
                    Capped = true;
                }
            }
            if (Solids.Count >= MaxPaints)
            {
                Capped = true;
                return;
            }
            bool light = (!path.Fill || PlainLight(context.State.FillColor)) && (!path.Stroke || PlainLight(context.State.StrokeColor));
            Solids.Add(new Solid(path.Stroke ? path.InkBounds : path.Bounds, light, order, null));
        }

        public override void PaintImage(ContentContext context, ImageInfo image)
        {
            if (Paints.Count >= MaxPaints || Solids.Count >= MaxPaints)
            {
                Capped = true;
                return;
            }
            int order = _order++;
            Paints.Add(new Paint(image.Bounds, false, !image.IsMask && !image.Dictionary.ContainsKey("SMask"), order));
            var state = context.State;
            bool opaque = context.Forms.Count == 0 && !image.IsMask && state.FillAlpha >= 1 && state.BlendMode is "Normal" or "Compatible" && state.SoftMask is null
                && state.ClipIsExact && image.Matrix.IsUpright && image.OptionalContent is null
                && !context.Marked.Any(m => m.OptionalContent is not null || m.Tag == "OC")
                && !new[] { "Mask", "SMask", "SMaskInData" }.Any(image.Dictionary.ContainsKey);
            Solids.Add(new Solid(image.Bounds, false, order, opaque ? image.Bounds.Intersect(state.Clip) : null));
        }

        public override void PaintShading(ContentContext context, ShadingInfo shading)
        {
            if (Paints.Count >= MaxPaints || Solids.Count >= MaxPaints)
            {
                Capped = true;
                return;
            }
            int order = _order++;
            Paints.Add(new Paint(shading.Bounds, false, false, order));
            Solids.Add(new Solid(shading.Bounds, false, order, null));
        }
    }

    /// <summary>The runs of text a reader cannot see (hidden) and the runs in render mode 3 (invisible); a run is one text-showing operator.</summary>
    public (int Hidden, int Invisible) Count()
    {
        var hidden = new HashSet<object>();
        var invisible = new HashSet<object>();
        var shown = new HashSet<object>();
        var interpreter = new ContentInterpreter(document);
        foreach (var page in document.Pages)
        {
            var scan = new Scan();
            interpreter.Run(page, scan);
            var images = scan.Paints.Where(p => p.Image).ToList();
            foreach (var glyph in scan.Glyphs)
            {
                var key = (page.Index, glyph.Run);
                if (glyph.Mode == 3)
                {
                    invisible.Add(key);
                    continue;
                }
                if (glyph.Mode == 7) continue;
                if (!glyph.Unseen) shown.Add(key);
                if (hidden.Contains(key)) continue;
                var center = (X: (glyph.Bounds.Left + glyph.Bounds.Right) / 2, Y: (glyph.Bounds.Bottom + glyph.Bounds.Top) / 2);
                bool covered = images.Any(p => p.Order > glyph.Order && Holds(p.Bounds, glyph.Bounds));
                bool blank = !covered && glyph.White && !scan.Paints.Any(p => p.Order < glyph.Order && !p.Light && Contains(p.Bounds, center.X, center.Y));
                if (covered || blank) hidden.Add(key);
            }
            foreach (var glyph in scan.Glyphs)
            {
                var key = (page.Index, glyph.Run);
                if (glyph.Unseen && glyph.Mode != 3 && glyph.Mode != 7 && !shown.Contains(key)) hidden.Add(key);
            }
        }
        return (hidden.Count, invisible.Count);
    }

    // The distance a hidden show covered, as the kerning number that moves the text by as much (positive moves left, in thousandths of the size).
    private static double Distance(double distance, double scale) => Math.Round(-distance * 1000 / scale, 4, MidpointRounding.AwayFromZero);

    // What stands in the place of a hidden show so that the text after it does not move; a TJ also moved by its own numbers.
    private static string Advance(double n, ContentOperation op)
    {
        if (op.Operator == "TJ" && op.Operands is [PdfArray items]) n += items.Items.OfType<PdfNumber>().Sum(i => i.Value);
        n = Math.Round(n, 4, MidpointRounding.AwayFromZero);
        return n == 0 || !double.IsFinite(n) ? "" : "[" + n.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "] TJ";
    }

    /// <summary>
    /// The shows that are certainly hidden, which is less than the shows <see cref="Count"/> reports: every glyph is fully transparent,
    /// too small to read or outside the page or the clip; or covered by a picture painted later that is fully opaque, upright, not
    /// masked, in the normal blend, not on a layer and clipped by nothing but rectangles; or white in a plain colour space with
    /// nothing inked under it on a page without annotations. Text in the render modes 3 to 7, vertical text, a page that hit a cap or was
    /// cut short, and a form unless every drawing of it on every page and annotation was walked (and the file has no Type 3 font)
    /// are left. A show in a form that is hidden in one drawing and not in another stays.
    /// </summary>
    private Dictionary<(PdfStream? Form, int Page, int Operator), double?> HiddenRuns()
    {
        var runs = new Dictionary<(PdfStream? Form, int Page, int Operator), double?>();
        var interpreter = new ContentInterpreter(document);
        var scans = new List<(Scan Scan, bool Cut, bool Annotated)>();
        foreach (var page in document.Pages)
        {
            var scan = new Scan();
            interpreter.Run(page, scan);
            bool cut = interpreter.IsTruncated;
            foreach (var (form, matrix) in PageAppearances.Of(document, page, shownOnly: true))
            {
                interpreter.Run(form, scan, matrix);
                cut |= interpreter.IsTruncated;
            }
            scans.Add((scan, cut, (document.Array(page.Dictionary, "Annots")?.Items.Count ?? 0) > 0));
        }
        bool complete = scans.All(s => !s.Scan.Capped && !s.Cut) && !PdfGraph.AllDictionaries(document).Any(d => document.Name(d, "Subtype") == "Type3");
        var unwalked = UnwalkedForms();
        for (int index = 0; index < scans.Count; index++)
        {
            var (scan, cut, annotated) = scans[index];
            bool pageOk = !scan.Capped && !cut;
            foreach (var group in Shows(scan.Glyphs))
            {
                var (form, op) = ((PdfStream?, int))group[0].Run;
                bool removable = form is null ? pageOk : complete && !unwalked.Contains(form);
                double distance = 0, scale = 0;
                foreach (var glyph in group)
                {
                    if (!Certain(scan, glyph, annotated) || !(glyph.Scale > 0)) removable = false;
                    distance += glyph.Advance;
                    scale = glyph.Scale;
                }
                // A show of a page is judged once; a show of a form on every page and every time the form is drawn.
                var key = (form, form is null ? index : 0, op);
                double? moved = removable ? Distance(distance, scale) : null;
                if (!runs.TryGetValue(key, out var known)) runs[key] = moved;
                else if (known != moved) runs[key] = null;
            }
        }
        return runs;
    }

    // The forms an annotation keeps for a look that is not shown (its down and rollover looks, the other states) are never walked,
    // and neither are the forms they draw.
    private HashSet<PdfStream> UnwalkedForms()
    {
        var found = new HashSet<PdfStream>();
        var queue = new Queue<PdfStream>();
        void Add(PdfObject? value)
        {
            if (document.Resolve(value) is PdfStream form && found.Add(form)) queue.Enqueue(form);
        }
        foreach (var annotation in PdfGraph.AllDictionaries(document))
        {
            if (document.Dict(annotation, "AP") is not { } looks) continue;
            var shown = document.Resolve(looks["N"]);
            if (shown is PdfDictionary states && document.Name(annotation, "AS") is { } state) shown = document.Resolve(states[state]);
            foreach (var (_, value) in looks.Entries.ToList())
            {
                var entry = document.Resolve(value);
                if (entry is PdfDictionary many)
                {
                    foreach (var (_, member) in many.Entries.ToList())
                    {
                        if (!ReferenceEquals(document.Resolve(member), shown)) Add(member);
                    }
                }
                else if (!ReferenceEquals(entry, shown))
                {
                    Add(entry);
                }
            }
        }
        while (queue.Count > 0)
        {
            var form = queue.Dequeue();
            if (document.Dict(document.Dict(form.Dictionary, "Resources"), "XObject") is not { } drawn) continue;
            foreach (var (_, value) in drawn.Entries.ToList()) Add(value);
        }
        return found;
    }

    private static bool Certain(Scan scan, Glyph glyph, bool annotated)
    {
        if (glyph.Mode is < 0 or > 2 || glyph.Vertical) return false;
        if (glyph.Unseen) return true;
        if (scan.Solids.Any(p => p.Cover is { } cover && p.Order > glyph.Order && (scan.ClipText is not { } clip || p.Order < clip)
            && glyph.Bounds.Left >= cover.Left && glyph.Bounds.Right <= cover.Right && glyph.Bounds.Bottom >= cover.Bottom && glyph.Bounds.Top <= cover.Top)) return true;
        return glyph.PlainWhite && !annotated && !scan.Solids.Any(p => p.Order < glyph.Order && !p.Light
            && p.Bounds.Left <= glyph.Bounds.Right && p.Bounds.Right >= glyph.Bounds.Left && p.Bounds.Bottom <= glyph.Bounds.Top && p.Bounds.Top >= glyph.Bounds.Bottom);
    }

    // The glyphs of each show: one operator's glyphs follow each other, and a form drawn twice shows the same operator twice, so a
    // run of glyphs ends where the position in the operator's strings does not go on.
    private static List<List<Glyph>> Shows(List<Glyph> glyphs)
    {
        var shows = new List<List<Glyph>>();
        foreach (var glyph in glyphs)
        {
            if (shows.Count > 0 && shows[^1][^1] is var last && Equals(last.Run, glyph.Run) && (glyph.Element, glyph.Offset).CompareTo((last.Element, last.Offset)) > 0)
            {
                shows[^1].Add(glyph);
            }
            else
            {
                shows.Add([glyph]);
            }
        }
        return shows;
    }

    /// <summary>Takes the hidden shows out of pages and forms; returns how many went.</summary>
    public int StripHidden()
    {
        var runs = HiddenRuns().Where(r => r.Value is not null).ToList();
        int removed = 0;
        foreach (var group in runs.GroupBy(r => (r.Key.Form, Page: r.Key.Form is null ? r.Key.Page : -1)))
        {
            var (form, pageIndex) = group.Key;
            var page = form is null ? document.Pages[pageIndex] : null;
            byte[] data;
            try
            {
                data = form is null ? SanitizeData.ReadContents(document, page!) : document.Data(form);
            }
            catch (PdfReadException)
            {
                throw PdfReadException.Damaged("A form could not be read, so the hidden text could not be removed; nothing was removed.");
            }
            var operations = ContentParser.Parse(data);
            var edits = new List<(ContentOperation Op, string Text)>();
            foreach (var run in group.OrderBy(r => r.Key.Operator))
            {
                if (run.Key.Operator >= operations.Count) continue;
                var op = operations[run.Key.Operator];
                var moved = run.Value!.Value;
                string advance = Advance(moved, op);
                string text = op.Operator switch
                {
                    "'" => advance.Length > 0 ? "T* " + advance : "T*",
                    "\"" => Replacement(op) + (advance.Length > 0 ? " " + advance : ""),
                    _ => advance,
                };
                edits.Add((op, text));
            }
            if (edits.Count == 0) continue;
            var output = new MemoryStream();
            int position = 0;
            foreach (var (op, text) in edits)
            {
                output.Write(data, position, op.Start - position);
                output.Write(System.Text.Encoding.Latin1.GetBytes(text));
                position = op.End;
            }
            output.Write(data, position, data.Length - position);
            var stream = new PdfStream(new PdfDictionary(), []);
            if (form is null)
            {
                PdfGraph.SetData(stream, output.ToArray());
                page!.Dictionary["Contents"] = document.Add(stream);
            }
            else
            {
                PdfGraph.SetData(form, output.ToArray());
            }
            removed += edits.Count;
        }
        return removed;
    }

    private static bool Contains(PdfRect box, double x, double y) => x >= box.Left && x <= box.Right && y >= box.Bottom && y <= box.Top;

    private static bool Holds(PdfRect outer, PdfRect inner) =>
        inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Bottom >= outer.Bottom - 0.5 && inner.Top <= outer.Top + 0.5;

    /// <summary>Takes the text objects whose every show is in render mode 3 out of pages and forms; returns how many shows went.</summary>
    public int Strip()
    {
        int removed = 0;
        foreach (var page in document.Pages)
        {
            byte[] data = SanitizeData.ReadContents(document, page);
            if (Rewrite(data) is not { } rebuilt) continue;
            removed += rebuilt.Removed;
            var stream = new PdfStream(new PdfDictionary(), []);
            PdfGraph.SetData(stream, rebuilt.Data);
            page.Dictionary["Contents"] = document.Add(stream);
        }
        foreach (var (_, value) in PdfGraph.Objects(document))
        {
            if (value is not PdfStream stream || document.Name(stream.Dictionary, "Subtype") != "Form") continue;
            byte[] data;
            try
            {
                data = document.Data(stream);
            }
            catch (PdfReadException)
            {
                throw PdfReadException.Damaged("A form could not be read, so the invisible text could not be removed; nothing was removed.");
            }
            if (Rewrite(data) is not { } rebuilt) continue;
            removed += rebuilt.Removed;
            PdfGraph.SetData(stream, rebuilt.Data);
        }
        return removed;
    }

    private static (byte[] Data, int Removed)? Rewrite(byte[] data)
    {
        if (data.AsSpan().IndexOf("Tr"u8) < 0) return null;
        var operations = ContentParser.Parse(data);
        var saved = new Stack<int>();
        int mode = 0;
        var edits = new List<(ContentOperation Op, string Text)>();
        var segment = new List<(ContentOperation Op, int Mode)>();
        bool inText = false;
        foreach (var op in operations)
        {
            switch (op.Operator)
            {
                case "q":
                    saved.Push(mode);
                    break;
                case "Q" when saved.Count > 0:
                    mode = saved.Pop();
                    break;
                case "Tr":
                    if (op.Number(0) is { } m) mode = (int)m;
                    break;
                case "BT":
                    inText = true;
                    segment.Clear();
                    break;
                case "Tj" or "TJ" or "'" or "\"" when inText:
                    segment.Add((op, mode));
                    break;
                case "ET":
                    inText = false;
                    if (segment.Count > 0 && segment.All(s => s.Mode == 3))
                    {
                        foreach (var (shown, _) in segment) edits.Add((shown, Replacement(shown)));
                    }
                    segment.Clear();
                    break;
            }
        }
        if (edits.Count == 0) return null;
        var output = new MemoryStream();
        int position = 0;
        foreach (var (op, text) in edits)
        {
            output.Write(data, position, op.Start - position);
            output.Write(System.Text.Encoding.Latin1.GetBytes(text));
            position = op.End;
        }
        output.Write(data, position, data.Length - position);
        return (output.ToArray(), edits.Count);
    }

    // The line moves of ' and " stay, so text that follows is placed where it was.
    private static string Replacement(ContentOperation op) => op.Operator switch
    {
        "'" => "T*",
        "\"" when op.Operands.Count >= 3 => $"{op.Operands[^3]} Tw {op.Operands[^2]} Tc T*",
        "\"" => "T*",
        _ => "",
    };
}
