using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace AeTool.Connectors;

/// <summary>Crée un classeur XLSX à une feuille dont toutes les valeurs sont des chaînes de texte.</summary>
public static class XlsxWriter
{
    private const int MaxRows = 1_048_576;
    private const int MaxColumns = 16_384;
    private const int MaxCellLength = 32_767;
    private const int MaxLineFeeds = 253;
    private const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Écrit les lignes dans leur ordre. Une valeur null donne une cellule vide.</summary>
    /// <exception cref="InvalidDataException">Une limite Excel est dépassée ou une valeur contient un texte Unicode invalide.</exception>
    public static byte[] Write(IEnumerable<string?[]> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WritePart(zip, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            WritePart(zip, "_rels/.rels", $"""
                <Relationships xmlns="{PackageRelationships}">
                  <Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            WritePart(zip, "xl/workbook.xml", $"""
                <workbook xmlns="{Spreadsheet}" xmlns:r="{Relationships}">
                  <sheets><sheet name="Sélection" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            WritePart(zip, "xl/_rels/workbook.xml.rels", $"""
                <Relationships xmlns="{PackageRelationships}">
                  <Relationship Id="rId1" Type="{Relationships}/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            using var sheet = zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
            WriteSheet(sheet, rows);
        }
        return buffer.ToArray();
    }

    private static void WritePart(ZipArchive zip, string path, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open());
        writer.Write(xml);
    }

    private static void WriteSheet(Stream stream, IEnumerable<string?[]> rows)
    {
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { NewLineHandling = NewLineHandling.None });
        writer.WriteStartElement("worksheet", Spreadsheet);
        writer.WriteStartElement("sheetData", Spreadsheet);

        var rowIndex = 0;
        foreach (var row in rows)
        {
            rowIndex++;
            if (rowIndex > MaxRows)
                throw new InvalidDataException($"La feuille Excel est limitée à {MaxRows} lignes.");
            if (row.Length > MaxColumns)
                throw new InvalidDataException($"La feuille Excel est limitée à {MaxColumns} colonnes.");

            var rowNumber = rowIndex.ToString(CultureInfo.InvariantCulture);
            writer.WriteStartElement("row", Spreadsheet);
            writer.WriteAttributeString("r", rowNumber);
            for (var index = 0; index < row.Length; index++)
            {
                writer.WriteStartElement("c", Spreadsheet);
                writer.WriteAttributeString("r", ColumnName(index + 1) + rowNumber);
                if (row[index] is { } value)
                {
                    writer.WriteAttributeString("t", "inlineStr");
                    writer.WriteStartElement("is", Spreadsheet);
                    writer.WriteStartElement("t", Spreadsheet);
                    writer.WriteAttributeString("xml", "space", null, "preserve");
                    writer.WriteString(EscapeText(value));
                    writer.WriteEndElement();
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static string ColumnName(int column)
    {
        Span<char> name = stackalloc char[3];
        var start = name.Length;
        while (column > 0)
        {
            column--;
            name[--start] = (char)('A' + column % 26);
            column /= 26;
        }
        return new string(name[start..]);
    }

    // Les chaînes SpreadsheetML encodent les caractères non admis par XML et le retour chariot en _xHHHH_.
    // Un souligné qui introduit déjà ce motif doit aussi être encodé pour préserver le texte littéral.
    private static string EscapeText(string value)
    {
        if (value.Length > MaxCellLength)
            throw new InvalidDataException($"Une cellule Excel est limitée à {MaxCellLength} caractères.");

        StringBuilder? escaped = null;
        var plainStart = 0;
        var lineFeeds = 0;
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character == '\n' && ++lineFeeds > MaxLineFeeds)
                throw new InvalidDataException($"Une cellule Excel est limitée à {MaxLineFeeds} sauts de ligne.");

            if (char.IsSurrogate(character))
            {
                if (index + 1 == value.Length || !char.IsSurrogatePair(character, value[index + 1]))
                    throw new InvalidDataException("Une cellule Excel contient du texte Unicode invalide.");
                index++;
                continue;
            }

            if (character != '\r' && XmlConvert.IsXmlChar(character) && !StartsEscape(value.AsSpan(index)))
                continue;

            escaped ??= new StringBuilder(value.Length);
            escaped.Append(value, plainStart, index - plainStart);
            escaped.Append("_x").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture)).Append('_');
            plainStart = index + 1;
        }
        return escaped is null ? value : escaped.Append(value, plainStart, value.Length - plainStart).ToString();
    }

    private static bool StartsEscape(ReadOnlySpan<char> value) =>
        value.Length >= 7 && value[0] == '_' && value[1] == 'x' && value[6] == '_'
        && char.IsAsciiHexDigit(value[2]) && char.IsAsciiHexDigit(value[3])
        && char.IsAsciiHexDigit(value[4]) && char.IsAsciiHexDigit(value[5]);
}
