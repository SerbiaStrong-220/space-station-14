// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Lathe;

namespace Content.Server.Lathe;

public sealed partial class LatheSystem
{
    /// <summary>
    /// Requires matching operators, bonus terms and paid costs so merged orders retain correct refunds.
    /// </summary>
    private static bool CanMergeMoodBatches(LatheRecipeBatch first, LatheRecipeBatch second)
    {
        if (first.Recipe != second.Recipe || first.MoodInitiator != second.MoodInitiator ||
            first.MoodSavingChance != second.MoodSavingChance || first.MoodSavingFraction != second.MoodSavingFraction ||
            first.MoodPaidMaterials == null || second.MoodPaidMaterials == null ||
            first.MoodPaidMaterials.Count != second.MoodPaidMaterials.Count)
            return false;

        foreach (var (material, amount) in first.MoodPaidMaterials)
        {
            if (!second.MoodPaidMaterials.TryGetValue(material, out var otherAmount) || amount != otherAmount)
                return false;
        }
        return true;
    }
}
