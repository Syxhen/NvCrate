using System.Text;
using System.Text.RegularExpressions;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace NvCrate.App.Services;

internal static partial class MarkdownDialogRenderer
{
    public static StackPanel Render(string markdown, string? dialogTitle = null)
    {
        var root = new StackPanel
        {
            Spacing = 8
        };

        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int i = 0;

        while (i < lines.Length)
        {
            string line = lines[i];
            string trimmed = line.Trim();

            if (string.IsNullOrEmpty(trimmed))
            {
                i++;
                continue;
            }

            if (trimmed is "---" or "***" or "___")
            {
                root.Children.Add(CreateDivider());
                i++;
                continue;
            }

            if (trimmed.StartsWith('#'))
            {
                int level = 0;
                while (level < trimmed.Length && trimmed[level] == '#')
                {
                    level++;
                }

                string headingText = trimmed[level..].Trim();
                bool isDuplicateTitle = level == 1
                    && root.Children.Count == 0
                    && !string.IsNullOrWhiteSpace(dialogTitle)
                    && string.Equals(headingText, dialogTitle.Trim(), StringComparison.OrdinalIgnoreCase);

                if (!isDuplicateTitle && !string.IsNullOrEmpty(headingText))
                {
                    root.Children.Add(CreateHeading(headingText, level));
                }

                i++;
                continue;
            }

            if (IsTableStart(lines, i))
            {
                i = AppendTableCards(root, lines, i);
                continue;
            }

            var paragraphBuilder = new StringBuilder();
            while (i < lines.Length)
            {
                string current = lines[i].Trim();
                if (string.IsNullOrEmpty(current)
                    || current.StartsWith('#')
                    || current is "---" or "***" or "___"
                    || IsTableStart(lines, i))
                {
                    break;
                }

                if (paragraphBuilder.Length > 0)
                {
                    paragraphBuilder.Append(' ');
                }

                paragraphBuilder.Append(current);
                i++;
            }

            if (paragraphBuilder.Length > 0)
            {
                root.Children.Add(CreateRichParagraph(paragraphBuilder.ToString()));
            }
        }

        return root;
    }

    private static TextBlock CreateHeading(string text, int level)
    {
        var block = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            FontWeight = FontWeights.SemiBold,
            FontSize = level switch
            {
                1 => 18,
                2 => 15,
                _ => 14
            },
            Margin = new Thickness(0, level == 1 ? 0 : 8, 0, 2)
        };

        return block;
    }

    private static Border CreateDivider()
    {
        var divider = new Border();
        ApplyCardStyle(divider);
        divider.Height = 1;
        divider.Margin = new Thickness(0, 6, 0, 4);
        divider.BorderThickness = new Thickness(0, 1, 0, 0);
        divider.Padding = new Thickness(0);
        divider.CornerRadius = new CornerRadius(0);
        return divider;
    }

    private static bool IsTableStart(string[] lines, int index)
    {
        if (index + 1 >= lines.Length)
        {
            return false;
        }

        string header = lines[index].Trim();
        string separator = lines[index + 1].Trim();
        return header.StartsWith('|')
            && header.EndsWith('|')
            && separator.StartsWith('|')
            && separator.Contains("---", StringComparison.Ordinal);
    }

    private static int AppendTableCards(StackPanel root, string[] lines, int startIndex)
    {
        string[] headers = SplitTableRow(lines[startIndex]);
        int i = startIndex + 2;

        while (i < lines.Length)
        {
            string trimmed = lines[i].Trim();
            if (!trimmed.StartsWith('|') || !trimmed.EndsWith('|'))
            {
                break;
            }

            string[] cells = SplitTableRow(trimmed);
            if (cells.Length > 0)
            {
                root.Children.Add(CreateTableRowCard(headers, cells));
            }

            i++;
        }

        return i;
    }

    private static Border CreateTableRowCard(string[] headers, string[] cells)
    {
        var content = new StackPanel { Spacing = 4 };

        // Primary row: component name (with inline links) + optional version badge
        var headerRow = new Grid { ColumnSpacing = 8 };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        RichTextBlock titleBlock = CreateRichParagraph(cells[0], boldFirstSegment: true);
        Grid.SetColumn(titleBlock, 0);
        headerRow.Children.Add(titleBlock);

        if (cells.Length > 1 && !string.IsNullOrWhiteSpace(cells[1]))
        {
            var versionText = new TextBlock
            {
                Text = cells[1],
                VerticalAlignment = VerticalAlignment.Top,
                FontSize = 12,
                IsTextSelectionEnabled = true
            };
            ApplyMutedStyle(versionText);
            Grid.SetColumn(versionText, 1);
            headerRow.Children.Add(versionText);
        }

        content.Children.Add(headerRow);

        // Remaining columns (e.g. License, Copyright) formatted cleanly as secondary metadata
        var details = new List<string>();
        for (int c = 2; c < cells.Length; c++)
        {
            if (string.IsNullOrWhiteSpace(cells[c]))
            {
                continue;
            }

            string label = c < headers.Length && !string.IsNullOrWhiteSpace(headers[c])
                ? $"{headers[c]}: {cells[c]}"
                : cells[c];
            details.Add(label);
        }

        if (details.Count > 0)
        {
            var detailBlock = new TextBlock
            {
                Text = string.Join("  •  ", details),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            };
            ApplyMutedStyle(detailBlock);
            content.Children.Add(detailBlock);
        }

        var card = new Border { Child = content };
        ApplyCardStyle(card);
        card.Padding = new Thickness(12, 8, 12, 8);
        card.CornerRadius = new CornerRadius(6);
        return card;
    }

    private static RichTextBlock CreateRichParagraph(string text, bool boldFirstSegment = false)
    {
        var rtb = new RichTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };

        var paragraph = new Paragraph();
        AppendFormattedInlines(paragraph.Inlines, text, boldFirstSegment);
        rtb.Blocks.Add(paragraph);
        return rtb;
    }

    private static void AppendFormattedInlines(InlineCollection inlines, string text, bool boldPlainPrefix)
    {
        int cursor = 0;
        bool isFirstToken = true;

        foreach (Match match in InlineTokenRegex().Matches(text))
        {
            if (match.Index > cursor)
            {
                string plain = text[cursor..match.Index];
                AppendPlainRun(inlines, plain, boldPlainPrefix && isFirstToken);
                isFirstToken = false;
            }

            if (match.Groups["linkText"].Success && match.Groups["linkUrl"].Success)
            {
                string label = match.Groups["linkText"].Value;
                string url = match.Groups["linkUrl"].Value;
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
                {
                    var link = new Hyperlink { NavigateUri = uri };
                    if (boldPlainPrefix && isFirstToken)
                    {
                        var bold = new Bold();
                        bold.Inlines.Add(new Run { Text = label });
                        link.Inlines.Add(bold);
                    }
                    else
                    {
                        link.Inlines.Add(new Run { Text = label });
                    }

                    inlines.Add(link);
                }
                else
                {
                    AppendPlainRun(inlines, label, boldPlainPrefix && isFirstToken);
                }
            }
            else if (match.Groups["autoUrl"].Success)
            {
                string url = match.Groups["autoUrl"].Value;
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
                {
                    var link = new Hyperlink { NavigateUri = uri };
                    link.Inlines.Add(new Run { Text = url });
                    inlines.Add(link);
                }
                else
                {
                    inlines.Add(new Run { Text = url });
                }
            }
            else if (match.Groups["bold"].Success)
            {
                var bold = new Bold();
                bold.Inlines.Add(new Run { Text = match.Groups["bold"].Value });
                inlines.Add(bold);
            }
            else if (match.Groups["italic"].Success)
            {
                var italic = new Italic();
                italic.Inlines.Add(new Run { Text = match.Groups["italic"].Value });
                inlines.Add(italic);
            }
            else if (match.Groups["code"].Success)
            {
                inlines.Add(new Run
                {
                    Text = match.Groups["code"].Value,
                    FontFamily = new FontFamily("Consolas")
                });
            }

            isFirstToken = false;
            cursor = match.Index + match.Length;
        }

        if (cursor < text.Length)
        {
            AppendPlainRun(inlines, text[cursor..], boldPlainPrefix && isFirstToken);
        }
    }

    private static void AppendPlainRun(InlineCollection inlines, string text, bool bold)
    {
        if (bold)
        {
            var span = new Bold();
            span.Inlines.Add(new Run { Text = text });
            inlines.Add(span);
        }
        else
        {
            inlines.Add(new Run { Text = text });
        }
    }

    private static void ApplyCardStyle(Border border)
    {
        if (Application.Current.Resources.TryGetValue("CardBorderStyle", out object styleObj) && styleObj is Style cardStyle)
        {
            border.Style = cardStyle;
        }
    }

    private static void ApplyMutedStyle(TextBlock block)
    {
        if (Application.Current.Resources.TryGetValue("MutedCaptionStyle", out object styleObj) && styleObj is Style mutedStyle)
        {
            block.Style = mutedStyle;
        }
    }

    private static string[] SplitTableRow(string row)
    {
        string inner = row.Trim().Trim('|');
        return inner.Split('|').Select(c => c.Trim()).ToArray();
    }

    [GeneratedRegex(
        @"\[(?<linkText>[^\]]+)\]\((?<linkUrl>https?://[^\s)]+)\)|<(?<autoUrl>https?://[^>]+)>|\*\*(?<bold>[^*]+)\*\*|\*(?<italic>[^*]+)\*|`(?<code>[^`]+)`",
        RegexOptions.Compiled)]
    private static partial Regex InlineTokenRegex();
}

