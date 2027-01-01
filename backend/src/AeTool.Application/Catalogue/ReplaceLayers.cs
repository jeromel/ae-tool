using AeTool.Core;

namespace AeTool.Application.Catalogue;

public static class ReplaceLayers
{
    public static LayerRules.Result Execute(Repository repo, IReadOnlyList<Layer> input, string user)
    {
        var result = LayerRules.Prepare(repo.Metamodel, input);
        if (result is LayerRules.Accepted accepted)
        {
            repo.Metamodel.Layers = accepted.Layers;
            repo.Log(user, "Métamodèle : couches modifiées");
        }
        return result;
    }
}
