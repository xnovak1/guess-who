using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace GuessWho.Catalog.Infrastructure.Wikipedia;

/// <summary>
/// Turns Wikipedia article HTML (Parsoid output) into compact plain text that an LLM can answer questions from:
/// a title heading, the infobox as <c>Key: Value</c> lines, then the article sections as Markdown-like text.
/// References, navigation boxes, media, tables and bibliography sections are dropped.
/// </summary>
internal static partial class WikipediaArticleParser
{
    private const char Separator = '\u001F';

    private const string NoiseSelectors =
        "style, script, link, meta, noscript, figure, img, audio, video, sup.reference, sup.mw-ref, .mw-ref, " +
        ".mw-editsection, .navbox, .navbox-styles, .vertical-navbox, .sidebar, .toc, #toc, .hatnote, .ambox, " +
        ".metadata, .mw-empty-elt, .reflist, .refbegin, .mw-references-wrap, .shortdescription, .noprint, " +
        ".side-box, .sistersitebox, .thumb, .mw-cite-backlink, .ext-phonos, .mwe-math-fallback-image-inline, " +
        ".mwe-math-fallback-image-display";

    private static readonly HashSet<string> ExcludedSections = new(StringComparer.OrdinalIgnoreCase)
    {
        "See also", "Notes", "References", "Further reading", "External links", "Bibliography", "Sources",
        "Citations", "Footnotes", "Works cited", "Explanatory notes", "Notes and references",
        "References and notes", "Cited sources", "General and cited sources", "Informational notes",
    };

    private static readonly HashSet<string> ContainerTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "body", "section", "div", "article", "main", "center", "header", "footer", "aside", "span",
    };

    public static string Parse(string html, string title)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(title);

        var document = new HtmlParser().ParseDocument(html);
        var body = document.Body ?? throw new FormatException("The article HTML has no body.");

        RemoveNoise(body);

        var infobox = body.QuerySelector("table.infobox");
        var infoboxLines = infobox is null ? [] : ReadInfobox(infobox);
        infobox?.Remove();
        foreach (var table in body.QuerySelectorAll("table").ToList())
        {
            table.Remove();
        }

        var output = new OutputBuilder();
        output.Heading(1, Clean(title.Replace('_', ' ')));
        if (infoboxLines.Count > 0)
        {
            output.Heading(2, "Infobox");
            output.Block(string.Join('\n', infoboxLines));
        }

        output.StartArticle();
        new BodyWalker(output).WalkChildren(body);
        return output.ToString();
    }

    private static void RemoveNoise(IElement root)
    {
        foreach (var element in root.QuerySelectorAll(NoiseSelectors).ToList())
        {
            element.Remove();
        }

        foreach (var element in root.QuerySelectorAll("[style]").ToList())
        {
            var style = element.GetAttribute("style")!.Replace(" ", string.Empty, StringComparison.Ordinal);
            if (style.Contains("display:none", StringComparison.OrdinalIgnoreCase))
            {
                element.Remove();
            }
        }
    }

    private static List<string> ReadInfobox(IElement infobox)
    {
        var lines = new List<string>();
        foreach (var row in infobox.QuerySelectorAll("tr"))
        {
            var headers = row.Children.Where(c => c.LocalName == "th").ToList();
            var cells = row.Children.Where(c => c.LocalName == "td").ToList();
            if (headers.Count != 1 || cells.Count != 1)
            {
                continue;
            }

            var label = Clean(InlineText(headers[0], separateBlocks: false));
            var value = JoinValueParts(InlineText(cells[0], separateBlocks: true)
                .Split(Separator)
                .Select(Clean)
                .Where(part => part.Length > 0));

            if (label.Length > 0 && value.Length > 0)
            {
                lines.Add($"{label}: {value}");
            }
        }

        return lines;
    }

    // Joins infobox value parts with commas; a parenthesized part qualifies the previous one ("Name (m. 1895)").
    private static string JoinValueParts(IEnumerable<string> parts)
    {
        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            if (builder.Length > 0)
            {
                builder.Append(part.StartsWith('(') ? " " : ", ");
            }

            builder.Append(part);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Concatenates the text below a node. Line breaks become spaces, or <see cref="Separator"/>
    /// (together with list items and block elements) when <paramref name="separateBlocks"/> is set.
    /// Nested lists are skipped when <paramref name="skipNestedLists"/> is set.
    /// </summary>
    private static string InlineText(INode node, bool separateBlocks, bool skipNestedLists = false)
    {
        var builder = new StringBuilder();
        Append(node);
        return builder.ToString();

        void Append(INode current)
        {
            foreach (var child in current.ChildNodes)
            {
                switch (child)
                {
                    case IText text:
                        builder.Append(text.Data);
                        break;
                    case IElement { LocalName: "br" }:
                        builder.Append(separateBlocks ? Separator : ' ');
                        break;
                    case IElement { LocalName: "ul" or "ol" } when skipNestedLists:
                        break;
                    case IElement element when IsBlock(element):
                        builder.Append(separateBlocks ? Separator : ' ');
                        Append(element);
                        builder.Append(separateBlocks ? Separator : ' ');
                        break;
                    case IElement element:
                        Append(element);
                        break;
                }
            }
        }
    }

    private static bool IsBlock(IElement element) =>
        element.LocalName is "p" or "div" or "li" or "ul" or "ol" or "dl" or "dt" or "dd" or "blockquote";

    private static string Clean(string text)
    {
        var cleaned = text.Replace(' ', ' ').Replace(Separator, ' ');
        cleaned = ZeroWidth().Replace(cleaned, string.Empty);
        cleaned = ReferenceMarker().Replace(cleaned, string.Empty);
        cleaned = Whitespace().Replace(cleaned, " ");
        cleaned = SpaceBeforePunctuation().Replace(cleaned, "$1");
        cleaned = SpaceAfterOpeningBracket().Replace(cleaned, "$1");
        return cleaned.Trim();
    }

    [GeneratedRegex(@"\[(?:\d+|[a-z]{1,2}|citation needed|note \d+|nb \d+|[a-z]+ \d+)\]", RegexOptions.IgnoreCase)]
    private static partial Regex ReferenceMarker();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("[​⁠﻿]")]
    private static partial Regex ZeroWidth();

    [GeneratedRegex(@"\s+([,.;:!?)\]])")]
    private static partial Regex SpaceBeforePunctuation();

    [GeneratedRegex(@"([(\[])\s+")]
    private static partial Regex SpaceAfterOpeningBracket();

    /// <summary>Walks the article body in document order, emitting headings and text blocks.</summary>
    private sealed class BodyWalker(OutputBuilder output)
    {
        // Heading level of an excluded section being skipped, or null when content is kept.
        private int? _skippingBelowLevel;

        public void WalkChildren(IElement parent)
        {
            foreach (var child in parent.Children)
            {
                Walk(child);
            }
        }

        private void Walk(IElement element)
        {
            var name = element.LocalName;
            if (name.Length == 2 && name[0] == 'h' && char.IsAsciiDigit(name[1]))
            {
                OnHeading(name[1] - '0', Clean(InlineText(element, separateBlocks: false)));
                return;
            }

            if (_skippingBelowLevel is not null)
            {
                if (ContainerTags.Contains(name))
                {
                    WalkChildren(element); // a later heading inside may end the skipped section
                }

                return;
            }

            switch (name)
            {
                case "p":
                case "pre":
                    output.Block(Clean(InlineText(element, separateBlocks: false)));
                    break;
                case "ul":
                case "ol":
                    output.Block(string.Join('\n', ListLines(element, depth: 0)));
                    break;
                case "dl":
                    output.Block(string.Join('\n', element.Children
                        .Where(c => c.LocalName is "dt" or "dd")
                        .Select(c => Clean(InlineText(c, separateBlocks: false)))
                        .Where(line => line.Length > 0)));
                    break;
                case "blockquote":
                    var quote = Clean(InlineText(element, separateBlocks: false));
                    output.Block(quote.Length > 0 ? "> " + quote : string.Empty);
                    break;
                default:
                    if (ContainerTags.Contains(name) && element.Children.Any(IsStructural))
                    {
                        WalkChildren(element);
                    }
                    else
                    {
                        output.Block(Clean(InlineText(element, separateBlocks: false)));
                    }

                    break;
            }
        }

        private void OnHeading(int level, string text)
        {
            level = Math.Max(level, 2);
            if (_skippingBelowLevel is { } skipped && level > skipped)
            {
                return;
            }

            _skippingBelowLevel = null;
            if (ExcludedSections.Contains(text))
            {
                _skippingBelowLevel = level;
                return;
            }

            if (text.Length > 0)
            {
                output.Heading(level, text);
            }
        }

        private static bool IsStructural(IElement element) =>
            IsBlock(element) || element.LocalName is "section" or "pre" or "table"
            || (element.LocalName.Length == 2 && element.LocalName[0] == 'h');

        private static IEnumerable<string> ListLines(IElement list, int depth)
        {
            foreach (var item in list.Children.Where(c => c.LocalName == "li"))
            {
                var text = Clean(InlineText(item, separateBlocks: false, skipNestedLists: true));
                if (text.Length > 0)
                {
                    yield return new string(' ', depth * 2) + "- " + text;
                }

                foreach (var nested in item.QuerySelectorAll(":scope > ul, :scope > ol"))
                {
                    foreach (var line in ListLines(nested, depth + 1))
                    {
                        yield return line;
                    }
                }
            }
        }
    }

    /// <summary>Accumulates headings and blank-line separated blocks.</summary>
    private sealed class OutputBuilder
    {
        private readonly StringBuilder _text = new();
        private bool _lastWasHeading;
        private bool _inArticle;
        private bool _articleHasHeading;

        public void StartArticle() => _inArticle = true;

        public void Heading(int level, string text)
        {
            if (_text.Length > 0)
            {
                _text.Append('\n');
            }

            _text.Append('#', level).Append(' ').Append(text).Append('\n');
            _lastWasHeading = true;
            _articleHasHeading |= _inArticle;
        }

        public void Block(string text)
        {
            if (text.Length == 0)
            {
                return;
            }

            // Content before the first section heading is the article lead.
            if (_inArticle && !_articleHasHeading)
            {
                Heading(2, "Overview");
            }

            if (!_lastWasHeading)
            {
                _text.Append('\n');
            }

            _text.Append(text).Append('\n');
            _lastWasHeading = false;
        }

        public override string ToString() => _text.ToString();
    }
}
