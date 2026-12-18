using System.Collections.Generic;
using Nebula.Modules;
using TMPro;
using UnityEngine;

namespace BetterNebula.Scripts.Presence;

/// <summary>
/// Adds a separate client label above the local player name and tints only the
/// player name pink. The label is placed below the achievement/title text and
/// above the player name, so the native colorblind text below the name is not
/// disturbed.
/// </summary>
internal static class PresenceNameTags
{
    private const string BrightPinkHex = "FF80FF";
    private const string GoldHex = "FFE066";
    private const string RedHex = "FF0000";
    private static readonly Color BrightPink = new(1f, 0.5019f, 1f, 1f);
    private static readonly Color Gold = new(1f, 0.8784f, 0.4f, 1f);
    private static readonly Color Red = new(1f, 0f, 0f, 1f);
    private static readonly Dictionary<int, TMP_Text> tags = new();
    private static readonly Dictionary<int, Color> originalColors = new();
    private static readonly Dictionary<Transform, Vector3> shiftedAchievements = new();

    internal static void Tick()
    {
        try
        {
            if (!BetterNebulaPresence.DisplayEnabled ||
                LobbyBehaviour.Instance == null)
            {
                ClearAll();
                return;
            }

            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player == null || player.cosmetics == null) continue;

                var nameText = player.cosmetics.nameText;
                if (nameText == null) continue;

                int playerId = player.PlayerId;
                int ownerId = player.OwnerId;

                var entry = BetterNebulaPresence.Get(ownerId);
                bool self = PlayerControl.LocalPlayer != null &&
                            PlayerControl.LocalPlayer.OwnerId == ownerId;
                bool selfKnownBetterNebula = self &&
                    BetterNebulaPresence.Enabled &&
                    !string.IsNullOrEmpty(BetterNebulaPresence.Endpoint);

                if (entry != null || selfKnownBetterNebula)
                {
                    string version = self
                        ? BetterNebulaPresence.ModVersion
                        : entry?.Version ?? "";

                    int relation = CompareWithLocal(version);
                    bool older = relation < 0;
                    bool same = relation == 0;
                    string colorHex = older ? RedHex : same ? GoldHex : BrightPinkHex;
                    Color nameColor = older ? Red : same ? Gold : BrightPink;

                    EnsureTag(playerId, nameText, version, colorHex);
                    if (!originalColors.ContainsKey(playerId))
                        originalColors[playerId] = nameText.color;
                    nameText.richText = true;
                    nameText.color = nameColor;
                }
                else
                {
                    RemoveTag(playerId, nameText);
                }
            }
        }
        catch
        {
        }
    }

    private static int CompareWithLocal(string remoteVersion)
    {
        if (string.IsNullOrWhiteSpace(remoteVersion)) return -1;

        string remote = remoteVersion.Trim().TrimStart('v', 'V');
        if (!System.Version.TryParse(remote, out var remoteVer)) return -1;
        if (!System.Version.TryParse(BetterNebulaPresence.ModVersion, out var localVer)) return -1;

        return System.Math.Sign(remoteVer.CompareTo(localVer));
    }

    private static void EnsureTag(int playerId, TMP_Text nameText, string version, string colorHex)
    {
        if (!tags.TryGetValue(playerId, out var tag) || tag == null)
        {
            tag = UnityEngine.Object.Instantiate(nameText, nameText.transform.parent);
            tag.name = "BN_PresenceClientTag";
            tag.text = "";
            tag.fontSize = nameText.fontSize;
            tag.alignment = TextAlignmentOptions.Center;
            tag.richText = true;
            tag.raycastTarget = false;

            tag.transform.localPosition = nameText.transform.localPosition +
                new Vector3(0f, 0.17f, -0.01f);
            tag.transform.localRotation = nameText.transform.localRotation;
            tag.transform.localScale = nameText.transform.localScale;

            tags[playerId] = tag;
        }

        ShiftAchievementUp(nameText);

        string text = Language.Translate("presence.clientTag");
        if (string.IsNullOrEmpty(text)) text = "BetterNebula v%VERSION%";
        text = text
            .Replace("%VERSION%", string.IsNullOrEmpty(version) ? "?" : version)
            .Replace("%COLOR%", colorHex);

        if (tag.text != text)
        {
            tag.text = text;
            tag.ForceMeshUpdate(true, true);
        }

        tag.gameObject.SetActive(true);
    }

    private static void RemoveTag(int playerId, TMP_Text? nameText)
    {
        if (tags.TryGetValue(playerId, out var tag))
        {
            if (tag != null) UnityEngine.Object.Destroy(tag.gameObject);
            tags.Remove(playerId);
        }

        if (nameText != null)
        {
            RestoreAchievement(nameText.transform.parent);
            if (originalColors.TryGetValue(playerId, out var color))
            {
                nameText.color = color;
                originalColors.Remove(playerId);
            }
        }
    }

    private static void ShiftAchievementUp(TMP_Text nameText)
    {
        var parent = nameText.transform.parent;
        if (parent == null) return;

        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == nameText.transform) continue;
            if (child.name.StartsWith("BN_Presence", System.StringComparison.Ordinal)) continue;

            var text = child.GetComponent<TMP_Text>();
            if (text == null || !text.gameObject.activeSelf) continue;
            if (child.localPosition.y <= 0.15f) continue;

            if (!shiftedAchievements.ContainsKey(child))
            {
                shiftedAchievements[child] = child.localPosition;
                var pos = child.localPosition;
                child.localPosition = new Vector3(pos.x, pos.y + 0.11f, pos.z);
            }
        }
    }

    private static void RestoreAchievement(Transform? parent)
    {
        if (parent == null) return;

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            if (shiftedAchievements.TryGetValue(child, out var original))
            {
                child.localPosition = original;
                shiftedAchievements.Remove(child);
            }
        }
    }

    private static void ClearAll()
    {
        foreach (var tag in tags.Values)
        {
            if (tag != null) UnityEngine.Object.Destroy(tag.gameObject);
        }
        tags.Clear();

        foreach (var pair in shiftedAchievements)
        {
            if (pair.Key != null) pair.Key.localPosition = pair.Value;
        }
        shiftedAchievements.Clear();

        if (originalColors.Count > 0)
        {
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player == null || player.cosmetics == null || player.cosmetics.nameText == null)
                    continue;

                if (originalColors.TryGetValue(player.PlayerId, out var color))
                    player.cosmetics.nameText.color = color;
            }
        }
        originalColors.Clear();
    }
}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
internal static class PresenceHudPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        PresenceNameTags.Tick();
    }
}
