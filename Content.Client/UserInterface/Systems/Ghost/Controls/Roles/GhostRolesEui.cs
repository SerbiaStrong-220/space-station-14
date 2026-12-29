using System.Linq;
using Content.Client.Eui;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared.Eui;
using Content.Shared.Ghost.Roles;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Ghost.Controls.Roles
{
    [UsedImplicitly]
    public sealed class GhostRolesEui : BaseEui
    {
        private readonly GhostRolesWindow _window;
        private GhostRoleRulesWindow? _windowRules = null;
        private uint _windowRulesId = 0;
        //SS220-ghost-role-categories begin
        private GhostRoleInfo[] _roles = [];
        private string? _windowRulesText;
        //SS220-ghost-role-categories end

        public GhostRolesEui()
        {
            _window = new GhostRolesWindow();

            _window.OnRoleRequestButtonClicked += info =>
            {
                if (info.Kind == GhostRoleKind.RaffleJoined)
                {
                    _windowRules?.Close(); //SS220-ghost-role-categories
                    SendMessage(new LeaveGhostRoleRaffleMessage(info.Identifier));
                    return;
                }

                OpenRulesWindow(info, _ => //SS220-ghost-role-categories
                {
                    SendMessage(new RequestGhostRoleMessage(info.Identifier));

                    // if raffle role, close rules window on request, otherwise do
                    // old behavior of waiting for the server to close it
                    if (info.Kind != GhostRoleKind.FirstComeFirstServe)
                        _windowRules?.Close();
                });
            };

            //SS220-ghost-role-categories begin
            _window.OnRoleRules += info => OpenRulesWindow(info);
            _window.OnFilterChanged += RefreshRoles;
            //SS220-ghost-role-categories end

            _window.OnRoleFollow += info =>
            {
                SendMessage(new FollowGhostRoleMessage(info.Identifier));
            };

            _window.OnClose += () =>
            {
                SendMessage(new CloseEuiMessage());
            };
        }

        //SS220-ghost-role-categories begin
        private void OpenRulesWindow(GhostRoleInfo info, Action<BaseButton.ButtonEventArgs>? requestAction = null)
        {
            _windowRules?.Close();
            _windowRules = new GhostRoleRulesWindow(info.Rules, requestAction);
            _windowRulesId = info.Identifier;
            _windowRulesText = info.Rules;
            _windowRules.OnClose += () => _windowRules = null;
            _windowRules.OpenCentered();
        }
        //SS220-ghost-role-categories end

        // ss220 add verb for ghost role start
        // public override void Opened()
        // {
        //     base.Opened();
        //     _window.OpenCentered();
        // }
        // ss220 add verb for ghost role end

        public override void Closed()
        {
            base.Closed();
            _window.Close();
            _windowRules?.Close();
        }

        public override void HandleState(EuiStateBase state)
        {
            base.HandleState(state);

            // ss220 add verb for ghost role start
            if (state is GhostRoleRuleEuiState ghostRoleState)
            {
                _windowRules = new GhostRoleRulesWindow(ghostRoleState.Rules,
                    _ =>
                    {
                        SendMessage(new RequestGhostRoleMessage(ghostRoleState.Identifier));
                        Closed();
                    });

                _windowRules.OpenCentered();
                return;
            }
            // ss220 add verb for ghost role end

            if (state is not GhostRolesEuiState ghostState)
                return;

            // ss220 add verb for ghost role start
            if (!_window.IsOpen)
                _window.OpenCentered();
            // ss220 add verb for ghost role end

            //SS220-ghost-role-categories begin
            _roles = ghostState.GhostRoles;
            RefreshRoles();
            _window.PruneCollapsibleBoxesStates(_roles);

            // Close the rules window if its role disappeared or acquired different rules.
            if (_roles.All(role => role.Identifier != _windowRulesId || role.Rules != _windowRulesText))
                _windowRules?.Close();
        }

        private void RefreshRoles()
        {
            //SS220-ghost-role-categories end
            // We must save BodyVisible state, so all Collapsible boxes will not close
            // on adding new ghost role.
            // Save the current state of each Collapsible box being visible or not
            _window.SaveCollapsibleBoxesStates();

            // Clearing the container before adding new roles
            _window.ClearEntries();

            var entityManager = IoCManager.Resolve<IEntityManager>();
            var sysManager = entityManager.EntitySysManager;
            var spriteSystem = sysManager.GetEntitySystem<SpriteSystem>();
            var requirementsManager = IoCManager.Resolve<JobRequirementsManager>();

            // Grouping roles
            //SS220-ghost-role-categories begin
            var search = _window.SearchQuery;
            var category = _window.SelectedCategory;
            var groupedRoles = _roles
                .Where(role => category == null || role.Category == category)
                .Where(role => MatchesSearch(role, search))
                .GroupBy(role => (
                    role.Category,
                    role.Name,
                    role.Description,
                    HasAccess: requirementsManager.IsAllowed(role.RolePrototypes.Item1, role.RolePrototypes.Item2, null, out var reason),
                    Reason: reason?.ToMarkup()));
            //SS220-ghost-role-categories end

            // Add a new entry for each role group
            foreach (var group in groupedRoles)
            {
                var reason = group.Key.Reason; //SS220-ghost-role-categories
                var name = group.Key.Name;
                var description = group.Key.Description;
                var prototypesAllowed = group.Key.HasAccess; //SS220-ghost-role-categories

                // Adding a new role
                _window.AddEntry(group.Key.Category, name, description, prototypesAllowed, reason, group, spriteSystem); //SS220-ghost-role-categories
            }
            // SS220 fix for merging role list end

            // Restore the Collapsible box state if it is saved
            _window.RestoreCollapsibleBoxesStates();
        }

        //SS220-ghost-role-categories begin
        private static bool MatchesSearch(GhostRoleInfo role, string search)
        {
            if (search.Length == 0)
                return true;

            return role.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                role.Description.Contains(search, StringComparison.OrdinalIgnoreCase);
        }
        //SS220-ghost-role-categories end
    }
}
