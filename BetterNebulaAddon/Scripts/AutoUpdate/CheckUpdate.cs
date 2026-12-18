using BepInEx;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterNebula.Scripts.Component;
using BetterNebula.Scripts.Settings;
using Nebula.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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

internal static class UpdateSession
{
    public static bool Cancelled { get; private set; }
    public static UnityWebRequest? ActiveRequest { get; private set; }
    public static CancellationTokenSource? ActiveCancellation { get; private set; }

    public static void Begin()
    {
        Cancelled = false;
        ActiveRequest = null;
        ActiveCancellation = null;
    }

    public static void Cancel()
    {
        Cancelled = true;
        var request = ActiveRequest;
        if (request != null)
        {
            try { request.Abort(); }
            catch { }
        }

        var cancellation = ActiveCancellation;
        if (cancellation != null)
        {
            try { cancellation.Cancel(); }
            catch { }
        }
    }

    public static void SetRequest(UnityWebRequest request)
    {
        ActiveRequest = request;
    }

    public static void ClearRequest(UnityWebRequest? request)
    {
        if (ReferenceEquals(ActiveRequest, request)) ActiveRequest = null;
    }

    public static void SetCancellation(CancellationTokenSource cancellation)
    {
        ActiveCancellation = cancellation;
    }

    public static void ClearCancellation(CancellationTokenSource? cancellation)
    {
        if (ReferenceEquals(ActiveCancellation, cancellation)) ActiveCancellation = null;
    }

    public static void End()
    {
        Cancelled = false;
        ActiveRequest = null;
        ActiveCancellation = null;
    }
}

[HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
public static class CheckUpdatePatch
{
    const string patcherUrl = "https://au.moonscar.cn/betternebula/BetterNebulaUpdatePatcher.dll";
    const string newAddonUrl = "https://au.moonscar.cn/betternebula/BetterNebulaAddon.zip";
    const string newtonsoftUrl = "https://au.moonscar.cn/betternebula/Newtonsoft.Json.dll";
    const string manifestUrl = "https://au.moonscar.cn/betternebula/manifest.json";
    private static bool started;
    private static BetterNebulaDialog.ProgressDialog? updateProgressDialog;
    private static readonly List<string> updateCleanupPaths = new();
    private static long updateTotalBytes;
    private static long updateCompletedBytes;

    private sealed class ManifestEntry
    {
        public string Name = "";
        public long Size;
        public string Sha256 = "";
    }

    [HarmonyPostfix]
    static void pf(MainMenuManager __instance)
    {
        if (started) return;
        started = true;

        if (ShowUpdateResult(__instance)) return;

        StartCheckUpdate(__instance);
    }

    static void StartCheckUpdate(MainMenuManager __instance)
    {
        if (!BetterNebulaGameplaySettings.AutoUpdate)
        {
            BNLog.Info("自动更新已禁用，跳过更新检查。");
            return;
        }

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
        var match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.IgnoreCase);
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
            BNLog.Warn($"删除文件失败：{path}", ex);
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
        UpdateSession.Begin();
        updateCleanupPaths.Clear();
        updateTotalBytes = 0;
        updateCompletedBytes = 0;

        BetterNebulaDialog.ProgressDialog? progress = null;
        progress = BetterNebulaDialog.ShowProgress(
            Language.Translate("ui.betternebula.updating"),
            Language.Translate("ui.betternebula.preparingupdate"),
            () =>
            {
                if (UpdateSession.Cancelled) return;
                UpdateSession.Cancel();
                progress?.SetStatus(Language.Translate("ui.betternebula.cancelling"));
            });
        updateProgressDialog = progress;

        yield return null;
        if (UpdateSession.Cancelled)
        {
            AbortUpdate();
            yield break;
        }

        progress?.SetStatus(Language.Translate("ui.betternebula.fetchingmanifest"));
        string? manifestJson = null;
        yield return Downloader.DownloadText(manifestUrl, text => manifestJson = text);
        if (UpdateSession.Cancelled)
        {
            AbortUpdate();
            yield break;
        }

        if (string.IsNullOrEmpty(manifestJson))
        {
            FailUpdate("获取 manifest.json 失败");
            yield break;
        }

        string? manifestVersion = ReadJsonString(manifestJson, "version");
        if (!IsSameVersion(manifestVersion, ver))
        {
            FailUpdate($"manifest 版本 {manifestVersion} 与远端版本 {ver} 不一致");
            yield break;
        }

        Dictionary<string, ManifestEntry>? files = ParseManifest(manifestJson);
        if (files == null)
        {
            FailUpdate("解析 manifest.json 失败");
            yield break;
        }

        if (!files.TryGetValue("BetterNebulaUpdatePatcher.dll", out ManifestEntry? patcherInfo) || patcherInfo == null)
        {
            FailUpdate("manifest.json 缺少 BetterNebulaUpdatePatcher.dll 信息");
            yield break;
        }

        if (!files.TryGetValue("BetterNebulaAddon.zip", out ManifestEntry? addonInfo) || addonInfo == null)
        {
            FailUpdate("manifest.json 缺少 BetterNebulaAddon.zip 信息");
            yield break;
        }

        files.TryGetValue("Newtonsoft.Json.dll", out ManifestEntry? libInfo);

        bool patcherExists = File.Exists(GetPatcherPath());
        bool libExists = File.Exists(GetLibPath());
        updateTotalBytes = addonInfo.Size;
        if (!patcherExists) updateTotalBytes += patcherInfo.Size;
        if (!libExists && libInfo != null) updateTotalBytes += libInfo.Size;
        updateCompletedBytes = 0;
        progress?.SetProgress(0f);

        bool patcherReady = false;
        yield return DownloadPatcher(patcherInfo, ready => patcherReady = ready);
        if (UpdateSession.Cancelled)
        {
            AbortUpdate();
            yield break;
        }
        if (!patcherReady)
        {
            FailUpdate("BetterNebulaUpdatePatcher 下载或校验失败");
            yield break;
        }

        bool addonReady = false;
        yield return DownloadNewAddon(ver, addonInfo, ready => addonReady = ready);
        if (UpdateSession.Cancelled)
        {
            AbortUpdate();
            yield break;
        }
        if (!addonReady)
        {
            FailUpdate("新版本插件下载或校验失败");
            yield break;
        }

        bool libsReady = false;
        yield return DownloadLibs(files, ready => libsReady = ready);
        if (UpdateSession.Cancelled)
        {
            AbortUpdate();
            yield break;
        }
        if (!libsReady)
        {
            FailUpdate("依赖库下载或校验失败");
            yield break;
        }

        progress?.SetProgress(1f);
        try { progress?.Close(); } catch { }
        updateProgressDialog = null;
        updateCleanupPaths.Clear();

        if (!WriteJson())
        {
            FailUpdate("写入 update.json 失败");
            yield break;
        }

        UpdateSession.End();
        Application.Quit();
    }
    static IEnumerator DownloadPatcher(ManifestEntry expected, Action<bool> onDone)
    {
        string path = GetPatcherPath();
        if (File.Exists(path))
        {
            if (!VerifyFile(path, expected, out string error))
                BNLog.Warn($"现有 patcher 校验未通过，仍继续使用：{error}");
            onDone(true);
            yield break;
        }

        bool downloaded = false;
        yield return DownloadFileWithProgress(path, patcherUrl, expected, ok => downloaded = ok);
        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        if (!downloaded)
        {
            onDone(false);
            yield break;
        }

        updateProgressDialog?.SetStatus(Language.Translate("ui.betternebula.verifying"));
        if (!VerifyFile(path, expected, out string verifyError))
        {
            BNLog.Error($"BetterNebulaUpdatePatcher 校验失败：{verifyError}");
            TryDeleteFile(path);
            onDone(false);
            yield break;
        }

        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        onDone(true);
    }
    static IEnumerator DownloadNewAddon(string ver, ManifestEntry expected, Action<bool> onDone)
    {
        string dir = GetNewAddonDir();
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string path = GetNewAddonPath(ver);

        bool downloaded = false;
        yield return DownloadFileWithProgress(path, newAddonUrl, expected, ok => downloaded = ok);
        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        if (!downloaded)
        {
            onDone(false);
            yield break;
        }

        updateProgressDialog?.SetStatus(Language.Translate("ui.betternebula.verifying"));
        if (!VerifyFile(path, expected, out string verifyError))
        {
            BNLog.Error($"新版本插件校验失败：{verifyError}");
            TryDeleteFile(path);
            onDone(false);
            yield break;
        }

        if (!IsValidAddonZip(path))
        {
            BNLog.Error($"下载的新版本压缩包无效：{path}");
            TryDeleteFile(path);
            onDone(false);
            yield break;
        }

        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        onDone(true);
    }

    static IEnumerator DownloadLibs(Dictionary<string, ManifestEntry> files, Action<bool> onDone)
    {
        string path = GetLibPath();
        if (File.Exists(path))
        {
            onDone(true);
            yield break;
        }

        if (!files.TryGetValue("Newtonsoft.Json.dll", out ManifestEntry? libInfo) || libInfo == null)
        {
            BNLog.Warn("manifest.json 未包含 Newtonsoft.Json.dll，跳过依赖库下载。");
            onDone(true);
            yield break;
        }

        bool downloaded = false;
        yield return DownloadFileWithProgress(path, newtonsoftUrl, libInfo, ok => downloaded = ok);
        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        if (!downloaded)
        {
            onDone(false);
            yield break;
        }

        updateProgressDialog?.SetStatus(Language.Translate("ui.betternebula.verifying"));
        if (!VerifyFile(path, libInfo, out string verifyError))
        {
            BNLog.Error($"Newtonsoft.Json.dll 校验失败：{verifyError}");
            TryDeleteFile(path);
            onDone(false);
            yield break;
        }

        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        onDone(true);
    }


    static string GetPatcherPath()
    {
        return Path.Combine(Paths.PatcherPluginPath, "BetterNebulaUpdatePatcher.dll");
    }

    static string GetLibPath()
    {
        return Path.Combine(Paths.BepInExRootPath, "core", "Newtonsoft.Json.dll");
    }

    static string GetNewAddonDir()
    {
        return Path.Combine(NebulaPaths.AddonsPath, "NewBetterNebula");
    }

    static string GetNewAddonPath(string ver)
    {
        return Path.Combine(GetNewAddonDir(), $"更好的星云 v{ver}.zip");
    }

    static void UpdateDownloadProgress(long baseBytes, long fileBytes, float progress)
    {
        if (updateProgressDialog == null || updateTotalBytes <= 0) return;
        float clamped = Mathf.Clamp01(progress);
        long completed = baseBytes + (long)(clamped * fileBytes);
        updateProgressDialog.SetProgress((float)completed / updateTotalBytes);
    }

    static IEnumerator DownloadFileWithProgress(string path, string url, ManifestEntry expected, Action<bool> onDone)
    {
        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }

        updateCleanupPaths.Add(path);
        updateProgressDialog?.SetStatus(Language.Translate("ui.betternebula.downloading"));
        long startBytes = updateCompletedBytes;
        bool downloaded = false;
        yield return Downloader.DownloadFile(
            path,
            url,
            ok => downloaded = ok,
            progress => UpdateDownloadProgress(startBytes, expected.Size, progress));

        if (UpdateSession.Cancelled)
        {
            onDone(false);
            yield break;
        }
        if (!downloaded)
        {
            onDone(false);
            yield break;
        }

        updateCompletedBytes = startBytes + expected.Size;
        if (updateTotalBytes > 0)
            updateProgressDialog?.SetProgress((float)updateCompletedBytes / updateTotalBytes);
        onDone(true);
    }

    static void AbortUpdate()
    {
        try { updateProgressDialog?.Close(); } catch { }
        updateProgressDialog = null;

        foreach (string path in updateCleanupPaths)
            TryDeleteFile(path);

        updateCleanupPaths.Clear();
        updateTotalBytes = 0;
        updateCompletedBytes = 0;
        UpdateSession.End();
        BNLog.Info("更新已取消，已删除本次下载的文件。");
    }

    static void FailUpdate(string reason, Exception? exception = null)
    {
        if (exception == null)
            BNLog.Error($"更新中止：{reason}");
        else
            BNLog.Error($"更新中止：{reason}", exception);

        try { updateProgressDialog?.Close(); } catch { }
        updateProgressDialog = null;
        updateCleanupPaths.Clear();
        updateTotalBytes = 0;
        updateCompletedBytes = 0;
        UpdateSession.End();

        try
        {
            BetterNebulaDialog.ShowConfirm(Language.Translate("ui.betternebula.updatefailed"));
        }
        catch (Exception ex)
        {
            BNLog.Error("显示更新失败提示失败", ex);
        }
    }

    static Dictionary<string, ManifestEntry>? ParseManifest(string json)
    {
        try
        {
            var result = new Dictionary<string, ManifestEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Regex.Matches(json, "\\{[^{}]*\\}"))
            {
                string block = match.Value;
                string? name = ReadJsonString(block, "name");
                string? sha256 = ReadJsonString(block, "sha256");
                var sizeMatch = Regex.Match(block, "\"size\"\\s*:\\s*(\\d+)", RegexOptions.IgnoreCase);
                if (string.IsNullOrEmpty(name) ||
                    string.IsNullOrEmpty(sha256) ||
                    !sizeMatch.Success ||
                    !long.TryParse(sizeMatch.Groups[1].Value, out long size))
                {
                    continue;
                }

                result[name] = new ManifestEntry
                {
                    Name = name,
                    Size = size,
                    Sha256 = sha256
                };
            }

            return result.Count > 0 ? result : null;
        }
        catch (Exception ex)
        {
            BNLog.Error("解析 manifest.json 失败", ex);
            return null;
        }
    }

    static bool VerifyFile(string path, ManifestEntry expected, out string error)
    {
        error = "";
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                error = "文件不存在";
                return false;
            }

            if (expected.Size > 0 && info.Length != expected.Size)
            {
                error = $"大小不一致（清单 {expected.Size}，实际 {info.Length}）";
                return false;
            }

            if (string.IsNullOrEmpty(expected.Sha256))
            {
                error = "清单缺少 SHA256";
                return false;
            }

            using var stream = File.OpenRead(path);
            using var sha256 = SHA256.Create();
            byte[] hash = sha256.ComputeHash(stream);
            string actual = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(actual, expected.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                error = $"SHA256 不一致（清单 {expected.Sha256}，实际 {actual}）";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    static bool IsSameVersion(string? manifestVersion, string remoteVersion)
    {
        if (string.IsNullOrEmpty(manifestVersion)) return false;

        manifestVersion = manifestVersion.Trim();
        if (System.Version.TryParse(manifestVersion, out System.Version? a) &&
            System.Version.TryParse(remoteVersion, out System.Version? b))
        {
            return a == b;
        }

        return string.Equals(manifestVersion, remoteVersion, StringComparison.OrdinalIgnoreCase);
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
    public static IEnumerator DownloadText(string url, Action<string?> onDone)
    {
        string? result = null;
        if (UpdateSession.Cancelled)
        {
            onDone?.Invoke(null);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            BNLog.Error("下载地址为空，跳过文本下载。");
            onDone?.Invoke(null);
            yield break;
        }

        UnityWebRequest? req = null;
        try
        {
            req = UnityWebRequest.Get(url);
            req.timeout = 30;
            UpdateSession.SetRequest(req);
            var op = req.SendWebRequest();
            while (!op.isDone)
            {
                if (UpdateSession.Cancelled)
                {
                    try { req.Abort(); } catch { }
                    break;
                }
                yield return null;
            }

            if (UpdateSession.Cancelled) yield break;

            if (req.result == UnityWebRequest.Result.Success)
                result = req.downloadHandler?.text;
            else
                BNLog.Error($"从{url}下载失败：{req.error}");
        }
        finally
        {
            UpdateSession.ClearRequest(req);
            req?.Dispose();
            onDone?.Invoke(result);
        }
    }

    private sealed class DownloadProgress
    {
        public long Received;
        public long Total;
    }

    private static async Task DownloadWithHttpClientAsync(string url, string path, DownloadProgress progress, CancellationToken token)
    {
        using var client = new HttpClient();
        client.Timeout = TimeSpan.FromSeconds(120);

        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        long contentLength = response.Content.Headers.ContentLength ?? 0;
        Interlocked.Exchange(ref progress.Total, contentLength);

        using var network = await response.Content.ReadAsStreamAsync(token);
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await network.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
        {
            await file.WriteAsync(buffer, 0, read, token);
            received += read;
            Interlocked.Exchange(ref progress.Received, received);
        }

        await file.FlushAsync(token);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
        }
    }

    public static IEnumerator DownloadFile(string path, string url, Action<bool>? onDone = null, Action<float>? onProgress = null)
    {
        if (UpdateSession.Cancelled)
        {
            onDone?.Invoke(false);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            BNLog.Error($"下载地址为空，跳过下载：{path}");
            onDone?.Invoke(false);
            yield break;
        }

        BNLog.Info($"开始下载：{url}");

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex)
            {
                BNLog.Error($"创建下载目录失败：{dir}", ex);
                onDone?.Invoke(false);
                yield break;
            }
        }

        var cts = new CancellationTokenSource();
        UpdateSession.SetCancellation(cts);
        var progress = new DownloadProgress();
        Task? task = null;
        try
        {
            task = DownloadWithHttpClientAsync(url, path, progress, cts.Token);
        }
        catch (Exception ex)
        {
            BNLog.Error($"开始下载失败：{url}", ex);
        }

        if (task == null)
        {
            UpdateSession.ClearCancellation(cts);
            cts.Dispose();
            TryDeleteFile(path);
            onDone?.Invoke(false);
            yield break;
        }

        float lastProgress = -1f;
        while (!task.IsCompleted)
        {
            if (UpdateSession.Cancelled)
            {
                try { cts.Cancel(); } catch { }
                while (!task.IsCompleted) yield return null;
                break;
            }

            long total = Interlocked.Read(ref progress.Total);
            if (total > 0)
            {
                float current = Mathf.Clamp01((float)Interlocked.Read(ref progress.Received) / total);
                if (current >= lastProgress + 0.01f)
                {
                    lastProgress = current;
                    onProgress?.Invoke(current);
                }
            }

            yield return null;
        }

        if (UpdateSession.Cancelled)
        {
            while (!task.IsCompleted) yield return null;
            UpdateSession.ClearCancellation(cts);
            cts.Dispose();
            TryDeleteFile(path);
            onDone?.Invoke(false);
            yield break;
        }

        if (task.IsFaulted)
        {
            BNLog.Error($"从{url}下载失败", task.Exception);
            UpdateSession.ClearCancellation(cts);
            cts.Dispose();
            TryDeleteFile(path);
            onDone?.Invoke(false);
            yield break;
        }

        if (task.IsCanceled)
        {
            BNLog.Error($"从{url}下载失败：请求被取消或超时");
            UpdateSession.ClearCancellation(cts);
            cts.Dispose();
            TryDeleteFile(path);
            onDone?.Invoke(false);
            yield break;
        }

        UpdateSession.ClearCancellation(cts);
        cts.Dispose();
        onProgress?.Invoke(1f);
        BNLog.Info($"文件已保存到{path}");
        onDone?.Invoke(true);
    }
}
