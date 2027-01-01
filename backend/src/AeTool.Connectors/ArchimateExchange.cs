using System.Text.Json;
using System.Xml.Linq;
using AeTool.Core;

namespace AeTool.Connectors;

/// <summary>
/// Import et export au format d'échange ArchiMate 3 (celui d'Archi : Fichier &gt; Exporter &gt; Modèle au format Open Exchange).
/// Les identifiants XML sont la clé d'intégration : ils sont conservés dans les deux sens et l'import est rejouable.
/// </summary>
public static partial class ArchimateExchange
{
    private static readonly XNamespace A = "http://www.opengroup.org/xsd/archimate/3.0/";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    public const string SourceTag = "archi";

    // ------------------------------------------------------------------ Import

    // Lire les objets, relations et vues sur une copie isolée, sans enrichissement de catalogue ni archivage.
    public static Repository ReadReturn(string xml, Metamodel metamodel, Repository? current = null)
    {
        if (string.IsNullOrWhiteSpace(xml)) throw new ArgumentException("Deux fichiers XML sont nécessaires.");
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var model = SafeXml.Load(stream).Root;
        if (model == null || model.Name != A + "model" || string.IsNullOrWhiteSpace((string?)model.Attribute("identifier")))
            throw new ArgumentException("Modèle Open Exchange ArchiMate 3 avec identifiant attendu.");
        var repo = new Repository
        {
            ModelId = (string)model.Attribute("identifier")!,
            Metamodel = JsonSerializer.Deserialize<Metamodel>(JsonSerializer.Serialize(metamodel))!
        };
        if (current != null) Translate(model, Links(current, repo.ModelId));
        var report = new ImportReport();
        var transcoder = new Transcoder(repo.Metamodel);
        var names = ImportPropertyDefinitions(model, report, transcoder);
        ImportElements(model, repo, report, names, transcoder, "lecture");
        ImportRelationships(model, repo, report, names, transcoder);
        ImportDiagrams(model, repo, report, names, transcoder);
        if (repo.Objects.Keys.Concat(repo.Relationships.Keys).Concat(repo.Diagrams.Keys).GroupBy(id => id).Any(g => g.Count() > 1))
            throw new ArgumentException("Un identifiant désigne plusieurs éléments du modèle.");
        if (report.Anomalies.FirstOrDefault(a => a.Severity == "erreur") is { } error)
            throw new ArgumentException(error.Message);
        return repo;
    }

    public static ImportReport Import(Stream xml, Repository repo, string user = "import", IdentityAnswers? answers = null)
    {
        var report = new ImportReport { Source = "Archi (format d'échange ArchiMate)" };
        XDocument doc;
        try { doc = SafeXml.Load(xml); }
        catch (Exception e) when (DecompressionBudget.IsLimit(e)) { report.Error("fichier-trop-grand", e.Message); return report; }
        catch (Exception e) { report.Error("xml-invalide", $"Fichier XML illisible : {e.Message}"); return report; }

        var model = doc.Root;
        if (model is null || model.Name != A + "model")
        {
            report.Error("format-inconnu", "La racine attendue est <model> dans l'espace de noms ArchiMate 3.0.");
            return report;
        }

        var modelId = (string?)model.Attribute("identifier") ?? "";
        // On n'archive les objets absents du fichier que si l'on réimporte le même modèle.
        if (!Resolve(model, modelId, repo, report, answers, user)) return report;
        var sameModel = repo.ModelId != "" && repo.ModelId == modelId;
        repo.ModelId = modelId;
        repo.ModelName = Text(model.Element(A + "name")) ?? repo.ModelName;
        repo.Language = (string?)model.Element(A + "name")?.Attribute(XNamespace.Xml + "lang") ?? repo.Language;
        repo.SchemaLocation = (string?)model.Attribute(Xsi + "schemaLocation");

        var transcoder = new Transcoder(repo.Metamodel);
        var propertyNames = ImportPropertyDefinitions(model, report, transcoder);
        var seenObjects = ImportElements(model, repo, report, propertyNames, transcoder, user);
        var seenRelations = ImportRelationships(model, repo, report, propertyNames, transcoder);
        ImportFolders(model, repo, report);
        var seenDiagrams = ImportDiagrams(model, repo, report, propertyNames, transcoder);

        if (sameModel)
        {
            report.For("Objets").Archived = ArchiveMissing(repo.Objects.Values.Where(o => o.Source == SourceTag && !o.Archived && !repo.FieldOrigins.ContainsKey(o.Id)),
                o => o.Id, seenObjects, o => o.Archived = true);
            report.For("Relations").Archived = ArchiveMissing(repo.Relationships.Values.Where(r => r.Source == SourceTag && !r.Archived),
                r => r.Id, seenRelations, r => r.Archived = true);
            report.For("Vues").Archived = ArchiveMissing(repo.Diagrams.Values.Where(d => d.Source == SourceTag && !d.Archived),
                d => d.Id, seenDiagrams, d => d.Archived = true);
        }
        else report.Notes.Add("Premier import de ce modèle : aucun objet existant n'a été archivé.");
        if (report.Returned.Count > 0)
            report.Notes.Add($"{report.Returned.Count} objet(s) créé(s) dans l'outil revenu(s) d'Archi : leur nom et leur description se modifient désormais dans Archi ({string.Join(", ", report.Returned.Take(10))}{(report.Returned.Count > 10 ? "…" : "")}).");
        if (report.ReturnedRelations > 0)
            report.Notes.Add($"{report.ReturnedRelations} relation(s) créée(s) dans l'outil revenue(s) d'Archi : elles se modifient désormais dans Archi, et sont archivées si elles en disparaissent.");
        if (report.ReturnedViews.Count > 0)
            report.Notes.Add($"{report.ReturnedViews.Count} vue(s) dessinée(s) dans l'outil revenue(s) d'Archi : leur contenu se modifie désormais dans Archi, et elles sont archivées si elles en disparaissent ({string.Join(", ", report.ReturnedViews.Take(10))}{(report.ReturnedViews.Count > 10 ? "…" : "")}).");
        if (report.Overwrites.Count > 0)
            report.Notes.Add($"{report.Overwrites.Count} valeur(s) saisie(s) dans l'outil remplacée(s) ou effacée(s) par Archi : voir le détail.");

        // Profils de poste sans code : l'outil leur en attribue un (PP-nnn), que la CMDB reprend dans son champ pivot.
        var coded = repo.ActiveObjects.Select(o => (o, code: CatalogueModel.AssignCode(repo, o))).Where(x => x.code is not null).ToList();
        if (coded.Count > 0) report.Notes.Add($"Code attribué à {coded.Count} profil(s) de poste : {string.Join(", ", coded.Select(x => $"{x.o.Name} ({x.code})"))}.");
        var shares = repo.ActiveObjects.Count(o => repo.Metamodel.Transcoding.Elements.Any(r => r.TypeKey == o.TypeKey && r.ArchimateType == "Node" && !r.Conditional)
                                                   && o.Name.TrimStart().StartsWith("Partage", StringComparison.OrdinalIgnoreCase));
        if (shares > 0) report.Warn("partage-sans-sous-type", $"{shares} nœud(s) nommé(s) « Partage… » sans la propriété {CatalogueModel.Subtype} : à reclasser en partages de fichiers depuis la page Qualité.");
        var deduced = new Analyzer(repo).RefreshDeducedImpacts();
        report.Notes.Add($"{deduced} impact(s) projet déduit(s) des vues rangées dans « {repo.Metamodel.Settings.ProjectFolderLabel} », à qualifier.");
        repo.Log(user, "Import Archi", modelId, Summary(report));
        return report;
    }

    private static int ArchiveMissing<T>(IEnumerable<T> items, Func<T, string> id, HashSet<string> seen, Action<T> archive)
    {
        var n = 0;
        foreach (var item in items.ToList())
            if (!seen.Contains(id(item))) { archive(item); n++; }
        return n;
    }

    private static Dictionary<string, string> ImportPropertyDefinitions(XElement model, ImportReport report, Transcoder transcoder)
    {
        // Archi renumérote les « propid-N » à chaque export : la clé stable est le nom Archi de la propriété.
        var names = new Dictionary<string, string>();
        var tally = report.For("Définitions de propriétés");
        foreach (var def in model.Element(A + "propertyDefinitions")?.Elements(A + "propertyDefinition") ?? Enumerable.Empty<XElement>())
        {
            var id = (string?)def.Attribute("identifier");
            if (string.IsNullOrEmpty(id)) { report.Error("identifiant-absent", "Définition de propriété sans identifiant."); continue; }
            var name = Text(def.Element(A + "name")) ?? "";
            if (name == "") report.Warn("propriete-sans-nom", "Définition de propriété sans nom ; importée sous la clé vide.", id);
            if (!names.TryAdd(id, name)) { report.Error("identifiant-duplique", "Définition de propriété en double.", id); continue; }
            if (transcoder.IsMarker(name)) continue; // le marqueur de type (et ses anciens noms) n'est pas une propriété de l'objet
            if (ShippedProperties.Reserved.Contains(name))
            {
                report.Warn("propriete-reservee", $"« {name} » est calculée par l'outil : ses valeurs ne sont pas importées.", id);
                continue;
            }
            if (transcoder.EnsureProperty(name, (string?)def.Attribute("type"), SourceTag)) tally.Added++; else tally.Unchanged++;
        }
        return names;
    }

    private static HashSet<string> ImportElements(XElement model, Repository repo, ImportReport report, Dictionary<string, string> propertyNames, Transcoder transcoder, string user)
    {
        var seen = new HashSet<string>();
        var tally = report.For("Objets");
        foreach (var el in model.Element(A + "elements")?.Elements(A + "element") ?? Enumerable.Empty<XElement>())
        {
            var id = (string?)el.Attribute("identifier");
            if (string.IsNullOrEmpty(id)) { report.Error("identifiant-absent", $"Élément sans identifiant : {Text(el.Element(A + "name"))}"); continue; }
            if (!seen.Add(id)) { report.Error("identifiant-duplique", "Élément en double dans le fichier ; seule la première occurrence est importée.", id); continue; }
            var concept = (string?)el.Attribute(Xsi + "type") ?? "";
            var raw = ReadProperties(el, propertyNames, report, id);
            repo.Objects.TryGetValue(id, out var existing);
            if (existing != null && (Bound(existing, repo.ModelId) || repo.FieldOrigins.ContainsKey(id)))
            {
                tally.Unchanged++;
                report.Notes.Add($"« {existing.Name} » : fiche liée conservée, relations et vues rattachées.");
                continue;
            }
            var (typeKey, origin) = ChooseObjectType(repo, report, transcoder, existing, concept, raw, id);
            var incoming = new ArchObject
            {
                Id = id, TypeKey = typeKey, TypeOrigin = origin, ArchimateType = concept, Name = Text(el.Element(A + "name")) ?? "",
                Documentation = Text(el.Element(A + "documentation")),
                Properties = transcoder.Values(raw), Source = SourceTag,
            };
            if (existing is null)
            {
                incoming.UpdatedAt = DateTime.UtcNow;
                Validation.Enter(incoming, Validation.ArchiImportStatus(repo.Metamodel), user, incoming.UpdatedAt);
                repo.Objects[id] = incoming;
                tally.Added++;
                continue;
            }
            // Les propriétés qui ne viennent pas d'Archi (reprise urbanisation, saisie) sont conservées.
            // Les propriétés tenues par le catalogue des données et des flux restent aussi, si Archi ne les porte pas.
            var local = existing.Properties.Where(p => (repo.Metamodel.Property(p.Key)?.Source != SourceTag || CatalogueModel.IsOwned(p.Key))
                                                       && incoming.Properties.All(i => i.Key != p.Key)).ToList();
            incoming.Properties.AddRange(local);
            // Un objet qui ne venait pas d'Archi et que le fichier porte en revient : il devient un objet d'Archi (décision 014, point 2).
            var returning = existing.Source != SourceTag;
            ReportOverwrites(repo.Metamodel, report, existing, incoming.Properties, returning);
            if (returning) ReportFields(report, existing, incoming);
            if (returning) report.Returned.Add(existing.Name);
            // Un objet créé dans l'outil n'a pas encore de concept : celui que l'export lui a donné ne compte pas comme une modification.
            var sameConcept = existing.ArchimateType == incoming.ArchimateType
                              || existing.ArchimateType is null && transcoder.ExportElement(existing).Concept == incoming.ArchimateType;
            var changed = existing.Archived || existing.TypeKey != incoming.TypeKey || !sameConcept
                          || existing.Name != incoming.Name
                          || existing.Documentation != incoming.Documentation || !Same(existing.Properties, incoming.Properties);
            // La bascule n'est pas une modification du contenu : elle est annoncée par une note, pas comptée « modifié ».
            if (returning) existing.Source = SourceTag;
            // L'origine du type suit l'import (marqueur ou règle) sans compter comme une modification du contenu.
            existing.TypeOrigin = origin;
            if (!changed) { tally.Unchanged++; continue; }
            existing.TypeKey = incoming.TypeKey;
            existing.ArchimateType = incoming.ArchimateType;
            existing.Name = incoming.Name;
            existing.Documentation = incoming.Documentation;
            existing.Properties = incoming.Properties;
            existing.Archived = false;
            existing.UpdatedAt = DateTime.UtcNow;
            tally.Updated++;
        }
        return seen;
    }

    /// <summary>
    /// Décision 015, point 4 : au premier retour d'un objet, son nom et sa description ont été saisis ici ; une ligne pour
    /// chacun quand le fichier les change. Aux retours suivants, ils sont verrouillés ici et ne sont pas listés.
    /// </summary>
    private static void ReportFields(ImportReport report, ArchObject existing, ArchObject incoming)
    {
        void Field(string key, string label, string? before, string? after)
        {
            var b = (before ?? "").Trim();
            var a = (after ?? "").Trim();
            if (b.Length == 0 || a == b) return;
            report.Overwrites.Add(new Overwrite(existing.Id, existing.Name, key, label, b, a.Length == 0 ? null : a));
        }
        Field(FieldName, "Nom", existing.Name, incoming.Name);
        Field(FieldDocumentation, "Description", existing.Documentation, incoming.Documentation);
    }

    /// <summary>Clés des champs d'un objet dans le compte rendu, à côté des clés de propriétés.</summary>
    public const string FieldName = "nom", FieldDocumentation = "description";

    /// <summary>
    /// Décision 014, point 3 : une ligne par valeur que l'import remplace ou efface alors qu'elle a pu être saisie ici, soit
    /// toute propriété qui ne vient pas d'Archi, soit toute propriété d'un objet qui revient d'Archi pour la première fois.
    /// Archi qui change sa propre donnée sur un objet d'Archi n'est pas listé : cette valeur n'a pas pu être saisie ici.
    /// </summary>
    private static void ReportOverwrites(Metamodel metamodel, ImportReport report, ArchObject existing, List<PropertyValue> after, bool returning)
    {
        static string Joined(IEnumerable<PropertyValue> values) =>
            string.Join(" ; ", values.Select(p => (p.Value ?? "").Trim()).Where(v => v.Length > 0));
        foreach (var group in existing.Properties.GroupBy(p => p.Key))
        {
            var def = metamodel.Property(group.Key);
            if (!returning && def?.Source == SourceTag) continue;
            var before = Joined(group);
            if (before.Length == 0) continue; // rien n'était saisi : Archi ajoute, il n'écrase pas
            var now = Joined(after.Where(p => p.Key == group.Key));
            if (now == before) continue;
            report.Overwrites.Add(new Overwrite(existing.Id, existing.Name, group.Key, def?.Label is { Length: > 0 } l ? l : group.Key, before, now.Length == 0 ? null : now));
        }
    }

    /// <summary>
    /// Un objet déjà présent garde son type tant que son concept Archi n'a pas changé : un retypage fait dans l'outil survit au réimport.
    /// Sinon la matrice décide ; un concept sans règle tombe dans le type « non classé » et l'anomalie est signalée.
    /// </summary>
    private static (string Type, string? Origin) ChooseObjectType(Repository repo, ImportReport report, Transcoder transcoder, ArchObject? existing,
        string concept, List<ArchiProperty> raw, string id)
    {
        ReportMarker(report, transcoder, raw, id, relation: false);
        var marked = repo.Metamodel.Type(transcoder.MarkerValue(raw) ?? "")?.Key;
        if (existing is not null && existing.ArchimateType == concept && repo.Metamodel.Type(existing.TypeKey) is not null)
            return Remarked(report, existing.TypeKey, existing.TypeOrigin, marked, t => repo.Metamodel.Type(t)?.Label ?? t, existing.Name, id);
        var choice = transcoder.ElementType(concept, raw);
        if (choice.Mapped) return (choice.TypeKey, marked is not null ? TypeOrigins.Marker : null);
        report.Warn("concept-non-transcode", $"Concept « {concept} » sans règle de transcodification : classé dans le type « {repo.Metamodel.Transcoding.UnmappedTypeKey} ».", id);
        return (transcoder.EnsureUnmappedType(), null);
    }

    private static HashSet<string> ImportRelationships(XElement model, Repository repo, ImportReport report, Dictionary<string, string> propertyNames, Transcoder transcoder)
    {
        var seen = new HashSet<string>();
        var tally = report.For("Relations");
        var elements = model.Element(A + "relationships")?.Elements(A + "relationship").ToList() ?? new List<XElement>();
        var relationIds = elements.Select(e => (string?)e.Attribute("identifier")).Where(i => i is not null).ToHashSet();
        foreach (var el in elements)
        {
            var id = (string?)el.Attribute("identifier");
            if (string.IsNullOrEmpty(id)) { report.Error("identifiant-absent", "Relation sans identifiant."); continue; }
            if (!seen.Add(id)) { report.Error("identifiant-duplique", "Relation en double dans le fichier.", id); continue; }
            var concept = (string?)el.Attribute(Xsi + "type") ?? "";
            var raw = ReadProperties(el, propertyNames, report, id);
            var sourceId = (string?)el.Attribute("source") ?? "";
            var targetId = (string?)el.Attribute("target") ?? "";
            repo.Relationships.TryGetValue(id, out var existing);
            var (relType, origin) = ChooseRelationType(repo, report, transcoder, existing, concept, raw, sourceId, targetId, id);
            var incoming = new Relationship
            {
                Id = id, TypeKey = relType, TypeOrigin = origin,
                ArchimateType = concept, SourceId = sourceId, TargetId = targetId,
                Name = Text(el.Element(A + "name")), Documentation = Text(el.Element(A + "documentation")),
                Properties = transcoder.Values(raw),
                AccessType = (string?)el.Attribute("accessType"), Modifier = (string?)el.Attribute("modifier"),
                // Comparée avec sa source d'avant ; la bascule vers Archi (décision 015) est appliquée après la comparaison.
                IsDirected = (bool?)el.Attribute("isDirected"), Source = existing?.Source ?? SourceTag,
            };
            foreach (var (end, label) in new[] { (incoming.SourceId, "source"), (incoming.TargetId, "cible") })
                if (!repo.Objects.ContainsKey(end) && !relationIds.Contains(end))
                    report.Error("reference-cassee", $"La {label} « {end} » de la relation n'existe pas dans le fichier. Relation conservée telle quelle.", id);
            if (repo.Objects.TryGetValue(incoming.SourceId, out var s) && repo.Objects.TryGetValue(incoming.TargetId, out var t)
                && repo.Metamodel.CheckRelationship(incoming.TypeKey, s.TypeKey, t.TypeKey) is string problem)
                report.Warn("relation-non-conforme", problem, id);

            // Rôle vis-à-vis d'une donnée, code et caractéristiques d'un flux : posés par le catalogue, gardés si Archi ne les porte pas.
            if (existing is not null)
                incoming.Properties.AddRange(existing.Properties.Where(p => CatalogueModel.IsOwned(p.Key) && incoming.Properties.All(i => i.Key != p.Key)));
            if (existing is null) { repo.Relationships[id] = incoming; tally.Added++; continue; }
            // Comparée avec l'origine d'avant : l'origine seule n'est pas une modification du contenu.
            incoming.TypeOrigin = existing.TypeOrigin;
            // Décision 015 : une relation revenue d'Archi devient une relation d'Archi, catalogue compris. Elle est archivée si
            // elle manque au fichier suivant. Les propriétés du catalogue restent gardées par IsOwned, ci-dessus.
            var returning = existing.Source != SourceTag;
            if (returning) report.ReturnedRelations++;
            // Comme pour un objet : une relation créée dans l'outil (catalogue, saisie) n'a pas encore de concept ;
            // celui que l'export lui a donné ne compte pas comme une modification. Il est gardé si la relation a vraiment changé.
            var received = incoming.ArchimateType;
            if (existing.ArchimateType is null && transcoder.ExportRelation(existing, repo).Concept == received) incoming.ArchimateType = null;
            // Comme pour un objet, la bascule seule n'est pas une modification du contenu.
            if (Json(existing) == Json(incoming)) { if (returning) existing.Source = SourceTag; existing.TypeOrigin = origin; tally.Unchanged++; continue; }
            incoming.TypeOrigin = origin;
            incoming.ArchimateType = received;
            incoming.Source = SourceTag;
            repo.Relationships[id] = incoming;
            tally.Updated++;
        }
        return seen;
    }

    /// <summary>Le marqueur ne se perd plus en silence : clé sans type, ou ancien nom contredit par le marqueur configuré.</summary>
    private static void ReportMarker(ImportReport report, Transcoder transcoder, List<ArchiProperty> raw, string id, bool relation)
    {
        var (unknown, overridden) = transcoder.MarkerIssues(raw, relation);
        if (unknown is not null)
            report.Warn("marqueur-inconnu", $"Marqueur « {unknown} » ignoré : aucun type {(relation ? "de relation " : "")}ne porte cette clé ; les règles de transcodification s'appliquent.", id);
        if (overridden is not null)
            report.Warn("marqueur-contredit", $"Deux marqueurs de type : « {transcoder.Marker} » l'emporte sur « {overridden} ».", id);
    }

    /// <summary>
    /// Objet ou relation déjà connu sous le même concept : il garde son type et son origine, sauf si un marqueur connu le
    /// fixe ; différent, il le reclasse (ADR 017, point 8). L'absence de marqueur ne défait jamais un type.
    /// </summary>
    private static (string Type, string? Origin) Remarked(ImportReport report, string current, string? currentOrigin, string? marked,
        Func<string, string> label, string? name, string id)
    {
        if (marked is null) return (current, currentOrigin);
        if (marked == current) return (current, TypeOrigins.Marker);
        report.Warn("reclasse-par-marqueur", $"{(name is null ? "Relation" : $"« {name} »")} reclassé{(name is null ? "e" : "")} de « {label(current)} » en « {label(marked)} » par le marqueur de type.", id);
        return (marked, TypeOrigins.Marker);
    }

    /// <summary>Même règle que pour les objets : le type d'une relation déjà connue survit au réimport tant que son concept Archi ne change pas.</summary>
    private static (string Type, string? Origin) ChooseRelationType(Repository repo, ImportReport report, Transcoder transcoder, Relationship? existing,
        string concept, List<ArchiProperty> raw, string sourceId, string targetId, string id)
    {
        ReportMarker(report, transcoder, raw, id, relation: true);
        var marked = repo.Metamodel.RelType(transcoder.MarkerValue(raw) ?? "")?.Key;
        if (existing is not null && existing.ArchimateType == concept && repo.Metamodel.RelType(existing.TypeKey) is not null)
            return Remarked(report, existing.TypeKey, existing.TypeOrigin, marked, t => repo.Metamodel.RelType(t)?.Label ?? t, null, id);
        // Les extrémités qui sont elles-mêmes des relations n'ont pas de type d'objet.
        var choice = transcoder.RelationType(concept, raw, repo.Objects.GetValueOrDefault(sourceId)?.TypeKey, repo.Objects.GetValueOrDefault(targetId)?.TypeKey);
        if (choice.Mapped) return (choice.TypeKey, marked is not null ? TypeOrigins.Marker : null);
        report.Warn("concept-non-transcode", $"Concept de relation « {concept} » sans règle de transcodification : classé dans le type « {repo.Metamodel.Transcoding.UnmappedRelationTypeKey} ».", id);
        return (transcoder.EnsureUnmappedRelationType(), null);
    }

    private static void ImportFolders(XElement model, Repository repo, ImportReport report)
    {
        Folder Read(XElement item)
        {
            var folder = new Folder { Label = Text(item.Element(A + "label")) ?? "", Documentation = Text(item.Element(A + "documentation")) };
            foreach (var child in item.Elements(A + "item"))
            {
                var reference = (string?)child.Attribute("identifierRef");
                if (reference is not null) folder.Entries.Add(reference);
                else folder.Children.Add(Read(child));
            }
            return folder;
        }
        var organizations = model.Elements(A + "organizations").SelectMany(o => o.Elements(A + "item")).ToList();
        if (organizations.Count == 0) return;
        var folders = new List<Folder>();
        foreach (var item in organizations)
        {
            // Un item racine peut être un dossier ou, plus rarement, une référence directe.
            if (item.Attribute("identifierRef") is not null)
            {
                var root = folders.FirstOrDefault(f => f.Label == "") ?? new Folder();
                if (!folders.Contains(root)) folders.Add(root);
                root.Entries.Add((string)item.Attribute("identifierRef")!);
            }
            else folders.Add(Read(item));
        }
        // Les dossiers qui ne viennent pas d'Archi (schémas draw.io) sont gardés, à la suite.
        var kept = repo.Folders.Where(f => f.Source is not null).ToList();
        var previous = repo.Folders.Where(f => f.Source is null).ToList();
        var first = previous.Count == 0;
        var changed = Json(previous) != Json(folders);
        repo.Folders = folders.Concat(kept).ToList();
        var tally = report.For("Dossiers");
        var count = CountFolders(folders);
        if (first) tally.Added = count; else if (changed) tally.Updated = count; else tally.Unchanged = count;
    }

    private static int CountFolders(IEnumerable<Folder> folders) => folders.Sum(f => 1 + CountFolders(f.Children));

    private static HashSet<string> ImportDiagrams(XElement model, Repository repo, ImportReport report, Dictionary<string, string> propertyNames, Transcoder transcoder)
    {
        var seen = new HashSet<string>();
        var tally = report.For("Vues");
        var nodeTally = report.For("Occurrences graphiques");
        var connectionTally = report.For("Connexions graphiques");
        var views = model.Element(A + "views")?.Element(A + "diagrams")?.Elements(A + "view") ?? Enumerable.Empty<XElement>();
        foreach (var view in views)
        {
            var id = (string?)view.Attribute("identifier");
            if (string.IsNullOrEmpty(id)) { report.Error("identifiant-absent", "Vue sans identifiant."); continue; }
            if (!seen.Add(id)) { report.Error("identifiant-duplique", "Vue en double dans le fichier.", id); continue; }
            var diagram = new Diagram
            {
                Id = id, Name = Text(view.Element(A + "name")) ?? "", Documentation = Text(view.Element(A + "documentation")),
                Viewpoint = (string?)view.Attribute("viewpoint"), Properties = transcoder.Values(ReadProperties(view, propertyNames, report, id)),
                Nodes = view.Elements(A + "node").Select(ReadNode).ToList(),
                Connections = view.Elements(A + "connection").Select(ReadConnection).ToList(), Source = SourceTag,
            };
            var nodeIds = new HashSet<string>();
            foreach (var node in diagram.AllNodes())
            {
                nodeIds.Add(node.Id);
                if (node.Kind == "Element" && (node.ElementId is null || !repo.Objects.ContainsKey(node.ElementId)))
                    report.Error("occurrence-orpheline", $"Dans la vue « {diagram.Name} », un nœud référence l'élément inexistant « {node.ElementId} ».", node.Id);
            }
            foreach (var c in diagram.Connections)
            {
                if (c.RelationshipId is not null && !repo.Relationships.ContainsKey(c.RelationshipId))
                    report.Error("occurrence-orpheline", $"Dans la vue « {diagram.Name} », une connexion référence la relation inexistante « {c.RelationshipId} ».", c.Id);
                if (!nodeIds.Contains(c.SourceNodeId) && !diagram.Connections.Any(x => x.Id == c.SourceNodeId)
                    || !nodeIds.Contains(c.TargetNodeId) && !diagram.Connections.Any(x => x.Id == c.TargetNodeId))
                    report.Error("reference-cassee", $"Dans la vue « {diagram.Name} », une connexion relie un nœud absent de la vue.", c.Id);
            }
            var nodeCount = diagram.AllNodes().Count();
            // Une disposition retouchée dans l'outil survit au réimport.
            if (repo.Diagrams.TryGetValue(id, out var previous)) diagram.KeepLayoutFrom(previous);
            if (previous is { Source: Diagram.DrawnHere }) report.ReturnedViews.Add(previous.Name);
            if (!repo.Diagrams.TryGetValue(id, out var existing)) { repo.Diagrams[id] = diagram; tally.Added++; nodeTally.Added += nodeCount; connectionTally.Added += diagram.Connections.Count; }
            else if (Json(existing) == Json(diagram)) { tally.Unchanged++; nodeTally.Unchanged += nodeCount; connectionTally.Unchanged += diagram.Connections.Count; }
            else { repo.Diagrams[id] = diagram; tally.Updated++; nodeTally.Updated += nodeCount; connectionTally.Updated += diagram.Connections.Count; }
        }
        return seen;
    }

    private static DiagramNode ReadNode(XElement n) => new()
    {
        Id = (string?)n.Attribute("identifier") ?? "", Kind = (string?)n.Attribute(Xsi + "type") ?? "Element",
        ElementId = (string?)n.Attribute("elementRef"), Label = Text(n.Element(A + "label")),
        ViewRefId = (string?)n.Element(A + "viewRef")?.Attribute("ref"),
        X = (int?)n.Attribute("x") ?? 0, Y = (int?)n.Attribute("y") ?? 0, W = (int?)n.Attribute("w") ?? 0, H = (int?)n.Attribute("h") ?? 0,
        Style = ReadStyle(n.Element(A + "style")), Children = n.Elements(A + "node").Select(ReadNode).ToList(),
    };

    private static DiagramConnection ReadConnection(XElement c) => new()
    {
        Id = (string?)c.Attribute("identifier") ?? "", Kind = (string?)c.Attribute(Xsi + "type") ?? "Relationship",
        RelationshipId = (string?)c.Attribute("relationshipRef"),
        SourceNodeId = (string?)c.Attribute("source") ?? "", TargetNodeId = (string?)c.Attribute("target") ?? "",
        Style = ReadStyle(c.Element(A + "style")),
        Bendpoints = c.Elements(A + "bendpoint").Select(b => new Point { X = (int?)b.Attribute("x") ?? 0, Y = (int?)b.Attribute("y") ?? 0 }).ToList(),
    };

    private static DiagramStyle? ReadStyle(XElement? s)
    {
        if (s is null) return null;
        var font = s.Element(A + "font");
        return new DiagramStyle
        {
            LineWidth = (string?)s.Attribute("lineWidth"),
            Fill = ReadColor(s.Element(A + "fillColor")), Line = ReadColor(s.Element(A + "lineColor")),
            Font = font is null ? null : new FontSpec
            {
                Name = (string?)font.Attribute("name"), Size = (string?)font.Attribute("size"),
                Style = (string?)font.Attribute("style"), Color = ReadColor(font.Element(A + "color")),
            },
        };
    }

    private static Rgba? ReadColor(XElement? c) => c is null ? null : new Rgba
        { R = (int?)c.Attribute("r") ?? 0, G = (int?)c.Attribute("g") ?? 0, B = (int?)c.Attribute("b") ?? 0, A = (int?)c.Attribute("a") };

    /// <summary>Propriétés d'un élément Archi, sous leur nom Archi : la conversion en clés du métamodèle revient au transcodeur.</summary>
    private static List<ArchiProperty> ReadProperties(XElement owner, Dictionary<string, string> names, ImportReport report, string ownerId)
    {
        var list = new List<ArchiProperty>();
        foreach (var p in owner.Element(A + "properties")?.Elements(A + "property") ?? Enumerable.Empty<XElement>())
        {
            var reference = (string?)p.Attribute("propertyDefinitionRef") ?? "";
            if (!names.TryGetValue(reference, out var name))
            {
                report.Error("definition-absente", $"Propriété rattachée à la définition inexistante « {reference} » ; valeur ignorée.", ownerId);
                continue;
            }
            list.Add(new ArchiProperty(name, Text(p.Element(A + "value"))));
        }
        return list;
    }

    private static string? Text(XElement? e) => e is null ? null : e.Value;
    private static string Json(object o) => JsonSerializer.Serialize(o);
    /// <summary>
    /// Mêmes propriétés, dans le même ordre. Une valeur absente et une valeur vide sont égales : le format d'échange ne sait
    /// pas écrire « pas de valeur », une propriété sans valeur revient vide.
    /// </summary>
    private static bool Same(List<PropertyValue> a, List<PropertyValue> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Key == p.Second.Key && (p.First.Value ?? "") == (p.Second.Value ?? ""));

    private static string Summary(ImportReport r) => string.Join(" ; ",
        r.Counts.Select(c => $"{c.Key} +{c.Value.Added} ~{c.Value.Updated} ={c.Value.Unchanged} -{c.Value.Archived}"))
        + $" ; {r.Anomalies.Count} anomalie(s)";

    // ------------------------------------------------------------------ Export

    /// <summary>
    /// Produit un fichier réimportable dans Archi. Chaque type de l'outil est écrit avec le concept que désigne la matrice de
    /// transcodification ; un type sans règle prend le concept de repli, avec un marqueur pour le retrouver au réimport.
    /// Les impacts projet qualifiés deviennent des associations nommées.
    /// Avec <paramref name="pending"/> (export B, « Pas encore dans Archi ») : seulement ce qui n'est pas encore dans Archi, sans
    /// dossiers ni vues ; les objets et relations d'Archi cités n'y figurent que par leur identifiant, leur type et leur nom.
    /// </summary>
    public static XDocument Export(Repository repo, IEnumerable<string>? onlyDiagramIds = null, ArchiPending? pending = null)
    {
        var lang = repo.Language;
        var transcoder = new Transcoder(repo.Metamodel);
        XElement Named(string tag, string? value) => new(A + tag, new XAttribute(XNamespace.Xml + "lang", lang), value ?? "");

        var definitions = new Dictionary<string, string>();
        string DefinitionId(string archiName)
        {
            if (!definitions.TryGetValue(archiName, out var id)) definitions[archiName] = id = $"propid-{definitions.Count + 1}";
            return id;
        }
        XElement? Properties(List<ArchiProperty> props) => props.Count == 0 ? null : new XElement(A + "properties",
            props.Select(p => new XElement(A + "property", new XAttribute("propertyDefinitionRef", DefinitionId(p.Name)), Named("value", p.Value))));
        XElement? Plain(List<PropertyValue> props) => Properties(transcoder.ArchiProperties(props));

        // Archi reste maître de ses vues : l'export complet n'emporte pas les schémas draw.io, l'export d'une vue choisie si.
        var diagrams = pending is not null ? new List<Diagram>()
            : repo.ActiveDiagrams.Where(d => onlyDiagramIds is null ? d.Source != DrawioImporter.SourceTag : onlyDiagramIds.Contains(d.Id)).ToList();
        HashSet<string>? scope = null;
        if (onlyDiagramIds is not null)
        {
            scope = diagrams.SelectMany(d => d.AllNodes()).Where(n => n.ElementId is not null).Select(n => n.ElementId!).ToHashSet();
            foreach (var d in diagrams) foreach (var c in d.Connections) if (c.RelationshipId is not null) scope.Add(c.RelationshipId);
        }
        var objects = pending?.Objects ?? repo.ActiveObjects.Where(o => scope is null || scope.Contains(o.Id)).ToList();
        var objectIds = objects.Select(o => o.Id).ToHashSet();
        var relations = pending?.Relations ?? repo.ActiveRelationships.Where(r => scope is null || scope.Contains(r.Id)).ToList();

        var elements = new XElement(A + "elements", objects.Select(o =>
        {
            var choice = transcoder.ExportElement(o);
            return new XElement(A + "element",
                new XAttribute("identifier", o.Id), new XAttribute(Xsi + "type", choice.Concept),
                Named("name", o.Name),
                o.Documentation is null ? null : Named("documentation", o.Documentation),
                Properties(transcoder.ArchiProperties(o.Properties, choice.Extra)));
        }));
        // Objets d'Archi cités (export B) : ni documentation ni propriétés, la fusion d'Archi garde alors leurs valeurs.
        if (pending is not null)
            elements.Add(pending.CitedObjects.Select(o => new XElement(A + "element",
                new XAttribute("identifier", o.Id), new XAttribute(Xsi + "type", transcoder.ExportElement(o).Concept), Named("name", o.Name))));

        var relationships = new XElement(A + "relationships", relations.Select(r =>
        {
            var choice = transcoder.ExportRelation(r, repo);
            return new XElement(A + "relationship",
                new XAttribute("identifier", r.Id), new XAttribute("source", r.SourceId), new XAttribute("target", r.TargetId),
                new XAttribute(Xsi + "type", choice.Concept),
                r.AccessType is null ? null : new XAttribute("accessType", r.AccessType),
                r.Modifier is null ? null : new XAttribute("modifier", r.Modifier),
                r.IsDirected is null ? null : new XAttribute("isDirected", r.IsDirected.Value ? "true" : "false"),
                r.Name is null ? null : Named("name", r.Name),
                r.Documentation is null ? null : Named("documentation", r.Documentation),
                Properties(transcoder.ArchiProperties(r.Properties, choice.Extra)));
        }));
        if (pending is not null)
            relationships.Add(pending.CitedRelations.Select(r => new XElement(A + "relationship",
                new XAttribute("identifier", r.Id), new XAttribute("source", r.SourceId), new XAttribute("target", r.TargetId),
                new XAttribute(Xsi + "type", transcoder.ExportRelation(r, repo).Concept))));

        // Impacts qualifiés : association nommée projet -> objet, identifiant dérivé donc stable d'un export à l'autre.
        var impacts = pending?.Impacts ?? repo.Impacts.Where(i => i.Nature != ImpactNature.ToQualify && i.Nature != "Hors périmètre"
                                                       && objectIds.Contains(i.ProjectId) && objectIds.Contains(i.ObjectId));
        foreach (var impact in impacts)
        {
            var id = ArchiPending.ImpactId(impact);
            if (repo.Relationships.ContainsKey(id)) continue;
            relationships.Add(new XElement(A + "relationship", new XAttribute("identifier", id),
                new XAttribute("source", impact.ProjectId), new XAttribute("target", impact.ObjectId),
                new XAttribute(Xsi + "type", "Association"), Named("name", $"Impact : {impact.Nature}")));
        }

        var exported = objectIds.Concat(relations.Select(r => r.Id)).Concat(diagrams.Select(d => d.Id)).ToHashSet();
        XElement Item(Folder f) => new(A + "item", Named("label", f.Label),
            f.Documentation is null ? null : Named("documentation", f.Documentation),
            f.Children.Where(c => c.Source is null).Select(Item),
            f.Entries.Where(exported.Contains)
                .Select(e => new XElement(A + "item", new XAttribute("identifierRef", e))));
        // Seul le modèle complet transporte le classement. Même les dossiers parents
        // peuvent décrire des projets étrangers à la sélection.
        var archiFolders = pending is null && onlyDiagramIds is null
            ? repo.Folders.Where(f => f.Source is null).ToList()
            : new List<Folder>();
        var organizations = archiFolders.Count == 0 ? null : new XElement(A + "organizations", archiFolders.Select(Item));

        var views = diagrams.Count == 0 ? null : new XElement(A + "views", new XElement(A + "diagrams", diagrams.Select(d =>
            new XElement(A + "view", new XAttribute("identifier", d.Id), new XAttribute(Xsi + "type", "Diagram"),
                d.Viewpoint is null ? null : new XAttribute("viewpoint", d.Viewpoint),
                Named("name", d.Name),
                d.Documentation is null ? null : Named("documentation", d.Documentation),
                Plain(d.Properties),
                d.Nodes.Select(n => WriteNode(n, lang, d)),
                d.Connections.Select(c => WriteConnection(c, d))))));

        // Les définitions sont écrites après coup : seules celles réellement utilisées sont exportées.
        var propertyDefinitions = definitions.Count == 0 ? null : new XElement(A + "propertyDefinitions",
            definitions.Select(kv => new XElement(A + "propertyDefinition", new XAttribute("identifier", kv.Value),
                new XAttribute("type", transcoder.ArchiDataType(kv.Key)), new XElement(A + "name", kv.Key))));

        var root = new XElement(A + "model",
            new XAttribute(XNamespace.Xmlns + "xsi", Xsi.NamespaceName),
            new XAttribute(Xsi + "schemaLocation", repo.SchemaLocation
                ?? "http://www.opengroup.org/xsd/archimate/3.0/ http://www.opengroup.org/xsd/archimate/3.1/archimate3_Diagram.xsd"),
            new XAttribute("identifier", repo.ModelId == "" ? "id-ae-tool" : repo.ModelId),
            Named("name", repo.ModelName), elements, relationships, organizations, propertyDefinitions, views);
        Translate(root, Links(repo, repo.ModelId).ToDictionary(p => p.Value, p => p.Key));
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }


    /// <summary>Nœud tel qu'affiché : une disposition retouchée dans l'outil part vers Archi.</summary>
    private static XElement WriteNode(DiagramNode n, string lang, Diagram d)
    {
        var b = d.Placed(n);
        // Le format d'échange ne connaît pas de position négative : une vue dessinée ici est décalée en entier.
        if (d.Source == Diagram.DrawnHere)
            b = b with { X = b.X - Math.Min(0, d.AllNodes().Min(x => x.X)), Y = b.Y - Math.Min(0, d.AllNodes().Min(x => x.Y)) };
        return new(A + "node",
        new XAttribute("identifier", n.Id),
        n.ElementId is null ? null : new XAttribute("elementRef", n.ElementId),
        new XAttribute(Xsi + "type", n.Kind),
        new XAttribute("x", b.X), new XAttribute("y", b.Y), new XAttribute("w", b.W), new XAttribute("h", b.H),
        // Le mot du collègue sur une forme reliée d'un dessin reste dans l'outil (infobulle) : Archi montre le nom de l'objet.
        n.Label is null || n.ElementId is not null && d.Source == DrawioImporter.SourceTag ? null : new XElement(A + "label", new XAttribute(XNamespace.Xml + "lang", lang), n.Label),
        WriteStyle(n.Style),
        n.ViewRefId is null ? null : new XElement(A + "viewRef", new XAttribute("ref", n.ViewRefId)),
        n.Children.Select(c => WriteNode(c, lang, d)));
    }

    private static XElement WriteConnection(DiagramConnection c, Diagram d) => new(A + "connection",
        new XAttribute("identifier", c.Id),
        c.RelationshipId is null ? null : new XAttribute("relationshipRef", c.RelationshipId),
        new XAttribute(Xsi + "type", c.Kind), new XAttribute("source", c.SourceNodeId), new XAttribute("target", c.TargetNodeId),
        WriteStyle(c.Style),
        d.Moved(c.SourceNodeId) || d.Moved(c.TargetNodeId) ? null
            : c.Bendpoints.Select(b => new XElement(A + "bendpoint", new XAttribute("x", b.X), new XAttribute("y", b.Y))));

    private static XElement? WriteStyle(DiagramStyle? s) => s is null ? null : new XElement(A + "style",
        s.LineWidth is null ? null : new XAttribute("lineWidth", s.LineWidth),
        WriteColor("fillColor", s.Fill), WriteColor("lineColor", s.Line),
        s.Font is null ? null : new XElement(A + "font",
            s.Font.Name is null ? null : new XAttribute("name", s.Font.Name),
            s.Font.Size is null ? null : new XAttribute("size", s.Font.Size),
            s.Font.Style is null ? null : new XAttribute("style", s.Font.Style),
            WriteColor("color", s.Font.Color)));

    private static XElement? WriteColor(string tag, Rgba? c) => c is null ? null : new XElement(A + tag,
        new XAttribute("r", c.R), new XAttribute("g", c.G), new XAttribute("b", c.B),
        c.A is null ? null : new XAttribute("a", c.A));
}
