using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>
/// Plan de création (lot 3, EV-14) : simuler, puis appliquer en une écriture, l'ajout ou la modification d'une étape et la
/// création d'un processus. La simulation n'écrit rien ; l'application refuse tant qu'une ligne est « à choisir ».
/// Complétion et simulations lisent l'existant (<c>ReadCurrent</c>) : l'application écrit sur l'existant, même quand l'interface
/// regarde un état projeté. SEC-01 point 9 : tout <c>/api/plan</c> est fermé au périmètre « métier », qui n'est que celui d'un
/// lecteur (<c>ScopeContext.IsClosed</c>).
/// </summary>
public static class PlanEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/plan/completion", (Workspace ws, string champ, string? q) =>
            ws.ReadCurrent((repo, _) => Results.Ok(new CreationPlan(repo).Suggest(champ, q).Select(c => new
            {
                c.Id, c.Name, c.TypeKey, TypeLabel = repo.Metamodel.Type(c.TypeKey)?.Label ?? c.TypeKey,
            }))));

        api.MapPost("/plan/simulation", (Workspace ws, PlanInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(Plan(repo, req).Simulate(input))));

        // E2 : chaque application est annulable par son auteur, tant que personne n'a écrit depuis.
        api.MapPost("/plan/application", (Workspace ws, PlanInput input, HttpRequest req) =>
        {
            var result = ws.WriteUndoable(repo => Plan(repo, req).Apply(input), r => r.Applied, User(req), r => Label(input, r), r => r.ProcessId);
            return result.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        });

        // Tranche 1b : « Nouveau processus » par collage d'une liste (« # Phase » ouvre une phase, chaque ligne est une étape).
        api.MapPost("/plan/collage/simulation", (Workspace ws, PasteInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(Paste(Plan(repo, req), input, apply: false))));

        api.MapPost("/plan/collage/application", (Workspace ws, PasteInput input, HttpRequest req) => Refusable(() =>
        {
            var result = ws.WriteUndoable(repo => Paste(Plan(repo, req), input, apply: true), r => r.Plan.Applied, User(req),
                r => $"processus « {input.NewProcessName?.Trim()} » créé avec {r.StepCount} étape{(r.StepCount > 1 ? "s" : "")}", r => r.Plan.ProcessId);
            return result.Plan.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        }));

        // E5 (M1) : coller plusieurs étapes dans un processus existant, à l'endroit d'un « + » ; un seul « Défaire » les retire.
        api.MapPost("/plan/insertion/simulation", (Workspace ws, InsertListInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(Insert(Plan(repo, req), input, apply: false))));

        api.MapPost("/plan/insertion/application", (Workspace ws, InsertListInput input, HttpRequest req) => Refusable(() =>
        {
            var result = ws.WriteUndoable(repo => Insert(Plan(repo, req), input, apply: true), r => r.Plan.Applied, User(req),
                r => $"{r.StepCount} étape{(r.StepCount > 1 ? "s" : "")} collée{(r.StepCount > 1 ? "s" : "")}", _ => input.ProcessId);
            return result.Plan.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        }));

        // E3 (M4) : retirer une étape ; la simulation dit ce qui en dépend, l'application refuse tant que la rupture n'a pas sa réponse.
        api.MapPost("/plan/retrait/simulation", (Workspace ws, RemovalInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(Plan(repo, req).Remove(input, apply: false))));

        api.MapPost("/plan/retrait/application", (Workspace ws, RemovalInput input, HttpRequest req) =>
        {
            var result = ws.WriteUndoable(repo => Plan(repo, req).Remove(input, apply: true), r => r.Applied, User(req),
                r => $"étape « {r.StepName} » retirée", _ => input.ProcessId);
            return result.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        });

        // E4 (M3) : renommer un objet partout ; la simulation dit les étapes et processus touchés, l'ancien nom devient un autre nom.
        api.MapPost("/plan/renommage/simulation", (Workspace ws, RenameInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(Plan(repo, req).RenameEverywhere(input, apply: false))));

        api.MapPost("/plan/renommage/application", (Workspace ws, RenameInput input, HttpRequest req) =>
        {
            var result = ws.WriteUndoable(repo => Plan(repo, req).RenameEverywhere(input, apply: true), r => r.Applied, User(req),
                r => $"« {r.OldName} » renommé en « {r.Name} »", _ => null);
            return result.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        });

        // E2 : ce que « Annuler » annulerait (204 : rien), puis l'annulation (409 : rien à annuler, ou quelqu'un a écrit depuis).
        api.MapGet("/plan/annulation", (Workspace ws, HttpRequest req) =>
            ws.Undoable(User(req)) is { } u ? Results.Ok(new { u.Label, u.At, u.ProcessId, u.StepId, u.ScenarioId }) : Results.NoContent());
        api.MapPost("/plan/annulation", (Workspace ws, HttpRequest req, string? etape, string? scenario) =>
            ws.Undo(User(req), ValidationEndpoints.IsValidator(req), etape, scenario) is { } label ? Results.Ok(new { Label = label })
                : Results.Conflict(new { problems = new[] { "Rien à annuler : la dernière modification a déjà été annulée, ou le référentiel a changé depuis." } }));
    }

    /// <summary>
    /// Revue E5 de Colbert : une étape refusée au milieu d'un collage (après la simulation, qui ne joue que la première) annule
    /// toute l'écriture ; l'utilisateur lit laquelle et pourquoi (422), pas une erreur générique.
    /// </summary>
    public static IResult Refusable(Func<IResult> write)
    {
        try { return write(); }
        catch (CreationPlan.PasteRefusedException e) { return Results.UnprocessableEntity(new { problems = new[] { e.Message } }); }
    }

    /// <summary>Le plan au nom de l'auteur ; valideur ou non, pour la même règle de validation que la fiche (M6).</summary>
    private static CreationPlan Plan(Repository repo, HttpRequest req) => new(repo, User(req), validator: ValidationEndpoints.IsValidator(req));

    /// <summary>Ce que dit « Annuler : … » : l'étape ajoutée ou modifiée, ou le processus créé.</summary>
    private static string Label(PlanInput input, PlanResult r)
    {
        if (!string.IsNullOrWhiteSpace(input.UndoLabel)) return input.UndoLabel.Trim().Length > 120 ? input.UndoLabel.Trim()[..120] : input.UndoLabel.Trim();
        if (input.Step is { } s)
            return s.StepId is null ? $"étape « {s.Name.Trim()} » ajoutée" : $"étape « {s.Name.Trim()} » modifiée";
        return $"processus « {input.NewProcessName?.Trim()} » créé";
    }

    public sealed class PasteInput
    {
        public string? NewProcessName { get; set; }
        public string? Capability { get; set; }
        public string? Text { get; set; }
        public Dictionary<string, string> Choices { get; set; } = new();
    }

    public sealed class InsertListInput
    {
        public string? ProcessId { get; set; }
        /// <summary>Où insérer : phase, étape d'avant (« debut » en tête), et la réponse à la rupture du passage.</summary>
        public PlanStepInput? At { get; set; }
        public string? Text { get; set; }
        public Dictionary<string, string> Choices { get; set; } = new();
    }

    private static PasteResult Insert(CreationPlan plan, InsertListInput input, bool apply)
    {
        var (result, list) = plan.InsertList(new PlanInput { ProcessId = input.ProcessId, Step = input.At, Choices = input.Choices }, input.Text, apply);
        return Result(plan, result, list, input.ProcessId);
    }

    /// <summary>
    /// Une phase collée : ses étapes et, pour chacune, ses tâches (M10) et la mise en garde d'une étape homonyme ailleurs (M9),
    /// dans le même ordre.
    /// </summary>
    public sealed record PastePhase(string? Name, List<string> Steps, List<List<string>> Tasks, List<List<string>> Homonyms);
    public sealed record PasteResult(PlanResult Plan, List<PastePhase> Phases, int StepCount, int TaskCount = 0);

    private static PasteResult Result(CreationPlan cp, PlanResult plan, CreationPlan.PastedList list, string? processId) =>
        new(plan, list.Phases.Select(p => new PastePhase(p.Phase, p.Steps.Select(s => s.Name).ToList(), p.Steps.Select(s => s.Tasks).ToList(),
            p.Steps.Select(s => cp.Homonyms(s.Name, processId ?? plan.ProcessId)).ToList())).ToList(), list.StepCount, list.TaskCount);

    private static PasteResult Paste(CreationPlan plan, PasteInput input, bool apply)
    {
        var (result, list) = plan.PasteList(new PlanInput { NewProcessName = input.NewProcessName, Capability = input.Capability, Choices = input.Choices }, input.Text, apply);
        return Result(plan, result, list, null);
    }
}
