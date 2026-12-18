using System;
using System.Collections.Generic;
using System.Text;
using BetterNebula.Scripts.Component;
using BetterNebula.Settings;
using BetterNebula.Scripts.Patches;
using HarmonyLib;
using InnerNet;
using Nebula.Modules;
using Nebula.Modules.Cosmetics;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Virial;
using Virial.Attributes;
using Virial.Runtime;

namespace BetterNebula.HUD;

[NebulaPreprocess(PreprocessPhase.PostLoadAddons)]
public static class PingDisplayLoader
{
    private const ClientOption.ClientOptionType OptEnabled = (ClientOption.ClientOptionType)831037;
    private const ClientOption.ClientOptionType OptLatency = (ClientOption.ClientOptionType)831038;
    private const ClientOption.ClientOptionType OptFps = (ClientOption.ClientOptionType)831039;
    private const ClientOption.ClientOptionType OptServer = (ClientOption.ClientOptionType)831040;
    private const ClientOption.ClientOptionType OptRoom = (ClientOption.ClientOptionType)831041;
    private const ClientOption.ClientOptionType OptHost = (ClientOption.ClientOptionType)831042;
    private const ClientOption.ClientOptionType OptTint = (ClientOption.ClientOptionType)831043;

    private static readonly string[] SwitchSelections =
    {
        "options.switch.off",
        "options.switch.on",
    };

    private static ClientOption[] contentOptions = Array.Empty<ClientOption>();

    private const string LabelColor = "607888";
    private const string SeparatorColor = "3B4E5C";
    private const string ServerColor = "D4E4F0";
    private const string GoodColor = "7FEC9A";
    private const string WarnColor = "EDE87A";
    private const string OrangeColor = "F5A84A";
    private const string BadColor = "F07070";
    private const string UnknownColor = "9AA7B4";

    private const string HostFallbackColor = "9FD3FF";

    private const string RoomCodeColor = "FFD9A3";

    private const int TopSortingOrder = 2000;
    private const float TopLocalZ = -350f;
    private const float BuildInterval = 0.1f;
    private const float PingRefreshRate = 0.1f;
    private const float FpsRefresh = 0.25f;
    private const float HostRefresh = 1f;
    private const float LobbySampleInterval = 0.5f;
    private const string Ellipsis = "...";
    private const int MaxCodeLength = 8;

    static PingDisplayLoader()
    {
        var enabled = new ClientOption(OptEnabled, "pingdisplay.enabled", SwitchSelections, 1);
        contentOptions = new[]
        {
            new ClientOption(OptLatency, "pingdisplay.latency", SwitchSelections, 1),
            new ClientOption(OptFps, "pingdisplay.fps", SwitchSelections, 1),
            new ClientOption(OptServer, "pingdisplay.server", SwitchSelections, 1),
            new ClientOption(OptRoom, "pingdisplay.room", SwitchSelections, 1),
            new ClientOption(OptHost, "pingdisplay.host", SwitchSelections, 1),
            new ClientOption(OptTint, "pingdisplay.tint", SwitchSelections, 1),
        };

        enabled.OnValueChanged = () =>
        {
            SyncContentVisibility();
            MarkDirty();
            ReactivateTrackerIfNeeded();
            BetterNebulaSettingsPage.RefreshIfOpen();
        };
        foreach (var option in contentOptions) option.OnValueChanged = () => { MarkDirty(); BetterNebulaSettingsPage.RefreshIfOpen(); };
        SyncContentVisibility();

        BetterNebulaClientOption.Register(enabled, 100, "显示");
        for (int i = 0; i < contentOptions.Length; i++)
            BetterNebulaClientOption.Register(contentOptions[i], 101 + i, "显示", visible: () => IsEnabled());
    }

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
        var harmony = new Harmony("BetterPingDisplay");
        PatchSafe(harmony, AccessTools.Method(typeof(PingTracker), nameof(PingTracker.Update)), nameof(PingTrackerPrefix), true);
        BNLog.Info("[BetterPingDisplay] BetterPingDisplay loaded (single-tracker SortingGroup/Z layering, no cloned GUI).");
    }

    private static void PatchSafe(Harmony harmony, System.Reflection.MethodBase? target, string handlerName, bool prefix)
    {
        if (target == null)
        {
            BNLog.Warn("[BetterPingDisplay] Patch target not found: " + handlerName);
            return;
        }
        try
        {
            var handler = typeof(PingDisplayLoader).GetMethod(handlerName,
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (handler == null)
            {
                BNLog.Warn("[BetterPingDisplay] Patch handler not found: " + handlerName);
                return;
            }
            if (prefix) harmony.Patch(target, new HarmonyMethod(handler), null);
            else harmony.Patch(target, null, new HarmonyMethod(handler));
        }
        catch (System.Exception e)
        {
            BNLog.Warn("[BetterPingDisplay] Patch failed (" + handlerName + ")", e);
        }
    }

    private static bool IsEnabled()
    {
        try { return ClientOption.GetValue(OptEnabled) == 1; }
        catch { return false; }
    }

    private static bool On(ClientOption.ClientOptionType option)
    {
        try { return ClientOption.GetValue(option) == 1; }
        catch { return true; }
    }

    private static void SyncContentVisibility()
    {
        foreach (var option in contentOptions) option.ShowOnClientSetting = false;
    }

    private static void MarkDirty()
    {
        dirty = true;
    }

    private static void ReactivateTrackerIfNeeded()
    {
        try
        {
            PingTracker? tracker = lastTracker;
            if (tracker == null || !IsEnabled()) return;
            if (tracker.gameObject.activeSelf) return;
            tracker.gameObject.SetActive(true);
            BNLog.Info("[BetterPingDisplay] Ping tracker reactivated.");
        }
        catch
        {
        }
    }

    private static int frames;
    private static float fpsAccum;
    private static int currentFps = 60;
    private static int lastTickFrame = -1;

    private static int lastPing = -1;
    private static float pingAt = -99f;

    private static float lastBuildAt = -99f;
    private static bool dirty = true;
    private static string lastText = "";

    private static PingTracker? lastTracker;

    private static string hostCache = "";
    private static float hostAt = -99f;

    private static int styledTmpId;
    private static TextAlignmentOptions vanillaAlignment;
    private static bool vanillaWordWrap;
    private static bool vanillaRichText;
    private static TextOverflowModes vanillaOverflow;

    private static int apId;
    private static Vector3 apBase;
    private static bool apHasBase;
    private static bool apApplied;

    private static SortingGroup? topGroup;
    private static int topGroupTrackerId;
    private static bool topLayerSaved;
    private static int vanillaSortingLayerId;
    private static int vanillaSortingOrder;

    private static string lobbyCode = "";
    private static int lobbyCodeGameId;
    private static float lobbySampleAt = -99f;
    private static readonly StringBuilder codeBuilder = new StringBuilder(16);

    public static bool PingTrackerPrefix(PingTracker __instance)
    {
        try
        {
            lastTracker = __instance;

            if (!IsEnabled())
            {
                RestoreVanilla(__instance);
                return true;
            }
            if (__instance == null || __instance.text == null) return true;

            Render(__instance);
            return false;
        }
        catch
        {
            return true;
        }
    }

    private static void Render(PingTracker tracker)
    {
        TMP_Text? tmp = tracker.text;
        if (tmp == null) return;

        EnsureTopLayer(tracker);
        ApplyPlacement(tracker);
        TickCounters();

        float now = Time.unscaledTime;
        if (!dirty && now - lastBuildAt < BuildInterval) return;
        dirty = false;
        lastBuildAt = now;

        ApplyStyle(tmp);

        string line = BuildLine();
        if (line != lastText || tmp.text != line)
        {
            lastText = line;
            tmp.text = line;
        }
    }

    private static void EnsureTopLayer(PingTracker tracker)
    {
        try
        {
            TextMeshPro? tmp = tracker.text;
            int trackerId = tracker.GetInstanceID();
            if (topGroup == null || topGroupTrackerId != trackerId)
            {
                topGroup = tracker.GetComponent<SortingGroup>();
                if (topGroup == null) topGroup = tracker.gameObject.AddComponent<SortingGroup>();
                topGroupTrackerId = trackerId;
                topLayerSaved = false;
            }

            if (tmp != null && !topLayerSaved)
            {
                vanillaSortingLayerId = tmp.sortingLayerID;
                vanillaSortingOrder = tmp.sortingOrder;
                topLayerSaved = true;
            }

            int targetLayerId;
            int targetOrder;

            if (OptionsMenuTracker.TryGetBackgroundSorting(out int menuLayerId, out int menuOrder))
            {
                targetLayerId = menuLayerId;
                targetOrder = menuOrder - 1;
            }
            else if (OptionsMenuTracker.IsOpen)
            {
                targetLayerId = vanillaSortingLayerId;
                targetOrder = vanillaSortingOrder;
            }
            else
            {
                int uiLayerId = SortingLayer.NameToID("UI");
                targetLayerId = uiLayerId != 0 ? uiLayerId : vanillaSortingLayerId;
                targetOrder = TopSortingOrder;
            }

            if (topGroup != null)
            {
                if (!topGroup.enabled) topGroup.enabled = true;
                if (topGroup.sortingLayerID != targetLayerId) topGroup.sortingLayerID = targetLayerId;
                if (topGroup.sortingOrder != targetOrder) topGroup.sortingOrder = targetOrder;
            }

            if (tmp != null)
            {
                if (tmp.sortingLayerID != targetLayerId) tmp.sortingLayerID = targetLayerId;
                if (tmp.sortingOrder != targetOrder) tmp.sortingOrder = targetOrder;
            }
        }
        catch
        {
        }
    }

    private static void RestoreTopLayer(PingTracker? tracker)
    {
        try
        {
            if (topGroup != null)
            {
                topGroup.enabled = false;
            }
            if (topLayerSaved && tracker != null && tracker.text != null && tracker.GetInstanceID() == topGroupTrackerId)
            {
                tracker.text.sortingLayerID = vanillaSortingLayerId;
                tracker.text.sortingOrder = vanillaSortingOrder;
            }
        }
        catch
        {
        }
        topLayerSaved = false;
    }

    private static void ApplyPlacement(PingTracker tracker)
    {
        try
        {
            AspectPosition? component = GetAspectPosition(tracker);
            if (component == null) return;

            Vector3 current = component.DistanceFromEdge;
            int instanceID = component.GetInstanceID();
            if (instanceID != apId)
            {
                apId = instanceID;
                apHasBase = false;
                apApplied = false;
            }

            if (!apHasBase)
            {
                if (current.sqrMagnitude < 1E-04f) return;
                apBase = current;
                apHasBase = true;
            }

            Vector3 edge = apBase;
            edge.y = apBase.y * 0.75f;
            edge.x = apBase.x + 0.12f;
            edge.z = TopLocalZ;

            if ((current - edge).sqrMagnitude > 1E-06f)
            {
                component.DistanceFromEdge = edge;
                component.AdjustPosition();
            }
            apApplied = true;
        }
        catch
        {
        }
    }

    private static void RestorePlacement(PingTracker? tracker)
    {
        if (!apApplied) return;
        try
        {
            AspectPosition? component = tracker != null ? GetAspectPosition(tracker) : null;
            if (component != null && apHasBase && component.GetInstanceID() == apId)
            {
                component.DistanceFromEdge = apBase;
                component.AdjustPosition();
            }
        }
        catch
        {
        }
        apApplied = false;
    }

    private static AspectPosition? GetAspectPosition(PingTracker tracker)
    {
        try
        {
            AspectPosition? aspectPosition = tracker.aspectPosition;
            if (aspectPosition != null) return aspectPosition;
            return tracker.GetComponent<AspectPosition>();
        }
        catch
        {
            return null;
        }
    }

    private static void TickCounters()
    {
        int frame = Time.frameCount;
        if (frame == lastTickFrame) return;
        lastTickFrame = frame;

        frames++;
        fpsAccum += Mathf.Max(Time.deltaTime, 0f);
        if (fpsAccum >= FpsRefresh)
        {
            currentFps = Mathf.Clamp(Mathf.RoundToInt(frames / Mathf.Max(fpsAccum, 0.0001f)), 1, 999);
            frames = 0;
            fpsAccum = 0f;
        }

        float now = Time.unscaledTime;
        if (now - pingAt < PingRefreshRate) return;
        pingAt = now;
        try
        {
            lastPing = AmongUsClient.Instance != null ? ((InnerNetClient)AmongUsClient.Instance).Ping : -1;
        }
        catch
        {
            lastPing = -1;
        }
    }

    private static void ApplyStyle(TMP_Text tmp)
    {
        int id = tmp.GetInstanceID();
        if (id != styledTmpId)
        {
            vanillaAlignment = tmp.alignment;
            vanillaWordWrap = tmp.enableWordWrapping;
            vanillaRichText = tmp.richText;
            vanillaOverflow = tmp.overflowMode;
            styledTmpId = id;
            lastText = "";
        }

        if (!tmp.richText) tmp.richText = true;
        if (tmp.enableWordWrapping) tmp.enableWordWrapping = false;
        if (tmp.alignment != TextAlignmentOptions.Center) tmp.alignment = TextAlignmentOptions.Center;
        if (tmp.overflowMode != TextOverflowModes.Overflow) tmp.overflowMode = TextOverflowModes.Overflow;
    }

    private static void RestoreVanilla(PingTracker? tracker)
    {
        try
        {
            TMP_Text? tmp = tracker != null ? tracker.text : null;
            RestoreStyle(tmp);
            RestorePlacement(tracker);
            RestoreTopLayer(tracker);
        }
        catch
        {
        }
    }

    private static void RestoreStyle(TMP_Text? tmp)
    {
        if (styledTmpId == 0) return;
        if (tmp == null || tmp.GetInstanceID() != styledTmpId)
        {
            styledTmpId = 0;
            lastText = "";
            return;
        }

        tmp.alignment = vanillaAlignment;
        tmp.enableWordWrapping = vanillaWordWrap;
        tmp.richText = vanillaRichText;
        tmp.overflowMode = vanillaOverflow;

        styledTmpId = 0;
        lastText = "";
    }

    private static void ResolveColors(out string labelColor, out string hostLabelColor, out string separatorColor)
    {
        bool tint = On(OptTint);
        UnityEngine.Color main = UnityEngine.Color.white;
        UnityEngine.Color shadow = new UnityEngine.Color(0.35f, 0.42f, 0.48f);
        if (tint) tint = TryMyColors(out main, out shadow);
        labelColor = tint ? Hex(main) : LabelColor;
        hostLabelColor = tint ? Hex(shadow) : LabelColor;
        separatorColor = tint ? Hex(shadow) : SeparatorColor;
    }

    private static string BuildLine()
    {
        var parts = new List<string>(5);

        ResolveColors(out string labelColor, out string hostLabelColor, out string separatorColor);

        if (On(OptLatency)) parts.Add(LatencyPart(labelColor));
        if (On(OptFps)) parts.Add(FpsPart(labelColor));
        if (On(OptServer))
        {
            string server = ServerPart();
            if (server.Length > 0)
            {
                parts.Add($"<color=#{labelColor}>{Label(ServerLabelKey, "服务器")}:</color>{server}");
            }
        }
        if (On(OptRoom))
        {
            string room = RoomPart(labelColor);
            if (room.Length > 0) parts.Add(room);
        }
        if (On(OptHost))
        {
            string host = HostPart(hostLabelColor);
            if (host.Length > 0) parts.Add(host);
        }

        if (parts.Count == 0) return "";
        string separator = "   <color=#" + separatorColor + ">|</color>   ";
        return "<size=82%>" + string.Join(separator, parts) + "</size>";
    }

    private static string LatencyPart(string labelColor)
    {
        string value = lastPing < 0 ? "--" : lastPing.ToString();
        string color = lastPing < 0 ? UnknownColor : (lastPing < 80 ? GoodColor : (lastPing < 160 ? WarnColor : BadColor));
        return $"<color=#{labelColor}>{Label(LatencyLabelKey, "延迟")}:</color><mspace=0.66em><b><color=#{color}>{value}</color></b></mspace><color=#{labelColor}>ms</color>";
    }

    private static string FpsPart(string labelColor)
    {
        string color = currentFps >= 55 ? GoodColor : (currentFps >= 30 ? WarnColor : (currentFps >= 20 ? OrangeColor : BadColor));
        return $"<color=#{labelColor}>{Label(FpsLabelKey, "帧率")}:</color><mspace=0.66em><b><color=#{color}>{currentFps}</color></b></mspace><color=#{labelColor}>fps</color>";
    }

    private static string ServerPart()
    {
        if (!IsOnline())
        {
            return $"<color=#{ServerColor}>{Label(LocalLabelKey, "本地")}</color>";
        }

        try
        {
            ServerManager? manager = ServerManager.Instance;
            if (manager == null) return "";
            var region = manager.CurrentRegion;
            if (region == null) return "";
            string? raw = region.Name;
            if (string.IsNullOrWhiteSpace(raw)) return "";

            string value = ExtractServerColorText(raw, out bool hasOwnColor);
            if (hasOwnColor)
            {
                value = value.Trim();
                return value;
            }

            string plain = Strip(value).Trim();
            return plain.Length > 0 ? $"<color=#{ServerColor}>{plain}</color>" : "";
        }
        catch
        {
            return "";
        }
    }

    private static string ExtractServerColorText(string input, out bool hasColor)
    {
        return ExtractColorText(input, 0, out hasColor);
    }

    private static string ExtractColorText(string input, int maxVisible, out bool hasColor)
    {
        hasColor = false;
        var result = new StringBuilder(input.Length + 16);
        int openColors = 0;
        int visible = 0;
        int i = 0;
        while (i < input.Length)
        {
            if (maxVisible > 0 && visible >= maxVisible) break;

            char c = input[i];
            if (c != '<')
            {
                result.Append(c);
                visible++;
                i++;
                continue;
            }

            int close = input.IndexOf('>', i + 1);
            if (close < 0)
            {
                result.Append(c);
                visible++;
                i++;
                continue;
            }

            string tag = input.Substring(i + 1, close - i - 1).Trim();
            string lower = tag.ToLowerInvariant();

            if (lower == "/color")
            {
                if (openColors > 0)
                {
                    openColors--;
                    result.Append("</color>");
                }
                i = close + 1;
                continue;
            }

            if (lower.StartsWith("color"))
            {
                int eq = tag.IndexOf('=');
                if (eq >= 0)
                {
                    string value = tag.Substring(eq + 1).Trim().Trim('"', '\'');
                    if (IsSafeColorValue(value))
                    {
                        result.Append("<color=").Append(value).Append('>');
                        openColors++;
                        hasColor = true;
                    }
                }
                i = close + 1;
                continue;
            }

            if (tag.StartsWith("#") && IsHexColor(tag.Substring(1)))
            {
                result.Append("<color=").Append(tag).Append('>');
                openColors++;
                hasColor = true;
                i = close + 1;
                continue;
            }

            i = close + 1;
        }

        while (openColors-- > 0) result.Append("</color>");
        return result.ToString();
    }

    private static bool IsSafeColorValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '#';
            if (!ok) return false;
        }
        return true;
    }

    private static bool IsHexColor(string value)
    {
        if (value.Length != 3 && value.Length != 4 && value.Length != 6 && value.Length != 8) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!ok) return false;
        }
        return true;
    }

    private static string RoomPart(string labelColor)
    {
        string label = $"<color=#{labelColor}>{Label(RoomLabelKey, "房间")}:</color>";

        if (!IsOnline())
        {
            return label + $"<b><color=#{RoomCodeColor}>{Label(LocalLabelKey, "本地")}</color></b>";
        }

        SampleLobbyCode();
        string code = ResolveRoomCode();
        if (code.Length == 0) code = "?";

        string count = PlayerCountText();
        string body = $"<b><color=#{RoomCodeColor}>{code}</color></b>";
        if (count.Length > 0) body += " " + count;
        return label + body;
    }

    private static string PlayerCountText()
    {
        try
        {
            int current = 0;
            if (PlayerControl.AllPlayerControls != null) current = PlayerControl.AllPlayerControls.Count;
            if (current <= 0) return "";

            int max = 0;
            var manager = GameOptionsManager.Instance;
            if (manager != null && manager.CurrentGameOptions != null) max = manager.CurrentGameOptions.MaxPlayers;
            if (max <= 0) max = current;

            string color = current > 1 ? GoodColor : BadColor;
            return $"<b><color=#{color}>({current}/{max})</color></b>";
        }
        catch
        {
            return "";
        }
    }

    private static string HostPart(string hostLabelColor)
    {
        string name = HostName();
        if (name.Length == 0) return "";
        string color = HexOrNull(HostColor()) ?? HostFallbackColor;
        return $"<color=#{hostLabelColor}>{Label(HostLabelKey, "房主")}:</color><b><color=#{color}>{name}</color></b>";
    }

    private static bool IsOnline()
    {
        try
        {
            var client = AmongUsClient.Instance;
            if (client == null) return false;
            return ((InnerNetClient)client).NetworkMode == NetworkModes.OnlineGame;
        }
        catch
        {
            return false;
        }
    }

    private static string HostName()
    {
        float now = Time.unscaledTime;
        if (now - hostAt < HostRefresh) return hostCache;
        hostAt = now;
        try
        {
            InnerNetClient instance = (InnerNetClient)(object)AmongUsClient.Instance;
            if (instance == null) return hostCache = "";
            ClientData host = instance.GetHost();
            string? name = host != null ? host.PlayerName : null;
            if (string.IsNullOrWhiteSpace(name) && host != null && host.Character != null && host.Character.Data != null)
            {
                name = host.Character.Data.PlayerName;
            }
            if (string.IsNullOrWhiteSpace(name)) return hostCache = "";

            string trimmed = ExtractColorText(name, 40, out bool hasColor).Trim();
            if (!hasColor) trimmed = Strip(trimmed).Trim();
            if (trimmed.Length == 0) return hostCache = "";
            return hostCache = trimmed;
        }
        catch
        {
            return hostCache = "";
        }
    }

    private static UnityEngine.Color? HostColor()
    {
        try
        {
            InnerNetClient instance = (InnerNetClient)(object)AmongUsClient.Instance;
            if (instance == null) return null;
            ClientData host = instance.GetHost();
            PlayerControl? character = host?.Character;
            if (character == null) return null;
            int pid = character.PlayerId;
            var colors = DynamicPalette.PlayerColors;
            if (colors == null || pid < 0 || pid >= colors.Length) return null;
            var value = colors[pid];
            return new UnityEngine.Color(value.R, value.G, value.B);
        }
        catch
        {
            return null;
        }
    }

    private static int CurrentGameId()
    {
        try
        {
            var client = AmongUsClient.Instance;
            if (client == null) return 0;
            return ((InnerNetClient)client).GameId;
        }
        catch
        {
            return 0;
        }
    }

    private static string ResolveRoomCode()
    {
        int gameId = CurrentGameId();
        if (gameId == 0) return "";
        if (lobbyCodeGameId == gameId && lobbyCode.Length > 0) return lobbyCode;
        string code = TryIntToGameNameV2(gameId);
        if (code.Length == 0) code = TryIntToGameName(gameId);
        return code;
    }

    private static string TryIntToGameNameV2(int gameId)
    {
        try { return FormatGameCode(InnerNet.GameCode.IntToGameNameV2(gameId)); }
        catch { return ""; }
    }

    private static string TryIntToGameName(int gameId)
    {
        try { return FormatGameCode(InnerNet.GameCode.IntToGameName(gameId)); }
        catch { return ""; }
    }

    private static void SampleLobbyCode()
    {
        float now = Time.unscaledTime;
        if (now - lobbySampleAt < LobbySampleInterval) return;
        lobbySampleAt = now;
        try
        {
            if (LobbyBehaviour.Instance == null) return;
            int gameId = CurrentGameId();
            if (gameId == 0) return;
            var manager = UnityEngine.Object.FindObjectOfType<GameStartManager>();
            if (manager == null) return;
            var label = manager.GameRoomNameCode;
            if (label == null) return;
            string code = ExtractLobbyCode(label.text);
            if (code.Length == 0) return;
            lobbyCode = code;
            lobbyCodeGameId = gameId;
        }
        catch
        {
        }
    }

    private static string ExtractLobbyCode(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        codeBuilder.Length = 0;
        bool inTag = false;
        int ascii = 0, cjk = 0;
        for (int i = 0; i < text!.Length; i++)
        {
            char c = text[i];
            if (c == '<') { inTag = true; continue; }
            if (c == '>') { inTag = false; continue; }
            if (inTag) continue;
            if (c >= 'a' && c <= 'z') c = (char)(c - 32);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) { codeBuilder.Append(c); ascii++; }
            else if (c >= '\u4e00' && c <= '\u9fff') { codeBuilder.Append(c); cjk++; }
        }
        if (ascii == 0 && cjk == 0) return "";
        if (cjk > 0) return (ascii == 0 && cjk <= 2) ? codeBuilder.ToString() : "";
        return (ascii >= 4 && ascii <= 6) ? codeBuilder.ToString() : "";
    }

    private static string FormatGameCode(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        codeBuilder.Length = 0;
        for (int i = 0; i < raw!.Length; i++)
        {
            char c = raw[i];
            if (c >= 'a' && c <= 'z') c = (char)(c - 32);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) codeBuilder.Append(c);
        }
        if (codeBuilder.Length == 0) return "";
        if (codeBuilder.Length > MaxCodeLength)
        {
            return codeBuilder.ToString(0, MaxCodeLength - Ellipsis.Length) + Ellipsis;
        }
        return codeBuilder.ToString();
    }

    private const string LatencyLabelKey = "config.client.pingdisplay.label.latency";
    private const string FpsLabelKey = "config.client.pingdisplay.label.fps";
    private const string ServerLabelKey = "config.client.pingdisplay.label.server";
    private const string RoomLabelKey = "config.client.pingdisplay.label.room";
    private const string HostLabelKey = "config.client.pingdisplay.label.host";
    private const string LocalLabelKey = "config.client.pingdisplay.label.local";

    private static string Label(string key, string fallback)
    {
        try
        {
            string text = Language.Translate(key);
            if (!string.IsNullOrEmpty(text) && !text.StartsWith("*")) return text;
        }
        catch
        {
        }
        return fallback;
    }

    private static string? HexOrNull(UnityEngine.Color? color)
    {
        if (color == null) return null;
        return Hex(color.Value);
    }

    private static bool TryMyColors(out UnityEngine.Color main, out UnityEngine.Color shadow)
    {
        main = UnityEngine.Color.white;
        shadow = new UnityEngine.Color(0.35f, 0.42f, 0.48f);
        try
        {
            PlayerControl? local = PlayerControl.LocalPlayer;
            if (local == null) return false;
            int pid = local.PlayerId;
            var mains = DynamicPalette.PlayerColors;
            var shadows = DynamicPalette.ShadowColors;
            if (mains == null || shadows == null) return false;
            if (pid < 0 || pid >= mains.Length || pid >= shadows.Length) return false;
            var m = mains[pid];
            var s = shadows[pid];
            main = new UnityEngine.Color(m.R, m.G, m.B);
            shadow = new UnityEngine.Color(s.R, s.G, s.B);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string Hex(UnityEngine.Color color)
    {
        var value = new UnityEngine.Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(color.r * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(color.g * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(color.b * 255f), 0, 255),
            255);
        return value.r.ToString("X2") + value.g.ToString("X2") + value.b.ToString("X2");
    }

    private static readonly StringBuilder stripBuilder = new StringBuilder(64);

    private static string Strip(string value)
    {
        if (string.IsNullOrEmpty(value) || (value.IndexOf('<') < 0 && value.IndexOf('&') < 0))
        {
            return value ?? "";
        }
        stripBuilder.Length = 0;
        int i = 0;
        while (i < value.Length)
        {
            char c = value[i];
            if (c == '<')
            {
                int close = value.IndexOf('>', i + 1);
                if (close >= 0)
                {
                    i = close + 1;
                    continue;
                }
            }
            stripBuilder.Append(c);
            i++;
        }
        stripBuilder.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
        return stripBuilder.ToString();
    }
}
