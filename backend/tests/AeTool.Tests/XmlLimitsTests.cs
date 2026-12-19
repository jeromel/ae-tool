using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// SEC-01, point 7 : limites de la lecture XML (taille, profondeur, nombre d'éléments), par les trois voies d'import
/// (Archi, draw.io, classeur). Un refus est propre (message présentable, rien d'importé) ; le jeu Hydréane passe toujours.
/// </summary>
public static class XmlLimitsTests
{
    private const string Sst = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static string Nested(string name, int depth) =>
        string.Concat(Enumerable.Repeat($"<{name}>", depth)) + string.Concat(Enumerable.Repeat($"</{name}>", depth));

    /// <summary>Le modèle des fixtures, avec <paramref name="inner"/> glissé juste avant la fermeture de la racine.</summary>
    private static string ArchiWith(string inner)
    {
        var model = Fixtures.Model();
        var end = model.LastIndexOf("</model>", StringComparison.Ordinal);
        return model[..end] + inner + model[end..];
    }

    private static InvalidDataException Refused(Action read)
    {
        try { read(); }
        catch (InvalidDataException e) { return e; }
        throw new Exception("le fichier aurait dû être refusé");
    }

    /// <summary>Flux de <paramref name="padding"/> octets d'espaces entre deux balises, produit à la demande : rien n'est tenu en mémoire ici.</summary>
    private sealed class PaddedStream(string head, long padding, string tail) : Stream
    {
        private readonly byte[] _head = Encoding.UTF8.GetBytes(head), _tail = Encoding.UTF8.GetBytes(tail);
        private long _pos;
        private long Total => _head.Length + padding + _tail.Length;
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = 0;
            while (n < count && _pos < Total)
            {
                buffer[offset + n] = _pos < _head.Length ? _head[_pos]
                    : _pos < _head.Length + padding ? (byte)' ' : _tail[_pos - _head.Length - padding];
                n++; _pos++;
            }
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => Total;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    private static Stream XlsxWithSharedStrings(string body)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Entry(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
            Entry("xl/workbook.xml", $"<workbook xmlns=\"{Sst}\"><sheets/></workbook>");
            Entry("xl/sharedStrings.xml", $"<sst xmlns=\"{Sst}\">{body}</sst>");
        }
        ms.Position = 0;
        return ms;
    }

    private static Stream Drawio(string modelInner) => Fixtures.Stream(
        $"<mxfile host=\"drawio\"><diagram id=\"p1\" name=\"Page 1\"><mxGraphModel><root>{modelInner}</root></mxGraphModel></diagram></mxfile>");

    private static string ParentChain(int shapes) =>
        "<mxCell id=\"0\"/><mxCell id=\"1\" parent=\"0\"/>" + string.Concat(Enumerable.Range(0, shapes).Select(i =>
            $"<mxCell id=\"c{i}\" value=\"Forme {i}\" style=\"group\" vertex=\"1\" parent=\"{(i == 0 ? "1" : $"c{i - 1}")}\"><mxGeometry x=\"1\" y=\"1\" width=\"10\" height=\"10\" as=\"geometry\"/></mxCell>"));

    public static void Run()
    {
        Console.WriteLine("SEC-01 point 7 : limites de la lecture XML");

        Test("XML : 64 niveaux sont lus ; 65 sont refusés, avec un message présentable", () =>
        {
            Equal(64, SafeXml.Load(Fixtures.Stream(Nested("n", 64))).Descendants().Count(), "niveaux lus");
            var e = Refused(() => SafeXml.Load(Fixtures.Stream(Nested("n", 65))));
            Equal("Fichier refusé : il imbrique plus de 64 niveaux d'éléments.", e.Message);
            True(DecompressionBudget.IsLimit(e), "le refus est marqué comme une limite");
        });

        Test("XML : un million d'éléments sont lus ; un de plus est refusé", () =>
        {
            Equal(SafeXml.MaxElements, SafeXml.Load(Fixtures.Stream("<r>" + string.Concat(Enumerable.Repeat("<e/>", SafeXml.MaxElements - 1)) + "</r>")).Root!.Elements().Count() + 1, "éléments lus");
            var e = Refused(() => SafeXml.Load(Fixtures.Stream("<r>" + string.Concat(Enumerable.Repeat("<e/>", SafeXml.MaxElements)) + "</r>")));
            Equal("Fichier refusé : il compte plus d'un million d'éléments.", e.Message);
        });

        Test("XML : au-delà de 100 Mo, le fichier est refusé en cours de lecture, sans être lu en entier", () =>
        {
            var s = new PaddedStream("<r>", SafeXml.MaxBytes + 10 * 1024 * 1024, "</r>");
            var e = Refused(() => SafeXml.Load(s));
            Equal("Fichier refusé : il dépasse 100 Mo.", e.Message);
            True(s.Position < s.Length, $"lecture arrêtée avant la fin ({s.Position} sur {s.Length} octets)");
        });

        Test("Archi : un fichier imbriqué sur 100 000 niveaux est refusé proprement, rien n'est importé (le processus survit)", () =>
        {
            var repo = new Repository();
            var report = ArchimateExchange.Import(Fixtures.Stream(ArchiWith(Nested("documentation", 100_000))), repo);
            Equal("fichier-trop-grand", report.Anomalies[0].Code);
            Equal("Fichier refusé : il imbrique plus de 64 niveaux d'éléments.", report.Anomalies[0].Message);
            Equal(0, repo.Objects.Count, "rien n'est importé");
        });

        Test("Archi : une vue aux nœuds imbriqués sur 100 000 niveaux est refusée avant sa lecture récursive", () =>
        {
            const string anchor = "<name xml:lang=\"fr\">POS simplifié</name>";
            var chain = string.Concat(Enumerable.Range(0, 100_000).Select(i => $"<node identifier=\"d{i}\" xsi:type=\"Container\" x=\"0\" y=\"0\" w=\"1\" h=\"1\">"))
                + string.Concat(Enumerable.Repeat("</node>", 100_000));
            var model = Fixtures.Model();
            var at = model.IndexOf(anchor, StringComparison.Ordinal) + anchor.Length;
            var repo = new Repository();
            var report = ArchimateExchange.Import(Fixtures.Stream(model[..at] + chain + model[at..]), repo);
            Equal("fichier-trop-grand", report.Anomalies[0].Code);
            Equal(0, repo.Diagrams.Count, "aucune vue importée");
        });

        Test("draw.io : XML trop profond refusé ; chaîne de parents de plus de 64 niveaux ou en boucle refusée ; 60 niveaux lus", () =>
        {
            Equal("Fichier refusé : il imbrique plus de 64 niveaux d'éléments.", Refused(() => DrawioReader.Read(Drawio(Nested("g", 70)))).Message);
            Equal("Dessin refusé : la page « Page 1 » imbrique des formes sur plus de 64 niveaux, ou en boucle.",
                Refused(() => DrawioReader.Read(Drawio(ParentChain(70)))).Message);
            Refused(() => DrawioReader.Read(Drawio("<mxCell id=\"0\"/><mxCell id=\"a\" vertex=\"1\" parent=\"b\"/><mxCell id=\"b\" vertex=\"1\" parent=\"a\"/>")));
            Equal(62, DrawioReader.Read(Drawio(ParentChain(60)))[0].Cells.Count, "chaîne de 60 formes lue");
            var report = DrawioImporter.Apply(Drawio(ParentChain(70)), "piege.drawio", new Repository(), "test", null);
            Equal("fichier-illisible", report.Anomalies[0].Code);
            True(report.Anomalies[0].Message.StartsWith("Dessin refusé"), report.Anomalies[0].Message);
        });

        Test("classeur : une feuille trop profonde est refusée, et le message dit pourquoi", () =>
        {
            var table = TabularReader.Read(XlsxWithSharedStrings(Nested("si", 70)), "piege.xlsx");
            Equal("Fichier refusé : il imbrique plus de 64 niveaux d'éléments.", table.Issues[0].Message);
            Refused(() => XlsxReader.Read(XlsxWithSharedStrings(Nested("si", 70))));
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles ignorés)"); return; }

        Test("jeu Hydréane : le modèle Archi se lit sous les limites (profondeur 11, 16 876 éléments) et s'importe", () =>
        {
            var path = Path.Combine(dir, "hydreane-referentiel.xml");
            using (var s = File.OpenRead(path))
            {
                var doc = SafeXml.Load(s);
                var depth = doc.Descendants().Max(d => d.Ancestors().Count() + 1);
                Equal(11, depth, "profondeur"); Equal(16_876, doc.Descendants().Count(), "éléments");
            }
            var repo = new Repository();
            using (var s = File.OpenRead(path)) Equal(0, ArchimateExchange.Import(s, repo).Anomalies.Count(a => a.Code is "xml-invalide" or "fichier-trop-grand"), "aucun refus");
            // ITSM : sept fiches liées au projet et une vue de quatre applications.
            Equal(632, repo.ActiveObjects.Count(), "objets");
        });

        Test("jeu Hydréane : les quatre dessins draw.io et les deux classeurs se lisent sous les limites", () =>
        {
            foreach (var f in Directory.GetFiles(dir, "*.drawio"))
                using (var s = File.OpenRead(f)) True(DrawioReader.Read(s).Count > 0, Path.GetFileName(f));
            foreach (var f in Directory.GetFiles(dir, "*.xlsx"))
                using (var s = File.OpenRead(f)) True(XlsxReader.Read(s).Count > 0, Path.GetFileName(f));
        });
    }
}
