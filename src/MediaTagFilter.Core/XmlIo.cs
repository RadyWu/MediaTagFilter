using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MediaTagFilter.Core;

internal static class XmlIo
{
    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);

    public static void Save(XDocument document, Stream stream)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = Utf8Bom,
            Indent = true,
            OmitXmlDeclaration = false,
            NewLineChars = "\r\n"
        };

        using var writer = XmlWriter.Create(stream, settings);
        document.Save(writer);
    }

    public static XDocument Load(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return XDocument.Load(stream, LoadOptions.None);
    }
}
