using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using AeTool.Application.Qualification;
using AeTool.Connectors;
using AeTool.Core;

namespace AeTool.Api.Storage;

public sealed class ArchiBatchReader : IArchiBatchReader
{
    public bool SameView(Diagram current, Diagram candidate)
    {
        candidate.KeepLayoutFrom(current);
        return JsonSerializer.Serialize(current) == JsonSerializer.Serialize(candidate);
    }

    public BatchSource Read(Metamodel metamodel, string xml, IReadOnlySet<string> keys, string user, bool graph)
    {
        XNamespace ns = "http://www.opengroup.org/xsd/archimate/3.0/";
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        XDocument doc;
        try { doc = SafeXml.Load(source); }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            throw new ArgumentException("Modèle XML illisible : " + ex.Message, ex);
        }

        // Ne lire le graphe complet que si les dépendances du lot doivent être vérifiées.
        var model = doc.Root;
        if (model?.Name != ns + "model")
            throw new ArgumentException("Modèle ArchiMate Open Exchange 3 attendu.");
        model.Elements(ns + "organizations").Remove();
        if (!graph)
        {
            var elements = model.Element(ns + "elements") ?? throw new ArgumentException("Modèle sans objets.");
            model.Elements().Where(e => e != elements && e.Name != ns + "propertyDefinitions").Remove();
            elements.Elements().Where(e => e.Name != ns + "element" || !keys.Contains((string?)e.Attribute("identifier") ?? "")).Remove();
        }

        var staging = new Repository
        {
            Metamodel = JsonSerializer.Deserialize<Metamodel>(JsonSerializer.SerializeToUtf8Bytes(metamodel))!
        };
        using var selected = new MemoryStream();
        model.Save(selected, SaveOptions.DisableFormatting);
        selected.Position = 0;
        ImportReport report;
        try { report = ArchimateExchange.Import(selected, staging, user); }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        { throw new ArgumentException("Valeur XML invalide dans le modèle.", ex); }
        if (report.Anomalies.FirstOrDefault(a => a.Severity == "erreur" && a.Code is not ("reference-cassee" or "occurrence-orpheline")) is { } error)
            throw new ArgumentException(error.Message);
        return new(staging.Objects, staging.Metamodel.PropertyDefinitions, staging.Relationships, staging.Diagrams);
    }
}
