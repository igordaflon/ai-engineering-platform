using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIEngineeringPlatform.Infrastructure.Integrations.Jira;

/// <summary>
/// Converte o Atlassian Document Format (descrição dos cards na API v3) em texto com marcação Markdown
/// para títulos, listas e código. Imagens e anexos são ignorados.
/// </summary>
internal static partial class AdfConverter
{
    public static string ToMarkdown(JsonElement document)
    {
        if (document.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        WriteBlocks(document, text, indent: string.Empty);
        return ExtraBlankLines().Replace(text.ToString().Replace("\r", string.Empty), "\n\n").Trim();
    }

    private static void WriteBlocks(JsonElement parent, StringBuilder text, string indent)
    {
        foreach (var child in Content(parent))
        {
            WriteBlock(child, text, indent);
        }
    }

    private static void WriteBlock(JsonElement node, StringBuilder text, string indent)
    {
        switch (Type(node))
        {
            case "paragraph":
                text.Append(indent).Append(Inline(node)).Append("\n\n");
                break;
            case "heading":
                var level = Math.Clamp(IntAttribute(node, "level") ?? 1, 1, 6);
                text.Append(indent).Append('#', level).Append(' ').Append(Inline(node)).Append("\n\n");
                break;
            case "bulletList" or "orderedList" or "taskList":
                WriteList(node, text, indent);
                text.Append('\n');
                break;
            case "codeBlock":
                text.Append(indent).Append("```\n").Append(Inline(node)).Append('\n').Append(indent).Append("```\n\n");
                break;
            case "blockquote":
                var quote = new StringBuilder();
                WriteBlocks(node, quote, string.Empty);
                foreach (var line in quote.ToString().TrimEnd().Split('\n'))
                {
                    text.Append(indent).Append("> ").Append(line).Append('\n');
                }

                text.Append('\n');
                break;
            case "rule":
                text.Append(indent).Append("---\n\n");
                break;
            case "table":
                foreach (var row in Content(node))
                {
                    var cells = Content(row).Select(cell => Inline(cell).Replace('\n', ' ').Trim());
                    text.Append(indent).Append("| ").AppendJoin(" | ", cells).Append(" |\n");
                }

                text.Append('\n');
                break;
            case "mediaSingle" or "mediaGroup" or "media":
                break;
            default:
                if (node.TryGetProperty("content", out _))
                {
                    WriteBlocks(node, text, indent);
                }

                break;
        }
    }

    private static void WriteList(JsonElement list, StringBuilder text, string indent)
    {
        var number = IntAttribute(list, "order") ?? 1;
        foreach (var item in Content(list))
        {
            var marker = Type(list) switch
            {
                "orderedList" => $"{number++}. ",
                "taskList" => StringAttribute(item, "state") == "DONE" ? "- [x] " : "- [ ] ",
                _ => "- ",
            };

            // Num taskItem, o texto vem direto no item; num listItem, vem em parágrafos.
            if (Type(item) == "taskItem")
            {
                text.Append(indent).Append(marker).Append(Inline(item).Replace("\n", " ")).Append('\n');
                foreach (var nested in Content(item).Where(IsList))
                {
                    WriteList(nested, text, indent + "  ");
                }

                continue;
            }

            var first = true;
            foreach (var child in Content(item))
            {
                if (IsList(child))
                {
                    if (first)
                    {
                        text.Append(indent).Append(marker.TrimEnd()).Append('\n');
                        first = false;
                    }

                    WriteList(child, text, indent + "  ");
                }
                else if (first)
                {
                    text.Append(indent).Append(marker).Append(Inline(child).Replace("\n", " ")).Append('\n');
                    first = false;
                }
                else
                {
                    text.Append(indent).Append("  ").Append(Inline(child).Replace("\n", " ")).Append('\n');
                }
            }
        }
    }

    private static string Inline(JsonElement node)
    {
        var text = new StringBuilder();
        foreach (var child in Content(node))
        {
            switch (Type(child))
            {
                case "text":
                    var value = StringProperty(child, "text") ?? string.Empty;
                    text.Append(value);
                    if (LinkTarget(child) is { } href && !string.Equals(href, value, StringComparison.Ordinal))
                    {
                        text.Append(" (").Append(href).Append(')');
                    }

                    break;
                case "hardBreak":
                    text.Append('\n');
                    break;
                case "mention" or "status":
                    text.Append(StringAttribute(child, "text"));
                    break;
                case "emoji":
                    text.Append(StringAttribute(child, "text") ?? StringAttribute(child, "shortName"));
                    break;
                case "inlineCard" or "blockCard":
                    text.Append(StringAttribute(child, "url"));
                    break;
                case "date":
                    if (long.TryParse(StringAttribute(child, "timestamp"), out var milliseconds))
                    {
                        text.Append(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    }

                    break;
                case "taskList" or "bulletList" or "orderedList":
                    break;
                default:
                    if (child.TryGetProperty("content", out _))
                    {
                        if (text.Length > 0 && text[^1] != ' ')
                        {
                            text.Append(' ');
                        }

                        text.Append(Inline(child));
                    }

                    break;
            }
        }

        return text.ToString();
    }

    private static bool IsList(JsonElement node) => Type(node) is "bulletList" or "orderedList" or "taskList";

    private static string? LinkTarget(JsonElement textNode)
    {
        if (!textNode.TryGetProperty("marks", out var marks) || marks.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return marks.EnumerateArray()
            .Where(mark => StringProperty(mark, "type") == "link")
            .Select(mark => StringAttribute(mark, "href"))
            .FirstOrDefault(href => href is not null);
    }

    private static IEnumerable<JsonElement> Content(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array
            ? content.EnumerateArray()
            : [];

    private static string? Type(JsonElement node) => StringProperty(node, "type");

    private static string? StringProperty(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? StringAttribute(JsonElement node, string name)
    {
        if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty("attrs", out var attrs)
            || attrs.ValueKind != JsonValueKind.Object || !attrs.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    private static int? IntAttribute(JsonElement node, string name) =>
        int.TryParse(StringAttribute(node, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLines();
}
