using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml;
using App.Core.Mail;

namespace App.Platform.Attachments;

// Invoked in the bounded worker. Reads package parts in memory; never extracts or executes them.
public static class OfficePackageInspector
{
    public static AttachmentCategory Inspect(string path, string mime)
    {
        var (main, contentType) = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".docx" => ("word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            ".xlsx" => ("xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            ".pptx" => ("ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation"),
            _ => ("", "")
        };
        if (main.Length == 0 || !string.Equals(mime.Split(';')[0].Trim(), contentType, StringComparison.OrdinalIgnoreCase)) return AttachmentCategory.Unknown;
        try
        {
            using var file = File.OpenRead(path);
            if (!BoundedDirectory(file)) return AttachmentCategory.Unknown;
            file.Position = 0;
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mainType = contentType + ".main+xml";
            if (main.StartsWith("word/", StringComparison.Ordinal)) mainType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
            var foundMainType = false; var foundRoot = false; long xmlBytes = 0;
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName;
                if (!names.Add(name) || name.Length > 512 || name.StartsWith('/') || name.Contains('\\') || name.Contains('%') || name.Contains(':') || name.Split('/').Any(s => s is "." or "..")) return AttachmentCategory.Unknown;
                if (name.EndsWith('/')) continue;
                if (name.Contains("vba", StringComparison.OrdinalIgnoreCase) || name.Contains("activex", StringComparison.OrdinalIgnoreCase) || name.Contains("embedding", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) return AttachmentCategory.ActiveContent;
                if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                {
                    if (Path.GetExtension(name).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg")) return AttachmentCategory.Unknown;
                    continue;
                }
                if (entry.Length > 2_097_152 || (xmlBytes += entry.Length) > 8_388_608) return AttachmentCategory.Unknown;
                using var input = entry.Open();
                // Bounded read protects against inconsistent entry sizes and compression bombs.
                using var bytes = new MemoryStream();
                var buffer = new byte[8192]; int read;
                while ((read = input.Read(buffer)) != 0)
                {
                    if (bytes.Length + read > entry.Length) return AttachmentCategory.Unknown;
                    bytes.Write(buffer, 0, read);
                }
                if (bytes.Length != entry.Length) return AttachmentCategory.Unknown;
                bytes.Position = 0;
                using var xml = XmlReader.Create(bytes, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_097_152 });
                while (xml.Read())
                {
                    if (xml.NodeType != XmlNodeType.Element) continue;
                    if (xml.Depth == 0)
                    {
                        if (name == "[Content_Types].xml" && (xml.LocalName != "Types" || xml.NamespaceURI != "http://schemas.openxmlformats.org/package/2006/content-types")) return AttachmentCategory.Unknown;
                        if (name == "_rels/.rels" && (xml.LocalName != "Relationships" || xml.NamespaceURI != "http://schemas.openxmlformats.org/package/2006/relationships")) return AttachmentCategory.Unknown;
                        var expected = Path.GetExtension(path).ToLowerInvariant() switch
                        {
                            ".docx" => ("document", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"),
                            ".xlsx" => ("workbook", "http://schemas.openxmlformats.org/spreadsheetml/2006/main"),
                            _ => ("presentation", "http://schemas.openxmlformats.org/presentationml/2006/main")
                        };
                        if (name == main && (xml.LocalName != expected.Item1 || xml.NamespaceURI != expected.Item2)) return AttachmentCategory.Unknown;
                    }
                    if (xml.LocalName is "OLEObject" or "object" or "altChunk" or "control" or "attachedTemplate" or "instrText" or "fldSimple") return AttachmentCategory.ActiveContent;
                    if (xml.GetAttribute("TargetMode")?.Equals("External", StringComparison.OrdinalIgnoreCase) == true) return AttachmentCategory.ActiveContent;
                    if (xml.GetAttribute("ContentType") is { } type)
                    {
                        if (type.Contains("macro", StringComparison.OrdinalIgnoreCase) || type.Contains("vba", StringComparison.OrdinalIgnoreCase) || type.Contains("oleObject", StringComparison.OrdinalIgnoreCase)) return AttachmentCategory.ActiveContent;
                        if (name == "[Content_Types].xml" && xml.LocalName == "Override" && xml.GetAttribute("PartName") == "/" + main && type == mainType) foundMainType = true;
                    }
                    if (name == "_rels/.rels" && xml.LocalName == "Relationship" && xml.GetAttribute("Type") == "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" && xml.GetAttribute("Target") == main) foundRoot = true;
                    if (xml.GetAttribute("action") is { Length: > 0 }) return AttachmentCategory.ActiveContent;
                    if (xml.LocalName == "f")
                    {
                        using var subtree = xml.ReadSubtree();
                        var text = new System.Text.StringBuilder();
                        while (subtree.Read()) if (subtree.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) text.Append(subtree.Value);
                        var formula = text.ToString().ToUpperInvariant();
                        if (formula.Contains('|') || formula.Contains('[') || new[] { "DDE", "WEBSERVICE", "HYPERLINK", "RTD(", "CALL(", "REGISTER.ID", "EXEC(" }.Any(formula.Contains)) return AttachmentCategory.ActiveContent;
                    }
                }
            }
            return foundMainType && foundRoot && names.Contains(main) ? AttachmentCategory.Ordinary : AttachmentCategory.Unknown;
        }
        catch (Exception error) when (error is IOException or XmlException or InvalidDataException or NotSupportedException or ArgumentException) { return AttachmentCategory.Unknown; }
    }

    private static bool BoundedDirectory(Stream file)
    {
        if (file.Length is < 22 or > 104857600) return false;
        Span<byte> signature = stackalloc byte[4]; file.Position = 0; file.ReadExactly(signature);
        if (BinaryPrimitives.ReadUInt32LittleEndian(signature) != 0x04034b50) return false;
        var tail = new byte[(int)Math.Min(file.Length, 65557)]; file.Position = file.Length - tail.Length; file.ReadExactly(tail);
        for (var i = tail.Length - 22; i >= 0; i--)
        {
            var end = tail.AsSpan(i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 || i + 22 + BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != tail.Length) continue;
            if (BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0) return false;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
            if (count is 0 or > 2048 || count != BinaryPrimitives.ReadUInt16LittleEndian(end[8..])) return false;
            var size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]); var offset = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
            if (size > 2_097_152 || (long)offset + size != file.Length - tail.Length + i) return false;
            var directory = new byte[(int)size]; file.Position = offset; file.ReadExactly(directory); var position = 0; long expanded = 0;
            for (var n = 0; n < count; n++)
            {
                if (directory.Length - position < 46) return false;
                var header = directory.AsSpan(position);
                if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x02014b50 || (BinaryPrimitives.ReadUInt16LittleEndian(header[8..]) & 1) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(header[10..]) is not (0 or 8)) return false;
                var compressed = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]); var length = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
                if (length > 33_554_432 || (expanded += length) > 134_217_728 || length > Math.Max(1L, compressed) * 200) return false;
                var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
                if (nameLength is 0 or > 512 || position + 46 + nameLength > directory.Length) return false;
                var localOffset = BinaryPrimitives.ReadUInt32LittleEndian(header[42..]);
                if ((long)localOffset + 30 > offset) return false;
                var local = new byte[30]; file.Position = localOffset; file.ReadExactly(local);
                if (BinaryPrimitives.ReadUInt32LittleEndian(local) != 0x04034b50 || BinaryPrimitives.ReadUInt16LittleEndian(local.AsSpan(26)) != nameLength ||
                    BinaryPrimitives.ReadUInt16LittleEndian(local.AsSpan(6)) != BinaryPrimitives.ReadUInt16LittleEndian(header[8..]) ||
                    BinaryPrimitives.ReadUInt16LittleEndian(local.AsSpan(8)) != BinaryPrimitives.ReadUInt16LittleEndian(header[10..]) ||
                    BinaryPrimitives.ReadUInt16LittleEndian(local.AsSpan(28)) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) != 0) return false;
                if ((long)localOffset + 30 + nameLength + compressed > offset) return false;
                var localName = new byte[nameLength]; file.ReadExactly(localName);
                if (!localName.AsSpan().SequenceEqual(header.Slice(46, nameLength)) || localName.Any(b => b is < 32 or > 126)) return false;
                position += 46 + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
                if (position > directory.Length) return false;
            }
            return position == directory.Length;
        }
        return false;
    }
}
