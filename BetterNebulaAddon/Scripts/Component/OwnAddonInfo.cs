using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Nebula.Utilities;

namespace BetterNebula.Scripts.Component;

public static class OwnAddonInfo
{
    public static string? GetOwnAddonZipPath(string addonId, bool fileNameOnly = false)
    {
        string addonsDir = Path.Combine(PathHelpers.GameRootPath, "Addons");
        if (!Directory.Exists(addonsDir)) return null;

        var pattern = new Regex(
            "\"Id\"\\s*:\\s*\"" + Regex.Escape(addonId) + "\"",
            RegexOptions.IgnoreCase);

        foreach (string file in Directory.EnumerateFiles(addonsDir))
        {
            string ext = Path.GetExtension(file);
            if (!ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".addon", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                using var zip = ZipFile.OpenRead(file);
                var entry = zip.Entries.FirstOrDefault(e => e.Name == "addon.meta");
                if (entry == null) continue;

                using var reader = new StreamReader(entry.Open());
                string json = reader.ReadToEnd();

                if (pattern.IsMatch(json))
                    return fileNameOnly ? Path.GetFileName(file) : file;
            }
            catch { }
        }

        return null;
    }
}
