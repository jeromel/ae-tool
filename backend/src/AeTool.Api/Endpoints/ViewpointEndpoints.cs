using System.Security.Claims;
using AeTool.Core;

namespace AeTool.Api.Endpoints;

/// <summary>
/// Points de vue et aperçu (029 §3 et §6, lot 3, sans écran de composition) : un petit formulaire choisit un point de vue
/// parmi les cinq de base et un périmètre, « tout » ou « ce dont O est responsable ». Aucune vue n'est enregistrée.
/// </summary>
public static class ViewpointEndpoints
{
    public sealed record PreviewInput(string? PointDeVue, string? Organisation, string? Projet = null);

    public static object Describe(Viewpoint vp) => new { vp.Key, vp.Label, vp.For, vp.Questions, vp.Restricted, vp.Pages };

    private static object Describe(ViewSpec view, string? orgName) => new
    {
        pointDeVue = view.Viewpoint is { } vp ? Describe(vp) : null,
        organisation = view.OrgId is null ? null : new { id = view.OrgId, name = orgName },
        projet = view.ProjectId is null ? null : new { id = view.ProjectId, name = orgName },
    };

    private static string? OrgName(Workspace ws, string? id) =>
        id is null ? null : ws.ReadCurrent((repo, _) => repo.Objects.TryGetValue(id, out var o) ? o.Name : "(organisation supprimée)");

    /// <summary>La vue demandée : un point de vue, et un périmètre au plus (une organisation, ou un projet : 031).</summary>
    private static ViewSpec? Spec(PreviewInput input, Workspace ws) => SpecError(input, ws) is null
        ? new ViewSpec(Viewpoints.Find(input.PointDeVue)!, Clean(input.Organisation), Clean(input.Projet)) : null;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? SpecError(PreviewInput input, Workspace ws)
    {
        if (Viewpoints.Find(input.PointDeVue) is null) return "Point de vue inconnu.";
        var (org, project) = (Clean(input.Organisation), Clean(input.Projet));
        if (org is not null && project is not null) return "Un périmètre à la fois : une organisation, ou un projet.";
        if (org is not null && !ws.ReadCurrent((repo, _) => repo.Objects.TryGetValue(org, out var o) && !o.Archived && Responsibility.IsOrganisation(repo, o)))
            return "Organisation inconnue.";
        if (project is not null && !ws.ReadCurrent((repo, _) => repo.Objects.TryGetValue(project, out var o) && !o.Archived && repo.Metamodel.IsA(o.TypeKey, Roles.Project)))
            return "Projet inconnu.";
        return null;
    }

    public static void Map(RouteGroupBuilder api)
    {
        // Le formulaire : les cinq points de vue et les organisations. Sous /api/apercu, il reste ouvert pendant l'aperçu.
        api.MapGet("/apercu/choix", (Workspace ws) => Results.Ok(new
        {
            pointsDeVue = Viewpoints.Base.Select(Describe),
            organisations = ws.ReadCurrent((repo, _) => Responsibility.Organisations(repo).Select(o => new { o.Id, o.Name }).ToList()),
        }));

        api.MapGet("/apercu", (Preview preview, Workspace ws, ClaimsPrincipal user) =>
            preview.Get(user.FindFirstValue(ClaimTypes.NameIdentifier)) is { } view ? Results.Ok(Describe(view, OrgName(ws, view.ProjectId ?? view.OrgId))) : Results.NoContent());

        api.MapPost("/apercu", (PreviewInput input, Preview preview, Workspace ws, ClaimsPrincipal user) =>
        {
            if (Spec(input, ws) is not { } view) return Results.BadRequest(new { error = SpecError(input, ws) });
            preview.Set(user.FindFirstValue(ClaimTypes.NameIdentifier)!, view);
            return Results.Ok(Describe(view, OrgName(ws, view.ProjectId ?? view.OrgId)));
        });

        // Sortie B : la vue en dossier zippé, en téléchargement. Pas de chemin d'écriture : rien ne s'écrit sur la machine.
        api.MapPost("/apercu/export", async (PreviewInput input, ViewExport export, Workspace ws, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (Spec(input, ws) is not { } view) return Results.BadRequest(new { error = SpecError(input, ws) });
            try
            {
                var r = await export.BuildAsync(view, user, ct);
                return Results.File(r.Zip, "application/zip", r.FileName);
            }
            catch (ExportRefused e) { return Results.Json(new { error = e.Message }, statusCode: StatusCodes.Status422UnprocessableEntity); }
        });

        api.MapDelete("/apercu", (Preview preview, ClaimsPrincipal user) =>
        {
            preview.Clear(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return Results.NoContent();
        });

        // Constat « responsable métier sans organisation » (029 §6, point 4) : un texte qui ne désigne aucune organisation,
        // ou plusieurs, ne retient rien dans un périmètre « responsable ». L'écran propose d'en faire un autre nom.
        api.MapGet("/quality/responsables", (Workspace ws) => ws.Read((repo, _) => new
        {
            items = Responsibility.Unresolved(repo),
            organisations = Responsibility.Organisations(repo).Select(o => new { o.Id, o.Name }).ToList(),
        }));

        // La vue de la requête et son bandeau : ce que le périmètre comprend, liste par liste, avec le critère de chaque objet.
        api.MapGet("/vue", (Workspace ws) =>
        {
            if (ScopeContext.View is not { Viewpoint: { } vp } view) return Results.NoContent();
            var p = ws.ViewPerimeter();
            // Un compte ou une colonne dont le type sort du périmètre dit « hors de cette vue », jamais 0 (Haussman, 10/12).
            var outside = p is null ? [] : ws.Read((repo, _) => new[] { AeTool.Core.Roles.Capability, AeTool.Core.Roles.Project, AeTool.Core.Roles.Process, AeTool.Core.Roles.Application, AeTool.Core.Roles.Data }
                .Where(role => !repo.Objects.Values.Any(o => !o.Archived && repo.Metamodel.IsA(o.TypeKey, role))).ToArray());
            return Results.Ok(new
            {
                pointDeVue = Describe(vp),
                horsVue = outside,
                perimetre = p is null ? null : new
                {
                    organisation = new { id = p.OrgId, name = p.OrgName },
                    p.Organisations, p.Processes, p.Steps, p.Applications, p.Data, p.NoProcessHasOwner,
                    disparue = p.OrgName.Length == 0,
                },
            });
        });
    }
}
