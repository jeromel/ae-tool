using System.Text;
using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Objets et relations du référentiel.</summary>
public static class ObjectEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/objects", (Workspace ws, string? type, string? layer, string? q, string? status, int? limit) => ws.Read((repo, _) =>
        {
            var query = repo.ActiveObjects;
            if (!string.IsNullOrEmpty(type)) query = query.Where(o => o.TypeKey == type);
            if (!string.IsNullOrEmpty(layer)) query = query.Where(o => repo.Metamodel.LayerOf(o.TypeKey) == layer);
            if (!string.IsNullOrEmpty(status)) query = query.Where(o => o.ValidationStatus == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var needle = UrbaImporter.Normalize(q);
                query = query.Where(o => UrbaImporter.Normalize(o.Name).Contains(needle)
                                         || o.Properties.Any(p => p.Value is not null && UrbaImporter.Normalize(p.Value).Contains(needle)));
            }
            var all = query.OrderBy(o => o.Name).ToList();
            return new { Total = all.Count, Items = all.Take(limit ?? 300).Select(o => Dto.Brief(repo, o)) };
        }));

        api.MapGet("/objects/{id}", (Workspace ws, string id) => ws.Read((repo, an) =>
        {
            if (!repo.Objects.TryGetValue(id, out var o)) return Results.NotFound();
            // Verbe de la relation lu depuis cette fiche (R4) : sortante ou entrante, accès précisé par son sens ; le concept
            // ArchiMate va en infobulle.
            object Rel(Relationship r, string otherId, bool outgoing) => new
            {
                r.Id, r.TypeKey, TypeLabel = repo.Metamodel.RelType(r.TypeKey)?.Label ?? r.TypeKey, r.Name,
                DestinationPort = repo.Metamodel.DestinationPort(r),
                Verb = RelationVerbs.Verb(repo.Metamodel.RelType(r.TypeKey), r.TypeKey, r.AccessType, outgoing),
                Concept = repo.Metamodel.RelConceptOf(r.TypeKey),
                Other = repo.Objects.TryGetValue(otherId, out var other) ? Dto.Brief(repo, other) : null,
            };
            return Results.Ok(new
            {
                Object = o,
                Brief = Dto.Brief(repo, o),
                // Périmètre « métier » : des relations vers l'infrastructure ne sont pas affichées (indicateur seulement).
                ScopeTrimmed = repo.Scope?.Objects.Contains(o.Id) == true,
                TypeVisual = repo.Metamodel.Type(o.TypeKey)?.Visual,
                // EV-05 R4 (condition de Colbert) : chaque autre nom, avec sa provenance quand il vient d'un dessin.
                Aliases = CreationPlan.Aliases(o).Select(a => new { Name = a, Origin = AliasOrigin(repo, o.Id, a) }).ToList(),
                EffectiveVisual = repo.Metamodel.EffectiveVisual(o),
                Properties = PropertyLabels.MergeOwner(PropertyLabels.MergeSources(o.Properties.Select(p =>
                {
                    var def = repo.Metamodel.Property(p.Key);
                    // Labeled : la fiche ne montre au lecteur que des libellés, jamais une clé (maquette carte objet §6, O1). Une
                    // définition sans libellé prend le libellé connu (N9) ; Technical : réservée à l'administrateur. DisplayValue :
                    // la valeur en français (N10), la valeur stockée restant celle que l'on modifie.
                    var label = !string.IsNullOrWhiteSpace(def?.Label) && def!.Label != p.Key ? def.Label : PropertyLabels.LabelOf(p.Key) ?? p.Key;
                    return new CardProperty(p.Key, label, label != p.Key, PropertyLabels.IsTechnical(p.Key), p.Value, def?.Source,
                        def?.DataType ?? PropertyTypes.Text, def?.AllowedValues ?? new List<string>(), def?.Required ?? false,
                        PropertyLabels.ValueLabel(p.Key, p.Value));
                }).ToList(), x => x.Key, x => x.Value, (x, label) => x with { Label = label, Labeled = true }),
                    o.Owner, x => x.Key, x => x.Value, (x, label) => x with { Label = label, Labeled = true }),
                MissingRequired = Conformity.MissingRequired(repo.Metamodel, o).Select(p => new { p.Key, Label = p.Label ?? p.Key, p.DataType, p.AllowedValues }),
                Outgoing = an.Outgoing(id).Select(r => Rel(r, r.TargetId, true)),
                Incoming = an.Incoming(id).Select(r => Rel(r, r.SourceId, false)),
                Diagrams = repo.ActiveDiagrams.Where(d => d.AllNodes().Any(n => n.ElementId == id)).Select(d => new { d.Id, d.Name }),
                Folders = an.FolderPaths(id),
                Projects = repo.Impacts.Where(i => i.ObjectId == id && repo.Objects.ContainsKey(i.ProjectId))
                    .Select(i => new { i.ProjectId, ProjectName = repo.Objects[i.ProjectId].Name, i.Nature, i.Origin }),
                HasAssessment = repo.Assessments.ContainsKey(id),
                // Régression du 03/12 : une application se note même sans notation importée ; « Noter » suit le rôle, pas
                // l'existence d'une note (maquette carte objet §6, revue de Camille).
                Scorable = Notation.IsScorable(repo, o),
                // EV-23 D2 : le maître et les copies d'une donnée (les mêmes RolesOn que le parcours), l'ancienne saisie en texte
                // et ce qu'elle désigne ; pour une application, les données dont elle est maître.
                DataMaster = DataMasters.IsData(repo, id) ? MasterCard(repo, o) : null,
                MasterOf = DataMasters.IsApplication(repo, id) ? DataMasters.MasterOf(repo, id).Select(x => new { x.Id, x.Name }) : null,
                // Actions de la fiche selon le type (inventaire des liens de Camille, F4, règle de sens de Haussman) : calculées
                // ici, pour qu'aucun bouton ne mène à un écran vide.
                // Concept ArchiMate du type, en infobulle (N6 : « Serveur » à l'écran, « Node » pour qui connaît ArchiMate).
                Concept = repo.Metamodel.ConceptOf(o.TypeKey),
                Lineage = Actions.LineageLabel(repo, id) is not null,
                LineageLabel = Actions.LineageLabel(repo, id),
                ImpactUseful = Actions.ImpactUseful(repo, id),
                Chain = Actions.ChainOf(repo, id),
                OnChains = Actions.OnChains(repo, id),
                // Décision d'urbanisation, retenue sinon calculée : la fiche la montre sous les propriétés de premier plan (§6).
                Decision = repo.Assessments.TryGetValue(id, out var a)
                    ? a.RetainedDecision ?? ScoringEngine.Evaluate(repo.Metamodel.Scoring, a, an.IsRetired(o)).ComputedDecision : null,
            });
        }));

        // Historique avant/après d'un objet : les plus récentes d'abord.
        api.MapGet("/objects/{id}/history", (Workspace ws, string id) => ws.Read((repo, _) =>
            repo.Objects.ContainsKey(id)
                ? Results.Ok(repo.Journal.Where(e => e.TargetId == id).Reverse().Take(200).ToList())
                : Results.NotFound()));

        api.MapPost("/objects", (Workspace ws, ObjectInput input, HttpRequest req) => ws.Write(repo =>
        {
            if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest(new { error = "Le nom est obligatoire." });
            if (repo.Metamodel.Type(input.TypeKey ?? "") is null) return Results.BadRequest(new { error = $"Type inconnu : {input.TypeKey}" });
            if (PropertyProblems(repo.Metamodel, input.Properties, null) is { Count: > 0 } problems) return InvalidValues(problems);
            // Un objet créé dans l'outil a la source « saisie » et aucun concept ArchiMate d'origine.
            // Un objet créé dans l'outil entre en brouillon : il faut le proposer, puis un valideur le valide.
            var o = new ArchObject { Id = StableIds.Object(repo, "saisie", input.TypeKey!, input.Name.Trim()), TypeKey = input.TypeKey!, Name = input.Name.Trim(), Source = "saisie",
                UpdatedAt = DateTime.UtcNow, UpdatedBy = User(req), ValidationStatus = Validation.Draft };
            Dto.Apply(o, input);
            CatalogueModel.AssignCode(repo, o);
            repo.Objects[o.Id] = o;
            repo.Log(User(req), "Objet créé", JournalKinds.Object, o.Id, ChangeSet.Between(repo.Metamodel, null, ChangeSet.Capture(o)), o.Name);
            return Results.Ok(o);
        }));

        api.MapPut("/objects/{id}", (Workspace ws, string id, ObjectInput input, HttpRequest req) => ws.Write(repo =>
        {
            if (!repo.Objects.TryGetValue(id, out var o)) return Results.NotFound();
            if (input.TypeKey is not null && repo.Metamodel.Type(input.TypeKey) is null) return Results.BadRequest(new { error = $"Type inconnu : {input.TypeKey}" });
            // Une donnée a un seul maître : ce qui vient d'Archi ou d'une source externe ne se modifie pas ici.
            if (Mastery.Violations(repo.Metamodel, o, input.Name, input.Documentation, input.Properties) is { Count: > 0 } mastered)
                return Results.BadRequest(new { error = string.Join(" ", mastered), problems = mastered });
            input = input with { Properties = Mastery.Keep(repo.Metamodel, o, input.Properties) };
            if (PropertyProblems(repo.Metamodel, input.Properties, o) is { Count: > 0 } problems) return InvalidValues(problems);
            var before = ChangeSet.Capture(o);
            if (!string.IsNullOrWhiteSpace(input.Name)) o.Name = input.Name.Trim();
            // Un type choisi dans l'outil est fixé : la matrice ne le défait plus (ADR 017, point 8).
            if (input.TypeKey is not null && input.TypeKey != o.TypeKey) { o.TypeKey = input.TypeKey; o.TypeOrigin = TypeOrigins.Manual; }
            Dto.Apply(o, input);
            CatalogueModel.AssignCode(repo, o);
            if (input.ClearVisualOverride == true) o.VisualOverride = null;
            // Un non-valideur qui modifie le fond d'un objet validé le renvoie à la validation.
            var backToProposed = Validation.AfterChange(o, before, ValidationEndpoints.IsValidator(req), User(req), DateTime.UtcNow);
            var changes = ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(o));
            // Rien n'a changé : ni journal, ni nouvelle date de modification.
            if (changes.Count == 0) return Results.Ok(o);
            o.UpdatedAt = DateTime.UtcNow;
            o.UpdatedBy = User(req);
            // Une modification faite à la main vaut relecture (032 §2 point 3).
            o.ReviewedAt = o.UpdatedAt;
            repo.Log(User(req), "Objet modifié", JournalKinds.Object, id, changes, backToProposed ? $"{o.Name} : repassé à l'état proposé" : o.Name);
            return Results.Ok(o);
        }));

        // EV-05 R4 : retirer un autre nom depuis la fiche. Annulable comme une saisie (« Annuler » : POST /plan/annulation).
        api.MapPost("/objects/{id}/autres-noms/retrait", (Workspace ws, string id, AliasInput input, HttpRequest req) =>
        {
            var name = (input.Name ?? "").Trim();
            var result = ws.WriteUndoable(repo =>
            {
                if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) return (Status: 404, Name: name);
                var before = ChangeSet.Capture(o);
                if (!CreationPlan.RemoveAlias(o, name, repo.Metamodel)) return (Status: 409, Name: name);
                o.UpdatedAt = DateTime.UtcNow;
                o.UpdatedBy = User(req);
                repo.Log(User(req), "Autre nom retiré", JournalKinds.Object, id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(o)),
                    $"« {name} » : n'est plus un autre nom de {o.Name}");
                return (Status: 200, Name: name);
            }, r => r.Status == 200, User(req), r => $"Retrait de l'autre nom « {r.Name} »", _ => null);
            return result.Status switch
            {
                404 => Results.NotFound(),
                409 => Results.Conflict(new { problems = new[] { $"« {name} » n'est pas un autre nom de cet objet." } }),
                _ => Results.Ok(new { Message = $"Autre nom retiré : « {name} ». Les prochains dessins ne le reconnaîtront plus." }),
            };
        });

        // Refonte statique, lot 1 (saisie autres-noms.csv) : retenir un autre nom, comme R4. Un objet venu d'Archi l'accepte :
        // l'autre nom est une propriété de l'outil (ae.alias), pas un champ maîtrisé par Archi.
        api.MapPost("/objects/{id}/autres-noms", (Workspace ws, string id, AliasInput input, HttpRequest req) =>
        {
            var name = (input.Name ?? "").Trim();
            var result = ws.WriteUndoable(repo =>
            {
                if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) return (Status: 404, Name: name);
                if (name.Length == 0) return (Status: 400, Name: name);
                var before = ChangeSet.Capture(o);
                if (!CreationPlan.AddAlias(o, name, repo.Metamodel)) return (Status: 204, Name: name);
                o.UpdatedAt = DateTime.UtcNow;
                o.UpdatedBy = User(req);
                repo.Log(User(req), "Autre nom retenu", JournalKinds.Object, id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(o)),
                    $"« {name} » : autre nom de {o.Name}");
                return (Status: 200, Name: name);
            }, r => r.Status == 200, User(req), r => $"Autre nom « {r.Name} »", _ => null);
            return result.Status switch
            {
                404 => Results.NotFound(),
                400 => Results.BadRequest(new { error = "Le nom est obligatoire." }),
                204 => Results.NoContent(),
                _ => Results.Ok(new { Message = $"Autre nom retenu : « {name} »." }),
            };
        });

        // EV-23 (cadrage de Colbert) : désigner l'application maître d'une donnée. L'accès existant prend le rôle « Maître »,
        // sinon il est créé. Un autre maître déjà déclaré : 409 avec la question, sans réponse d'avance (« remplacer » : l'ancien
        // devient Relais ; « ajouter » : deux maîtres, signalés). Journalisé, annulable, M6 sur la donnée.
        api.MapPut("/objects/{id}/maitre", (Workspace ws, string id, MasterInput input, HttpRequest req) =>
        {
            var mode = input.Mode switch { "remplacer" => DataMasters.Mode.Replace, "ajouter" => DataMasters.Mode.Add, _ => DataMasters.Mode.Ask };
            var outcome = ws.WriteUndoable(repo =>
            {
                var o = DataMasters.Designate(repo, id, input.ApplicationId ?? "", mode);
                if (o.Status == DataMasters.Status.Done) LogMaster(repo, id, o, "Maître désigné", req);
                // D5 : le maître saisi en texte, repris sur geste, est retiré : il n'y a qu'une vérité.
                if (input.FromText == true && o.Status is DataMasters.Status.Done or DataMasters.Status.Unchanged
                    && repo.Objects[id].Get(DataMasters.LegacyText) is string text)
                {
                    var data = repo.Objects[id];
                    data.Properties.RemoveAll(p => p.Key == DataMasters.LegacyText);
                    repo.Log(User(req), "Objet modifié", JournalKinds.Object, id,
                        new[] { new FieldChange(PropertyLabels.LabelOf(DataMasters.LegacyText) ?? DataMasters.LegacyText, text, null) },
                        $"{data.Name} : maître saisi en texte « {text} » repris");
                    o.Status = DataMasters.Status.Done;
                }
                return o;
            }, o => o.Status == DataMasters.Status.Done, User(req), o => $"Maître : {DataMasters.Names(o.After)}", _ => null);
            return MasterResult(outcome);
        });

        api.MapDelete("/objects/{id}/maitre/{applicationId}", (Workspace ws, string id, string applicationId, HttpRequest req) =>
        {
            var outcome = ws.WriteUndoable(repo =>
            {
                var o = DataMasters.Remove(repo, id, applicationId);
                if (o.Status == DataMasters.Status.Done) LogMaster(repo, id, o, "Maître retiré", req);
                return o;
            }, o => o.Status == DataMasters.Status.Done, User(req), o => "Retrait d'un maître", _ => null);
            return MasterResult(outcome);
        });

        api.MapDelete("/objects/{id}", (Workspace ws, string id, HttpRequest req) => ws.Write(repo =>
        {
            if (!repo.Objects.TryGetValue(id, out var o)) return Results.NotFound();
            if (o.Archived) return Results.NoContent();
            var before = ChangeSet.Capture(o);
            o.Archived = true; // archivage, jamais de suppression physique
            repo.Log(User(req), "Objet archivé", JournalKinds.Object, id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(o)), o.Name);
            return Results.NoContent();
        }));

        static string? CheckPort(Metamodel meta, string type, string? port)
        {
            if (port is null) return null;
            if (!meta.CanSetFlowPort(type)) return "Le port doit être une propriété technique d’un flux.";
            if (port.Trim().Length == 0) return null;
            return System.Text.RegularExpressions.Regex.IsMatch(port.Trim(), @"^(?:(?:TCP|UDP) )?[0-9]{1,5}$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                && int.Parse(port.Trim().Split(' ')[^1]) is >= 1 and <= 65535
                ? null : "Saisissez un port de 1 à 65535, éventuellement précédé de TCP ou UDP.";
        }
        static void SetPort(Metamodel meta, Relationship r, string? port)
        {
            if (port is null) return;
            r.Properties.RemoveAll(p => p.Key == meta.Settings.FlowPortKey);
            if (port.Trim().Length > 0) r.Properties.Add(new PropertyValue { Key = meta.Settings.FlowPortKey, Value = port.Trim().ToUpperInvariant() });
        }

        api.MapPost("/relationships", (Workspace ws, RelationshipInput input, HttpRequest req) => ws.Write(repo =>
        {
            if (!repo.Objects.TryGetValue(input.SourceId, out var s) || !repo.Objects.TryGetValue(input.TargetId, out var t))
                return Results.BadRequest(new { error = "Source ou cible inconnue." });
            if (repo.Metamodel.CheckRelationship(input.TypeKey, s.TypeKey, t.TypeKey) is string problem) return Results.BadRequest(new { error = problem });
            var r = new Relationship { Id = StableIds.Relation(repo, input.TypeKey, s.Id, t.Id, input.Name), TypeKey = input.TypeKey, SourceId = s.Id, TargetId = t.Id, Name = input.Name };
            if (CheckPort(repo.Metamodel, r.TypeKey, input.DestinationPort) is string issue) return Results.BadRequest(new { error = issue });
            SetPort(repo.Metamodel, r, input.DestinationPort);
            repo.Relationships[r.Id] = r;
            repo.Log(User(req), "Relation créée", JournalKinds.Relationship, r.Id, ChangeSet.Between(repo.Metamodel, null, ChangeSet.Capture(repo, r)), $"{s.Name} -[{r.TypeKey}]-> {t.Name}");
            OnRelationChange(repo, r, Validation.RelationAdded, null, RelationPhrase(repo, r), req);
            return Results.Ok(r);
        }));

        api.MapPut("/relationships/{id}", (Workspace ws, string id, RelationshipUpdate input, HttpRequest req) => ws.Write(repo =>
        {
            if (!repo.Relationships.TryGetValue(id, out var r)) return Results.NotFound();
            if (input.TypeKey is not null)
            {
                if (repo.Objects.TryGetValue(r.SourceId, out var s) && repo.Objects.TryGetValue(r.TargetId, out var t))
                {
                    if (repo.Metamodel.CheckRelationship(input.TypeKey, s.TypeKey, t.TypeKey) is string problem) return Results.BadRequest(new { error = problem });
                }
                else if (repo.Metamodel.RelType(input.TypeKey) is null) return Results.BadRequest(new { error = $"Type de relation inconnu : {input.TypeKey}" });
            }
            if (PropertyProblems(repo.Metamodel, input.Properties, null) is { Count: > 0 } problems) return InvalidValues(problems);
            var portValue = input.DestinationPort ?? input.Properties?.FirstOrDefault(p => p.Key == repo.Metamodel.Settings.FlowPortKey)?.Value;
            if (CheckPort(repo.Metamodel, input.TypeKey ?? r.TypeKey, portValue) is string issue) return Results.BadRequest(new { error = issue });
            var before = ChangeSet.Capture(repo, r);
            var phraseBefore = RelationPhrase(repo, r);
            if (input.Name is not null) r.Name = string.IsNullOrWhiteSpace(input.Name) ? null : input.Name.Trim();
            if (input.TypeKey is not null && input.TypeKey != r.TypeKey) { r.TypeKey = input.TypeKey; r.TypeOrigin = TypeOrigins.Manual; }
            if (input.Properties is not null) r.Properties = input.Properties;
            SetPort(repo.Metamodel, r, portValue);
            var changes = ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(repo, r));
            if (changes.Count > 0)
            {
                repo.Log(User(req), "Relation modifiée", JournalKinds.Relationship, id, changes);
                OnRelationChange(repo, r, Validation.RelationChanged, phraseBefore, RelationPhrase(repo, r), req);
            }
            return Results.Ok(r);
        }));

        api.MapDelete("/relationships/{id}", (Workspace ws, string id, HttpRequest req) => ws.Write(repo =>
        {
            if (!repo.Relationships.TryGetValue(id, out var r)) return Results.NotFound();
            if (r.Archived) return Results.NoContent();
            var before = ChangeSet.Capture(repo, r);
            r.Archived = true;
            repo.Log(User(req), "Relation archivée", JournalKinds.Relationship, id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(repo, r)));
            OnRelationChange(repo, r, Validation.RelationRemoved, RelationPhrase(repo, r), null, req);
            return Results.NoContent();
        }));
    }

    /// <summary>« DICT Express se compose de ATLAS SIG » : source, verbe du type, cible.</summary>
    private static string RelationPhrase(Repository repo, Relationship r)
    {
        string Name(string id) => repo.Objects.TryGetValue(id, out var o) ? o.Name
            : repo.Relationships.TryGetValue(id, out var x) ? x.Name ?? repo.Metamodel.RelType(x.TypeKey)?.Label ?? x.TypeKey : id;
        var verb = RelationVerbs.Phrase(RelationVerbs.Verb(repo.Metamodel.RelType(r.TypeKey), r.TypeKey, r.AccessType, true));
        return $"{Name(r.SourceId)} {verb} {Name(r.TargetId)}";
    }

    /// <summary>
    /// Validation des relations (décision de Colbert, 29/11) : une entrée de journal sur l'objet source, pour tout auteur,
    /// que « À valider » et « Mes saisies » lisent ; puis la règle du Core (un non-valideur fait repasser la source à
    /// « proposé »).
    /// </summary>
    private static object MasterCard(Repository repo, ArchObject data)
    {
        var roles = new LineageHelpers(repo).RolesOn(data.Id);
        return new
        {
            Masters = DataMasters.Masters(repo, data.Id).Select(m => new { m.AppId, m.AppName }),
            // Les autres applications qui accèdent à la donnée : des copies, avec leur rôle (relais, consommateur, ou accès hors catalogue).
            Copies = roles.Where(r => r.Role != CatalogueModel.RoleMaster).Select(r => new { r.AppId, r.AppName, Role = r.Catalogue ? r.Role : null }),
            Legacy = DataMasters.Recognize(repo, data),
        };
    }

    private static IResult MasterResult(DataMasters.Outcome o) => o.Status switch
    {
        DataMasters.Status.NotData => Results.NotFound(new { error = "Ce n'est pas une donnée du référentiel." }),
        DataMasters.Status.NotApplication => Results.BadRequest(new { error = "Le maître d'une donnée est une application du référentiel." }),
        DataMasters.Status.Invalid => Results.BadRequest(new { error = o.Error }),
        DataMasters.Status.NotMaster => Results.Conflict(new { problems = new[] { "Cette application n'est pas maître de la donnée." } }),
        DataMasters.Status.Question => Results.Conflict(new
        {
            question = "masters",
            error = $"La donnée a déjà pour maître {DataMasters.Names(o.Before)} : remplacer ou ajouter ?",
            message = $"La donnée a déjà pour maître {DataMasters.Names(o.Before)}. Remplacer (l'ancien devient une copie, en relais) ou ajouter un second maître ?",
            masters = o.Before.Select(m => new { m.AppId, m.AppName }),
        }),
        _ => Results.Ok(new { masters = o.After.Select(m => new { m.AppId, m.AppName }), message = $"Maître : {DataMasters.Names(o.After)}." }),
    };

    /// <summary>
    /// Journal d'un changement de maître : la relation créée ou modifiée, et sur la donnée « Maître d'Abonné : CRM Usagers
    /// (avant : aucun) » (D1). M6 : le maître est un fait d'architecture ; changé par un non-valideur, la donnée validée
    /// repasse à « Proposé ».
    /// </summary>
    private static void LogMaster(Repository repo, string dataId, DataMasters.Outcome o, string action, HttpRequest req)
    {
        var data = repo.Objects[dataId];
        if (o.Created is { } created)
            repo.Log(User(req), "Relation créée", JournalKinds.Relationship, created.Id, ChangeSet.Between(repo.Metamodel, null, ChangeSet.Capture(repo, created)),
                $"{repo.Objects[created.SourceId].Name} -[{created.TypeKey}]-> {data.Name}");
        foreach (var (r, before) in o.Changed)
            repo.Log(User(req), "Relation modifiée", JournalKinds.Relationship, r.Id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(repo, r)));
        var now = DateTime.UtcNow;
        var proposed = Validation.AfterRelationChange(data, ValidationEndpoints.IsValidator(req), User(req), now);
        if (proposed) { data.UpdatedAt = now; data.UpdatedBy = User(req); }
        repo.Log(User(req), action, JournalKinds.Object, dataId, new[] { new FieldChange("Maître", DataMasters.Names(o.Before), DataMasters.Names(o.After)) },
            $"Maître de {data.Name} : {DataMasters.Names(o.After)} (avant : {DataMasters.Names(o.Before)})" + (proposed ? $" ; {data.Name} : repassé à « {Validation.Proposed} »" : ""));
    }

    private static void OnRelationChange(Repository repo, Relationship r, string action, string? before, string? after, HttpRequest req)
    {
        if (Validation.SourceObject(repo, r) is not { } source) return;
        var now = DateTime.UtcNow;
        var proposed = Validation.AfterRelationChange(source, ValidationEndpoints.IsValidator(req), User(req), now);
        repo.Log(User(req), action, JournalKinds.Object, source.Id, new[] { new FieldChange(Validation.RelationField, before, after) },
            proposed ? $"{source.Name} : repassé à « {Validation.Proposed} »" : null);
        if (proposed) { source.UpdatedAt = now; source.UpdatedBy = User(req); }
    }

    /// <summary>
    /// Valeurs de propriétés non conformes à leur définition (liste, nombre, date, booléen). Seules les valeurs modifiées
    /// sont contrôlées : un ancien écart n'empêche pas d'enregistrer autre chose.
    /// </summary>
    private static List<string> PropertyProblems(Metamodel m, List<PropertyValue>? values, ArchObject? current) =>
        (values ?? new List<PropertyValue>())
            .Where(v => current is null || current.Get(v.Key) != v.Value)
            .Select(v => ShippedProperties.Reserved.Contains(v.Key) && !string.IsNullOrEmpty(v.Value)
                ? $"« {v.Key} » est calculée par l'outil, elle ne se saisit pas."
                : m.Property(v.Key) is { } def ? Conformity.ValueProblem(def, v.Value)?.Message : null)
            .OfType<string>().ToList();

    private static IResult InvalidValues(List<string> problems) =>
        Results.BadRequest(new { error = "Valeurs de propriétés invalides : " + string.Join(" ", problems), problems });

    /// <summary>« depuis le dessin « facturation-cible.drawio », 03/12 » : la dernière entrée du journal qui l'a ajouté.</summary>
    private static string? AliasOrigin(Repository repo, string objectId, string alias)
    {
        var entry = repo.Journal.LastOrDefault(j => j.TargetId == objectId && j.Action == "Autre nom ajouté depuis un dessin"
            && (j.Detail ?? "").StartsWith($"« {alias} »", StringComparison.Ordinal));
        if (entry?.Detail is not { } d) return null;
        var at = d.IndexOf("depuis le dessin ", StringComparison.Ordinal);
        return at < 0 ? null : $"{d[at..]}, {entry.At:dd/MM}";
    }
}

/// <summary>EV-05 R4 : l'autre nom à retirer.</summary>
/// <param name="Mode">« remplacer », « ajouter », ou rien : la question est rendue s'il y a déjà un maître.</param>
public sealed record MasterInput(string? ApplicationId, string? Mode = null, bool? FromText = null);
public sealed record AliasInput(string? Name);

/// <summary>Propriété telle que la fiche la montre (libellé, valeur affichée, droits d'affichage).</summary>
public sealed record CardProperty(string Key, string Label, bool Labeled, bool Technical, string? Value, string? Source,
    string DataType, List<string> AllowedValues, bool Required, string? DisplayValue);
