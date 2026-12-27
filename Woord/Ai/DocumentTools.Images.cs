using System.ComponentModel;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;

namespace Woord.Ai;

/// <summary>Pictures that an image model makes. The user reads the description first, and decides about the picture.</summary>
public sealed partial class DocumentTools
{
    const int MaxDescription = 2000;

    string InsertImage(
        [Description("What the picture has to show, in a few sentences: subject, style, colours, mood. Take over nothing from the document that the picture does not need, such as names or numbers.")] string description,
        [Description("square, landscape or portrait")] string shape = "landscape",
        [Description("Exact text from the paragraph to put the picture after. Leave out for the place of the cursor.")] string after = "",
        [Description("Put it at the end of the document")] bool at_end = false,
        CancellationToken cancellation = default)
    {
        const string What = "a picture";
        try
        {
            if (!Enum.TryParse<ImageShape>(shape.Trim(), ignoreCase: true, out var form) || !Enum.IsDefined(form)) return "Error: the shape has to be square, landscape or portrait.";
            if (string.IsNullOrWhiteSpace(description)) return "Error: the description is empty.";
            if (description.Length > MaxDescription) return $"Error: the description has {description.Length} characters. Use at most {MaxDescription}.";
            // Before the window: nobody has to pay for a picture that has nowhere to go.
            if (editor.ReadOnly || !editor.Enabled) return "Error: the document cannot be changed right now.";
            if (Place(after, at_end, What, out var problem) == null) return $"Error: {problem}";

            var made = image!(description, form, cancellation);
            cancellation.ThrowIfCancellationRequested(); // then it was not the user who closed the window
            if (made == null) return "The user closed the window without a picture. Do not try again unless the user asks for it.";

            // The window can have been open for minutes.
            if (editor.IsDisposed || editor.ReadOnly || !editor.Enabled) return "Error: the document cannot be changed right now.";
            if (Place(after, at_end, What, out problem) is not { } paragraph) return $"Error: {problem}";
            Insert(made, paragraph);
            return "Inserted.";
        }
        catch (ImageException e) { return $"Error: {e.Message}"; }
        catch (Exception e) when (e is not OperationCanceledException) { return $"Error: that did not work ({e.GetType().Name}). Read the document before you go on."; }
    }

    void Insert(MadeImage made, Paragraph paragraph)
    {
        var document = editor.Document;
        SizeF pixels;
        using (var bitmap = ImageMaker.Load(made.Data)) pixels = bitmap.Size;
        // As wide as the text, but a portrait would take the whole page then.
        var text = TextSize(paragraph);
        var scale = text.Width > 0 && text.Height > 0 ? Math.Min(text.Width / pixels.Width, text.Height / 2 / pixels.Height) : 0;
        // Not by way of a document of its own: InsertDocumentContent takes the theme of that one along, and Undo does not bring the old one back.
        Change(document, () =>
        {
            var shape = document.Shapes.InsertPicture(OwnParagraph(paragraph).Range.Start, DocumentImageSource.FromStream(new MemoryStream(made.Data)));
            shape.TextWrapping = TextWrappingType.InLineWithText;
            shape.AltText = made.Description;
            if (scale > 0) shape.Size = new SizeF(pixels.Width * scale, pixels.Height * scale);
        });
    }
}
