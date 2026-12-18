using Nebula.Modules;
using BetterNebula.Settings;
using BetterNebula.Scripts.Patches;

namespace BetterNebula.Scripts.Settings;

public static class BetterNebulaGameplaySettings
{
    private static readonly string[] SwitchSelections = { "options.switch.off", "options.switch.on" };

    private const ClientOption.ClientOptionType OptBubbleAnim = (ClientOption.ClientOptionType)114519;
    private const ClientOption.ClientOptionType OptIntroRoleText = (ClientOption.ClientOptionType)114523;
    private const ClientOption.ClientOptionType OptDeadReplay = (ClientOption.ClientOptionType)114524;
    private const ClientOption.ClientOptionType OptLobbyChatNameColor = (ClientOption.ClientOptionType)114525;
    private const ClientOption.ClientOptionType OptUnlockChatBox = (ClientOption.ClientOptionType)114526;
    private const ClientOption.ClientOptionType OptAutoUpdate = (ClientOption.ClientOptionType)114527;

    public static bool BubbleAnim => On(OptBubbleAnim, true);
    public static bool LobbyChatNameColor => On(OptLobbyChatNameColor, true);
    public static bool UnlockChatBox => On(OptUnlockChatBox, false);
    public static bool IntroRoleText => On(OptIntroRoleText, true);
    public static bool DeadReplay => On(OptDeadReplay, true);
    public static bool AutoUpdate => On(OptAutoUpdate, true);

    public static void Register()
    {
        var bubbleAnim = new ClientOption(OptBubbleAnim, "bubbleAnim", SwitchSelections, 1);
        var lobbyChatNameColor = new ClientOption(OptLobbyChatNameColor, "lobbyChatNameColor", SwitchSelections, 1);
        var unlockChatBox = new ClientOption(OptUnlockChatBox, "unlockChatBox", SwitchSelections, 0);
        unlockChatBox.OnValueChanged = FreeChatRichInputHelper.RefreshActiveChatBox;
        var introRoleText = new ClientOption(OptIntroRoleText, "introRoleText", SwitchSelections, 1);
        var deadReplay = new ClientOption(OptDeadReplay, "deadReplay", SwitchSelections, 1);
        var autoUpdate = new ClientOption(OptAutoUpdate, "autoUpdate", SwitchSelections, 1);

        BetterNebulaClientOption.Register(bubbleAnim, 400, "聊天", "聊天动画");
        BetterNebulaClientOption.Register(lobbyChatNameColor, 401, "聊天", "大厅聊天玩家昵称显示为玩家颜色");
        BetterNebulaClientOption.Register(unlockChatBox, 402, "聊天", "解锁聊天框");
        BetterNebulaClientOption.Register(introRoleText, 500, "其他", "开场职业文本描边");
        BetterNebulaClientOption.Register(deadReplay, 600, "其他", "死亡复盘按钮");
        BetterNebulaClientOption.Register(autoUpdate, 700, "其他", "启用自动更新");
    }

    private static bool On(ClientOption.ClientOptionType type, bool defaultValue)
    {
        try
        {
            return ClientOption.GetValue(type) == 1;
        }
        catch
        {
            return defaultValue;
        }
    }
}
