using System.IO.Compression;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Preloader.Core.Patching;

namespace BetterNebulaUpdatePatcher;

[PatcherPluginInfo("cn.betternebula.updatepatcher", "BetterNebulaUpdatePatcher", "1.0.0")]
public class BetterNebulaUpdatePatcher : BasePatcher
{
    public override void Initialize()
    {
        string addonDir = Path.Combine(Paths.GameRootPath, "Addons");
        string newAddonDir = Path.Combine(addonDir, "NewBetterNebula");
        string updateJsonPath = Path.Combine(newAddonDir, "update.json");

        try
        {
            if (!File.Exists(updateJsonPath)) return;

            string json = File.ReadAllText(updateJsonPath);
            string? currentAddonName = ReadJsonString(json, "CurrentAddonName");
            string? needUpdate = ReadJsonString(json, "NeedUpdate");
            if (!string.Equals(needUpdate, "true", StringComparison.OrdinalIgnoreCase)) return;

            if (string.IsNullOrWhiteSpace(currentAddonName))
            {
                Log.LogError("[BetterNebula] update.json 缺少 CurrentAddonName，未执行更新。");
                WriteUpdateState(updateJsonPath, "", false, "error");
                return;
            }

            string oldZipPath = Path.Combine(addonDir, Path.GetFileName(currentAddonName));
            if (!File.Exists(oldZipPath))
            {
                Log.LogError($"[BetterNebula] 找不到当前插件：{oldZipPath}");
                WriteUpdateState(updateJsonPath, currentAddonName, false, "error");
                return;
            }

            if (!Directory.Exists(newAddonDir))
            {
                Log.LogError("[BetterNebula] 找不到更新目录。");
                WriteUpdateState(updateJsonPath, currentAddonName, false, "error");
                return;
            }

            string? newZipPath = Directory.GetFiles(newAddonDir, "*.zip")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (newZipPath == null || !IsValidAddonZip(newZipPath))
            {
                Log.LogError("[BetterNebula] 未找到有效的新版本 zip。");
                WriteUpdateState(updateJsonPath, currentAddonName, false, "error");
                return;
            }

            string tempPath = oldZipPath + ".updating";
            try
            {
                File.Copy(newZipPath, tempPath, true);
                File.Move(tempPath, oldZipPath, true);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { }
                }
            }

            try { File.Delete(newZipPath); } catch { }

            WriteUpdateState(updateJsonPath, currentAddonName, false, "success");
            Log.LogInfo($"[BetterNebula] 更新完成：{Path.GetFileName(newZipPath)} -> {Path.GetFileName(oldZipPath)}");
        }
        catch (Exception ex)
        {
            Log.LogError($"[BetterNebula]更新失败！{ex}");
            try
            {
                if (File.Exists(updateJsonPath))
                {
                    string currentAddonName = ReadJsonString(File.ReadAllText(updateJsonPath), "CurrentAddonName") ?? "";
                    WriteUpdateState(updateJsonPath, currentAddonName, false, "error");
                }
            }
            catch { }
        }
    }

    private static bool IsValidAddonZip(string path)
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
        catch
        {
            return false;
        }
    }

    private static string? ReadJsonString(string json, string key)
    {
        var match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
        return match.Success ? Regex.Unescape(match.Groups[1].Value) : null;
    }

    private static void WriteUpdateState(string path, string currentAddonName, bool needUpdate, string state)
    {
        string json = "{\"CurrentAddonName\":" + Quote(currentAddonName)
                    + ",\"NeedUpdate\":\"" + (needUpdate ? "true" : "false") + "\""
                    + ",\"state\":" + Quote(state) + "}";
        File.WriteAllText(path, json);
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
