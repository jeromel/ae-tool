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
    public BatchSource Read(Metamodel metamodel, string xml, IReadOnlySet<string> keys, string user)
    {
        XNamespace ns = "http://www.opengroup.org/xsd/archimate/3.0/";
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        XDocument doc;
        try { doc = SafeXml.Load(source); }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            throw new ArgumentException("Modèle XML illisible : " + ex.Message, ex);
        }

        // L'import complet traite aussi les vues, les dossiers et les relations. Les écarter avant la conversion.
        var model = doc.Root;
        if (model?.Name != ns + "model" || model.Element(ns + "elements") is not { } elements)
            throw new ArgumentException("Modèle ArchiMate Open Exchange 3 avec éléments attendu.");
        model.Elements().Where(e => e != elements && e.Name != ns + "propertyDefinitions").Remove();
        elements.Elements().Where(e => e.Name != ns + "element" || !keys.Contains((string?)e.Attribute("identifier") ?? "")).Remove();

        var staging = new Repository
        {
            Metamodel = JsonSerializer.Deserialize<Metamodel>(JsonSerializer.SerializeToUtf8Bytes(metamodel))!
        };
        using var selected = new MemoryStream();
        model.Save(selected, SaveOptions.DisableFormatting);
        selected.Position = 0;
        var report = ArchimateExchange.Import(selected, staging, user);
        if (report.Anomalies.FirstOrDefault(a => a.Severity == "erreur") is { } error)
            throw new ArgumentException(error.Message);
        return new(staging.Objects, staging.Metamodel.PropertyDefinitions);
    }
}
