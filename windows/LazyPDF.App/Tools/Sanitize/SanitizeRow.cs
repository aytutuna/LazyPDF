using System.Windows;
using LazyPDF.Core;

namespace LazyPDF.App.Tools.Sanitize;

/// <summary>One thing the scan found. Some can be switched off; the rest are always removed or only reported.</summary>
public sealed class SanitizeRow(SanitizeFinding finding)
{
    public SanitizeItem Item { get; } = finding.Item;

    public int Count { get; } = finding.Count;

    public string Label => Loc.T("{0} ({1})", OptimizeText.ItemName(Item), Count);

    public bool CanTick => Item is not (SanitizeItem.PreviousVersions or SanitizeItem.Signatures);

    /// <summary>Invisible text may be a scan's text layer, so it starts off. Comments, form data and web links are things the reader can see, so they start off too, and so do the kinds that change what the file says about itself or what it shows: hidden text, bookmark titles, alternative text, tooltips and choice lists, page labels and layer names.</summary>
    public bool IsChecked { get; set; } = finding.Item is not (SanitizeItem.HiddenText or SanitizeItem.InvisibleText or SanitizeItem.Comments or SanitizeItem.FormData or SanitizeItem.ExternalLinks
        or SanitizeItem.OutlineTitles or SanitizeItem.AltText or SanitizeItem.FormHints or SanitizeItem.PageLabels or SanitizeItem.LayerNames);

    public string Note => Item switch
    {
        SanitizeItem.HiddenText => Loc.T("Text a reader cannot see: white or transparent text, text covered by a picture, and text outside the page. Only text that is certainly hidden is removed."),
        SanitizeItem.InvisibleText => Loc.T("May be the text layer of a scan. Off unless you tick it."),
        SanitizeItem.Comments => Loc.T("Notes, highlights, drawings, stamps and text boxes on the pages. Off unless you tick it."),
        SanitizeItem.FormData => Loc.T("What was typed into the form. Off unless you tick it."),
        SanitizeItem.ExternalLinks => Loc.T("Links to web pages stop working. Off unless you tick it."),
        SanitizeItem.OutlineTitles => Loc.T("Bookmarks stay but lose their titles."),
        SanitizeItem.AltText => Loc.T("Descriptions of pictures and the text a screen reader says in place of the page text."),
        SanitizeItem.FormHints => Loc.T("Field tooltips, and the entries of a choice list other than the ones chosen. A list with nothing chosen is emptied."),
        SanitizeItem.PageLabels => Loc.T("Page numbers go back to 1, 2, 3."),
        SanitizeItem.LayerNames => Loc.T("Layers are called Layer 1, Layer 2 and so on, and the user and creator names of a layer are removed."),
        SanitizeItem.PreviousVersions or SanitizeItem.Signatures => Loc.T("Always removed."),
        _ => "",
    };

    public Visibility NoteVisibility => Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}
