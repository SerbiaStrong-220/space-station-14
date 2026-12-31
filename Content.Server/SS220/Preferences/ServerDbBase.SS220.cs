// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Threading.Tasks;
using Content.Shared.Preferences;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    public async Task<Preference> InitPrefsAsync(NetUserId userId, HumanoidCharacterProfile defaultProfile)
    {
        // If another server created this account first, load its profile after releasing our DB guard.
        return await InsertPrefsAsync(userId, defaultProfile)
            ?? await GetPlayerPreferencesAsync(userId)
            ?? throw new InvalidOperationException($"Preferences disappeared during creation for {userId}.");
    }

    private static async Task<Preference?> InsertPostgresPrefsAsync(
        PostgresServerDbContext db, Preference prefs, Profile profile)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var inserted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO preference (user_id, selected_character_slot, admin_ooc_color, construction_favorites)
            VALUES ({prefs.UserId}, {prefs.SelectedCharacterSlot}, {prefs.AdminOOCColor}, {prefs.ConstructionFavorites})
            ON CONFLICT (user_id) DO NOTHING
            """);
        if (inserted == 0)
            return null;

        var created = await db.Preference.SingleAsync(p => p.UserId == prefs.UserId);
        created.Profiles.Add(profile);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return created;
    }

    private async Task<bool> WriteCharacterAsync(NetUserId userId, long revision, Func<ServerDbContext, Task> update)
    {
        await using var guard = await GetDb();
        var db = guard.DbContext;
        await using var transaction = db is PostgresServerDbContext
            ? await db.Database.BeginTransactionAsync()
            : null;

        if (transaction != null)
        {
            // Claim the loaded revision before reading or replacing any child rows. The update
            // holds the preference row lock until the entire change commits or rolls back.
            var claimed = await db.Preference
                .Where(p => p.UserId == userId.UserId && p.CharacterRevision == revision)
                .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.CharacterRevision, p => p.CharacterRevision + 1));
            if (claimed == 0)
                return false;
        }

        await update(db);
        await db.SaveChangesAsync();
        if (transaction != null)
            await transaction.CommitAsync();

        return true;
    }
}
