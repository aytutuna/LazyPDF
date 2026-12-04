using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LazyPDF.Core;

namespace LazyPDF.Core.Tests;

// The corpus of the sanitizer golden: files with something of every kind in them, each marked, run through "Clean for
// sharing" with three sets of options, and what the engine reads back from each result, with the markers that are still in
// its bytes (a leak, if it is not meant to be). Read by the Rust port (LazyKit testdata/pdf/sanitize). Run with
// LAZYPDF_WRITE_GOLDEN=1 to write the files and the output again.
internal static class SanitizeCorpusGolden
{
    public static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "Tests", "Fixtures", "golden", "sanitize", "corpus"));

    private static string Hex(string text) => string.Concat(Encoding.Latin1.GetBytes(text).Select(b => b.ToString("X2")));

    public static IReadOnlyList<(string Name, byte[] File)> Cases()
    {
        var cases = new List<(string, byte[])>();
        cases.Add(("dirty", SanitizeKit.Dirty()));

        cases.Add(("actions", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Visible) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</S /GoTo /D [3 0 R /Fit] /Next 24 0 R>>");
            pdf.Obj(24, "<</S /JavaScript /JS (MARKERJS1) /Next 25 0 R>>");
            pdf.Obj(25, "<</S /URI /URI (http://MARKERURL1.example/) /Next [26 0 R 27 0 R]>>");
            pdf.Obj(26, "<</S /Launch /F (MARKERLAUNCH1.exe)>>");
            pdf.Obj(27, "<</S /Named /N /NextPage /Next <</S /JavaScript /JS (MARKERJS2)>>>>");
            pdf.Obj(21, "<</S /JavaScript /JS (MARKERJS3)>>");
            pdf.Obj(22, "<</S /JavaScript /JS (MARKERJS4) /Next 28 0 R>>");
            pdf.Obj(28, "<</S /SubmitForm /F (http://MARKERSUBMIT.example/)>>");
            pdf.Obj(23, "<</S /GoTo /D [3 0 R /Fit]>>");
            pdf.Obj(29, "<</S /Rendition /JS (MARKERJS6) /OP 0>>");
            pdf.Obj(30, "<</Type /Annot /Subtype /Link /Rect [0 0 10 10] /A 25 0 R>>");
            pdf.Obj(31, "<</Type /Annot /Subtype /Link /Rect [20 0 30 10] /A 34 0 R>>");
            pdf.Obj(32, "<</Type /Annot /Subtype /Link /Rect [40 0 50 10] /A 38 0 R /AA <</E 24 0 R /X 21 0 R>>>>");
            pdf.Obj(34, "<</S /GoTo /D [3 0 R /Fit] /Next 35 0 R>>");
            pdf.Obj(35, "<</S /JavaScript /JS (MARKERJS7) /Next [36 0 R 37 0 R]>>");
            pdf.Obj(36, "<</S /GoTo /D [3 0 R /XYZ 0 0 0]>>");
            pdf.Obj(37, "<</S /Named /N /PrevPage>>");
            pdf.Obj(38, "<</S /JavaScript /JS (MARKERJS8) /Next [36 0 R 37 0 R]>>");
            pdf.Stream(40, "", "<xdp><script>MARKERXFA</script></xdp>");
            pdf.Obj(41, "<</Type /Annot /Subtype /Link /Rect [60 0 70 10] /A <</S /URI /URI (http://MARKERURL2.example/)>> /PA <</S /JavaScript /JS (MARKERJS9)>>>>");
        }, pageExtra: "/AA <</O 29 0 R /C <</S /JavaScript /JS (MARKERJS5)>>>> /Annots [30 0 R 31 0 R 32 0 R 41 0 R]",
        catalogExtra: "/OpenAction 20 0 R /AA <</WC 21 0 R>> /URI <</Base (http://MARKERBASE.example/)>> " +
            "/Names <</JavaScript <</Names [(a) 22 0 R]>> /Templates <</Names [(t) 23 0 R]>>>> /AcroForm <</Fields [] /XFA 40 0 R>>")));

        cases.Add(("layers", OptimizeKit.Build(
            "/OC /L1 BDC 1 0 0 rg 0 0 50 50 re f BT /F1 12 Tf 10 10 Td (MARKERHIDDENTEXT) Tj ET EMC " +
            "BT /F1 12 Tf 10 100 Td (VISIBLETEXT) Tj ET /OC /L2 BDC BT /F1 12 Tf 10 120 Td (SHOWNLAYER) Tj ET EMC " +
            "/OC /M1 BDC BT /F1 12 Tf 10 140 Td (MARKERHIDDENMEMBER) Tj ET EMC " +
            "q /Fm0 Do Q q /Fm1 Do Q q 20 0 0 20 100 100 cm /Im0 Do Q",
            "/Font <</F1 8 0 R>> /Properties <</L1 5 0 R /L2 6 0 R /M1 7 0 R>> /XObject <</Fm0 9 0 R /Fm1 10 0 R /Im0 11 0 R>>",
            pdf =>
            {
                pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYER)>>");
                pdf.Obj(6, "<</Type /OCG /Name (Shown)>>");
                pdf.Obj(7, "<</Type /OCMD /OCGs [5 0 R]>>");
                pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(9, "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /OC 5 0 R", "BT /F1 12 Tf (MARKERHIDDENFORM) Tj ET");
                pdf.Stream(10, "/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources <</Font <</F1 8 0 R>> /Properties <</L1 5 0 R>>>>",
                    "BT /F1 12 Tf 10 60 Td (INSIDEVISIBLE) Tj ET /OC /L1 BDC BT /F1 12 Tf (MARKERINSIDEHIDDEN) Tj ET EMC");
                pdf.Stream(11, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /OC 5 0 R", "H");
                pdf.Obj(12, "<</Type /Annot /Subtype /Stamp /Rect [0 0 10 10] /OC 5 0 R /Contents (MARKERHIDDENNOTE)>>");
                pdf.Obj(13, "<</Type /Annot /Subtype /Stamp /Rect [10 0 20 10] /OC 6 0 R /Contents (SHOWNNOTE)>>");
            }, pageExtra: "/Annots [12 0 R 13 0 R]",
            catalogExtra: "/OCProperties <</OCGs [5 0 R 6 0 R] /D <</OFF [5 0 R] /Order [5 0 R 6 0 R]>>>>")));

        cases.Add(("forms", OptimizeKit.Build("BT /F1 12 Tf 10 180 Td (Form) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Tx /T (name) /V (MARKERFORMV) /DV (MARKERFORMDV) /Rect [10 100 150 120] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(21, "<</T (group) /FT /Tx /V (MARKERPARENTV) /DV (MARKERPARENTDV) /Kids [22 0 R 23 0 R]>>");
            pdf.Obj(22, "<</Type /Annot /Subtype /Widget /T (a) /Parent 21 0 R /Rect [10 60 150 80] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(23, "<</Type /Annot /Subtype /Widget /T (b) /Parent 21 0 R /Rect [10 30 150 50] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(24, "<</Type /Annot /Subtype /Widget /FT /Btn /T (check) /V /Yes /AS /Yes /Rect [160 100 180 120] /P 3 0 R /AP <</N <</Yes 30 0 R /Off 31 0 R>>>>>>");
            pdf.Obj(25, "<</Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (pick) /Opt [(MARKEROPT1) (MARKEROPT2)] /V (MARKEROPT2) /I [1] /Rect [160 60 190 80] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(26, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (push) /Rect [160 30 190 50] /P 3 0 R /MK <</CA (MARKERBUTTON)>>>>");
            pdf.Stream(30, "/Type /XObject /Subtype /Form /BBox [0 0 20 20]", "0 0 20 20 re f");
            pdf.Stream(31, "/Type /XObject /Subtype /Form /BBox [0 0 20 20]", "");
        }, pageExtra: "/Annots [20 0 R 22 0 R 23 0 R 24 0 R 25 0 R 26 0 R]",
        catalogExtra: "/AcroForm <</Fields [20 0 R 21 0 R 24 0 R 25 0 R 26 0 R] /DA (/Helv 0 Tf 0 g) /DR <</Font <</Helv 8 0 R>>>>>>")));

        cases.Add(("signed", OptimizeKit.Build("BT /F1 12 Tf 10 180 Td (Signed) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /V 21 0 R /Rect [10 10 100 40] /P 3 0 R /AP <</N 22 0 R>>>>");
            pdf.Obj(21, "<</Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <" + Hex("MARKERCMS") + "> /Reason (MARKERREASON) /Name (MARKERSIGNER) /Location (MARKERPLACE)>>");
            pdf.Stream(22, "/Type /XObject /Subtype /Form /BBox [0 0 90 30]", "BT /F1 8 Tf 2 10 Td (MARKERSIGNATUREAP) Tj ET");
            pdf.Obj(23, "<</Type /TransformParams /P 2 /V /1.2>>");
            pdf.Obj(24, "<</Certs [25 0 R]>>");
            pdf.Stream(25, "", "MARKERCERT");
        }, pageExtra: "/Annots [20 0 R]",
        catalogExtra: "/AcroForm <</Fields [20 0 R] /SigFlags 3>> /Perms <</DocMDP 21 0 R>> /DSS 24 0 R")));

        cases.Add(("hidden-text", OptimizeKit.Build(
            "BT /F1 12 Tf 10 190 Td (SHOWN) Tj ET " +
            "1 1 1 rg BT /F1 12 Tf 10 170 Td (MARKERWHITE) Tj ET 0 g " +
            "BT /F1 12 Tf 10 150 Td (MARKERCOVERED) Tj ET 0.5 g q 100 0 0 20 5 145 cm /Im0 Do Q 0 g " +
            "/GS0 gs BT /F1 12 Tf 10 130 Td (MARKERALPHA) Tj ET /GS1 gs " +
            "BT /F1 0.5 Tf 10 110 Td (MARKERTINY) Tj ET " +
            "BT /F1 12 Tf -5000 100 Td (MARKERAWAY) Tj ET " +
            "BT 3 Tr /F1 12 Tf 10 90 Td (MARKEROCR) Tj ET " +
            "BT 3 Tr /F1 12 Tf 10 70 Td (MARKEROCRTWO) Tj 0 Tr (MARKERMIXED) Tj ET " +
            "BT 3 Tr /F1 12 Tf 10 50 Td 14 TL (MARKEROCRTHREE) ' 1 2 (MARKEROCRFOUR) \" ET " +
            "q 3 Tr BT /F1 12 Tf 10 30 Td (MARKEROCRFIVE) Tj ET Q BT /F1 12 Tf 10 10 Td (AFTERQ) Tj ET",
            "/Font <</F1 8 0 R>> /ExtGState <</GS0 <</ca 0>> /GS1 <</ca 1>>>> /XObject <</Im0 9 0 R>>",
            pdf =>
            {
                pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "H");
            })));

        cases.Add(("attachments", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Attach) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Kids [21 0 R 22 0 R] /Limits [(a) (z)]>>");
            pdf.Obj(21, "<</Names [(a.txt) 23 0 R] /Limits [(a) (m)]>>");
            pdf.Obj(22, "<</Names [(n.txt) 24 0 R] /Limits [(n) (z)]>>");
            pdf.Obj(23, "<</Type /Filespec /F (a.txt) /EF <</F 30 0 R>>>>");
            pdf.Obj(24, "<</Type /Filespec /F (n.txt) /UF (n.txt) /EF <</UF 31 0 R>> /RF <</F 31 0 R>>>>");
            pdf.Obj(25, "<</Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /Contents (MARKERATTNOTE) /FS 26 0 R>>");
            pdf.Obj(26, "<</Type /Filespec /F (c.txt) /EF <</F 32 0 R>>>>");
            pdf.Stream(30, "/Type /EmbeddedFile", "MARKERATTACHA");
            pdf.Stream(31, "/Type /EmbeddedFile", "MARKERATTACHN");
            pdf.Stream(32, "/Type /EmbeddedFile", "MARKERATTACHC");
            pdf.Obj(33, "<</Type /StructTreeRoot /K 34 0 R>>");
            pdf.Obj(34, "<</Type /StructElem /S /Document /K [35 0 R 36 0 R]>>");
            pdf.Obj(35, "<</Type /StructElem /S /Link /P 34 0 R /K <</Type /OBJR /Obj 25 0 R /Pg 3 0 R>>>>");
            pdf.Obj(36, "<</Type /StructElem /S /Note /P 34 0 R /K [<</Type /OBJR /Obj 25 0 R /Pg 3 0 R>> 0]>>");
            pdf.Obj(37, "<</Collection <</Type /Collection>>>>");
        }, pageExtra: "/Annots [25 0 R] /AF [26 0 R]",
        catalogExtra: "/Names <</EmbeddedFiles 20 0 R>> /AF [23 0 R] /Collection <</Type /Collection /Schema <</Type /CollectionSchema>>>> /StructTreeRoot 33 0 R")));

        cases.Add(("comments", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Comments) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Text /Rect [0 0 10 10] /Contents (MARKERNOTE1) /Popup 21 0 R /T (MARKERAUTHOR1)>>");
            pdf.Obj(21, "<</Type /Annot /Subtype /Popup /Rect [0 0 100 100] /Parent 20 0 R>>");
            pdf.Obj(22, "<</Type /Annot /Subtype /Highlight /Rect [0 20 10 30] /QuadPoints [0 30 10 30 0 20 10 20] /Contents (MARKERNOTE2)>>");
            pdf.Obj(23, "<</Type /Annot /Subtype /FreeText /Rect [0 40 50 60] /DA (/Helv 12 Tf 0 g) /Contents (MARKERNOTE3)>>");
            pdf.Obj(24, "<</Type /Annot /Subtype /Link /Rect [0 70 10 80] /Border [0 0 0]>>");
            pdf.Obj(25, "<</Type /Annot /Subtype /Stamp /Rect [0 90 10 100] /Contents (MARKERNOTE4)>>");
            pdf.Obj(26, "<</Type /StructTreeRoot /K 27 0 R>>");
            pdf.Obj(27, "<</Type /StructElem /S /Document /K [28 0 R]>>");
            pdf.Obj(28, "<</Type /StructElem /S /Note /P 27 0 R /K <</Type /OBJR /Obj 20 0 R /Pg 3 0 R>>>>");
            pdf.Obj(29, "[20 0 R 21 0 R 22 0 R 23 0 R 24 0 R 25 0 R]");
        }, pageExtra: "/Annots 29 0 R", catalogExtra: "/StructTreeRoot 26 0 R")));

        cases.Add(("paths", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Paths) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Link /Rect [0 0 10 10] /A <</S /GoToR /F 24 0 R /D [0 /Fit]>>>>");
            pdf.Obj(24, "<</Type /Filespec /F (C:\\\\Users\\\\bob\\\\MARKERPATH1.pdf) /UF (/home/bob/MARKERPATH2.pdf) /DOS (C:\\\\MARKERDOS.pdf) /Mac (Macintosh HD:MARKERMAC.pdf) /Unix (/MARKERUNIX.pdf)>>");
            pdf.Obj(21, "<</Type /Annot /Subtype /Link /Rect [10 0 20 10] /A <</S /Launch /F (C:\\\\Tools\\\\MARKERLAUNCHPATH.exe) /Win <</F (MARKERWINF.exe) /D (C:\\\\MARKERWIND) /P (MARKERWINP) /O (open)>>>>>>");
            pdf.Obj(22, "<</Type /Filespec /FS /URL /F (http://MARKERURLSPEC.example/dir/file.pdf)>>");
            pdf.Obj(23, "<</Type /Filespec /FS /URL /F (file:///C:/MARKERFILEURL/file.pdf)>>");
            pdf.Obj(25, "<</Type /Filespec /F 26 0 R>>");
            pdf.Obj(26, "<</Type /Filespec /F (D:\\\\MARKERNESTED\\\\inner.pdf)>>");
            pdf.Obj(27, "<</Type /XObject /Subtype /Image /OPI <</1.3 <</Type /OPI /Version 1.3 /F 28 0 R>>>>>>");
            pdf.Obj(28, "<</Type /Filespec /F (E:\\\\MARKEROPI\\\\pic.tif)>>");
        }, pageExtra: "/Annots [20 0 R 21 0 R] /Extra [22 0 R 23 0 R 25 0 R 27 0 R]")));

        cases.Add(("metadata", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Meta) Tj ET q /Fm0 Do Q", "/Font <</F1 8 0 R>> /XObject <</Fm0 9 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Metadata 22 0 R /PieceInfo <</App <</Data (MARKERFORMPIECE)>>>> /LastModified (D:20260101000000Z) /ACME_Form (MARKERFORMPRIV)", "");
            pdf.Stream(20, "/Type /Metadata /Subtype /XML", "<x:xmpmeta>MARKERXMPCATALOG</x:xmpmeta>");
            pdf.Stream(21, "/Type /Metadata /Subtype /XML", "<x:xmpmeta>MARKERXMPPAGE</x:xmpmeta>");
            pdf.Stream(22, "/Type /Metadata /Subtype /XML", "<x:xmpmeta>MARKERXMPFORM</x:xmpmeta>");
            pdf.Obj(23, "<</Title (MARKERTITLE) /Author (MARKERAUTHOR) /Producer (MARKERPRODUCER) /CreationDate (D:20260101000000Z)>>");
            pdf.Obj(24, "<</Type /XObject /Subtype /Image /Width 1 /Height 1>>");
        }, pageExtra: "/Metadata 21 0 R /PieceInfo <</App <</Data (MARKERPAGEPIECE)>>>> /LastModified (D:20260101000000Z) /Thumb 24 0 R /ID (MARKERPAGEID) /ACME_Page (MARKERPAGEPRIV)",
        catalogExtra: "/Metadata 20 0 R /PieceInfo <</App <</Data (MARKERCATPIECE)>>>> /LastModified (D:20260101000000Z) /SpiderInfo <</X (MARKERSPIDER)>> /Names <</IDS <</Names []>> /URLS <</Names []>>>> /Co_Private (MARKERCATPRIV)")));

        // What a sanitizer does not look at: it is here so that the golden shows what stays.
        // Scripts behind actions that stay, direct ones and ones in an array that is an object of its own.
        cases.Add(("actions-kept", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Kept) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</S /GoTo /D [3 0 R /Fit] /Next <</S /Named /N /NextPage /Next 22 0 R>>>>");
            pdf.Obj(22, "<</S /JavaScript /JS (MARKERDIRECTJS) /Next <</S /GoTo /D [3 0 R /Fit] /Next 23 0 R>>>>");
            pdf.Obj(23, "<</S /JavaScript /JS (MARKERLASTJS)>>");
            pdf.Obj(30, "<</S /GoTo /D [3 0 R /Fit] /Next 31 0 R>>");
            pdf.Obj(31, "[32 0 R <</S /Named /N /PrevPage /Next 23 0 R>> 33 0 R]");
            pdf.Obj(32, "<</S /GoTo /D [3 0 R /Fit] /Next 23 0 R>>");
            pdf.Obj(33, "<</S /JavaScript /JS (MARKERSECONDJS) /Next <</S /Named /N /LastPage /Next 23 0 R>>>>");
            pdf.Obj(34, "<</Type /Annot /Subtype /Link /Rect [0 0 10 10] /A 30 0 R>>");
        }, pageExtra: "/Annots [34 0 R]", catalogExtra: "/OpenAction 20 0 R")));

        // Hidden content that no page paints, an appearance on a hidden layer, and a file whose form cannot be read.
        string layerCatalog2 = "/OCProperties <</OCGs [5 0 R 6 0 R] /D <</OFF [5 0 R]>>>>";
        string layerCatalog = "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>>";
        cases.Add(("layers-reach", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (FIRSTOP) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Watermark /Rect [0 0 20 20] /AP <</N 21 0 R /D 22 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 20 20]", "BT (SHOWN) Tj ET");
            pdf.Stream(22, "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources <</Properties <</L 5 0 R>>>>", "/OC /L BDC BT (MARKERPRESSED) Tj ET EMC BT (PRESSEDSHOWN) Tj ET");
            pdf.Obj(23, "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [1 0 0 1 0 0] /CharProcs <</a 24 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10] /Resources <</Properties <</L 5 0 R>>>>>>");
            pdf.Stream(24, "", "10 0 d0 /OC /L BDC 0 0 5 5 re f EMC MARKERGLYPH");
            pdf.Obj(25, "<</Type /Annot /Subtype /Watermark /Rect [30 0 50 20] /AP <</N 26 0 R>>>>");
            pdf.Stream(26, "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /OC 5 0 R", "BT (MARKERHIDDENAPPEARANCE) Tj ET");
            pdf.Obj(27, "<</Type /Annot /Subtype /Watermark /Rect [60 0 80 20] /AP <</N 28 0 R>>>>");
            pdf.Stream(28, "/Type /XObject /Subtype /Form /BBox [0 0 20 20]", "BT (KEPTAPPEARANCE) Tj ET");
        }, pageExtra: "/Annots [20 0 R 25 0 R 27 0 R]", catalogExtra: layerCatalog)));
        cases.Add(("layers-unreadable", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (FIRSTOP) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Watermark /Rect [0 0 20 20] /AP <</N 21 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Filter /FlateDecode", "this is not deflate data");
        }, pageExtra: "/Annots [20 0 R]", catalogExtra: layerCatalog)));

        // A field with no default appearance, so that nothing can draw its value again, and file names with wide characters.
        cases.Add(("field-no-default", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Field) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Tx /T (name) /V (MARKERFIELDVALUE) /Rect [10 10 150 30] /P 3 0 R /AP <</N 21 0 R>> /AS /N>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 140 20]", "BT 2 5 Td (MARKERAPPEARANCE) Tj ET");
        }, pageExtra: "/Annots [20 0 R]", catalogExtra: "/AcroForm <</Fields [20 0 R]>>")));
        cases.Add(("wide-paths", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Wide) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Link /Rect [0 0 10 10] /A <</S /Launch /F <FEFF8CC7 6599 002F 5831 544A 002E 0070 0064 0066>>>>>>".Replace(" ", ""));
            pdf.Obj(21, "<</Type /Annot /Subtype /Link /Rect [10 0 20 10] /A <</S /GoToR /F 22 0 R /D [0 /Fit]>>>>");
            pdf.Obj(22, "<</Type /Filespec /F (MARKERDIR\\351/MARKERNAME\\351.pdf) /UF (MARKERUFDIR\\351\\\\MARKERUFNAME.pdf)>>");
        }, pageExtra: "/Annots [20 0 R 21 0 R]")));
        // Names that two pages use for different things.
        byte[] TwoPages(string page1, string page2, string content2, Action<TestPdf> more, string fonts2 = "")
        {
            var pdf = new TestPdf();
            pdf.Obj(1, $"<</Type /Catalog /Pages 2 0 R {layerCatalog2}>>");
            pdf.Obj(2, "<</Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200]>>");
            pdf.Obj(3, $"<</Type /Page /Parent 2 0 R /Contents 10 0 R /Resources <</Properties <</oc1 5 0 R>> /XObject <</Im0 12 0 R {page1}>> /Font <</F1 15 0 R>>>>>>");
            pdf.Obj(4, $"<</Type /Page /Parent 2 0 R /Contents 11 0 R /Resources <</Properties <</oc1 6 0 R>> /XObject <</Im0 13 0 R {page2}>> /Font <</F1 15 0 R {fonts2}>>>>>>");
            pdf.Obj(5, "<</Type /OCG /Name (MARKERHIDDENNAME)>>");
            pdf.Obj(6, "<</Type /OCG /Name (Shown)>>");
            pdf.Stream(10, "", page1.Contains("Fm0") ? "q /Fm0 Do Q /OC /oc1 BDC BT (MARKERPAGEONE) Tj ET EMC q 10 0 0 10 0 0 cm /Im0 Do Q" : "/OC /oc1 BDC BT (MARKERPAGEONE) Tj ET EMC q 10 0 0 10 0 0 cm /Im0 Do Q BT /F1 12 Tf (b) Tj ET");
            pdf.Stream(11, "", content2);
            pdf.Stream(12, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /OC 5 0 R", "H");
            pdf.Stream(13, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "V");
            pdf.Obj(15, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            more(pdf);
            return pdf.Finish();
        }
        const string formDict = "/Type /XObject /Subtype /Form /BBox [0 0 50 50]";
        cases.Add(("names-form", TwoPages("", "/Fm0 14 0 R", "q /Fm0 Do Q", pdf =>
            pdf.Stream(14, formDict, "/OC /oc1 BDC BT (FORMSHOWN) Tj ET EMC q 5 0 0 5 0 0 cm /Im0 Do Q"))));
        cases.Add(("names-hidden-form", TwoPages("/Fm0 14 0 R", "", "BT (PAGETWOSHOWN) Tj ET", pdf =>
            pdf.Stream(14, formDict, "/OC /oc1 BDC BT (MARKERFORM) Tj ET EMC q 5 0 0 5 0 0 cm /Im0 Do Q BT (FORMKEPT) Tj ET"))));
        cases.Add(("names-mixed", TwoPages("/Fm0 14 0 R", "/Fm0 14 0 R", "q /Fm0 Do Q", pdf =>
            pdf.Stream(14, formDict, "/OC /oc1 BDC BT (MARKERSHAREDFORM) Tj ET EMC"))));
        string type3 = "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [1 0 0 1 0 0] /CharProcs <</a 21 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10]>>";
        cases.Add(("names-glyph", TwoPages("", "", "BT /F2 12 Tf (a) Tj ET", pdf =>
        {
            pdf.Obj(16, type3);
            pdf.Stream(21, "", "10 0 d0 q 5 0 0 5 0 0 cm /Im0 Do Q MARKERGLYPH");
        }, "/F2 16 0 R")));

        // A chain of direct actions with a script at its end, and a push button with a hidden pressed look.
        string chain = "<</S /JavaScript /JS (MARKERDEEPJS)>>";
        for (int i = 0; i < 70; i++) chain = $"<</S /Named /N /NextPage /Next {chain}>>";
        cases.Add(("actions-deep", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Deep) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>"), catalogExtra: $"/OpenAction {chain}")));
        cases.Add(("button-hidden-look", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Button) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (go) /Rect [0 0 40 20] /P 3 0 R /AP <</N 21 0 R /D 22 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 0 40 20]", "BT (BUTTONSHOWN) Tj ET");
            pdf.Stream(22, "/Type /XObject /Subtype /Form /BBox [0 0 40 20] /OC 5 0 R", "BT (MARKERPRESSEDLOOK) Tj ET");
        }, pageExtra: "/Annots [20 0 R]", catalogExtra: "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>> /AcroForm <</Fields [20 0 R]>>")));
        // Streams that run in the resources of whatever uses them: a soft mask group, a widget's icon and a glyph of a font a
        // graphics state names, and one that nobody uses at all.
        string layerHidden = "/OCProperties <</OCGs [5 0 R] /D <</OFF [5 0 R]>>>>";
        cases.Add(("smask-group", OptimizeKit.Build("/GS0 gs 0 0 10 10 re f BT /F1 12 Tf (x) Tj ET", "/Font <</F1 8 0 R>> /Properties <</oc1 5 0 R>> /ExtGState <</GS0 <</Type /ExtGState /SMask <</Type /Mask /S /Luminosity /G 30 0 R>>>>>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(30, "/Type /XObject /Subtype /Form /BBox [0 0 50 50]", "/OC /oc1 BDC BT (MARKERSMASK) Tj ET EMC BT (SMASKKEPT) Tj ET");
        }, catalogExtra: layerHidden)));
        cases.Add(("mk-icon", OptimizeKit.Build("BT /F1 12 Tf (x) Tj ET", "/Font <</F1 8 0 R>> /Properties <</oc1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (go) /Rect [0 0 40 20] /P 3 0 R /MK <</I 31 0 R>>>>");
            pdf.Stream(31, "/Type /XObject /Subtype /Form /BBox [0 0 40 20]", "/OC /oc1 BDC BT (MARKERICON) Tj ET EMC BT (ICONKEPT) Tj ET");
        }, pageExtra: "/Annots [20 0 R]", catalogExtra: layerHidden + " /AcroForm <</Fields [20 0 R]>>")));
        cases.Add(("state-font", OptimizeKit.Build("/GS1 gs BT (a) Tj ET q 1 0 0 1 0 0 cm /Im0 Do Q", "/Properties <</oc1 5 0 R>> /XObject <</Im0 12 0 R>> /ExtGState <</GS1 <</Type /ExtGState /Font [16 0 R 12]>>>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Obj(16, "<</Type /Font /Subtype /Type3 /FontBBox [0 0 10 10] /FontMatrix [1 0 0 1 0 0] /CharProcs <</a 21 0 R>> /Encoding <</Type /Encoding /Differences [97 /a]>> /FirstChar 97 /LastChar 97 /Widths [10]>>");
            pdf.Stream(21, "", "10 0 d0 q 5 0 0 5 0 0 cm /Im0 Do Q MARKERGLYPHTEXT");
            pdf.Stream(12, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /OC 5 0 R", "H");
        }, catalogExtra: layerHidden)));
        cases.Add(("no-caller", OptimizeKit.Build("BT (page) Tj ET", "/Properties <</oc1 5 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERNAME)>>");
            pdf.Stream(40, "/Type /XObject /Subtype /Form /BBox [0 0 50 50]", "/OC /oc1 BDC BT (MARKERLOST) Tj ET EMC");
        }, catalogExtra: layerHidden + " /PieceInfo <</App <</Data 40 0 R>>>>")));
        // An OCR file with a form that cannot be read: a scan counts, cleaning up with invisible text taken out stops.
        cases.Add(("scan-damaged-form", OptimizeKit.Build("BT 3 Tr /F1 12 Tf 10 100 Td (MARKEROCR) Tj ET q /Fm0 Do Q", "/Font <</F1 8 0 R>> /XObject <</Fm0 9 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, "/Type /XObject /Subtype /Form /BBox [0 0 50 50] /Filter /FlateDecode", "this is not deflate data");
        })));

        // The kinds that are off unless asked for: bookmark titles, page labels and layer names; alternative text; tooltips and choices;
        // hidden text.
        cases.Add(("opt-labels", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Labels) Tj ET", "/Font <</F1 8 0 R>> /Properties <</L1 5 0 R /L2 6 0 R>>", pdf =>
        {
            pdf.Obj(5, "<</Type /OCG /Name (MARKERLAYERONE)>>");
            pdf.Obj(6, "<</Type /OCG /Name (MARKERLAYERTWO)>>");
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Outlines /First 21 0 R /Last 22 0 R /Count 3>>");
            pdf.Obj(21, "<</Title (MARKEROUTLINEONE) /Parent 20 0 R /Next 22 0 R /First 23 0 R /Last 23 0 R /Count 1 /Dest [3 0 R /Fit]>>");
            pdf.Obj(22, "<</Title (MARKEROUTLINETWO) /Parent 20 0 R /Prev 21 0 R /Dest [3 0 R /Fit]>>");
            pdf.Obj(23, "<</Title (MARKEROUTLINETHREE) /Parent 21 0 R /Dest [3 0 R /Fit]>>");
            pdf.Obj(24, "<</Nums [0 <</S /r /P (MARKERLABELPREFIX)>>]>>");
        }, catalogExtra: "/Outlines 20 0 R /PageLabels 24 0 R /OCProperties <</OCGs [5 0 R 6 0 R] /D <</Name (MARKERCONFIGNAME) /Creator (MARKERCREATOR) /Order [(MARKERGROUPLABEL) [5 0 R 6 0 R]]>>>>")));
        cases.Add(("opt-alt", OptimizeKit.Build("/Figure <</Alt (MARKERINLINEALT) /MCID 0 /Lang (en)>> BDC BT /F1 12 Tf 10 100 Td (Figure) Tj ET EMC /Span <</ActualText (MARKERINLINEACTUAL) /MCID 1>> BDC BT /F1 12 Tf 10 80 Td (Span) Tj ET EMC /P /MCID 2 BDC q /Fm0 Do Q EMC q 10 0 0 10 0 0 cm /Im0 Do Q",
            "/Font <</F1 8 0 R>> /XObject <</Im0 9 0 R /Fm0 10 0 R>> /Properties <</MC0 11 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Alt (MARKERIMAGEALT)", "H");
            pdf.Stream(10, "/Type /XObject /Subtype /Form /BBox [0 0 50 50]", "/Span <</ActualText (MARKERFORMACTUAL)>> BDC BT (inside) Tj ET EMC");
            pdf.Obj(11, "<</MCID 3 /ActualText (MARKERPROPERTYACTUAL)>>");
            pdf.Obj(20, "<</Type /StructTreeRoot /K 21 0 R>>");
            pdf.Obj(21, "<</Type /StructElem /S /Figure /Alt (MARKERSTRUCTALT) /ActualText (MARKERSTRUCTACTUAL) /T (MARKERSTRUCTTITLE) /K 0 /Pg 3 0 R>>");
        }, catalogExtra: "/StructTreeRoot 20 0 R")));
        cases.Add(("opt-form", OptimizeKit.Build("BT /F1 12 Tf 10 190 Td (Choices) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (combo) /TU (MARKERTIPONE) /Opt [[(a) (MARKERDISPLAYA)] [(b) (MARKERDISPLAYB)] [(c) (MARKERDISPLAYC)]] /V (b) /I [1] /TI 1 /Rect [10 150 100 170] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(21, "<</Type /Annot /Subtype /Widget /FT /Ch /T (list) /Ff 2097152 /Opt [(MARKERONE) (MARKERTWO) (MARKERTHREE)] /V [(MARKERONE) (MARKERTHREE)] /I [0 2] /Rect [10 100 100 140] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(22, "<</Type /Annot /Subtype /Widget /FT /Ch /Ff 393216 /T (edit) /Opt [(MARKEREDITA) (MARKEREDITB)] /V (typed by hand) /Rect [10 60 100 90] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(23, "<</Type /Annot /Subtype /Widget /FT /Tx /T (text) /TU (MARKERTIPTWO) /Rect [10 20 100 40] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(24, "<</T (group) /FT /Ch /V (MARKERPARENTB) /Opt [(MARKERPARENTA) (MARKERPARENTB)] /Kids [25 0 R]>>");
            pdf.Obj(25, "<</Type /Annot /Subtype /Widget /T (kid) /Parent 24 0 R /Rect [110 20 200 40] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(26, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 32768 /T (radio) /Opt [(MARKERRADIOONE) (MARKERRADIOTWO)] /V /0 /Rect [110 60 130 80] /P 3 0 R>>");
        }, pageExtra: "/Annots [20 0 R 21 0 R 22 0 R 23 0 R 25 0 R 26 0 R]",
        catalogExtra: "/AcroForm <</Fields [20 0 R 21 0 R 22 0 R 23 0 R 24 0 R 26 0 R] /DA (/Helv 0 Tf 0 g) /DR <</Font <</Helv 8 0 R>>>>>>")));
        // A choice list is cut by what its field held before the form data is reset, and a list box stops drawing what went.
        cases.Add(("opt-form-ap", OptimizeKit.Build("BT /F1 12 Tf 10 190 Td (Lists) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(21, "<</Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (combo) /Opt [(Red) (Green) (MARKERBLUE)] /V (Green) /Rect [0 0 100 20] /P 3 0 R>>");
            pdf.Obj(22, "<</Type /Annot /Subtype /Widget /FT /Ch /T (list) /Opt [(One) (MARKERLISTTWO)] /V (One) /Rect [0 30 100 80] /P 3 0 R /AP <</N 23 0 R>>>>");
            pdf.Obj(24, "<</Type /Annot /Subtype /Widget /FT /Ch /T (none) /Opt [(MARKERNOTHELD) (MARKERTOO)] /Rect [0 90 100 120] /P 3 0 R /AP <</N 23 0 R>>>>");
            pdf.Stream(23, "/Type /XObject /Subtype /Form /BBox [0 0 100 50] /Resources <</Font <</Helv 8 0 R>>>>", "/Tx BMC BT /Helv 10 Tf 2 30 Td (One) Tj 0 -12 Td (MARKERLISTSHOWN) Tj ET EMC");
        }, pageExtra: "/Annots [21 0 R 22 0 R 24 0 R]",
        catalogExtra: "/AcroForm <</Fields [21 0 R 22 0 R 24 0 R] /DA (/Helv 0 Tf 0 g) /DR <</Font <</Helv 8 0 R>>>>>>")));
        // The held value is the marker: with the form data removed the lists stay whole, with it kept they are cut to it.
        cases.Add(("opt-form-held", OptimizeKit.Build("BT /F1 12 Tf 10 190 Td (Held) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(21, "<</Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (combo) /TU (MARKERHELDTIP) /Opt [(Red) (MARKERHELDCOMBO) (Blue)] /V (MARKERHELDCOMBO) /I [1] /TI 1 /Rect [0 0 100 20] /P 3 0 R>>");
            pdf.Obj(22, "<</Type /Annot /Subtype /Widget /FT /Ch /T (list) /Opt [(One) (MARKERHELDLIST) (Two)] /V [(MARKERHELDLIST)] /I [1] /Rect [0 30 100 80] /P 3 0 R /AP <</N 23 0 R>>>>");
            pdf.Stream(23, "/Type /XObject /Subtype /Form /BBox [0 0 100 50] /Resources <</Font <</Helv 8 0 R>>>>", "/Tx BMC BT /Helv 10 Tf 2 30 Td (MARKERHELDLIST) Tj ET EMC");
        }, pageExtra: "/Annots [21 0 R 22 0 R]",
        catalogExtra: "/AcroForm <</Fields [21 0 R 22 0 R] /DA (/Helv 0 Tf 0 g) /DR <</Font <</Helv 8 0 R>>>>>>")));
        cases.Add(("opt-usage", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Usage) Tj ET", "/Font <</F1 8 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Obj(5, "<</Type /OCG /Name (Layer 1) /Usage <</User <</Type /Ind /Name (MARKERUSERNAME)>> /CreatorInfo <</Creator (MARKERCREATORNAME) /Subtype /Artwork>>>>>>");
        }, catalogExtra: "/OCProperties <</OCGs [5 0 R] /D <</Order [5 0 R]>>>>")));
        // Text that cannot be seen next to text that can; the shows after a hidden one keep their place.
        cases.Add(("opt-hidden", System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(OptimizeKit.Build(
            "BT /F1 12 Tf 10 190 Td (SHOWN) Tj ET " +
            "BT /F1 12 Tf 10 170 Td 1 g (MARKERWHITE) Tj 0 g (AFTERWHITE) Tj ET " +
            "BT /F1 12 Tf 10 150 Td (MARKERCOVERED) Tj ET q 0.5 g 130 0 0 20 5 145 cm /Im0 Do Q 0 g " +
            "BT /F1 12 Tf 10 130 Td (MARKERHALFCOVER) Tj ET q 60 0 0 20 5 125 cm /Im0 Do Q " +
            "/GS0 gs BT /F1 12 Tf 10 110 Td (MARKERALPHA) Tj ET /GS1 gs " +
            "BT /F1 0.5 Tf 10 100 Td (MARKERTINY) Tj ET " +
            "BT /F1 12 Tf -5000 90 Td (MARKERAWAY) Tj ET " +
            "BT /F1 12 Tf 14 TL 10 70 Td 1 g (MARKERQUOTE) ' 0 g (AFTERQUOTE) Tj ET " +
            "BT /F1 12 Tf 10 40 Td 1 g [(MARKERKERN) -300 (MORE)] TJ 0 g (AFTERKERN) Tj ET " +
            "q 1 0 0 1 0 0 cm /Fm0 Do Q q 1 0 0 1 0 0 cm /Fm1 Do Q BT /F1 12 Tf 10 20 Td (END) Tj ET",
            "/Font <</F1 8 0 R>> /ExtGState <</GS0 <</ca 0>> /GS1 <</ca 1>>>> /XObject <</Im0 9 0 R /Fm0 10 0 R /Fm1 11 0 R>>",
            pdf =>
            {
                pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "H");
                pdf.Stream(10, "/Type /XObject /Subtype /Form /BBox [0 0 300 300] /Resources <</Font <</F1 8 0 R>>>>", "BT /F1 12 Tf 150 150 Td 1 g (MARKERFORMWHITE) Tj 0 g (FORMAFTER) Tj ET");
                pdf.Stream(11, "/Type /XObject /Subtype /Form /BBox [0 0 300 300] /Resources <</Font <</F1 8 0 R>>>>", "BT /F1 12 Tf 150 120 Td 1 g (MARKERFORMTWO) Tj ET");
            }))))); 
        // Text that looks hidden to a looser rule and is not: each of these must keep its marker when hidden text is removed.
        static byte[] Keep(string content, string resources, Action<TestPdf>? more = null, string pageExtra = "", string catalogExtra = "") =>
            OptimizeKit.Build(content, "/Font <</F1 8 0 R>> " + resources, pdf =>
            {
                pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "H");
                more?.Invoke(pdf);
            }, pageExtra, catalogExtra);
        static byte[] Picture(string content, string resources, string imageEntries, string catalogExtra = "") =>
            OptimizeKit.Build(content, "/Font <</F1 8 0 R>> " + resources, pdf =>
            {
                pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 " + imageEntries, "H");
                pdf.Obj(10, "<</Type /OCG /Name (Secret)>>");
            }, "", catalogExtra);
        const string Layers = "/OCProperties <</OCGs [10 0 R] /D <</OFF [10 0 R]>>>>";
        cases.Add(("hid-cropped", Picture("BT /F1 12 Tf 150 50 Td (MARKERCROPVIS) Tj ET q 0 0 100 200 re W n 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>>", "")));
        cases.Add(("hid-cropped-shape", Picture("BT /F1 12 Tf 150 50 Td (MARKERSHAPEVIS) Tj ET q 0 0 m 100 0 l 100 200 l 0 200 l h 0 0 m 200 0 l 0 200 l h W n 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>>", "")));
        cases.Add(("hid-layer-picture", Picture("BT /F1 12 Tf 50 50 Td (MARKERUNDERHIDDEN) Tj ET q 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>>", "/OC 10 0 R", Layers)));
        cases.Add(("hid-alpha", Picture("BT /F1 12 Tf 50 50 Td (MARKERUNDERALPHA) Tj ET q /G1 gs 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>> /ExtGState <</G1 <</ca 0.3>>>>", "")));
        cases.Add(("hid-mask", Picture("BT /F1 12 Tf 50 50 Td (MARKERUNDERMASK) Tj ET q 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>>", "/Mask [0 255]")));
        cases.Add(("hid-multiply", Picture("BT /F1 12 Tf 50 50 Td (MARKERUNDERMULT) Tj ET q /G1 gs 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>> /ExtGState <</G1 <</BM /Multiply>>>>", "")));
        cases.Add(("hid-clipmode", Picture("q BT 5 Tr /F1 40 Tf 10 50 Td (MARKERCLIP) Tj ET 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R>>", "")));
        cases.Add(("hid-oc-around", Picture("BT /F1 12 Tf 50 50 Td (MARKERUNDEROC) Tj ET /OC /L1 BDC q 200 0 0 200 0 0 cm /Im0 Do Q EMC", "/XObject <</Im0 9 0 R>> /Properties <</L1 10 0 R>>", "", Layers)));
        cases.Add(("hid-spot", Keep("/CS0 cs 1 sc BT /F1 12 Tf 50 50 Td (MARKERSPOT) Tj ET",
            "/ColorSpace <</CS0 [/Separation /Tint /DeviceGray <</FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1>>]>>")));
        cases.Add(("hid-background", Keep("0 g 0 0 200 200 re f 1 g BT /F1 12 Tf 50 50 Td (MARKERWHITEONDARK) Tj ET", "")));
        cases.Add(("hid-stroke-background", Keep("0 G 40 w 0 60 m 200 60 l S 1 g BT /F1 12 Tf 50 50 Td (MARKERWHITEONLINE) Tj ET", "")));
        cases.Add(("hid-annotated", Keep("1 g BT /F1 12 Tf 50 50 Td (MARKERWHITEANNOT) Tj ET", "", pdf =>
        {
            pdf.Obj(20, "<</Type /Annot /Subtype /Highlight /Rect [0 40 200 70] /QuadPoints [0 70 200 70 0 40 200 40] /C [0 0 0] /F 4 /AP <</N 21 0 R>>>>");
            pdf.Stream(21, "/Type /XObject /Subtype /Form /BBox [0 40 200 70]", "0 g 0 40 200 30 re f");
        }, "/Annots [20 0 R]")));
        cases.Add(("hid-form-annotation", Keep("/Fm0 Do q 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R /Fm0 10 0 R>>", pdf =>
        {
            pdf.Stream(10, "/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources <</Font <</F1 8 0 R>>>>", "BT /F1 12 Tf 50 100 Td (MARKERFORMAP) Tj ET");
            pdf.Obj(20, "<</Type /Annot /Subtype /Stamp /Rect [0 0 200 200] /F 4 /AP <</N 10 0 R>>>>");
        }, "/Annots [20 0 R]")));
        // The form is under the picture on the page, and also the look of a pressed button, which is never walked.
        cases.Add(("hid-form-look", Keep("/Fm0 Do q 200 0 0 200 0 0 cm /Im0 Do Q", "/XObject <</Im0 9 0 R /Fm0 10 0 R>>", pdf =>
        {
            pdf.Stream(10, "/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources <</Font <</F1 8 0 R>>>>", "BT /F1 12 Tf 50 100 Td (MARKERFORMLOOK) Tj ET");
            pdf.Stream(11, "/Type /XObject /Subtype /Form /BBox [0 0 40 20]", "0 0 40 20 re S");
            pdf.Obj(20, "<</Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (go) /Rect [0 0 40 20] /P 3 0 R /F 4 /AP <</N 11 0 R /D 10 0 R>>>>");
        }, "/Annots [20 0 R]", "/AcroForm <</Fields [20 0 R]>>")));
        cases.Add(("hid-spacing", Keep("BT /F1 10 Tf 2 Tc 3 Tw 80 Tz 10 50 Td 1 1 1 rg [(A B) -120 (C)] TJ 0 g (MARKERAFTER) Tj ET", "")));
        {
            // More fills than the scan keeps: whether the white text sits on a dark one is no longer known.
            var content = new System.Text.StringBuilder();
            for (int i = 0; i < 20_001; i++) content.Append($"0 0 0 rg {i % 180} 0 1 1 re f\n");
            content.Append("0 g 0 0 200 200 re f 1 g BT /F1 12 Tf 50 50 Td (MARKERWHITEONDARKCAP) Tj ET");
            using var packed = new MemoryStream();
            using (var z = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true)) z.Write(System.Text.Encoding.Latin1.GetBytes(content.ToString()));
            cases.Add(("hid-capped", OptimizeKit.Build("", "/Font <</F1 8 0 R>>", pdf =>
            {
                pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
                pdf.Stream(30, "/Filter /FlateDecode", packed.ToArray());
            }, contents: "30 0 R")));
        }
        cases.Add(("other", OptimizeKit.Build("BT /F1 12 Tf 10 100 Td (Other) Tj ET q 20 0 0 20 0 0 cm /Im0 Do Q", "/Font <</F1 8 0 R>> /XObject <</Im0 9 0 R>> /Properties <</L2 6 0 R>>", pdf =>
        {
            pdf.Obj(8, "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica>>");
            pdf.Stream(9, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Alt (MARKERIMAGEALT)", "H");
            pdf.Obj(6, "<</Type /OCG /Name (MARKERVISIBLELAYER)>>");
            pdf.Obj(20, "<</Type /Outlines /First 21 0 R /Last 21 0 R /Count 1>>");
            pdf.Obj(21, "<</Title (MARKEROUTLINE) /Parent 20 0 R /Dest [3 0 R /Fit]>>");
            pdf.Obj(22, "<</Type /Annot /Subtype /Link /Rect [0 0 10 10] /Contents (MARKERLINKCONTENTS) /Border [0 0 0]>>");
            pdf.Obj(23, "<</Type /Annot /Subtype /Widget /FT /Tx /T (tip) /TU (MARKERTOOLTIP) /Rect [10 10 50 30] /P 3 0 R /DA (/Helv 0 Tf 0 g)>>");
            pdf.Obj(24, "<</Type /StructTreeRoot /K 25 0 R>>");
            pdf.Obj(25, "<</Type /StructElem /S /Figure /Alt (MARKERSTRUCTALT) /ActualText (MARKERACTUAL) /T (MARKERSTRUCTTITLE) /K 0 /Pg 3 0 R>>");
            pdf.Obj(26, "<</Nums [0 <</S /D /P (MARKERLABEL)>>]>>");
            pdf.Obj(27, "<</Dest1 [3 0 R /Fit]>>");
        }, pageExtra: "/Annots [22 0 R 23 0 R]",
        catalogExtra: "/Outlines 20 0 R /StructTreeRoot 24 0 R /PageLabels 26 0 R /Dests 27 0 R /Lang (MARKERLANG) /AcroForm <</Fields [23 0 R] /DA (/Helv 0 Tf 0 g) /DR <</Font <</Helv 8 0 R>>>>>> /OCProperties <</OCGs [6 0 R] /D <</Order [6 0 R]>>>>")));
        return cases;
    }

    private static string FormHash(PdfDocument d, PdfStream form)
    {
        try
        {
            return Sha(d.Data(form));
        }
        catch (PdfReadException)
        {
            return "unreadable";
        }
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()[..16];

    public static IEnumerable<string> MarkersOf(byte[] file)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        void Take(byte[] bytes)
        {
            foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(bytes), "MARKER[A-Z0-9]*")) found.Add(m.Value);
        }
        Take(file);
        using var document = PdfDocument.Open(file);
        foreach (int number in document.ObjectNumbers)
        {
            if (document.Get(number) is not PdfStream stream) continue;
            try
            {
                Take(document.Data(stream));
            }
            catch (PdfReadException)
            {
            }
        }
        return found;
    }

    private static string Names(IEnumerable<string> names) => string.Join(",", names.Order(StringComparer.Ordinal));

    public static IEnumerable<string> Facts(byte[] file, IReadOnlyList<string> markers)
    {
        yield return $"leaks {string.Join(",", markers.Where(m => OptimizeKit.Everywhere(file, m)))}";
        using var d = PdfDocument.Open(file);
        yield return $"pages {d.Pages.Count}";
        yield return $"catalog {Names(d.Catalog.Entries.Select(e => e.Key))}";
        yield return $"names {Names(d.Dict(d.Catalog, "Names")?.Entries.Select(e => e.Key) ?? [])}";
        // /DR is left out: the C# engine adds a font to it when it draws a field again, the Rust one does not draw a field it has no default appearance for.
        yield return $"acroform {Names((d.Dict(d.Catalog, "AcroForm")?.Entries.Select(e => e.Key) ?? []).Where(k => k != "DR"))}";
        yield return $"ocproperties {d.Catalog.ContainsKey("OCProperties")} layers {PdfLayers.Read(d).Layers.Count}";
        yield return $"layer names {string.Join("|", PdfLayers.Read(d).Layers.Select(l => l.Name))}";
        var titles = new List<string>();
        var seenItems = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var pendingItems = new Stack<PdfDictionary>();
        if (d.Dict(d.Dict(d.Catalog, "Outlines"), "First") is { } firstItem) pendingItems.Push(firstItem);
        while (pendingItems.Count > 0)
        {
            var item = pendingItems.Pop();
            if (!seenItems.Add(item)) continue;
            titles.Add(PdfText.Read(d, item, "Title") ?? "-");
            if (d.Dict(item, "Next") is { } nextItem) pendingItems.Push(nextItem);
            if (d.Dict(item, "First") is { } childItem) pendingItems.Push(childItem);
        }
        yield return $"outlines {string.Join("|", titles)}";
        yield return $"trailer {Names(d.Trailer.Entries.Select(e => e.Key).Where(k => k is "Info" or "Encrypt"))}";
        for (int index = 0; index < d.Pages.Count; index++)
        {
            var page = d.Pages[index];
            var contents = new List<byte>();
            var value = d.Resolve(page.Dictionary["Contents"]);
            foreach (var item in value is PdfArray list ? list.Items : [value ?? PdfNull.Instance])
            {
                if (d.Resolve(item) is PdfStream part)
                {
                    contents.AddRange(d.Data(part));
                    contents.Add((byte)'\n');
                }
            }
            yield return $"p{index} contents {Sha([.. contents])}";
            yield return $"p{index} keys {Names(page.Dictionary.Entries.Select(e => e.Key))}";
            yield return $"p{index} annots {string.Join(",", (d.Array(page.Dictionary, "Annots")?.Items ?? []).Select(i => d.Name(d.Resolve(i) as PdfDictionary, "Subtype") ?? "-"))}";
            foreach (var entry in (d.Dict(page.Resources, "XObject")?.Entries ?? []).OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                if (d.Resolve(entry.Value) is PdfStream form && d.Name(form.Dictionary, "Subtype") == "Form") yield return $"p{index} form {entry.Key} {FormHash(d, form)}";
            }
        }
        foreach (var field in PdfForm.Read(d).Fields.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            yield return $"field {field.Name} {field.Kind} value={field.Value ?? "-"} dv={field.DefaultValue ?? "-"} opt={string.Join("|", field.Options.Select(o => o.Export))}";
        }
        var actions = new List<string>();
        foreach (var dictionary in PdfGraph.AllDictionaries(d))
        {
            if (dictionary["S"] is PdfName s && dictionary.ContainsKey("Next") | dictionary.ContainsKey("JS") | dictionary.ContainsKey("F") | dictionary.ContainsKey("URI") | dictionary.ContainsKey("N") | dictionary.ContainsKey("D") | dictionary.ContainsKey("R") | dictionary.ContainsKey("OP"))
                actions.Add(s.Value);
        }
        actions.Sort(StringComparer.Ordinal);
        yield return $"actions {string.Join(",", actions)}";
        int objects = 0, files = 0;
        foreach (var dictionary in PdfGraph.AllDictionaries(d))
        {
            if (dictionary.ContainsKey("EF")) files++;
        }
        foreach (int number in d.ObjectNumbers) if (d.Get(number) is not null) objects++;
        yield return $"files {files}";
    }

    private static string Spell(IReadOnlyList<SanitizeFinding> findings) => string.Join(" ", findings.Select(f => $"{f.Item}={f.Count}"));

    public static string Run()
    {
        var output = new StringBuilder();
        foreach (var (name, file) in Cases())
        {
            var markers = MarkersOf(file).ToList();
            using var scanned = PdfDocument.Open(file);
            output.Append("> ").Append(name).Append(" scan\n< ").Append(Spell(new PdfSanitizer(scanned).Scan())).Append('\n');
            var variants = new (string Label, SanitizeOptions Options)[]
            {
                ("default", new SanitizeOptions()),
                ("text", new SanitizeOptions { InvisibleText = true }),
                ("more", new SanitizeOptions { HiddenText = true, OutlineTitles = true, AltText = true, FormHints = true, PageLabels = true, LayerNames = true }),
                ("hints", new SanitizeOptions { FormData = false, FormHints = true }),
                ("keep", new SanitizeOptions
                {
                    JavaScript = false, LaunchActions = false, EmbeddedFiles = false, HiddenLayers = false, Comments = false, FormData = false,
                    Metadata = false, PieceInfo = false, Thumbnails = false, SearchIndexes = false, ExternalLinks = false, FilePaths = false,
                }),
            };
            foreach (var (label, options) in variants)
            {
                using var document = PdfDocument.Open(file);
                output.Append("> ").Append(name).Append(' ').Append(label).Append('\n');
                SanitizeResult result;
                try
                {
                    result = new PdfSanitizer(document).Run(options);
                }
                catch (PdfReadException)
                {
                    output.Append("< error").Append((char)10);
                    continue;
                }
                output.Append("< removed ").Append(Spell(result.Removed)).Append('\n');
                output.Append("< kept ").Append(Spell(result.Kept)).Append('\n');
                foreach (string fact in Facts(result.Bytes, markers)) output.Append("< ").Append(fact).Append('\n');
            }
        }
        return output.ToString();
    }
}
