using System;
using System.IO;
using System.Linq;
using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using PurpleExplorer.Models;

namespace PurpleExplorer.Helpers;

public static class MessageContentFormatter
{
    private static readonly JsonSerializerOptions _indentedJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static MessageContentFormat? ResolveFormat(string? contentType, MessageContentFormat fallback)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return fallback is MessageContentFormat.Json or MessageContentFormat.Xml ? fallback : null;

        string mediaType = contentType.Split(';', 2)[0].Trim();
        if (mediaType.Equals("json", StringComparison.OrdinalIgnoreCase))
            return MessageContentFormat.Json;

        if (mediaType.Equals("xml", StringComparison.OrdinalIgnoreCase))
            return MessageContentFormat.Xml;

        if (!MediaTypeHeaderValue.TryParse(mediaType, out _))
            return null;

        if (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase) ||
            mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase))
            return MessageContentFormat.Json;

        if (mediaType.Equals("application/xml", StringComparison.OrdinalIgnoreCase) ||
            mediaType.Equals("text/xml", StringComparison.OrdinalIgnoreCase) ||
            mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase))
            return MessageContentFormat.Xml;

        return null;
    }

    public static string? TryFormat(string content, MessageContentFormat format)
    {
        try
        {
            return format switch
            {
                MessageContentFormat.Json => FormatJson(content),
                MessageContentFormat.Xml => FormatXml(content),
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
        catch (ArgumentException) when (format == MessageContentFormat.Json)
        {
            // JsonDocument rejects invalid UTF-16 before parsing the JSON.
            return null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string FormatJson(string content)
    {
        using JsonDocument document = JsonDocument.Parse(content);
        return JsonSerializer.Serialize(document.RootElement, _indentedJson);
    }

    private static string FormatXml(string content)
    {
        using var input = new StringReader(content);
        using var reader = XmlReader.Create(
            input,
            new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });
        XDocument document = XDocument.Load(reader);

        // Indenting mixed content can introduce spaces that become part of the text.
        if (document.Descendants()
            .Any(element =>
                (string?)element.Attribute(XNamespace.Xml + "space") == "preserve" ||
                (element.Nodes().OfType<XText>().Any() && element.Nodes().Any(node => node is not XText))))
            return content;

        using var output = new StringWriter();
        using (var writer = XmlWriter.Create(
                   output,
                   new XmlWriterSettings
                   {
                       Indent = true,
                       NewLineHandling = NewLineHandling.Entitize,
                       OmitXmlDeclaration = true
                   }))
        {
            document.Save(writer);
        }

        return document.Declaration is null
            ? output.ToString()
            : $"{document.Declaration}{Environment.NewLine}{output}";
    }
}
