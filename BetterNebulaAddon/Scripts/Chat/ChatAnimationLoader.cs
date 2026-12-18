using System;
using BetterNebula.Scripts.Component;
using BetterNebula.Scripts.Settings;
using HarmonyLib;
using Nebula.Modules.Cosmetics;
using UnityEngine;
using Virial;
using Virial.Attributes;
using Virial.Runtime;
using Color = UnityEngine.Color;

namespace BetterNebula.Scripts.Patches;

[HarmonyPatch(typeof(ChatBubble), "SetText")]
public static class ChatBubbleSetTextPatch
{
    [HarmonyPostfix]
    public static void Postfix(ChatBubble __instance) => ChatAnimationLoader.OnSetText(__instance);
}

[HarmonyPatch(typeof(ChatController), "Toggle")]
public static class ChatTogglePatch
{
    [HarmonyPrefix]
    public static void Prefix(ChatController __instance, out bool __state) => ChatAnimationLoader.OnTogglePrefix(__instance, out __state);

    [HarmonyPostfix]
    public static void Postfix(ChatController __instance, bool __state) => ChatAnimationLoader.OnTogglePostfix(__instance, __state);
}

[HarmonyPatch(typeof(ChatController), "Update")]
public static class ChatUpdatePatch
{
    [HarmonyPostfix]
    public static void Postfix(ChatController __instance) => ChatAnimationLoader.OnUpdate(__instance);
}

[HarmonyPatch(typeof(ChatController), "AlignAllBubbles")]
public static class ChatAlignPatch
{
    [HarmonyPrefix]
    public static void Prefix(ChatController __instance) => ChatAnimationLoader.OnAlignPrefix(__instance);

    [HarmonyPostfix]
    public static void Postfix() => ChatAnimationLoader.OnAlignPostfix();
}

[HarmonyPatch(typeof(ChatController), "SetChatBubbleName")]
public static class ChatBubbleNamePatch
{
    [HarmonyPrefix]
    public static void Prefix(NetworkedPlayerInfo playerInfo, [HarmonyArgument(4)] ref Color nameColor)
        => ChatAnimationLoader.OnSetChatBubbleName(playerInfo, ref nameColor);
}

[HarmonyPatch(typeof(MeetingHud), "Update")]
public static class MeetingChatUpdatePatch
{
    [HarmonyPostfix]
    public static void Postfix() => ChatAnimationLoader.OnMeetingUpdate();
}

public static class ChatAnimationLoader
{
    internal static bool AnimationEnabled
    {
        get { return BetterNebulaGameplaySettings.BubbleAnim; }
    }

    internal static bool CascadeEnabled
    {
        get { return true; }
    }

    internal static bool ReflowEnabled
    {
        get { return true; }
    }

    internal static float AnimationSpeed
    {
        get { return 1f; }
    }

    public static void OnSetText(ChatBubble __instance)
    {
        ChatBubbleAnimator.Register(__instance);
    }

    public static void OnTogglePrefix(ChatController __instance, out bool __state)
    {
        try { __state = __instance != null && __instance.IsOpenOrOpening; }
        catch { __state = false; }
    }

    public static void OnTogglePostfix(ChatController __instance, bool __state)
    {
        try
        {
            if (!__state && __instance != null && __instance.IsOpenOrOpening)
            {
                ChatBubbleAnimator.Cascade(__instance);
            }
        }
        catch (Exception e)
        {
            BNLog.Warn("[ChatAnimation] toggle cascade failed", e);
        }
    }

    public static void OnUpdate(ChatController __instance)
    {
        ChatBubbleAnimator.Tick(__instance);
    }

    public static void OnMeetingUpdate()
    {
        try
        {
            HudManager? hud = HudManager.Instance;
            if (hud == null) return;
            ChatController? chat = hud.Chat;
            if (chat == null) return;
            ChatBubbleAnimator.Tick(chat);
        }
        catch { }
    }

    public static void OnAlignPrefix(ChatController __instance)
    {
        ChatBubbleAnimator.Before(__instance);
    }

    public static void OnAlignPostfix()
    {
        ChatBubbleAnimator.After();
    }

    public static void OnSetChatBubbleName(NetworkedPlayerInfo playerInfo, [HarmonyArgument(4)] ref Color nameColor)
    {
        try
        {
            if (!BetterNebulaGameplaySettings.LobbyChatNameColor) return;
            if (LobbyBehaviour.Instance == null) return;
            if (playerInfo == null) return;
            if (IsSystemName(playerInfo.PlayerName)) return;

            nameColor = ResolveLobbyNameColor(playerInfo);
        }
        catch (Exception e)
        {
            BNLog.Warn("[ChatAnimation] lobby name color failed", e);
        }
    }

    private static bool IsSystemName(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;

        string plain = name.Trim();
        if (string.Equals(plain, "Emojis Chat", StringComparison.Ordinal)) return true;
        if (plain.IndexOf("<color=", StringComparison.OrdinalIgnoreCase) >= 0) return true;

        return false;
    }

    private static Color ResolveLobbyNameColor(NetworkedPlayerInfo playerInfo)
    {
        PlayerControl? player = playerInfo.Object;
        int colorId = -1;
        if (player != null && player.CurrentOutfit != null)
        {
            colorId = player.CurrentOutfit.ColorId;
        }
        else if (playerInfo.DefaultOutfit != null)
        {
            colorId = playerInfo.DefaultOutfit.ColorId;
        }

        Color result = Color.white;

        if (colorId >= 0 && colorId < DynamicPalette.PlayerColors.Length)
        {
            Color dynamicColor = (Color)DynamicPalette.PlayerColors[colorId];
            if (dynamicColor.a > 0.01f) result = dynamicColor;
            else if (colorId < Palette.PlayerColors.Length) result = Palette.PlayerColors[colorId];
        }
        else if (colorId >= 0 && colorId < Palette.PlayerColors.Length)
        {
            result = Palette.PlayerColors[colorId];
        }

        return result;
    }
}
