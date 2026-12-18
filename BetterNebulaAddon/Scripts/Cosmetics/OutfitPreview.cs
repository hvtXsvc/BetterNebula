using Nebula;
using Nebula.Behavior;
using Nebula.Utilities;
using UnityEngine;

namespace BetterNebula.Scripts.Cosmetics;

internal static class OutfitPreview
{
    public static PlayerDisplay? Create(Transform parent, Vector3 localPosition, float scale, OutfitPreset? preset)
    {
        try
        {
            var display = VanillaAsset.GetPlayerDisplay();
            display.transform.SetParent(parent, false);
            display.transform.localPosition = localPosition;
            display.transform.localScale = new Vector3(scale, scale, 1f);
            display.SetLayer(Nebula.Extensions.LayerExpansion.GetUILayer());
            display.UpdateFromDefault();

            if (preset != null && preset.HasOutfit)
            {
                OutfitPresetCapture.ApplyToCosmetics(display.Cosmetics, preset);

                var main = new Virial.Color(preset.MainR, preset.MainG, preset.MainB);
                var shadow = new Virial.Color(preset.ShadowR, preset.ShadowG, preset.ShadowB);
                var visor = new Virial.Color(preset.VisorR, preset.VisorG, preset.VisorB);
                OutfitPresetCapture.ApplyMaterials(display.gameObject, main, shadow, visor);
            }
            else
            {
                display.Cosmetics.SetBodyColor(0);
            }

            return display;
        }
        catch
        {
            return null;
        }
    }
}
