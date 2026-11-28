

namespace FinerNebula.Scripts.Patches;

[HarmonyPatch(typeof(HudManager), nameof(HudManager.SetHudActive), typeof(PlayerControl), typeof(RoleBehaviour), typeof(bool))]
public static class TaskPanelPatch
{
    public static void Postfix(HudManager __instance, RoleBehaviour role, bool isActive)
    {
        if (!MeetingHud.Instance) return;

        var openPosition = __instance.TaskPanel.openPosition;
        openPosition.z = -20f;
        __instance.TaskPanel.openPosition = openPosition;
        __instance.TaskPanel.gameObject.SetActive(true);
    }
}
[HarmonyPatch(typeof(TaskPanelBehaviour), nameof(TaskPanelBehaviour.SetTaskText))]
[HarmonyPriority(Priority.Low)]
public static class TaskPanelPatch2
{
    [HarmonyPostfix]
    public static void Postfix(TaskPanelBehaviour __instance)
    {
        var orig = __instance.taskText.text;
        var local = GamePlayer.LocalPlayer;

        if (local != null)
        {
            string roleName = local.Role.DisplayName;
            string intro = local.Role.DisplayIntroBlurb;
            var color = ColorUtility.ToHtmlStringRGB(local.Role.Role.UnityColor);

            var realRole = local.Role.Role;
            if (realRole != null && local.Role.DisplayName != realRole.DisplayName)
            {
                bool canSeeAllInfo = NebulaGameManager.Instance?.CanSeeAllInfo ?? false;
                if (!canSeeAllInfo)
                {
                    var real = local.Role.AssignableOnHelp?.OfType<DefinedRole>().FirstOrDefault(
                        r => local.Role.DisplayName == r.DisplayName || local.Role.DisplayName.Contains(r.DisplayName)
                        );
                    if (real != null && real != realRole)
                    {
                        intro = real.DisplayIntroBlurb;
                        color = ColorUtility.ToHtmlStringRGB(real.UnityColor);
                    }
                }
            }

            string taskText = orig;
            string pressH_ToGetHelp = Language.Translate("taskpanel.tip");
            //
            var actualRole = local.Role.Role;
            if (actualRole != null
                && actualRole.GetType().FullName == "Plana.Roles.Neutral.Dissociation")
            {
                var extRole = local.Role.AssignableOnHelp?
                    .OfType<DefinedRole>()
                    .FirstOrDefault(r => r != actualRole && roleName.Contains($"({r.DisplayName})"));
                if (extRole != null)
                {
                    string extName = extRole.DisplayName;
                    string extColor = ColorUtility.ToHtmlStringRGB(extRole.UnityColor);
                    string extNameWithParentheses = $"({extName})";
                    if (!string.IsNullOrEmpty(extName) && roleName.Contains(extNameWithParentheses))
                        roleName = roleName.Replace(extNameWithParentheses, $"(<color=#{extColor}>{extName}</color>)");
                }
            }

            string colorLabel = $"<color=#{color}>";
            string colorLabelEnd = "</color>";
            string coloredRoleNameNIntro = $"{colorLabel}{roleName}:\n{intro}{colorLabelEnd}\n";

            string finallyText = $"{coloredRoleNameNIntro}<size=90%>{taskText}</size>\n \n{pressH_ToGetHelp}";

            __instance.taskText.text = finallyText;
        }
    }
}