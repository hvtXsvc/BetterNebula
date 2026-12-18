using System;
using System.Collections.Generic;
using AmongUs.GameOptions;
using BetterNebula.MiniMap;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;

namespace BetterNebula.Scripts.Patches;

internal static class MapLogoNotificationHelper
{
    private const string Sentinel = "__BN_MAP_LOGO__";
    private const string LogoChildName = "BN_MapLogo";
    private const float TargetLogoHeight = 0.40f;
    private const float LogoGap = 0.08f;

    private static readonly Dictionary<MapNames, Sprite?> LogoCache = new();
    private static bool updatingMapLogo;

    internal static Sprite? GetMapLogo(MapNames map)
    {
        MapNames key = map == MapNames.Dleks ? MapNames.Skeld : map;
        if (LogoCache.TryGetValue(key, out var cached) && cached != null) return cached;

        string? path = key switch
        {
            MapNames.Skeld => "Maps/logos/skeld.png",
            MapNames.MiraHQ => "Maps/logos/mira.png",
            MapNames.Polus => "Maps/logos/polus.png",
            MapNames.Airship => "Maps/logos/airship.png",
            MapNames.Fungle => "Maps/logos/fungle.png",
            _ => null
        };

        Sprite? sprite = null;
        if (path != null)
        {
            sprite = MiniMapLoader.LoadSprite(path);
        }

        if (sprite == null)
        {
            try
            {
                var gsm = GameStartManager.Instance;
                if (gsm != null && gsm.AllMapIcons != null)
                {
                    for (int i = 0; i < gsm.AllMapIcons.Count; i++)
                    {
                        var entry = gsm.AllMapIcons[i];
                        if (entry != null && entry.Name == key && entry.NameImage != null)
                        {
                            sprite = entry.NameImage;
                            break;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        if (sprite != null) LogoCache[key] = sprite;
        return sprite;
    }

    internal static bool TryResolveMap(string? value, out MapNames map)
    {
        if (!string.IsNullOrEmpty(value))
        {
            string lower = value.ToLowerInvariant();
            if (lower.Contains("dleks")) { map = MapNames.Dleks; return true; }
            if (lower.Contains("skeld")) { map = MapNames.Skeld; return true; }
            if (lower.Contains("mira")) { map = MapNames.MiraHQ; return true; }
            if (lower.Contains("polus")) { map = MapNames.Polus; return true; }
            if (lower.Contains("airship") || lower.Contains("飞艇")) { map = MapNames.Airship; return true; }
            if (lower.Contains("fungle") || lower.Contains("蘑菇")) { map = MapNames.Fungle; return true; }
        }

        try
        {
            var opts = GameOptionsManager.Instance?.CurrentGameOptions;
            if (opts != null)
            {
                map = (MapNames)opts.MapId;
                return map is MapNames.Skeld or MapNames.MiraHQ or MapNames.Polus or MapNames.Dleks or MapNames.Airship or MapNames.Fungle;
            }
        }
        catch
        {
        }

        map = MapNames.Skeld;
        return false;
    }

    internal static string BuildPrefixText(StringNames key)
    {
        try
        {
            var tc = DestroyableSingleton<TranslationController>.Instance;
            string keyLabel = "<font=\"Barlow-Black SDF\" material=\"Barlow-Black Outline\">" +
                              tc.GetString(key, new Il2CppReferenceArray<Il2CppSystem.Object>(0)) +
                              "</font>";

            var args = new Il2CppReferenceArray<Il2CppSystem.Object>(2);
            args[0] = (Il2CppSystem.String)keyLabel;
            args[1] = (Il2CppSystem.String)Sentinel;

            string formatted = tc.GetString(StringNames.LobbyChangeSettingNotification, args);
            int idx = formatted.IndexOf(Sentinel, StringComparison.Ordinal);
            if (idx >= 0)
            {
                return formatted.Substring(0, idx);
            }
            return keyLabel;
        }
        catch
        {
            return "地图设为";
        }
    }

    internal static void ApplyLogoToLatestMessage(NotificationPopper popper, MapNames map, Sprite logo)
    {
        try
        {
            var list = popper.activeMessages;
            if (list == null || list.Count == 0) return;
            var msg = list[list.Count - 1];
            if (msg == null || msg.Text == null) return;

            var tmp = msg.Text;
            tmp.ForceMeshUpdate(true, true);

            float rightX = 0f;
            float midY = 0f;
            float targetH = TargetLogoHeight;

            var info = tmp.textInfo;
            if (info != null && info.characterCount > 0)
            {
                var chars = info.characterInfo;
                float maxX = float.MinValue;
                for (int i = 0; i < info.characterCount; i++)
                {
                    var ci = chars[i];
                    float rx = ci.xAdvance > ci.origin ? ci.xAdvance : ci.topRight.x;
                    if (rx > maxX) maxX = rx;
                }
                if (maxX > float.MinValue) rightX = maxX;

                if (info.lineCount > 0)
                {
                    var li = info.lineInfo[0];
                    midY = (li.ascender + li.descender) * 0.5f;
                    float lh = li.ascender - li.descender;
                    if (lh > 0.05f) targetH = Mathf.Clamp(lh * 1.45f, 0.34f, 0.48f);
                }
            }
            else
            {
                rightX = tmp.renderedWidth;
            }

            Transform? logoTr = tmp.transform.Find(LogoChildName);
            SpriteRenderer sr;
            if (logoTr == null)
            {
                var go = new GameObject(LogoChildName);
                go.layer = tmp.gameObject.layer;
                go.transform.SetParent(tmp.transform, false);
                sr = go.AddComponent<SpriteRenderer>();
            }
            else
            {
                sr = logoTr.GetComponent<SpriteRenderer>() ?? logoTr.gameObject.AddComponent<SpriteRenderer>();
                logoTr.gameObject.SetActive(true);
            }

            sr.sprite = logo;
            if (msg.Icon != null)
            {
                sr.sortingLayerID = msg.Icon.sortingLayerID;
                sr.sortingOrder = msg.Icon.sortingOrder;
            }
            else
            {
                sr.sortingLayerID = tmp.sortingLayerID;
                sr.sortingOrder = tmp.sortingOrder;
            }

            float spriteH = logo.bounds.size.y;
            float spriteW = logo.bounds.size.x;
            float scale = spriteH > 0.001f ? targetH / spriteH : 1f;
            float scaledW = spriteW * scale;

            sr.transform.localScale = new Vector3(scale, scale, 1f);
            sr.transform.localPosition = new Vector3(rightX + LogoGap + scaledW * 0.5f, midY, 0f);
            sr.flipX = map == MapNames.Dleks || (map == MapNames.Skeld && AprilFoolsMode.ShouldFlipSkeld());
            sr.color = new Color(1f, 1f, 1f, tmp.color.a);
        }
        catch
        {
        }
    }

    internal static void BeginMapLogoUpdate() => updatingMapLogo = true;
    internal static void EndMapLogoUpdate() => updatingMapLogo = false;
    internal static bool IsUpdatingMapLogo => updatingMapLogo;

    internal static void SyncLogoAlpha(LobbyNotificationMessage msg)
    {
        if (msg == null || msg.Text == null) return;
        try
        {
            Transform? logoTr = msg.Text.transform.Find(LogoChildName);
            if (logoTr == null || !logoTr.gameObject.activeSelf) return;
            var sr = logoTr.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = new Color(1f, 1f, 1f, msg.Text.color.a);
            }
        }
        catch
        {
        }
    }

    internal static void HideLogoIfNonMap(LobbyNotificationMessage msg)
    {
        if (updatingMapLogo || msg == null || msg.Text == null) return;
        try
        {
            Transform? logoTr = msg.Text.transform.Find(LogoChildName);
            if (logoTr != null && logoTr.gameObject.activeSelf)
            {
                logoTr.gameObject.SetActive(false);
            }
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(NotificationPopper), nameof(NotificationPopper.AddSettingsChangeMessage),
    typeof(StringNames), typeof(string), typeof(bool), typeof(RoleTypes))]
public static class MapLogoAddSettingsChangePatch
{
    [HarmonyPrefix]
    public static bool Prefix(
        NotificationPopper __instance,
        StringNames key,
        string value,
        bool playSound,
        RoleTypes associatedRole)
    {
        if (key != StringNames.GameMapName) return true;
        if (!MapLogoNotificationHelper.TryResolveMap(value, out MapNames map)) return true;

        Sprite? logo = MapLogoNotificationHelper.GetMapLogo(map);
        if (logo == null) return true;

        try
        {
            string prefixText = MapLogoNotificationHelper.BuildPrefixText(key);
            MapLogoNotificationHelper.BeginMapLogoUpdate();
            try
            {
                __instance.SettingsChangeMessageLogic(key, prefixText, playSound);
            }
            finally
            {
                MapLogoNotificationHelper.EndMapLogoUpdate();
            }

            MapLogoNotificationHelper.ApplyLogoToLatestMessage(__instance, map, logo);
            return false;
        }
        catch
        {
            return true;
        }
    }
}

[HarmonyPatch(typeof(LobbyNotificationMessage), nameof(LobbyNotificationMessage.Update))]
public static class MapLogoNotificationAlphaPatch
{
    [HarmonyPostfix]
    public static void Postfix(LobbyNotificationMessage __instance)
    {
        MapLogoNotificationHelper.SyncLogoAlpha(__instance);
    }
}

[HarmonyPatch(typeof(LobbyNotificationMessage), nameof(LobbyNotificationMessage.UpdateMessage), typeof(string))]
public static class MapLogoNotificationResetPatch
{
    [HarmonyPostfix]
    public static void Postfix(LobbyNotificationMessage __instance)
    {
        MapLogoNotificationHelper.HideLogoIfNonMap(__instance);
    }
}
