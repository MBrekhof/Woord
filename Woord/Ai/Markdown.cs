using System.Text.RegularExpressions;
using DevExpress.XtraRichEdit.API.Native;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Woord.Ai;

/// <summary>Models answer in Markdown; this puts it into a document as real formatting.</summary>
static partial class Markdown
{
    // Raw HTML is off: the text of a model may be steered by whatever document it has read.
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().UseEmphasisExtras().DisableHtml().Build();

    /// <summary>
    /// Inserts Markdown and returns its range. Text without any formatting takes over that of its surroundings, unless it
    /// has to become <paramref name="normal"/> paragraphs. With merge fields given, {{Name}} becomes a real field.
    /// </summary>
    public static DocumentRange Insert(SubDocument document, DocumentPosition position, string markdown, IReadOnlyCollection<string>? mergeFields = null, bool normal = false)
    {
        var (lead, parsed, trail) = Split(markdown, normal);
        DocumentRange range;
        if (IsPlain(parsed) && !normal) range = document.InsertText(position, PlainText(markdown));
        else
        {
            // The editor would download a picture from the web, and its address can carry text out of the document.
            foreach (var image in parsed.Descendants<LinkInline>().Where(l => l.IsImage).ToList())
                image.ReplaceBy(new LiteralInline($"[{string.Concat(image.Descendants<LiteralInline>())}]"), copyChildren: false);
            var html = parsed.ToHtml(Pipeline).Replace("<table>", "<table border=\"1\" cellspacing=\"0\" cellpadding=\"4\">");
            if (!Visible().IsMatch(html)) return document.CreateRange(position, 0);
            range = HasBlocks(parsed) || normal
                ? InsertBlocks(document, position, html, parsed[0] is ParagraphBlock)
                : InsertInline(document, position.ToInt(), lead, html, trail);
        }
        return mergeFields is { Count: > 0 } ? AddMergeFields(document, range, mergeFields) : range;
    }

    /// <summary>
    /// The editor gives the last inserted paragraph the format of the one it lands in, so a heading or list item there would
    /// become normal text. A mark in a paragraph of its own takes that place, and goes away again.
    /// </summary>
    static DocumentRange InsertBlocks(SubDocument document, DocumentPosition position, string html, bool joinsText)
    {
        var start = position.ToInt();
        if (!joinsText && start > document.Paragraphs.Get(position).Range.Start.ToInt())
        {
            document.InsertText(position, "\r\n");
            start++;
        }
        var end = document.InsertHtmlText(document.CreatePosition(start), html + "<p>&#167;</p>", InsertOptions.MatchDestinationFormatting).End.ToInt();
        var nothingFollows = document.Paragraphs.Get(document.CreatePosition(end)).Range.End.ToInt() == end + 1;
        var extra = nothingFollows ? 2 : 1; // with the paragraph mark in front, or else the text after it stays a paragraph
        document.Delete(document.CreateRange(end - extra, extra));
        return document.CreateRange(start, end - extra - start);
    }

    static DocumentRange InsertInline(SubDocument document, int start, string lead, string html, string trail)
    {
        var before = document.Range.Length;
        if (trail.Length > 0) document.InsertText(document.CreatePosition(start), trail);
        document.InsertHtmlText(document.CreatePosition(start), html, InsertOptions.MatchDestinationFormatting);
        if (lead.Length > 0) document.InsertText(document.CreatePosition(start), lead);
        return document.CreateRange(start, document.Range.Length - before);
    }

    /// <summary>Whether the text brings paragraphs with a format of their own, instead of going into an existing one.</summary>
    public static bool HasBlocks(string markdown) => HasBlocks(Split(markdown, normal: false).Parsed);

    static bool HasBlocks(MarkdownDocument parsed) => !IsPlain(parsed) && parsed is not [ParagraphBlock];

    /// <summary>
    /// Markdown drops the spaces around a text, and makes a list of a single line such as "2. Overview". Within a paragraph
    /// neither is what was meant, so there they are kept apart from the Markdown.
    /// </summary>
    static (string Lead, MarkdownDocument Parsed, string Trail) Split(string markdown, bool normal)
    {
        var text = markdown.ReplaceLineEndings("\n").Trim('\n');
        var parts = Edges().Match(text);
        var inner = Markdig.Markdown.Parse(parts.Groups[2].Value, Pipeline);
        return normal || HasBlocks(inner) ? ("", Markdig.Markdown.Parse(text, Pipeline), "") : (parts.Groups[1].Value, inner, parts.Groups[3].Value);
    }

    static bool IsPlain(MarkdownDocument parsed) =>
        parsed.All(b => b is ParagraphBlock) && parsed.Descendants<Inline>().All(i => i is LiteralInline or LineBreakInline or ContainerInline { Parent: null });

    static string PlainText(string markdown) =>
        Escapes().Replace(BlankLines().Replace(markdown.ReplaceLineEndings("\n").Trim('\n'), "\n"), "$1").Replace("\n", "\r\n");

    static DocumentRange AddMergeFields(SubDocument document, DocumentRange range, IReadOnlyCollection<string> names)
    {
        foreach (var name in names)
            // From the back, so that the positions in front stay right.
            foreach (var found in document.FindAll("{{" + name + "}}", SearchOptions.None, range).Reverse())
            {
                var start = found.Start.ToInt();
                var code = name.Any(c => !char.IsLetterOrDigit(c) && c != '_') ? $"MERGEFIELD \"{name}\"" : $"MERGEFIELD {name}";
                document.Replace(found, code); // the code keeps the format of the text, and the field takes that of its code
                document.Fields.Create(document.CreateRange(start, code.Length)).Update(); // only this one: others could change length, or load a picture from the web
            }
        return range;
    }

    [GeneratedRegex(@"^( *(?:\d+[.)] +(?=[^\n]*$))?)(.*?)( *)$", RegexOptions.Singleline)] private static partial Regex Edges();
    [GeneratedRegex(@">[^<]*[^<\s]|<hr")] private static partial Regex Visible();
    [GeneratedRegex(@"\\([!-/:-@\[-`{-~\n])")] private static partial Regex Escapes();
    [GeneratedRegex(@"\n[ \t]*(\n[ \t]*)+")] private static partial Regex BlankLines();
}
