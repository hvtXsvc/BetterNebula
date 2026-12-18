using BepInEx;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterNebula.Scripts.Component;
using Nebula.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine.Networking;
using Virial.Text;

namespace BetterNebula.Scripts.AutoUpdate;

// 从远端获取最新版本

public class VersionFetcher : MonoBehaviour
{
    const string url = "https://au.moonscar.cn/api/betternebula/version";

    private static TaskCompletionSource<string> _tcs = new();
    public static Task<string> FetchTask => _tcs.Task;
    public static string RemoteVersion { get; private set; } = "";
    void Start()
    {
        StartCoroutine(FetchVersion().WrapToIl2Cpp());
    }

    IEnumerator FetchVersion()
    {
        var req = UnityWebRequest.Get(url);
        req.timeout = 10;

        yield return req.SendWebRequest();

        try
        {
            if (req.result != UnityWebRequest.Result.Success)
            {
                BNLog.Error($"请求失败:{req.error}");
                _tcs.TrySetException(new Exception(req.error));
                yield break;
            }

            string json = req.downloadHandler.text;
            BNLog.Info($"原始JSON:{json}");
            try
            {
                var match = Regex.Match(json, "\"Version\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                if (!match.Success || string.IsNullOrEmpty(match.Groups[1].Value))
                    throw new Exception("Version字段为空");

                RemoteVersion = match.Groups[1].Value.Trim();
                _tcs.TrySetResult(RemoteVersion);
            }
            catch (Exception ex)
            {
                BNLog.Error("解析失败", ex);
                _tcs.TrySetException(ex);
            }
        }
        catch { }
        finally
        {
            req.Dispose();
        }
    }

}
[HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
public static class CheckUpdatePatch
{
    const string patcherUrl = "";
    const string newAddonUrl = "";
    private static bool started;
    [HarmonyPostfix]
    static void pf(MainMenuManager __instance)
    {
        if (started) return;
        started = true;

        // TODO：接入配置项：启用自动更新
        if (ShowUpdateResult(__instance)) return;

        StartCheckUpdate(__instance);
    }

    static void StartCheckUpdate(MainMenuManager __instance)
    {
        var fetcher = new GameObject("BetterNebulaVersionFetcher");
        UnityEngine.Object.DontDestroyOnLoad(fetcher);
        fetcher.AddComponent<VersionFetcher>();

        __instance.StartCoroutine(CoCheckUpdate(__instance).WrapToIl2Cpp());
    }

    static bool ShowUpdateResult(MainMenuManager __instance)
    {
        string path = Path.Combine(NebulaPaths.AddonsPath, "NewBetterNebula", "update.json");
        try
        {
            if (!File.Exists(path)) return false;

            string json = File.ReadAllText(path);
            string? needUpdate = ReadJsonString(json, "NeedUpdate");
            if (!string.Equals(needUpdate, "false", StringComparison.OrdinalIgnoreCase)) return false;

            string? state = ReadJsonString(json, "state");
            string key;
            if (string.Equals(state, "success", StringComparison.OrdinalIgnoreCase))
                key = "ui.betternebula.updatesuccess";
            else if (string.Equals(state, "error", StringComparison.OrdinalIgnoreCase))
                key = "ui.betternebula.updatefailed";
            else
                return false;

            BetterNebulaDialog.ShowConfirm(
                Language.Translate(key),
                () =>
                {
                    TryDeleteFile(path);
                    StartCheckUpdate(__instance);
                },
                canCancelClickOutside: false,
                showCloseButton: false);
            return true;
        }
        catch (Exception ex)
        {
            BNLog.Error("读取更新结果失败", ex);
            return false;
        }
    }

    static string? ReadJsonString(string json, string key)
    {
        var match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
        return match.Success ? Regex.Unescape(match.Groups[1].Value) : null;
    }

    static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            BNLog.Warn($"删除 update.json 失败：{path}", ex);
        }
    }

    static IEnumerator CoCheckUpdate(MainMenuManager __instance)
    {
        var task = VersionFetcher.FetchTask;

        while (!task.IsCompleted)
            yield return null;

        if (task.IsFaulted)
        {
            BNLog.Error("版本获取失败", task.Exception);
            yield break;
        }

        string ver = task.Result.Trim(); // 远端版本
        bool needUpdate = IsRemoteVersionNewer(ver, BetterNebulaAddon.AddonVersion);
        ShowUpdateWindowIf(needUpdate,ver,__instance);

    }

    static bool IsRemoteVersionNewer(string remote, string local)
    {
        if (System.Version.TryParse(remote, out System.Version? remoteVersion) &&
            System.Version.TryParse(local, out System.Version? localVersion))
        {
            return remoteVersion > localVersion;
        }

        BNLog.Warn($"版本号格式无法解析，改用字符串比较：远端 {remote}，本地 {local}");
        return !string.Equals(remote, local, StringComparison.OrdinalIgnoreCase);
    }

    static void ShowUpdateWindowIf(bool needUpdate,string ver,MainMenuManager __instance)
    {
        if(!needUpdate) return;
        BetterNebulaDialog.ShowYesNo(
            Language.Translate("ui.betternebula.needupdate").Replace("%OLD%",BetterNebulaAddon.AddonVersion).Replace("%NEW%",ver),
            () => __instance.StartCoroutine(CoUpdate(ver).WrapToIl2Cpp()),
            () => { }
            );
    }
    static IEnumerator CoUpdate(string ver)
    {
        BetterNebulaDialog.ShowConfirm(
            Language.Translate("ui.waitupdate")
            );
        yield return new WaitForSeconds(2f);

        bool patcherReady = false;
        yield return DownloadPatcher(ready => patcherReady = ready);
        if (!patcherReady)
        {
            BNLog.Error("更新中止：BetterNebulaUpdatePatcher 下载失败。");
            yield break;
        }

        bool addonReady = false;
        yield return DownloadNewAddon(ver, ready => addonReady = ready);
        if (!addonReady)
        {
            BNLog.Error("更新中止：新版本插件下载失败。");
            yield break;
        }

        if (!WriteJson())
        {
            BNLog.Error("更新中止：写入 update.json 失败。");
            yield break;
        }

        Application.Quit();
    }
    static IEnumerator DownloadPatcher(Action<bool> onDone)
    {
        string path = Path.Combine(Paths.PatcherPluginPath,"BetterNebulaUpdatePatcher.dll");
        if (File.Exists(path))
        {
            onDone(true);
            yield break;
        }
        yield return Downloader.DownloadFile(path,patcherUrl,onDone);
    }
    static IEnumerator DownloadNewAddon(string ver, Action<bool> onDone)
    {
        string dir = Path.Combine(NebulaPaths.AddonsPath,"NewBetterNebula");
        if(!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string path = Path.Combine(dir,$"{Language.Translate("bn").Replace("*bn","BetterNebula")} v{ver}.zip");
        bool downloaded = false;
        yield return Downloader.DownloadFile(path,newAddonUrl,ok => downloaded = ok);
        if (!downloaded)
        {
            onDone(false);
            yield break;
        }

        if (!IsValidAddonZip(path))
        {
            BNLog.Error($"下载的新版本压缩包无效：{path}");
            try { File.Delete(path); } catch { }
            onDone(false);
            yield break;
        }

        onDone(true);
    }

    static bool IsValidAddonZip(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => e.Name == "addon.meta");
            if (entry == null) return false;

            using var reader = new StreamReader(entry.Open());
            string meta = reader.ReadToEnd();
            return Regex.IsMatch(meta, "\"Id\"\\s*:\\s*\"BetterNebula\"", RegexOptions.IgnoreCase);
        }
        catch (Exception ex)
        {
            BNLog.Error($"校验新版本压缩包失败：{path}", ex);
            return false;
        }
    }

    static bool WriteJson()
    {
        string? addonName = OwnAddonInfo.GetOwnAddonZipPath("BetterNebula", true);
        if (string.IsNullOrEmpty(addonName))
        {
            BNLog.Error("无法找到当前 BetterNebula 压缩包，更新信息未写入。");
            return false;
        }

        try
        {
            string dir = Path.Combine(NebulaPaths.AddonsPath, "NewBetterNebula");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string json = $"{{\"CurrentAddonName\":\"{EscapeJson(addonName)}\",\"NeedUpdate\":\"true\",\"state\":\"\"}}";
            File.WriteAllText(Path.Combine(dir, "update.json"), json);
            return true;
        }
        catch (Exception ex)
        {
            BNLog.Error("写入 update.json 失败", ex);
            return false;
        }
    }

    static string EscapeJson(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
public static class Downloader
{
    public static IEnumerator DownloadFile(string path, string url, Action<bool>? onDone = null)
    {
        bool success = false;
        if (string.IsNullOrWhiteSpace(url))
        {
            BNLog.Error($"下载地址为空，跳过下载：{path}");
            onDone?.Invoke(false);
            yield break;
        }

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        UnityWebRequest req = null!;
        try
        {
            req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 120
            };
            var op = req.SendWebRequest();
            int lastPercent = -1;
            while (!op.isDone)
            {
                int percent = Mathf.RoundToInt(req.downloadProgress * 100f);
                if (percent >= lastPercent + 10)
                {
                    lastPercent = percent;
                    BNLog.Info($"下载中 {percent}%");
                }
                yield return null;
            }

            if (req.result != UnityWebRequest.Result.Success)
            {
                BNLog.Error($"从{url}下载失败：{req.error}");
                if (File.Exists(path)) File.Delete(path);
                yield break;
            }

            var data = req.downloadHandler.data;
            var bytes = new byte[data.Length];
            for (int i = 0; i < data.Length; i++) bytes[i] = data[i];
            File.WriteAllBytes(path, bytes);

            success = true;
            BNLog.Info($"文件已保存到{path}");
        }
        finally
        {
            req?.Dispose();
            onDone?.Invoke(success);
        }
    }

} 
