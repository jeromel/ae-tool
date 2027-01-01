using System.Globalization;
using AeTool.Core;

namespace AeTool.Application.Trajectories;

public static partial class FieldScenario
{
    public static (FieldApply? Result, ScenarioRefusal? Refusal) Apply(Repository repo, FieldPack start, FieldPack returned,
        string author, DateOnly interventionOn, string fingerprint, string? token, IReadOnlyCollection<string>? chosen,
        string user, string mark, DateTime now, Func<string, string> newId, ViewFilter? filter)
    {
        if (AlreadyUsed(repo, fingerprint) is { } replay) return (null, replay);
        if (Open(repo, start.ScenarioId, start.StepId) is { Refusal: { } closed }) return (null, closed);
        var comparison = Review(repo, start, returned, author, interventionOn, fingerprint, filter);
        if (token != comparison.Review.Token) return (null, ScenarioRefusal.Conflict("Le scénario a changé depuis la comparaison. Rouvrez le fichier de retour."));
        var keys = (chosen ?? []).ToList();
        if (keys.Count == 0) return (null, ScenarioRefusal.Invalid("Choisissez au moins une ligne à reprendre."));
        if (keys.Distinct().Count() != keys.Count) return (null, ScenarioRefusal.Invalid("Une ligne est choisie plusieurs fois."));
        var selected = comparison.Differences.Where(x => keys.Contains(x.Row.Key)).ToList();
        if (selected.Count != keys.Count || selected.Any(x => x.Row.State is not (OfflineScenario.Applicable or OfflineScenario.Conflict)))
            return (null, ScenarioRefusal.Invalid("Une ligne choisie ne peut pas être reprise."));
        if (Dependencies(start, returned, selected) is { } dependency) return (null, ScenarioRefusal.Invalid(dependency));

        var origin = repo.Scenarios[start.ScenarioId];
        var ids = new Dictionary<string, string>();
        var draft = Projection.CloneFieldReturn(origin, newId, ids);
        draft.Name = origin.Name + " — constat terrain";
        draft.Status = ScenarioStatus.Draft;
        draft.Participants = new ScenarioParticipants(Creator: user);
        draft.CreatedBy = user; draft.CreatedAt = now; draft.UpdatedBy = user; draft.UpdatedAt = now;
        draft.FieldReturn = new FieldReturnProvenance
        {
            DraftScenarioId = draft.Id, OriginScenarioId = origin.Id, OriginStepId = start.StepId, ExportMark = mark, ReturnFingerprint = fingerprint,
            Author = author, InterventionOn = interventionOn, ReturnedAt = now,
        };
        string Map(string id) => ids.GetValueOrDefault(id, id);
        TrajectoryStep? constat = null;
        TrajectoryStep Step()
        {
            if (constat is not null) return constat;
            constat = new TrajectoryStep
            {
                Id = newId("etp"), Name = "Constat terrain", Order = draft.Steps.Max(x => x.Order) + 1,
                Date = interventionOn, Description = $"Auteur déclaré, non vérifié : {author}",
            };
            draft.Steps.Add(constat);
            return constat;
        }
        void Change(TrajectoryChange change)
        {
            change.Id = newId("chg");
            change.Note = $"Dossier de terrain {mark}";
            Step().Changes.Add(change);
        }

        foreach (var row in selected.Where(x => x.Kind is Kind.StepDate or Kind.StepDescription or Kind.Note))
        {
            if (row.Kind == Kind.Note)
            {
                var change = draft.Steps.SelectMany(x => x.Changes).FirstOrDefault(x => x.Id == Map(row.EntityId));
                if (change is null) return (null, ScenarioRefusal.Invalid("Le changement annoté n'existe plus dans la copie."));
                change.Note = row.Value;
                continue;
            }
            var step = draft.Steps.FirstOrDefault(x => x.Id == Map(row.EntityId));
            if (step is null) return (null, ScenarioRefusal.Invalid("L'étape modifiée n'existe plus dans la copie."));
            if (row.Kind == Kind.StepDate)
                step.Date = row.Value is null ? null : DateOnly.ParseExact(row.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            else step.Description = row.Value;
        }

        foreach (var row in selected.Where(x => x.Kind == Kind.ObjectAdded))
        {
            var item = returned.Objects.Single(x => x.Id == row.EntityId);
            var input = new EnvisionedInput(Line(item.Name), item.TypeKey, Clean(item.Documentation), item.Properties.Select(p => new PropertyValue { Key = p.Key, Value = Clean(p.Value) }).ToList());
            var (created, error) = TrajectoryChangePolicy.NewEnvisioned(repo.Metamodel, input, user, newId);
            if (created is null) return (null, ScenarioRefusal.Invalid(error!));
            draft.Envisioned[created.Id] = created;
            ids[item.Id] = created.Id;
            Change(new TrajectoryChange { Op = ChangeOps.Add, ElementId = created.Id });
        }

        foreach (var group in selected.Where(x => x.Kind is Kind.ObjectName or Kind.ObjectDocumentation or Kind.ObjectProperty).GroupBy(x => x.EntityId))
        {
            var before = start.Objects.Single(x => x.Id == group.Key);
            var change = new TrajectoryChange { Op = ChangeOps.Modify, ElementId = Map(group.Key), Target = "objet" };
            foreach (var row in group)
            {
                if (row.Kind == Kind.ObjectName) { change.NewName = row.Value; change.BeforeName = before.Name; }
                else if (row.Kind == Kind.ObjectDocumentation) { change.DocumentationSet = true; change.Documentation = row.Value; change.BeforeDocumentation = before.Documentation; }
                else
                {
                    if (row.Key is not { } key) return (null, ScenarioRefusal.Invalid("La propriété modifiée n'a pas de clé."));
                    change.Set ??= new(); change.Before ??= new();
                    change.Set.Add(new PropertyValue { Key = key, Value = row.Value });
                    change.Before.Add(new PropertyValue { Key = key, Value = before.Properties.FirstOrDefault(p => p.Key == key)?.Value ?? "" });
                }
            }
            Change(change);
        }
        foreach (var row in selected.Where(x => x.Kind == Kind.ObjectRemoved))
            Change(new TrajectoryChange { Op = ChangeOps.Remove, ElementId = Map(row.EntityId), Target = "objet" });

        foreach (var group in selected.Where(x => x.Kind is Kind.RelationName or Kind.RelationDocumentation or Kind.RelationProperty).GroupBy(x => x.EntityId))
        {
            var before = start.Relations.Single(x => x.Id == group.Key);
            var change = new TrajectoryChange { Op = ChangeOps.Modify, ElementId = Map(group.Key), Target = "relation" };
            foreach (var row in group)
            {
                if (row.Kind == Kind.RelationName) { change.NewName = row.Value; change.BeforeName = before.Name; }
                else if (row.Kind == Kind.RelationDocumentation) { change.DocumentationSet = true; change.Documentation = row.Value; change.BeforeDocumentation = before.Documentation; }
                else
                {
                    if (row.Key is not { } key) return (null, ScenarioRefusal.Invalid("La propriété modifiée n'a pas de clé."));
                    change.Set ??= new(); change.Before ??= new();
                    change.Set.Add(new PropertyValue { Key = key, Value = row.Value });
                    change.Before.Add(new PropertyValue { Key = key, Value = before.Properties.FirstOrDefault(p => p.Key == key)?.Value ?? "" });
                }
            }
            Change(change);
        }
        foreach (var row in selected.Where(x => x.Kind == Kind.RelationRemoved))
            Change(new TrajectoryChange { Op = ChangeOps.Remove, ElementId = Map(row.EntityId), Target = "relation" });

        foreach (var row in selected.Where(x => x.Kind == Kind.RelationAdded))
        {
            var item = returned.Relations.Single(x => x.Id == row.EntityId);
            var relation = new PlannedRelation
            {
                TypeKey = item.TypeKey, SourceId = Map(item.SourceId), TargetId = Map(item.TargetId), Name = Clean(item.Name),
                Properties = item.Properties.Select(p => new PropertyValue { Key = p.Key, Value = Clean(p.Value) }).ToList(),
            };
            var policy = new TrajectoryChangePolicy(repo.Metamodel, repo.Objects, repo.Relationships, new[] { draft }.Concat(Projection.ScenariosOf(repo, origin)));
            var (plan, error) = policy.Prepare(new ChangeInput(ChangeOps.Add, "relation", null, null, relation, null, null, null, null), user, newId);
            if (plan is null) return (null, ScenarioRefusal.Invalid(error!));
            Step().Changes.Add(plan.Change);
            ids[item.Id] = plan.Change.Id;
        }

        if (selected.Any(x => x.Kind is Kind.ViewName or Kind.ViewDocumentation or Kind.NodeAdded or Kind.NodePosition or Kind.NodeLabel or Kind.NodeRemoved
            or Kind.ConnectionAdded or Kind.ConnectionLabel or Kind.ConnectionBendpoints or Kind.ConnectionRemoved))
        {
            var projected = Projection.Build(repo, origin.Id, start.StepId).Repo;
            foreach (var group in selected.Where(x => x.OwnerId.Length > 0 && x.Kind is not Kind.Note).GroupBy(x => x.OwnerId))
            {
                var viewId = group.Key;
                var old = start.Views.Single(x => x.Id == viewId);
                var returnedView = returned.Views.Single(x => x.Id == viewId);
                if (!projected.Diagrams.TryGetValue(viewId, out var currentView)) return (null, ScenarioRefusal.Invalid("La vue modifiée n'existe plus."));
                var view = new PlannedView();
                var nodes = new Dictionary<string, DiagramNode>();
                var links = new Dictionary<string, DiagramConnection>();
                foreach (var row in group)
                {
                    if (row.Kind == Kind.ViewName) view.Name = row.Value;
                    else if (row.Kind == Kind.ViewDocumentation) { view.DocumentationSet = true; view.Documentation = row.Value; }
                    else if (row.Kind == Kind.NodeRemoved) view.RemovedNodeIds.Add(row.EntityId);
                    else if (row.Kind == Kind.ConnectionRemoved) view.RemovedConnectionIds.Add(row.EntityId);
                    else if (row.Kind == Kind.NodeAdded)
                    {
                        var item = returnedView.Nodes.Single(x => x.Id == row.EntityId);
                        var id = newId("node");
                        ids[item.Id] = id;
                        nodes[id] = new DiagramNode { Id = id, Kind = "Element", ElementId = Map(item.ElementId!), Label = Clean(item.Label), X = item.X, Y = item.Y, W = item.W, H = item.H };
                    }
                    else if (row.Kind == Kind.ConnectionAdded)
                    {
                        var item = returnedView.Connections.Single(x => x.Id == row.EntityId);
                        var id = newId("link");
                        ids[item.Id] = id;
                        links[id] = new DiagramConnection
                        {
                            Id = id, RelationshipId = item.RelationshipId is null ? null : Map(item.RelationshipId),
                            SourceNodeId = Map(item.SourceNodeId), TargetNodeId = Map(item.TargetNodeId), Label = Clean(item.Label),
                            Bendpoints = item.Bendpoints.Select(p => new Point { X = p.X, Y = p.Y }).ToList(),
                        };
                    }
                    else if (row.Kind is Kind.NodePosition or Kind.NodeLabel)
                    {
                        var current = currentView.AllNodes().FirstOrDefault(x => x.Id == row.EntityId);
                        if (current is null) return (null, ScenarioRefusal.Invalid("La forme modifiée n'existe plus."));
                        if (!nodes.TryGetValue(current.Id, out var node)) nodes[current.Id] = node = Copy(current);
                        var item = returnedView.Nodes.Single(x => x.Id == row.EntityId);
                        if (row.Kind == Kind.NodeLabel) node.Label = Clean(item.Label);
                        else
                        {
                            node.X = item.X; node.Y = item.Y; node.W = item.W; node.H = item.H;
                            view.Layout[current.Id] = new Box(item.X, item.Y, item.W, item.H);
                        }
                    }
                    else if (row.Kind is Kind.ConnectionLabel or Kind.ConnectionBendpoints)
                    {
                        var current = currentView.Connections.FirstOrDefault(x => x.Id == row.EntityId);
                        if (current is null) return (null, ScenarioRefusal.Invalid("Le trait modifié n'existe plus."));
                        if (!links.TryGetValue(current.Id, out var link)) links[current.Id] = link = Copy(current);
                        var item = returnedView.Connections.Single(x => x.Id == row.EntityId);
                        if (row.Kind == Kind.ConnectionLabel) link.Label = Clean(item.Label);
                        else link.Bendpoints = item.Bendpoints.Select(p => new Point { X = p.X, Y = p.Y }).ToList();
                    }
                }
                view.Nodes = nodes.Values.ToList(); view.Connections = links.Values.ToList();
                Change(new TrajectoryChange { Op = ChangeOps.Modify, Target = "vue", ElementId = viewId, View = view });
            }
        }

        if (AlreadyUsed(repo, fingerprint) is { } used) return (null, used);
        repo.Scenarios[draft.Id] = draft;
        if (constat is not null)
        {
            try
            {
                var check = Projection.Build(repo, draft.Id, constat.Id);
                if (check.Issues.FirstOrDefault(x => x.Severity == "erreur" && x.StepId == constat.Id) is { } issue)
                {
                    repo.Scenarios.Remove(draft.Id);
                    return (null, ScenarioRefusal.Invalid(issue.Message));
                }
            }
            catch { repo.Scenarios.Remove(draft.Id); throw; }
        }
        repo.FieldReturnReceipts[fingerprint] = draft.FieldReturn.Copy();
        repo.Log(user, "Retour de dossier de terrain repris", "scenario", draft.Id,
            selected.Select(x => new FieldChange($"{x.Row.Owner} · {x.Row.Label}", x.Row.Current, x.Row.Returned)).ToList(),
            $"« {origin.Name} » · {selected.Count} ligne(s) · extrait {mark} · auteur déclaré, non vérifié : {author} · intervention {interventionOn:dd/MM/yyyy}");
        return (new FieldApply(selected.Count, draft.Id, constat?.Id ?? Map(start.StepId)), null);
    }

    private static string? Dependencies(FieldPack start, FieldPack returned, List<Difference> selected)
    {
        bool Chosen(Kind kind, string id) => selected.Any(x => x.Kind == kind && x.EntityId == id);
        foreach (var relation in returned.Relations.Where(x => x.Added && Chosen(Kind.RelationAdded, x.Id)))
            foreach (var end in new[] { relation.SourceId, relation.TargetId })
                if (end.StartsWith("local-", StringComparison.Ordinal))
                {
                    if (returned.Objects.Any(x => x.Id == end && x.Added) && !Chosen(Kind.ObjectAdded, end)) return "Choisissez aussi le nouvel objet utilisé par le nouveau flux.";
                    if (returned.Relations.Any(x => x.Id == end && x.Added) && !Chosen(Kind.RelationAdded, end)) return "Choisissez aussi la relation utilisée comme extrémité.";
                }
        foreach (var view in returned.Views)
            foreach (var node in view.Nodes.Where(x => x.Added && Chosen(Kind.NodeAdded, x.Id)))
                if (node.ElementId?.StartsWith("local-", StringComparison.Ordinal) == true && !Chosen(Kind.ObjectAdded, node.ElementId))
                    return "Choisissez aussi l'objet désigné par la nouvelle forme.";
        foreach (var view in returned.Views)
        {
            foreach (var link in view.Connections.Where(x => x.Added && Chosen(Kind.ConnectionAdded, x.Id)))
            {
                if (link.RelationshipId?.StartsWith("local-", StringComparison.Ordinal) == true && !Chosen(Kind.RelationAdded, link.RelationshipId))
                    return "Choisissez aussi le flux dessiné par le nouveau trait.";
                foreach (var end in new[] { link.SourceNodeId, link.TargetNodeId })
                    if (end.StartsWith("local-", StringComparison.Ordinal) && !Chosen(Kind.NodeAdded, end)) return "Choisissez aussi la forme à une extrémité du nouveau trait.";
            }
            foreach (var node in view.Nodes.Where(x => x.Removed && Chosen(Kind.NodeRemoved, x.Id)))
                foreach (var link in view.Connections.Where(x => !x.Removed && (x.SourceNodeId == node.Id || x.TargetNodeId == node.Id)))
                    if (!Chosen(Kind.ConnectionRemoved, link.Id)) return "Choisissez aussi les traits qui aboutissent à la forme retirée.";
            foreach (var relation in returned.Relations.Where(x => x.Removed && Chosen(Kind.RelationRemoved, x.Id)))
                foreach (var link in view.Connections.Where(x => !x.Removed && x.RelationshipId == relation.Id))
                    if (!Chosen(Kind.ConnectionRemoved, link.Id)) return "Choisissez aussi les traits du flux retiré.";
        }
        foreach (var obj in returned.Objects.Where(x => x.Removed && Chosen(Kind.ObjectRemoved, x.Id)))
            foreach (var relation in returned.Relations.Where(x => !x.Removed && (x.SourceId == obj.Id || x.TargetId == obj.Id)))
                if (!Chosen(Kind.RelationRemoved, relation.Id)) return "Choisissez aussi les relations qui aboutissent à l'objet retiré.";
        return null;
    }

    private static DiagramNode Copy(DiagramNode node) => new()
    {
        Shape = node.Shape, Id = node.Id, Kind = node.Kind, ElementId = node.ElementId, Label = node.Label, ViewRefId = node.ViewRefId,
        X = node.X, Y = node.Y, W = node.W, H = node.H, Style = node.Style, Children = node.Children.Select(Copy).ToList(),
    };

    private static DiagramConnection Copy(DiagramConnection link) => new()
    {
        Id = link.Id, Kind = link.Kind, RelationshipId = link.RelationshipId, SourceNodeId = link.SourceNodeId, TargetNodeId = link.TargetNodeId,
        Style = link.Style, Bendpoints = link.Bendpoints.Select(p => new Point { X = p.X, Y = p.Y }).ToList(), Label = link.Label,
        Head = link.Head, Dashed = link.Dashed, Orthogonal = link.Orthogonal,
    };
}
