using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterNebula.Scripts.Component;
using BetterNebula.Settings;
using Il2CppInterop.Runtime.Injection;
using InnerNet;
using Nebula;
using Nebula.Modules;
using UnityEngine;
using UnityEngine.Networking;
using Virial;

namespace BetterNebula.Scripts.Presence;

internal sealed class PresenceEntry
{
    public int ClientId;
    public string Version = "";
    public string Name = "";
}
internal static class BetterNebulaPresence
{
    internal const string ModVersion = "0.7.5";

    private const string ConfigFileName = "BetterNebulaPresence.cfg";

    private static readonly Dictionary<int, PresenceEntry> entries = new();

    internal static readonly List<PresenceEntry> Snapshot = new();

    private static ConfigFile? config;
    private static ConfigEntry<bool>? enabled;
    private static ConfigEntry<bool>? displayEnabled;
    private static ConfigEntry<string>? endpoint;
    private static ConfigEntry<string>? token;
    private static ConfigEntry<float>? pollSeconds;

    private static bool initialized;
    private static float lastErrorLogAt = -100f;

    private static string gameCode = "";
    private static int clientId = -1;

    internal static bool Enabled
    {
        get
        {
            try { return enabled?.Value ?? false; }
            catch { return false; }
        }
    }

    internal static bool DisplayEnabled
    {
        get
        {
            try { return displayEnabled?.Value ?? true; }
            catch { return true; }
        }
    }

    internal static float PollSeconds
    {
        get
        {
            try { return Mathf.Clamp(pollSeconds?.Value ?? 2f, 1f, 10f); }
            catch { return 2f; }
        }
    }

    internal static string Endpoint
    {
        get
        {
            try { return endpoint?.Value?.Trim() ?? ""; }
            catch { return ""; }
        }
    }

    internal static string Token
    {
        get
        {
            try { return token?.Value ?? ""; }
            catch { return ""; }
        }
    }

    internal static void ToggleDisplay()
    {
        try
        {
            if (displayEnabled != null)
                displayEnabled.Value = !displayEnabled.Value;

            config?.Save();
        }
        catch
        {
        }
    }

    internal static void RegisterSettingsEntry()
    {
        BetterNebulaClientOption.Register(
            "presence.display",
            150,
            "网络",
            () => Language.Translate("presence.settings.display"),
            () => DisplayEnabled
                ? Language.Translate("presence.settings.on")
                : Language.Translate("presence.settings.off"),
            ToggleDisplay);
    }

    internal static void Initialize()
    {
        if (initialized) return;
        initialized = true;

        try
        {
            config = new ConfigFile(Path.Combine(Paths.ConfigPath, ConfigFileName), true);
            enabled = config.Bind("Presence", "Enabled", true,
                "Show BetterNebula users registered in the same room.");
            displayEnabled = config.Bind("Presence", "DisplayEnabled", true,
                "Show the BetterNebula name tag locally.");
            endpoint = config.Bind("Presence", "Endpoint", "https://au.moonscar.cn/api/betternebula",
                "Base URL of the BetterNebula presence service, e.g. https://your-server/api/betternebula");
            token = config.Bind("Presence", "Token", "7ce8995d84c7a60cda07adcb7ed2723e",
                "Shared token also configured on the presence server.");
            pollSeconds = config.Bind("Presence", "PollSeconds", 2f,
                "Heartbeat and list refresh interval in seconds (1-10).");
        }
        catch (Exception e)
        {
            BNLog.Info("[BetterNebulaPresence] " + "config init failed: " + e.Message);
        }

        try
        {
            var go = new GameObject("BetterNebulaPresence");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PresenceBehaviour>();
        }
        catch (Exception e)
        {
            BNLog.Info("[BetterNebulaPresence] " + "presence behaviour start failed: " + e.Message);
        }

        RegisterSettingsEntry();
    }

    internal static PresenceEntry? Get(int ownerId)
    {
        return entries.TryGetValue(ownerId, out var entry) ? entry : null;
    }

    internal static bool Contains(int ownerId) => entries.ContainsKey(ownerId);

    private static void ReplaceEntries(List<PresenceEntry> incoming)
    {
        entries.Clear();
        foreach (var entry in incoming)
            entries[entry.ClientId] = entry;

        Snapshot.Clear();
        Snapshot.AddRange(incoming);
    }

    private static string BaseUrl => Endpoint.TrimEnd('/');

    private static IEnumerator SendRegister(string code, int ownerId, string playerName)
    {
        if (string.IsNullOrEmpty(BaseUrl)) yield break;

        var form = new Dictionary<string, string>
        {
            ["game"] = code,
            ["client"] = ownerId.ToString(),
            ["name"] = playerName,
            ["version"] = ModVersion,
            ["token"] = Token
        };

        yield return SendForm("/register", form, null);
    }

    private static IEnumerator SendLeave(string code, int ownerId)
    {
        if (string.IsNullOrEmpty(BaseUrl) || string.IsNullOrEmpty(code) || ownerId < 0) yield break;

        var form = new Dictionary<string, string>
        {
            ["game"] = code,
            ["client"] = ownerId.ToString(),
            ["token"] = Token
        };

        yield return SendForm("/leave", form, null);
    }

    private static IEnumerator SendList(string code)
    {
        if (string.IsNullOrEmpty(BaseUrl)) yield break;

        var form = new Dictionary<string, string>
        {
            ["game"] = code,
            ["token"] = Token
        };

        yield return SendForm("/list", form, ReplaceFromResponse);
    }

    private static IEnumerator SendForm(string path, Dictionary<string, string> form, Action<string>? onSuccess)
    {
        UnityWebRequest? request = null;
        try
        {
            request = UnityWebRequest.Get(BuildUrl(path, form));
            request.timeout = 5;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                if (Time.unscaledTime - lastErrorLogAt > 30f)
                {
                    lastErrorLogAt = Time.unscaledTime;
                    BNLog.Info($"[BetterNebulaPresence] HTTP {path} failed: {request.responseCode} {request.error}");
                }
                yield break;
            }

            onSuccess?.Invoke(request.downloadHandler?.text ?? "");
        }
        finally
        {
            request?.Dispose();
        }
    }

    private static string BuildUrl(string path, Dictionary<string, string> form)
    {
        var builder = new StringBuilder(BaseUrl);
        builder.Append(path);
        builder.Append('?');

        bool first = true;
        foreach (var pair in form)
        {
            if (!first) builder.Append('&');
            first = false;
            builder.Append(UnityWebRequest.EscapeURL(pair.Key));
            builder.Append('=');
            builder.Append(UnityWebRequest.EscapeURL(pair.Value ?? ""));
        }

        return builder.ToString();
    }

    private static void ReplaceFromResponse(string text)
    {
        var parsed = new List<PresenceEntry>();
        if (string.IsNullOrEmpty(text))
        {
            ReplaceEntries(parsed);
            return;
        }

        string[] lines = text.Replace("\r", "").Split('\n');
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            string[] parts = line.Split('|');
            if (parts.Length < 3) continue;
            if (!int.TryParse(parts[0], out int id)) continue;

            string name = "";
            try
            {
                name = Encoding.UTF8.GetString(Convert.FromBase64String(parts[2].Trim()));
            }
            catch
            {
                continue;
            }

            parsed.Add(new PresenceEntry
            {
                ClientId = id,
                Version = parts[1].Trim(),
                Name = name
            });
        }

        ReplaceEntries(parsed);
    }

    internal static IEnumerator SyncOnce()
    {
        if (!Enabled || string.IsNullOrEmpty(BaseUrl)) yield break;

        var client = AmongUsClient.Instance;
        var local = PlayerControl.LocalPlayer;
        if (client == null || local == null || local.Data == null)
        {
            yield return LeaveCurrent();
            yield break;
        }

        if (LobbyBehaviour.Instance == null && ShipStatus.Instance == null)
        {
            yield return LeaveCurrent();
            yield break;
        }

        int currentGameId = client.GameId;
        if (currentGameId == 0)
        {
            yield return LeaveCurrent();
            yield break;
        }

        string currentCode;
        try
        {
            currentCode = GameCode.IntToGameName(currentGameId);
        }
        catch
        {
            yield break;
        }

        if (string.IsNullOrEmpty(currentCode)) yield break;

        int currentClientId = local.OwnerId;
        string playerName = local.Data.PlayerName ?? local.name ?? "";

        if (!string.Equals(gameCode, currentCode, StringComparison.OrdinalIgnoreCase) ||
            clientId != currentClientId)
        {
            yield return LeaveCurrent();

            gameCode = currentCode;
            clientId = currentClientId;
        }

        yield return SendRegister(currentCode, currentClientId, playerName);
        yield return SendList(currentCode);
    }

    private static IEnumerator LeaveCurrent()
    {
        if (!string.IsNullOrEmpty(gameCode) && clientId >= 0)
            yield return SendLeave(gameCode, clientId);

        gameCode = "";
        clientId = -1;
        ReplaceEntries(new List<PresenceEntry>());
    }

}

internal sealed class PresenceBehaviour : MonoBehaviour
{

    private void Start()
    {
        StartCoroutine(Loop().WrapToIl2Cpp());
    }

    private IEnumerator Loop()
    {
        while (true)
        {
            yield return BetterNebulaPresence.SyncOnce();
            yield return new WaitForSecondsRealtime(BetterNebulaPresence.PollSeconds);
        }
    }
}
