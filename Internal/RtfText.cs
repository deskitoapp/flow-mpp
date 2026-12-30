// SPDX-License-Identifier: LGPL-2.1-or-later
// Equivalente semplificato di org.mpxj.common.RtfHelper.strip (MPXJ),
// tradotto da zaf-mpp (src/rtf.rs). Recupera il testo delle note semplici che
// Project scrive; non è un parser RTF completo.

using System.Text;

namespace DeskitoFlow.Formats.Mpp.Internal;

internal static class RtfText
{
    private static readonly HashSet<string> SkippedDestinations =
        ["fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "themedata", "datastore", "generator"];

    /// <summary>Se il testo non inizia con <c>{\rtf</c> è già testo semplice e torna invariato.</summary>
    public static string Strip(string text)
    {
        if (!text.StartsWith("{\\rtf", StringComparison.Ordinal)) return text;

        var sb = new StringBuilder(text.Length);
        var i = 0;
        var depth = 0;
        int? skipUntilDepth = null;

        while (i < text.Length)
        {
            var c = text[i];
            switch (c)
            {
                case '{':
                    depth++;
                    i++;
                    break;
                case '}':
                    depth--;
                    if (skipUntilDepth is { } d && depth <= d) skipUntilDepth = null;
                    i++;
                    break;
                case '\\':
                {
                    var (name, param, symbol, len) = ReadControl(text, i);
                    i += len;
                    if (skipUntilDepth is not null) break;
                    if (name is not null)
                    {
                        switch (name)
                        {
                            case "par" or "line": sb.Append('\n'); break;
                            case "tab": sb.Append('\t'); break;
                            case "u":
                                if (param is { } p) sb.Append((char)(short)p);
                                // \uN è seguito da un carattere di ripiego: va saltato
                                if (i < text.Length && text[i] is not ('\\' or '{' or '}')) i++;
                                break;
                            default:
                                if (SkippedDestinations.Contains(name)) skipUntilDepth = depth - 1;
                                break;
                        }
                    }
                    else if (symbol == '\'')
                    {
                        if (i + 2 <= text.Length &&
                            byte.TryParse(text.AsSpan(i, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
                            sb.Append(Cp1252(b));
                        i += 2;
                    }
                    else if (symbol is '\\' or '{' or '}')
                    {
                        sb.Append(symbol.Value);
                    }
                    break;
                }
                case '\r' or '\n':
                    // CR/LF nel sorgente RTF sono formattazione del markup, non a capo reali
                    i++;
                    break;
                default:
                    if (skipUntilDepth is null) sb.Append(c);
                    i++;
                    break;
            }
        }
        return sb.ToString().Trim('\n');
    }

    /// <summary>Legge una control word (<c>\nome123</c>) o un control symbol (<c>\'</c>, <c>\\</c>…).</summary>
    private static (string? name, int? param, char? symbol, int len) ReadControl(string text, int start)
    {
        if (start + 1 >= text.Length) return (null, null, ' ', 1);
        var next = text[start + 1];
        if (!char.IsAsciiLetter(next)) return (null, null, next, 2);

        var end = start + 1;
        while (end < text.Length && char.IsAsciiLetter(text[end])) end++;
        var name = text[(start + 1)..end];

        var paramEnd = end;
        if (paramEnd < text.Length && (text[paramEnd] == '-' || char.IsAsciiDigit(text[paramEnd])))
        {
            paramEnd++;
            while (paramEnd < text.Length && char.IsAsciiDigit(text[paramEnd])) paramEnd++;
        }
        int? param = int.TryParse(text.AsSpan(end, paramEnd - end), out var p) ? p : null;

        var consumed = paramEnd;
        if (consumed < text.Length && text[consumed] == ' ') consumed++;
        return (name, param, null, consumed - start);
    }

    /// <summary>Byte <c>\'XX</c> in Windows-1252 (coincide con Latin-1 tranne 0x80–0x9F).</summary>
    internal static char Cp1252(byte b) => b switch
    {
        0x80 => '€', 0x82 => '‚', 0x83 => 'ƒ', 0x84 => '„', 0x85 => '…',
        0x86 => '†', 0x87 => '‡', 0x88 => 'ˆ', 0x89 => '‰', 0x8A => 'Š',
        0x8B => '‹', 0x8C => 'Œ', 0x8E => 'Ž', 0x91 => '‘', 0x92 => '’',
        0x93 => '“', 0x94 => '”', 0x95 => '•', 0x96 => '–', 0x97 => '—',
        0x98 => '˜', 0x99 => '™', 0x9A => 'š', 0x9B => '›', 0x9C => 'œ',
        0x9E => 'ž', 0x9F => 'Ÿ',
        _ => (char)b,
    };
}
