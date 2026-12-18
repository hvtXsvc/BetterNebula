using System;
using System.Collections.Generic;
using System.IO;
using AmongUs.Data;
using Nebula.Modules.Cosmetics;
using Nebula.Utilities;
using UnityEngine;

namespace BetterNebula.Scripts.Cosmetics;

[Serializable]
public sealed class OutfitPreset
{
    [JsonSerializableField]
    public string Name = "";
    [JsonSerializableField]
    public bool HasOutfit;

    [JsonSerializableField]
    public int ColorId;
    [JsonSerializableField]
    public string Hat = "";
    [JsonSerializableField]
    public string Visor = "";
    [JsonSerializableField]
    public string Skin = "";
    [JsonSerializableField]
    public string Pet = "";
    [JsonSerializableField]
    public string NamePlate = "";

    [JsonSerializableField]
    public float MainR;
    [JsonSerializableField]
    public float MainG;
    [JsonSerializableField]
    public float MainB;
    [JsonSerializableField]
    public int MainHue;
    [JsonSerializableField]
    public int MainDistance;
    [JsonSerializableField]
    public float MainBrightness = 1f;

    [JsonSerializableField]
    public float ShadowR;
    [JsonSerializableField]
    public float ShadowG;
    [JsonSerializableField]
    public float ShadowB;
    [JsonSerializableField]
    public int ShadowHue;
    [JsonSerializableField]
    public int ShadowDistance;
    [JsonSerializableField]
    public float ShadowBrightness = 1f;

    [JsonSerializableField]
    public int ShadowType;
    [JsonSerializableField]
    public string ColorName = "none";

    [JsonSerializableField]
    public float VisorR;
    [JsonSerializableField]
    public float VisorG;
    [JsonSerializableField]
    public float VisorB;

    public void Reset()
    {
        Name = "";
        HasOutfit = false;

        ColorId = 0;
        Hat = "";
        Visor = "";
        Skin = "";
        Pet = "";
        NamePlate = "";

        MainR = MainG = MainB = 0f;
        MainHue = 0;
        MainDistance = 0;
        MainBrightness = 1f;

        ShadowR = ShadowG = ShadowB = 0f;
        ShadowHue = 0;
        ShadowDistance = 0;
        ShadowBrightness = 1f;

        ShadowType = 0;
        ColorName = "none";

        VisorR = VisorG = VisorB = 0f;
    }
}

[Serializable]
public sealed class OutfitFile
{
    [JsonSerializableField]
    public List<OutfitPreset> Slots = [];
}

public static class OutfitPresetStore
{
    private static OutfitFile? file;

    public static string ConfigPath =>
        Path.Combine(Application.persistentDataPath, "BetterNebulaCosmic.json");

    private static string LegacyConfigPath =>
        Path.Combine(Application.persistentDataPath, "FinerNebulaCosmic.json");

    public static List<OutfitPreset> Slots
    {
        get
        {
            EnsureLoaded();
            return file!.Slots;
        }
    }

    private static void EnsureLoaded()
    {
        if (file != null) return;

        try
        {
            string sourcePath = File.Exists(ConfigPath)
                ? ConfigPath
                : File.Exists(LegacyConfigPath)
                    ? LegacyConfigPath
                    : ConfigPath;

            file = File.Exists(sourcePath)
                ? JsonStructure.Deserialize<OutfitFile>(File.ReadAllText(sourcePath))
                : new OutfitFile();

            if (sourcePath == LegacyConfigPath)
                migrateLegacy = true;
        }
        catch
        {
            file = new OutfitFile();
        }

        file ??= new OutfitFile();
        file.Slots ??= [];

        while (file.Slots.Count < 6)
            file.Slots.Add(new OutfitPreset());

        if (file.Slots.Count > 6)
            file.Slots.RemoveRange(6, file.Slots.Count - 6);

        if (migrateLegacy) Save();
    }

    private static bool migrateLegacy;

    public static void Save()
    {
        EnsureLoaded();

        try
        {
            string? directory = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(ConfigPath, file!.Serialize());
        }
        catch
        {
        }
    }
}

public static class OutfitPresetCapture
{
    public static void Capture(OutfitPreset preset)
    {
        var data = DataManager.Player.Customization;
        preset.ColorId = data.Color;
        preset.Hat = data.Hat ?? "";
        preset.Visor = data.Visor ?? "";
        preset.Skin = data.Skin ?? "";
        preset.Pet = data.Pet ?? "";
        preset.NamePlate = data.NamePlate ?? "";

        var color = DynamicPalette.MyColor;
        color.GetMainParam(out byte mainHue, out byte mainDistance, out float mainBrightness);
        color.GetShadowParam(out byte shadowHue, out byte shadowDistance, out float shadowBrightness);

        preset.MainHue = mainHue;
        preset.MainDistance = mainDistance;
        preset.MainBrightness = mainBrightness;
        preset.MainR = color.MainColor.R;
        preset.MainG = color.MainColor.G;
        preset.MainB = color.MainColor.B;

        preset.ShadowHue = shadowHue;
        preset.ShadowDistance = shadowDistance;
        preset.ShadowBrightness = shadowBrightness;
        preset.ShadowR = color.ShadowColor.R;
        preset.ShadowG = color.ShadowColor.G;
        preset.ShadowB = color.ShadowColor.B;

        preset.ShadowType = color.GetShadowPattern();
        preset.ColorName = color.Name;

        var visor = DynamicPalette.MyVisorColor.ToColor(DynamicPalette.VanillaVisorColor);
        preset.VisorR = visor.R;
        preset.VisorG = visor.G;
        preset.VisorB = visor.B;

        preset.HasOutfit = true;
    }

    public static void Apply(OutfitPreset preset)
    {
        var data = DataManager.Player.Customization;
        data.Color = (byte)preset.ColorId;
        data.Hat = preset.Hat;
        data.Visor = preset.Visor;
        data.Skin = preset.Skin;
        data.Pet = preset.Pet;
        data.NamePlate = preset.NamePlate;

        var main = new Virial.Color(preset.MainR, preset.MainG, preset.MainB);
        var shadow = new Virial.Color(preset.ShadowR, preset.ShadowG, preset.ShadowB);
        var visor = new Virial.Color(preset.VisorR, preset.VisorG, preset.VisorB);

        DynamicPalette.MyColor.RestoreColor(
            main,
            shadow,
            (byte)preset.ShadowType,
            ((byte)preset.MainHue, (byte)preset.MainDistance, preset.MainBrightness),
            ((byte)preset.ShadowHue, (byte)preset.ShadowDistance, preset.ShadowBrightness),
            preset.ColorName);

        DynamicPalette.MyVisorColor.Edit(visor);

        var local = PlayerControl.LocalPlayer;
        if (local != null)
        {
            local.SetHat(preset.Hat, preset.ColorId);
            local.SetVisor(preset.Visor, preset.ColorId);
            local.SetSkin(preset.Skin, preset.ColorId);
            local.SetPet(preset.Pet, preset.ColorId);
            local.SetNamePlate(preset.NamePlate);
            local.cosmetics.SetBodyColor(preset.ColorId);

            DynamicPalette.PlayerColors[local.PlayerId] = main;
            DynamicPalette.ShadowColors[local.PlayerId] = shadow;
            DynamicPalette.VisorColors[local.PlayerId] = visor;

            ApplyMaterials(local.cosmetics.gameObject, main, shadow, visor);

            if (AmongUsClient.Instance != null && AmongUsClient.Instance.IsInGame)
                DynamicPalette.RpcShareMyColor();
        }

        var preview = PlayerCustomizationMenu.Instance != null
            ? PlayerCustomizationMenu.Instance.PreviewArea
            : null;

        if (preview != null)
            ApplyToPoolable(preview, preset);
    }

    internal static void ApplyMaterials(GameObject root, Virial.Color main, Virial.Color shadow, Virial.Color visor)
    {
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            try
            {
                AmongUsUtil.SetPlayerMaterial(renderer, main, shadow, visor);
            }
            catch
            {
            }
        }
    }

    internal static void ApplyToCosmetics(CosmeticsLayer cosmetics, OutfitPreset preset)
    {
        cosmetics.SetBodyColor(preset.ColorId);
        cosmetics.SetSkin(preset.Skin, preset.ColorId);
        cosmetics.SetHat(preset.Hat, preset.ColorId);
        cosmetics.SetVisor(preset.Visor, preset.ColorId);

        if (!string.IsNullOrEmpty(preset.Pet))
        {
            var pet = DestroyableSingleton<HatManager>.Instance.GetPetById(preset.Pet);
            if (pet != null)
                cosmetics.SetPetIdle(pet, preset.ColorId, null);
        }
    }

    internal static void ApplyToPoolable(PoolablePlayer player, OutfitPreset preset)
    {
        player.SetBodyColor(preset.ColorId);
        player.SetSkin(preset.Skin, preset.ColorId);
        player.SetHat(preset.Hat, preset.ColorId);
        player.SetVisor(preset.Visor, preset.ColorId);

        if (!string.IsNullOrEmpty(preset.Pet))
        {
            var pet = DestroyableSingleton<HatManager>.Instance.GetPetById(preset.Pet);
            if (pet != null)
                player.SetPetIdle(pet, preset.ColorId);
        }

        var main = new Virial.Color(preset.MainR, preset.MainG, preset.MainB);
        var shadow = new Virial.Color(preset.ShadowR, preset.ShadowG, preset.ShadowB);
        var visor = new Virial.Color(preset.VisorR, preset.VisorG, preset.VisorB);
        ApplyMaterials(player.gameObject, main, shadow, visor);
    }
}
