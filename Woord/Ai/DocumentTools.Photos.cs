using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraRichEdit.Commands;
using Woord.Photos;

namespace Woord.Ai;

/// <summary>Photos of others, with their credit line. Not a tool of the chat: only the user gets something from the web.</summary>
public sealed partial class DocumentTools
{
    /// <summary>Why no photo can go at the cursor, or null.</summary>
    public string? PhotoProblem()
    {
        // The API of the document itself looks at nothing, not even at a protected document.
        if (!editor.Enabled || !editor.CreateCommand(RichEditCommandId.InsertPicture).CanExecute()) return "The document cannot be changed here.";
        return Place("", false, "a photo", out _) == null ? "The cursor is in a header, footer or text box, where a photo cannot go." : null;
    }

    public void InsertPhoto(Photo photo, byte[] data, bool resized)
    {
        var document = editor.Document;
        if (Place("", false, "a photo", out _) is not { } paragraph) return;
        Change(document, () =>
        {
            var own = OwnParagraph(paragraph);
            var start = own.Range.Start.ToInt();
            // The credit first, or the picture would have to be found again.
            var credit = photo.Credit(resized);
            var text = string.Concat(credit.Select(p => p.Text));
            document.InsertText(document.CreatePosition(start), "\r\n" + text);
            var line = document.CreateRange(start + 1, text.Length);
            var at = start + 1 + text.Length;
            foreach (var (part, link) in credit.Reverse()) // from the back, because a link takes room for its address
            {
                at -= part.Length;
                if (link != null) AddLink(document.CreateRange(at, part.Length), link);
            }
            var characters = document.BeginUpdateCharacters(line); // after the links, which bring a format along
            characters.FontSize = 8;
            document.EndUpdateCharacters(characters);
            document.Paragraphs.Get(document.CreatePosition(start)).KeepWithNext = true;
            Insert(new MadeImage(data, photo.Title.Length > 0 ? photo.Title : "Photo"), document.Paragraphs.Get(document.CreatePosition(start)));
        });
        editor.ScrollToCaret();
    }

    void AddLink(DocumentRange range, Uri address)
    {
        var (start, end) = (range.Start.ToInt(), range.End); // the end moves along with what is inserted
        editor.Document.Hyperlinks.Create(range);
        // What Create returns can be another link of the document.
        editor.Document.Hyperlinks.First(h => h.Range.Start.ToInt() >= start && h.Range.End.ToInt() <= end.ToInt()).NavigateUri = address.AbsoluteUri;
    }
}
