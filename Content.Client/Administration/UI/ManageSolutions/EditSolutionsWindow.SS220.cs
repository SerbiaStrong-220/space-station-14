// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.Diagnostics.CodeAnalysis;
using Content.Shared.Chemistry.Components.SolutionManager;

namespace Content.Client.Administration.UI.ManageSolutions;

public sealed partial class EditSolutionsWindow
{
    /// <summary>
    ///     Resolves the entity and the solution name that console commands must target for the selected solution.
    ///     The list may hold solutions of other entities (splatters of worn items), so the window target
    ///     is not always the owner and the list name is not always the solution name.
    /// </summary>
    private bool TryGetSelectedSolutionTarget(out NetEntity owner, [NotNullWhen(true)] out string? solutionName)
    {
        owner = NetEntity.Invalid;
        solutionName = null;

        if (_solutions == null
            || _selectedSolution == null
            || !_solutions.TryGetValue(_selectedSolution, out var solution)
            || !_entityManager.TryGetComponent(solution, out ContainedSolutionComponent? contained)
            || !_entityManager.TryGetNetEntity(contained.Container, out var netOwner))
            return false;

        owner = netOwner.Value;
        solutionName = contained.ContainerName;
        return true;
    }
}
