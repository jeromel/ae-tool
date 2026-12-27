using System.IO.Compression;
using System.Xml.Linq;
using AeTool.Connectors;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class XlsxWriterTests
{
    private static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";

    public static void Run()
    {
        Console.WriteLine("Écriture XLSX");

        Test("le classeur est rattaché à une seule feuille, même sans résultats", () =>
        {
            var bytes = XlsxWriter.Write(Array.Empty<string?[]>());
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            Equal("xl/workbook.xml", (string?)Part(zip, "_rels/.rels").Root!.Element(Rel + "Relationship")?.Attribute("Target"));
            Equal("worksheets/sheet1.xml", (string?)Part(zip, "xl/_rels/workbook.xml.rels").Root!.Element(Rel + "Relationship")?.Attribute("Target"));
            True(Part(zip, "[Content_Types].xml").Root!.Elements(Types + "Override")
                .Any(part => (string?)part.Attribute("PartName") == "/xl/worksheets/sheet1.xml"), "type de la feuille déclaré");
            Equal(0, XlsxReader.Read(new MemoryStream(bytes)).Values.Single().Count);
        });

        Test("les contenus ressemblant à des formules ou valeurs typées restent du texte exact", () =>
        {
            string?[] values = ["=SUM(A1:A2)", "+1", "-2", "@SUM(A1)", "00123", "2026-12-27", "  été 🗺 & < >\n ", "", null];
            var bytes = XlsxWriter.Write([values, [], ["fin"]]);
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            var worksheet = Part(zip, "xl/worksheets/sheet1.xml");
            var cells = worksheet.Descendants(M + "row").First().Elements(M + "c").ToArray();
            Equal(values.Length, cells.Length, "nombre de cellules");
            Equal(0, worksheet.Descendants(M + "f").Count(), "aucune formule exécutable");
            for (var index = 0; index < values.Length - 1; index++)
            {
                Equal("inlineStr", (string?)cells[index].Attribute("t"));
                Equal("preserve", (string?)cells[index].Descendants(M + "t").Single().Attribute(XNamespace.Xml + "space"));
            }
            var result = XlsxReader.Read(new MemoryStream(bytes)).Values.Single();
            Equal(3, result.Count);
            True(values.SequenceEqual(result[0]), "valeurs, blanc et chaîne vide conservés");
            Equal(0, result[1].Length, "ligne vide conservée");
            Equal("fin", result[2].Single());
        });

        Test("les séquences d’échappement et contrôles XML sont codés pour Excel", () =>
        {
            using var zip = new ZipArchive(new MemoryStream(XlsxWriter.Write([["_x000A_\0\u000B\r\n"]])), ZipArchiveMode.Read);
            var cellText = Part(zip, "xl/worksheets/sheet1.xml").Descendants(M + "t").Single().Value;
            Equal("_x005F_x000A__x0000__x000B__x000D_\n", cellText);
        });

        Test("la dernière cellule de colonne et la longueur maximale sont acceptées", () =>
        {
            var row = new string?[16_384];
            row[^1] = new string('é', 32_767);
            using var zip = new ZipArchive(new MemoryStream(XlsxWriter.Write([row, [new string('\n', 253)]])), ZipArchiveMode.Read);
            var sheet = Part(zip, "xl/worksheets/sheet1.xml");
            var cell = sheet.Descendants(M + "c").Single(c => (string?)c.Attribute("r") == "XFD1");
            Equal(row[^1], cell.Descendants(M + "t").Single().Value);
            Equal(new string('\n', 253), sheet.Descendants(M + "t").Last().Value);
        });

        Test("le dépassement d’une limite Excel lève InvalidDataException", () =>
        {
            Refuse([new string?[16_385]]);
            Refuse([[new string('a', 32_768)]]);
            Refuse([[new string('\n', 254)]]);
            Refuse(Enumerable.Repeat(Array.Empty<string?>(), 1_048_577));
        });
    }

    private static XDocument Part(ZipArchive zip, string path)
    {
        using var entry = zip.GetEntry(path)!.Open();
        return XDocument.Load(entry);
    }

    private static void Refuse(IEnumerable<string?[]> rows)
    {
        try { XlsxWriter.Write(rows); }
        catch (InvalidDataException) { return; }
        throw new Exception("Dépassement de limite Excel accepté.");
    }
}
