using System;
using System.Collections.Generic;
using System.IO;
using AmongUs.Data;
using BetterNebula.Scripts.Cosmetics;
using HarmonyLib;
using Nebula.Modules.Cosmetics;
using Nebula.Utilities;
using UnityEngine;
using UnityEngine.Events;

namespace BetterNebula.Scripts.Patches;

[Serializable]
public sealed class ColorSlotOutfit
{
    [JsonSerializableField]
    public bool HasOutfit;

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
}

[Serializable]
public sealed class ColorSlotOutfitFile
{
    [JsonSerializableField]
    public List<ColorSlotOutfit> Slots = [];
}

internal static class ColorSlotOutfitStore
{
    private const int SlotCount = 5;
    private static ColorSlotOutfitFile? file;

    public static string ConfigPath =>
        Path.Combine(Application.persistentDataPath, "BetterNebulaColorSlotOutfits.json");

    public static List<ColorSlotOutfit> Slots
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
            file = File.Exists(ConfigPath)
                ? JsonStructure.Deserialize<ColorSlotOutfitFile>(File.ReadAllText(ConfigPath))
                : new ColorSlotOutfitFile();
        }
        catch
        {
            file = new ColorSlotOutfitFile();
        }

        file ??= new ColorSlotOutfitFile();
        file.Slots ??= [];

        while (file.Slots.Count < SlotCount)
            file.Slots.Add(new ColorSlotOutfit());

        if (file.Slots.Count > SlotCount)
            file.Slots.RemoveRange(SlotCount, file.Slots.Count - SlotCount);
    }

    public static void Save()
    {
        EnsureLoaded();
        try
        {
            string? dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, file!.Serialize());
        }
        catch
        {
        }
    }

    public static void CaptureSlot(int index)
    {
        if (index < 0 || index >= SlotCount) return;
        try
        {
            var data = DataManager.Player.Customization;
            var slot = Slots[index];
            slot.Hat = data.Hat ?? "";
            slot.Visor = data.Visor ?? "";
            slot.Skin = data.Skin ?? "";
            slot.Pet = data.Pet ?? "";
            slot.NamePlate = data.NamePlate ?? "";
            slot.HasOutfit = true;
            Save();
        }
        catch
        {
        }
    }

    public static void ApplySlot(int index, NebulaPlayerTab tab)
    {
        if (index < 0 || index >= SlotCount) return;
        var slot = Slots[index];
        if (!slot.HasOutfit) return;

        try
        {
            var data = DataManager.Player.Customization;
            data.Hat = slot.Hat ?? "";
            data.Visor = slot.Visor ?? "";
            data.Skin = slot.Skin ?? "";
            data.Pet = slot.Pet ?? "";
            data.NamePlate = slot.NamePlate ?? "";
            DataManager.Player.Save();

            var local = PlayerControl.LocalPlayer;
            if (local != null)
            {
                int colorId = local.CurrentOutfit != null ? local.CurrentOutfit.ColorId : local.PlayerId;
                local.SetHat(data.Hat, colorId);
                local.SetVisor(data.Visor, colorId);
                local.SetSkin(data.Skin, colorId);
                local.SetPet(data.Pet, colorId);
                local.SetNamePlate(data.NamePlate);

                var main = DynamicPalette.MyColor.MainColor;
                var shadow = DynamicPalette.MyColor.ShadowColor;
                var visor = DynamicPalette.MyVisorColor.ToColor(DynamicPalette.VanillaVisorColor);
                OutfitPresetCapture.ApplyMaterials(local.cosmetics.gameObject, main, shadow, visor);
            }

            ApplyToPreview(
                tab,
                data.Hat,
                data.Visor,
                data.Skin,
                data.Pet,
                DynamicPalette.MyColor.MainColor,
                DynamicPalette.MyColor.ShadowColor,
                DynamicPalette.MyVisorColor.ToColor(DynamicPalette.VanillaVisorColor));
        }
        catch
        {
        }
    }

    public static void PreviewSlot(int index, NebulaPlayerTab tab)
    {
        if (index < 0 || index >= SlotCount) return;
        var slot = Slots[index];
        if (!slot.HasOutfit) return;

        try
        {
            var saved = DynamicPalette.SavedColor[index];
            ApplyToPreview(
                tab,
                slot.Hat,
                slot.Visor,
                slot.Skin,
                slot.Pet,
                saved.color.MainColor,
                saved.color.ShadowColor,
                saved.visorColor.ToColor(DynamicPalette.VanillaVisorColor));
        }
        catch
        {
        }
    }

    public static void RestoreCurrentPreview(NebulaPlayerTab tab)
    {
        try
        {
            var data = DataManager.Player.Customization;
            ApplyToPreview(
                tab,
                data.Hat ?? "",
                data.Visor ?? "",
                data.Skin ?? "",
                data.Pet ?? "",
                DynamicPalette.MyColor.MainColor,
                DynamicPalette.MyColor.ShadowColor,
                DynamicPalette.MyVisorColor.ToColor(DynamicPalette.VanillaVisorColor));
        }
        catch
        {
        }
    }

    private static void ApplyToPreview(
        NebulaPlayerTab tab,
        string hat,
        string visor,
        string skin,
        string petId,
        Virial.Color main,
        Virial.Color shadow,
        Virial.Color visorColor)
    {
        PoolablePlayer? preview = null;
        if (tab != null && tab.playerTab != null)
            preview = tab.playerTab.PlayerPreview;
        if (preview == null && PlayerCustomizationMenu.Instance != null)
            preview = PlayerCustomizationMenu.Instance.PreviewArea;
        if (preview == null) return;

        int previewColorId = NebulaPlayerTab.PreviewColorId;
        preview.SetBodyColor(previewColorId);
        preview.SetSkin(skin ?? "", previewColorId);
        preview.SetHat(hat ?? "", previewColorId);
        preview.SetVisor(visor ?? "", previewColorId);

        string resolvedPet = string.IsNullOrEmpty(petId) ? PetData.EmptyId : petId;
        var pet = DestroyableSingleton<HatManager>.Instance.GetPetById(resolvedPet);
        if (pet != null)
            preview.SetPetIdle(pet, previewColorId);

        OutfitPresetCapture.ApplyMaterials(preview.gameObject, main, shadow, visorColor);
    }
}

[HarmonyPatch(typeof(NebulaPlayerTab), nameof(NebulaPlayerTab.Start))]
public static class NebulaPlayerTabColorSlotOutfitPatch
{
    [HarmonyPostfix]
    public static void Postfix(NebulaPlayerTab __instance)
    {
        if (__instance == null) return;

        try
        {
            Transform root = __instance.transform;
            int slotIndex = 0;
            for (int i = 0; i < root.childCount && slotIndex < 5; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null || child.name != "SavedColor") continue;

                int idx = slotIndex++;
                if (child.Find("BN_OutfitHooked") != null) continue;

                var marker = new GameObject("BN_OutfitHooked");
                marker.transform.SetParent(child, false);

                var loadBtn = child.GetComponent<PassiveButton>();
                if (loadBtn != null)
                {
                    loadBtn.OnClick.AddListener((UnityAction)(() => ColorSlotOutfitStore.ApplySlot(idx, __instance)));
                    loadBtn.OnMouseOver.AddListener((UnityAction)(() => ColorSlotOutfitStore.PreviewSlot(idx, __instance)));
                    loadBtn.OnMouseOut.AddListener((UnityAction)(() => ColorSlotOutfitStore.RestoreCurrentPreview(__instance)));
                }

                Transform? saveTr = child.Find("SaveButton");
                var saveBtn = saveTr != null ? saveTr.GetComponent<PassiveButton>() : null;
                if (saveBtn != null)
                {
                    saveBtn.OnClick.AddListener((UnityAction)(() => ColorSlotOutfitStore.CaptureSlot(idx)));
                }
            }
        }
        catch
        {
        }
    }
}
