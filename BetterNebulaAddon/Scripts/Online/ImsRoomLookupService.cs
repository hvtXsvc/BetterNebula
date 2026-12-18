using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterNebula.Scripts.Component;
using Il2CppInterop.Runtime.Injection;
using Nebula.Modules;
using UnityEngine;
using UnityEngine.Networking;
using Virial;

namespace BetterNebula.Scripts.Online;

internal sealed class ImsRoom
{
    public string Code = "";
    public string Host = "";
    public int Players;
    public int Max;
    public string State = "";
    public string Note = "";
    public bool CanJoin = true;
}

internal sealed class ImsFetchResult
{
    public bool Success;
    public List<ImsRoom> Rooms = [];
}

internal static class ImsRoomLookupService
{
    private const string StatusUrl = "https://au.ims-lat.top/api/qqbridge/status";
    private const string StarUrl = "https://au.moonscar.cn/api/public/games";
    private static ImsLookupBehaviour? host;

    internal static void Fetch(bool star, Action<ImsFetchResult> callback)
    {
        if (host == null)
        {
            try
            {
                var go = new GameObject("BetterNebulaImsLookup");
                UnityEngine.Object.DontDestroyOnLoad(go);
                host = go.AddComponent<ImsLookupBehaviour>();
            }
            catch (Exception e)
            {
                BNLog.Info("[BetterNebulaIMS] " + "lookup host failed: " + e.Message);
                callback(new ImsFetchResult());
                return;
            }
        }

        host.StartCoroutine(CoFetch(star, callback).WrapToIl2Cpp());
    }

    private static IEnumerator CoFetch(bool star, Action<ImsFetchResult> callback)
    {
        UnityWebRequest request;
        try
        {
            request = UnityWebRequest.Get(star ? StarUrl : StatusUrl);
            request.timeout = 10;
        }
        catch (Exception e)
        {
            BNLog.Info("[BetterNebulaIMS] " + "request create failed: " + e.Message);
            callback(new ImsFetchResult());
            yield break;
        }

        yield return request.SendWebRequest();

        bool success = request.result == UnityWebRequest.Result.Success;
        string error = request.error;
        long responseCode = request.responseCode;
        string body = success ? request.downloadHandler?.text ?? "" : "";
        request.Dispose();

        if (!success)
        {
            BNLog.Info($"[BetterNebulaIMS] HTTP failed: {responseCode} {error}");
            callback(new ImsFetchResult());
            yield break;
        }

        callback(new ImsFetchResult
        {
            Success = true,
            Rooms = ImsRoomParser.Parse(body, star)
        });
    }

}

internal sealed class ImsLookupBehaviour : MonoBehaviour
{
}

internal static class ImsRoomParser
{
    internal static List<ImsRoom> Parse(string json, bool includeHidden = false)
    {
        var rooms = new List<ImsRoom>();
        if (string.IsNullOrEmpty(json)) return rooms;

        int key = json.IndexOf("\"rooms\"", StringComparison.Ordinal);
        if (key < 0) return rooms;

        int colon = json.IndexOf(':', key + 7);
        if (colon < 0) return rooms;

        int arrayStart = json.IndexOf('[', colon + 1);
        if (arrayStart < 0) return rooms;

        int arrayEnd = FindClosing(json, arrayStart, '[', ']');
        if (arrayEnd <= arrayStart) return rooms;

        string body = json.Substring(arrayStart + 1, arrayEnd - arrayStart - 1);
        foreach (string obj in SplitObjects(body))
        {
            if (!includeHidden && ReadBool(obj, "hidden")) continue;

            string code = ReadString(obj, "code");
            if (string.IsNullOrEmpty(code)) continue;

            rooms.Add(new ImsRoom
            {
                Code = code,
                Host = ReadString(obj, "host", "hostName"),
                Players = ReadInt(obj, "players", "playerCount"),
                Max = ReadInt(obj, "max", "maxPlayers"),
                State = ReadString(obj, "state"),
                Note = ReadString(obj, "note"),
                CanJoin = !obj.Contains("\"canJoin\"") || ReadBool(obj, "canJoin")
            });
        }

        return rooms;
    }

    private static int FindClosing(string text, int start, char open, char close)
    {
        int depth = 0;
        bool quoted = false;
        bool escaped = false;

        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];

            if (quoted)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') quoted = false;
                continue;
            }

            if (c == '"')
            {
                quoted = true;
                continue;
            }

            if (c == open) depth++;
            else if (c == close)
            {
                depth--;
                if (depth == 0) return i;
            }
        }

        return -1;
    }

    private static IEnumerable<string> SplitObjects(string body)
    {
        int index = 0;
        while (index < body.Length)
        {
            int start = body.IndexOf('{', index);
            if (start < 0) yield break;

            int end = FindClosing(body, start, '{', '}');
            if (end < 0) yield break;

            yield return body.Substring(start, end - start + 1);
            index = end + 1;
        }
    }

    private static string ReadString(string obj, string key)
    {
        int keyIndex = obj.IndexOf($"\"{key}\"", StringComparison.Ordinal);
        if (keyIndex < 0) return "";

        int colon = obj.IndexOf(':', keyIndex + key.Length + 2);
        if (colon < 0) return "";

        int start = colon + 1;
        while (start < obj.Length && char.IsWhiteSpace(obj[start])) start++;
        if (start >= obj.Length || obj[start] != '"') return "";

        var sb = new StringBuilder();
        for (int i = start + 1; i < obj.Length; i++)
        {
            char c = obj[i];
            if (c == '"') break;

            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            if (++i >= obj.Length) break;
            char esc = obj[i];
            switch (esc)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    if (i + 4 < obj.Length &&
                        int.TryParse(obj.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                    {
                        sb.Append((char)code);
                        i += 4;
                    }
                    break;
            }
        }

        return sb.ToString();
    }

    private static string ReadString(string obj, string key, string fallbackKey)
    {
        string value = ReadString(obj, key);
        return string.IsNullOrEmpty(value) ? ReadString(obj, fallbackKey) : value;
    }

    private static int ReadInt(string obj, string key)
    {
        int keyIndex = obj.IndexOf($"\"{key}\"", StringComparison.Ordinal);
        if (keyIndex < 0) return 0;

        int colon = obj.IndexOf(':', keyIndex + key.Length + 2);
        if (colon < 0) return 0;

        int start = colon + 1;
        while (start < obj.Length && char.IsWhiteSpace(obj[start])) start++;

        int end = start;
        while (end < obj.Length && (char.IsDigit(obj[end]) || obj[end] == '-')) end++;

        return int.TryParse(obj.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : 0;
    }

    private static int ReadInt(string obj, string key, string fallbackKey)
    {
        int value = ReadInt(obj, key);
        return value > 0 ? value : ReadInt(obj, fallbackKey);
    }

    private static bool ReadBool(string obj, string key)
    {
        int keyIndex = obj.IndexOf($"\"{key}\"", StringComparison.Ordinal);
        if (keyIndex < 0) return false;

        int colon = obj.IndexOf(':', keyIndex + key.Length + 2);
        if (colon < 0) return false;

        int start = colon + 1;
        while (start < obj.Length && char.IsWhiteSpace(obj[start])) start++;

        return start + 4 <= obj.Length &&
               obj.Substring(start, 4).Equals("true", StringComparison.OrdinalIgnoreCase);
    }
}
