using System;
using System.Collections.Generic;
using PurpleExplorer.Models;

namespace PurpleExplorer.Helpers;

internal static class MessageSyntaxHighlighter
{
    internal readonly record struct SyntaxToken(int Start, int Length, TokenKind Kind);

    internal enum TokenKind
    {
        Name,
        String,
        Literal,
        Comment,
        Markup
    }

    public static IEnumerable<SyntaxToken> Tokenize(string text, MessageContentFormat format) =>
        format switch
        {
            MessageContentFormat.Json => TokenizeJson(text),
            MessageContentFormat.Xml => TokenizeXml(text),
            _ => Array.Empty<SyntaxToken>()
        };

    private static IEnumerable<SyntaxToken> TokenizeJson(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            int start = index;
            char current = text[index++];
            if (current == '"')
            {
                while (index < text.Length)
                {
                    char character = text[index++];
                    if (character == '"')
                        break;
                    if (character == '\\' && index < text.Length)
                        index++;
                }

                int next = index;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                    next++;

                TokenKind kind = next < text.Length && text[next] == ':' ? TokenKind.Name : TokenKind.String;
                yield return new SyntaxToken(start, index - start, kind);
            }
            else if (current is '{' or '}' or '[' or ']' or ':' or ',')
            {
                yield return new SyntaxToken(start, 1, TokenKind.Markup);
            }
            else if (IsJsonAtomCharacter(current))
            {
                while (index < text.Length && IsJsonAtomCharacter(text[index]))
                    index++;

                if (IsJsonLiteral(text.AsSpan(start, index - start)))
                    yield return new SyntaxToken(start, index - start, TokenKind.Literal);
            }
        }
    }

    private static bool IsJsonAtomCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '-' or '+' or '.' or '_';

    private static bool IsJsonLiteral(ReadOnlySpan<char> value)
    {
        if (value is "true" or "false" or "null")
            return true;

        int index = value[0] == '-' ? 1 : 0;
        if (index == value.Length || !char.IsAsciiDigit(value[index]))
            return false;

        if (value[index] == '0')
            index++;
        else
            SkipDigits(value, ref index);

        if (index < value.Length && value[index] == '.')
        {
            int digitsStart = ++index;
            SkipDigits(value, ref index);
            if (index == digitsStart)
                return false;
        }

        if (index < value.Length && value[index] is 'e' or 'E')
        {
            index++;
            if (index < value.Length && value[index] is '+' or '-')
                index++;

            int digitsStart = index;
            SkipDigits(value, ref index);
            if (index == digitsStart)
                return false;
        }

        return index == value.Length;
    }

    private static void SkipDigits(ReadOnlySpan<char> value, ref int index)
    {
        while (index < value.Length && char.IsAsciiDigit(value[index]))
            index++;
    }

    private static IEnumerable<SyntaxToken> TokenizeXml(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            int start = index;
            if (StartsAt(text, index, "<!--"))
            {
                index = FindTerminator(text, index + 4, "-->");
                yield return new SyntaxToken(start, index - start, TokenKind.Comment);
            }
            else if (StartsAt(text, index, "<![CDATA["))
            {
                index = FindTerminator(text, index + 9, "]]>");
                yield return new SyntaxToken(start, index - start, TokenKind.String);
            }
            else if (StartsAt(text, index, "<?") &&
                     !(StartsAt(text, index, "<?xml") && index + 5 < text.Length &&
                       char.IsWhiteSpace(text[index + 5])))
            {
                index = FindTerminator(text, index + 2, "?>");
                yield return new SyntaxToken(start, index - start, TokenKind.Markup);
            }
            else if (StartsAt(text, index, "<!"))
            {
                index = ReadXmlDeclaration(text, index + 2);
                yield return new SyntaxToken(start, index - start, TokenKind.Markup);
            }
            else if (text[index] == '<')
            {
                index++;
                if (index < text.Length && text[index] is '/' or '?')
                    index++;

                yield return new SyntaxToken(start, index - start, TokenKind.Markup);

                foreach (SyntaxToken token in TokenizeXmlTag(text, index))
                {
                    yield return token;
                    index = token.Start + token.Length;
                }
            }
            else if (text[index] == '&' && TryReadEntity(text, index, text.Length, out int end))
            {
                index = end;
                yield return new SyntaxToken(start, index - start, TokenKind.Literal);
            }
            else
            {
                index++;
            }
        }
    }

    private static IEnumerable<SyntaxToken> TokenizeXmlTag(string text, int index)
    {
        while (index < text.Length && text[index] != '<')
        {
            int start = index;
            char current = text[index++];
            if (current == '>' || (current is '/' or '?' && index < text.Length && text[index] == '>'))
            {
                int length = current == '>' ? 1 : 2;
                yield return new SyntaxToken(start, length, TokenKind.Markup);
                yield break;
            }

            if (current is '"' or '\'')
            {
                int closingQuote = text.IndexOf(current, index);
                index = closingQuote < 0 ? text.Length : closingQuote + 1;
                foreach (SyntaxToken token in TokenizeXmlAttribute(text, start, index))
                    yield return token;
            }
            else if (IsXmlNameStart(current))
            {
                while (index < text.Length && IsXmlNameCharacter(text[index]))
                    index++;

                yield return new SyntaxToken(start, index - start, TokenKind.Name);
            }
            else if (current == '=')
            {
                yield return new SyntaxToken(start, 1, TokenKind.Markup);
            }
        }
    }

    private static IEnumerable<SyntaxToken> TokenizeXmlAttribute(string text, int start, int end)
    {
        int segmentStart = start;
        for (int index = start + 1; index < end; index++)
        {
            if (text[index] != '&' || !TryReadEntity(text, index, end, out int entityEnd))
                continue;

            if (index > segmentStart)
                yield return new SyntaxToken(segmentStart, index - segmentStart, TokenKind.String);

            yield return new SyntaxToken(index, entityEnd - index, TokenKind.Literal);
            segmentStart = entityEnd;
            index = entityEnd - 1;
        }

        if (end > segmentStart)
            yield return new SyntaxToken(segmentStart, end - segmentStart, TokenKind.String);
    }

    private static int ReadXmlDeclaration(string text, int index)
    {
        var bracketDepth = 0;
        while (index < text.Length)
        {
            if (StartsAt(text, index, "<!--"))
            {
                index = FindTerminator(text, index + 4, "-->");
                continue;
            }

            char current = text[index++];
            if (current is '"' or '\'')
            {
                int closingQuote = text.IndexOf(current, index);
                index = closingQuote < 0 ? text.Length : closingQuote + 1;
            }
            else if (current == '[')
            {
                bracketDepth++;
            }
            else if (current == ']' && bracketDepth > 0)
            {
                bracketDepth--;
            }
            else if (current == '>' && bracketDepth == 0)
            {
                break;
            }
        }

        return index;
    }

    private static bool TryReadEntity(string text, int start, int limit, out int end)
    {
        end = start + 1;
        if (end == limit)
            return false;

        if (text[end] == '#')
        {
            end++;
            bool hexadecimal = end < limit && text[end] == 'x';
            if (hexadecimal)
                end++;

            int digitsStart = end;
            while (end < limit && (hexadecimal ? char.IsAsciiHexDigit(text[end]) : char.IsAsciiDigit(text[end])))
                end++;

            if (end == digitsStart)
                return false;
        }
        else
        {
            if (!IsXmlNameStart(text[end]))
                return false;

            do
            {
                end++;
            } while (end < limit && IsXmlNameCharacter(text[end]));
        }

        if (end == limit || text[end] != ';')
            return false;

        end++;
        return true;
    }

    private static bool IsXmlNameStart(char character) => character is '_' or ':' || char.IsLetter(character) ||
                                                          char.IsSurrogate(character);

    private static bool IsXmlNameCharacter(char character) => IsXmlNameStart(character) ||
                                                              char.IsDigit(character) ||
                                                              character is '-' or '.' or '\u00b7'
                                                                  or >= '\u0300' and <= '\u036f' or '\u203f'
                                                                  or '\u2040';

    private static bool StartsAt(string text, int index, string value) =>
        text.AsSpan(index).StartsWith(value, StringComparison.Ordinal);

    private static int FindTerminator(string text, int start, string terminator)
    {
        int end = text.IndexOf(terminator, start, StringComparison.Ordinal);
        return end < 0 ? text.Length : end + terminator.Length;
    }
}
