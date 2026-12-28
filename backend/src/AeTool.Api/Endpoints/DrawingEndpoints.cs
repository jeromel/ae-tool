using AeTool.Application.Drawings;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public sealed record DrawingNameInput(string? Name);
/// <summary>Un objet à déposer : à un endroit, dans un cadre, et avec ou sans les relations déjà connues (avec, par défaut).</summary>
public sealed record DrawingObjectInput(string? ObjectId, int? X = null, int? Y = null, string? ParentId = null, bool Relations = true);
public sealed record DrawingParentInput(string? ParentId);
public sealed record DrawingRelationInput(string? RelationshipId, string? SourceNodeId, string? TargetNodeId);

/// <summary>
/// Dessiner dans l'outil : contributeur (table des habilitations). Chaque geste est une écriture courte, qui rend la vue à jour.
/// 400 : une règle ; 409 : la vue a un autre maître, ou la forme visée a disparu.
/// </summary>
public static class DrawingEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/diagrams", (Workspace ws, HttpRequest req, DrawingNameInput input) =>
            Edit(ws, repo => EditDrawing.Create(repo, input.Name, User(req))));
        api.MapPut("/diagrams/{id}/nom", (Workspace ws, HttpRequest req, string id, DrawingNameInput input) =>
            Edit(ws, repo => EditDrawing.Rename(repo, id, input.Name, User(req))));
        api.MapDelete("/diagrams/{id}", (Workspace ws, HttpRequest req, string id) =>
            Edit(ws, repo => EditDrawing.Archive(repo, id, User(req))));
        api.MapPost("/diagrams/{id}/formes", (Workspace ws, HttpRequest req, string id, DrawingObjectInput input) =>
            Edit(ws, repo => EditDrawing.AddObject(repo, id, input.ObjectId, input.X, input.Y, input.ParentId, input.Relations, User(req))));
        api.MapDelete("/diagrams/{id}/formes/{nodeId}", (Workspace ws, HttpRequest req, string id, string nodeId) =>
            Edit(ws, repo => EditDrawing.RemoveNode(repo, id, nodeId, User(req))));
        api.MapPut("/diagrams/{id}/formes/{nodeId}/cadre", (Workspace ws, HttpRequest req, string id, string nodeId, DrawingParentInput input) =>
            Edit(ws, repo => EditDrawing.Nest(repo, id, nodeId, input.ParentId, User(req))));
        api.MapPost("/diagrams/{id}/liens", (Workspace ws, HttpRequest req, string id, DrawingRelationInput input) =>
            Edit(ws, repo => EditDrawing.ShowRelation(repo, id, input.RelationshipId, input.SourceNodeId, input.TargetNodeId, User(req))));
        api.MapDelete("/diagrams/{id}/liens/{connectionId}", (Workspace ws, HttpRequest req, string id, string connectionId) =>
            Edit(ws, repo => EditDrawing.HideRelation(repo, id, connectionId, User(req))));
    }

    private static IResult Edit(Workspace ws, Func<Repository, Diagram?> change)
    {
        ScopeClosedException.ThrowIfBusiness();
        try { return ws.Write(repo => change(repo) is { } d ? Results.Ok(Dto.Diagram(repo, d, true)) : Results.NotFound()); }
        catch (DrawingRefusedException e) { return e.Conflict ? Results.Conflict(new { error = e.Message }) : Results.BadRequest(new { error = e.Message }); }
    }
}
