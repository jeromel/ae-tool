using AeTool.Core;

namespace AeTool.Api;

internal sealed class OpinionBook(Repository repo) : IOpinionBook
{
    internal Dictionary<string, ArchitectureOpinion> Items { get; } = new(repo.Opinions);
    public IEnumerable<ArchitectureOpinion> Entries => Items.Values;
    public void Save(ArchitectureOpinion opinion) => Items[opinion.Id] = opinion;
    public Dictionary<string,string> Capture(string projectId, string? scenarioId) =>
        OpinionBasis.Capture(repo, projectId, scenarioId);
}
