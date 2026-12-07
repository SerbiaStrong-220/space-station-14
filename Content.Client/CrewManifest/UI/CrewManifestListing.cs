using Content.Shared.CrewManifest;
using Content.Client.SS220.CrewManifest;
using Content.Client.SS220.CrewManifest.UI;
using Content.Shared.Roles;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CrewManifest.UI;

public sealed class CrewManifestListing : BoxContainer
{
    [Dependency] private readonly IEntitySystemManager _entitySystem = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    private readonly SpriteSystem _spriteSystem;

    private static readonly ProtoId<DepartmentPrototype> CryoDepartmentId = "Cryo";

    public CrewManifestListing()
    {
        IoCManager.InjectDependencies(this);
        _spriteSystem = _entitySystem.GetEntitySystem<SpriteSystem>();
    }

    public void AddCrewManifestEntries(CrewManifestEntries entries, string? filterText = null) // SS220 Silicon-Manifest
    {
        var entryDict = new Dictionary<DepartmentPrototype, List<CrewManifestEntry>>();
        var cryoList = new List<CrewManifestEntry>(); // SS220 Cryo-Manifest

        foreach (var entry in entries.Entries)
        {
            // SS220 Cryo-Manifest begin
            if (entry.IsInCryo)
            {
                cryoList.Add(entry);
                continue;
            }
            // SS220 Cryo-Manifest end

            foreach (var department in _prototypeManager.EnumeratePrototypes<DepartmentPrototype>())
            {
                // this is a little expensive, and could be better
                if (department.Roles.Contains(entry.JobPrototype))
                {
                    entryDict.GetOrNew(department).Add(entry);
                }
            }
        }

        var entryList = new List<(DepartmentPrototype section, List<CrewManifestEntry> entries)>();

        foreach (var (section, listing) in entryDict)
        {
            entryList.Add((section, listing));
        }

        entryList.Sort((a, b) => DepartmentUIComparer.Instance.Compare(a.section, b.section));

        foreach (var item in entryList)
        {
            AddChild(new CrewManifestSection(_prototypeManager, _spriteSystem, item.section, item.entries));
        }

        // SS220 Silicon-Manifest begin
        var synthetics = entries.Synthetics;
        if (synthetics is { Length: > 0 } && !string.IsNullOrWhiteSpace(filterText))
            synthetics = SyntheticManifestFilter.Filter(synthetics, filterText, _prototypeManager);

        if (synthetics is { Length: > 0 })
            AddChild(new CrewManifestSiliconSection(_prototypeManager, _spriteSystem, synthetics));
        // SS220 Silicon-Manifest end

        // SS220 Cryo-Manifest
        if (cryoList.Count > 0)
        {
            if (_prototypeManager.TryIndex(CryoDepartmentId, out var cryoDepartment))
                AddChild(new CrewManifestSection(_prototypeManager, _spriteSystem, cryoDepartment, cryoList));
        }
    }
}
