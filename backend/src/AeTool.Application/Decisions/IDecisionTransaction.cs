using AeTool.Core;

namespace AeTool.Application.Decisions;

/// <summary>La commande et le contrôle de version s'exécutent dans la même transaction.</summary>
public interface IDecisionTransaction
{
    ActDecision.Result? Commit(Func<IDecisionBook, TimeProvider, ActDecision.Result?> apply);
}
