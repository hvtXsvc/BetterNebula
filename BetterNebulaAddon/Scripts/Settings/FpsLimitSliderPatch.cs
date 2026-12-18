using System;
using System.IO;
using AmongUs.Data;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using Nebula.Modules;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace BetterNebula.Scripts.Patches;

[Serializable]
public sealed class FpsLimitConfigFile
{
    [JsonSerializableField]
    public bool Enabled;

    [JsonSerializableField]
    public int TargetFps = -1;
}

public sealed class FpsLimitEnforcerBehaviour : MonoBehaviour
{
    private static FpsLimitEnforcerBehaviour? instance;
    internal static void EnsureInstalled()
    {
        if (instance != null) return;
        try
        {
            var go = new GameObject("BetterNebula_FpsLimitEnforcer");
            UnityEngine.Object.DontDestroyOnLoad(go);
            instance = go.AddComponent<FpsLimitEnforcerBehaviour>();
        }
        catch
        {
        }
    }

    private void LateUpdate()
    {
        FpsLimitStore.EnforceFrameRate();
    }
}

internal static class FpsLimitStore
{
    internal static readonly int[] Presets = { 30, 60, 75, 90, 120, 144, 165, 180, 240, 300, 360, -1 };

    private static FpsLimitConfigFile? config;

    private static string ConfigPath =>
        Path.Combine(Application.persistentDataPath, "BetterNebulaFpsLimit.json");

    private static void EnsureLoaded()
    {
        if (config != null) return;
        try
        {
            config = File.Exists(ConfigPath)
                ? JsonStructure.Deserialize<FpsLimitConfigFile>(File.ReadAllText(ConfigPath))
                : new FpsLimitConfigFile();
        }
        catch
        {
            config = new FpsLimitConfigFile();
        }
        config ??= new FpsLimitConfigFile();
    }

    internal static int CurrentIndex()
    {
        EnsureLoaded();
        int fps = config!.Enabled ? config.TargetFps : Application.targetFrameRate;
        if (fps <= 0) return Presets.Length - 1;

        int bestIdx = 0;
        int bestDiff = int.MaxValue;
        for (int i = 0; i < Presets.Length - 1; i++)
        {
            int diff = Math.Abs(Presets[i] - fps);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    internal static void SetIndex(int index)
    {
        EnsureLoaded();
        index = Mathf.Clamp(index, 0, Presets.Length - 1);
        config!.Enabled = true;
        config.TargetFps = Presets[index];
        Save();
        FpsLimitEnforcerBehaviour.EnsureInstalled();
        EnforceFrameRate();
    }

    internal static void ApplyIfConfigured()
    {
        FpsLimitEnforcerBehaviour.EnsureInstalled();
        EnforceFrameRate();
    }

    internal static void EnforceFrameRate()
    {
        EnsureLoaded();
        if (!config!.Enabled) return;

        try
        {
            bool vsyncOn = DataManager.Settings != null &&
                           DataManager.Settings.Video != null &&
                           DataManager.Settings.Video.VSync;

            if (!vsyncOn && QualitySettings.vSyncCount != 0)
            {
                QualitySettings.vSyncCount = 0;
            }

            int desired = config.TargetFps;
            if (Application.targetFrameRate != desired)
            {
                Application.targetFrameRate = desired;
            }
        }
        catch
        {
        }
    }

    private static void Save()
    {
        EnsureLoaded();
        try
        {
            string? dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, config!.Serialize());
        }
        catch
        {
        }
    }

    internal static string TitleLabel()
    {
        try
        {
            string t = Language.Translate("ui.graphics.fpsLimit");
            if (!string.IsNullOrEmpty(t) && !t.StartsWith("*")) return t;
        }
        catch
        {
        }
        return "FPS上限";
    }

    internal static string FormatPreset(int index)
    {
        index = Mathf.Clamp(index, 0, Presets.Length - 1);
        int fps = Presets[index];
        if (fps <= 0)
        {
            try
            {
                string t = Language.Translate("ui.graphics.fpsUnlimited");
                if (!string.IsNullOrEmpty(t) && !t.StartsWith("*")) return t;
            }
            catch
            {
            }
            return "无限制";
        }
        return fps + " FPS";
    }
}

internal static class FpsLimitSliderUI
{
    private const string SliderName = "BN_FpsSlider";
    private const string DisplayName = "BN_FpsDisplay";

    private const float ResShiftY = 0.18f;
    private const float FpsRowGapY = 0.78f;
    private const float ButtonsShiftY = -0.68f;

    private static int layoutInstanceId;
    private static Vector3 baseSliderPos;
    private static Vector3 baseDisplayPos;
    private static bool hasFullscreenBase;
    private static Vector3 baseFullscreenPos;
    private static bool hasVSyncBase;
    private static Vector3 baseVSyncPos;
    private static bool hasScreenshakeBase;
    private static Vector3 baseScreenshakePos;

    private static int currentIdx = -1;

    private static void CaptureBaseLayoutIfNeeded(ResolutionSlider res)
    {
        int id = res.GetInstanceID();
        if (id == layoutInstanceId) return;

        layoutInstanceId = id;
        baseSliderPos = res.slider.transform.localPosition;
        baseDisplayPos = res.Display.transform.localPosition;

        hasFullscreenBase = res.Fullscreen != null;
        if (hasFullscreenBase) baseFullscreenPos = res.Fullscreen!.transform.localPosition;

        hasVSyncBase = res.VSync != null;
        if (hasVSyncBase) baseVSyncPos = res.VSync!.transform.localPosition;

        hasScreenshakeBase = res.Screenshake != null;
        if (hasScreenshakeBase) baseScreenshakePos = res.Screenshake!.transform.localPosition;
    }

    private static void ApplyLayoutShifts(ResolutionSlider res, bool displayIsChildOfSlider)
    {
        res.slider.transform.localPosition = new Vector3(baseSliderPos.x, baseSliderPos.y + ResShiftY, baseSliderPos.z);

        if (!displayIsChildOfSlider)
        {
            res.Display.transform.localPosition = new Vector3(baseDisplayPos.x, baseDisplayPos.y + ResShiftY, baseDisplayPos.z);
        }

        if (hasFullscreenBase && res.Fullscreen != null)
            res.Fullscreen.transform.localPosition = new Vector3(baseFullscreenPos.x, baseFullscreenPos.y + ButtonsShiftY, baseFullscreenPos.z);

        if (hasVSyncBase && res.VSync != null)
            res.VSync.transform.localPosition = new Vector3(baseVSyncPos.x, baseVSyncPos.y + ButtonsShiftY, baseVSyncPos.z);

        if (hasScreenshakeBase && res.Screenshake != null)
            res.Screenshake.transform.localPosition = new Vector3(baseScreenshakePos.x, baseScreenshakePos.y + ButtonsShiftY, baseScreenshakePos.z);
    }

    private static string GetRelativePath(Transform root, Transform descendant)
    {
        var parts = new List<string>();
        Transform? cur = descendant;
        while (cur != null && cur != root)
        {
            parts.Add(cur.name);
            cur = cur.parent;
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static Transform? FindDescendant(Transform root, string name)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == name) return child;
            Transform? nested = FindDescendant(child, name);
            if (nested != null) return nested;
        }
        return null;
    }

    private static bool IsSameOrChild(Transform target, Transform? excludeRoot)
    {
        if (excludeRoot == null) return false;
        return target.GetInstanceID() == excludeRoot.GetInstanceID() || target.IsChildOf(excludeRoot);
    }

    private static void StripTranslators(GameObject root)
    {
        var translators = root.GetComponentsInChildren<TextTranslatorTMP>(true);
        for (int i = 0; i < translators.Length; i++)
        {
            if (translators[i] != null)
            {
                translators[i].enabled = false;
                UnityEngine.Object.DestroyImmediate(translators[i]);
            }
        }
    }

    private static void SetSliderTitle(SlideBar slider, TextMeshPro? excludeDisplay, string title)
    {
        if (slider == null) return;
        StripTranslators(slider.gameObject);

        Transform? excludeTr = excludeDisplay != null ? excludeDisplay.transform : null;

        if (slider.Title != null && !IsSameOrChild(slider.Title.transform, excludeTr))
        {
            slider.Title.text = title;
        }

        var texts = slider.GetComponentsInChildren<TextMeshPro>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            TextMeshPro? tmp = texts[i];
            if (tmp == null) continue;
            if (IsSameOrChild(tmp.transform, excludeTr)) continue;
            tmp.text = title;
        }
    }

    internal static void EnsureAndRefresh(ResolutionSlider res)
    {
        if (res == null || res.slider == null || res.Display == null) return;

        try
        {
            Transform parent = res.slider.transform.parent;
            Transform displayParent = res.Display.transform.parent;
            if (parent == null || displayParent == null) return;

            bool displayIsChildOfSlider = res.Display.transform.IsChildOf(res.slider.transform);

            CaptureBaseLayoutIfNeeded(res);
            ApplyLayoutShifts(res, displayIsChildOfSlider);

            Transform? existingSliderTr = parent.Find(SliderName);
            Transform? existingDisplayTr = displayIsChildOfSlider
                ? (existingSliderTr != null ? FindDescendant(existingSliderTr, DisplayName) : null)
                : displayParent.Find(DisplayName);

            SlideBar fpsSlider;
            TextMeshPro fpsDisplay;

            float fpsSliderY = baseSliderPos.y + ResShiftY - FpsRowGapY;
            float fpsDisplayY = baseDisplayPos.y + ResShiftY - FpsRowGapY;

            if (existingSliderTr == null || existingDisplayTr == null)
            {
                if (existingSliderTr != null) UnityEngine.Object.DestroyImmediate(existingSliderTr.gameObject);
                if (!displayIsChildOfSlider && existingDisplayTr != null) UnityEngine.Object.DestroyImmediate(existingDisplayTr.gameObject);

                fpsSlider = UnityEngine.Object.Instantiate(res.slider, parent);
                fpsSlider.name = SliderName;
                fpsSlider.transform.localScale = res.slider.transform.localScale;
                fpsSlider.sliderSegmentIncrement = 1f / (FpsLimitStore.Presets.Length - 1);

                TextMeshPro? createdDisplay;
                if (displayIsChildOfSlider)
                {
                    string relPath = GetRelativePath(res.slider.transform, res.Display.transform);
                    Transform? clonedDisplayTr = !string.IsNullOrEmpty(relPath) ? fpsSlider.transform.Find(relPath) : null;
                    if (clonedDisplayTr != null)
                    {
                        clonedDisplayTr.name = DisplayName;
                        createdDisplay = clonedDisplayTr.GetComponent<TextMeshPro>();
                    }
                    else
                    {
                        createdDisplay = UnityEngine.Object.Instantiate(res.Display, fpsSlider.transform);
                        createdDisplay.name = DisplayName;
                        createdDisplay.transform.localScale = res.Display.transform.localScale;
                    }
                }
                else
                {
                    createdDisplay = UnityEngine.Object.Instantiate(res.Display, displayParent);
                    createdDisplay.name = DisplayName;
                    createdDisplay.transform.localScale = res.Display.transform.localScale;
                }

                if (createdDisplay == null) return;
                fpsDisplay = createdDisplay;
                StripTranslators(fpsDisplay.gameObject);

                fpsSlider.OnValueChange = new UnityEvent();
                fpsSlider.OnValueChange.AddListener((UnityAction)(() => OnSliderChanged(fpsSlider, fpsDisplay)));
            }
            else
            {
                fpsSlider = existingSliderTr.GetComponent<SlideBar>();
                fpsDisplay = existingDisplayTr.GetComponent<TextMeshPro>();
                if (fpsSlider == null || fpsDisplay == null) return;
            }

            fpsSlider.transform.localPosition = new Vector3(baseSliderPos.x, fpsSliderY, baseSliderPos.z);
            if (!displayIsChildOfSlider)
            {
                fpsDisplay.transform.localPosition = new Vector3(baseDisplayPos.x, fpsDisplayY, baseDisplayPos.z);
            }

            SetSliderTitle(fpsSlider, fpsDisplay, FpsLimitStore.TitleLabel());

            currentIdx = FpsLimitStore.CurrentIndex();
            float normalized = (float)currentIdx / (FpsLimitStore.Presets.Length - 1);
            fpsSlider.SetValue(normalized);
            fpsDisplay.text = FpsLimitStore.FormatPreset(currentIdx);
        }
        catch
        {
        }
    }

    private static void OnSliderChanged(SlideBar slider, TextMeshPro display)
    {
        if (slider == null || display == null) return;
        int maxIdx = FpsLimitStore.Presets.Length - 1;
        int idx = Mathf.Clamp(Mathf.RoundToInt(slider.Value * maxIdx), 0, maxIdx);
        float snapped = (float)idx / maxIdx;

        if (Mathf.Abs(slider.Value - snapped) > 0.0001f)
        {
            slider.SetValue(snapped);
        }

        if (idx != currentIdx)
        {
            currentIdx = idx;
            display.text = FpsLimitStore.FormatPreset(idx);
            FpsLimitStore.SetIndex(idx);
        }
    }
}

[HarmonyPatch(typeof(ResolutionSlider), nameof(ResolutionSlider.OnEnable))]
public static class FpsLimitResolutionOnEnablePatch
{
    [HarmonyPostfix]
    public static void Postfix(ResolutionSlider __instance)
    {
        FpsLimitStore.ApplyIfConfigured();
        FpsLimitSliderUI.EnsureAndRefresh(__instance);
    }
}

[HarmonyPatch(typeof(ResolutionSlider), nameof(ResolutionSlider.SaveChange))]
public static class FpsLimitResolutionSavePatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        FpsLimitStore.ApplyIfConfigured();
    }
}

[HarmonyPatch(typeof(ResolutionSlider), nameof(ResolutionSlider.ToggleVSync))]
public static class FpsLimitResolutionVSyncPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        FpsLimitStore.ApplyIfConfigured();
    }
}

[HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start))]
public static class FpsLimitStartupPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        FpsLimitStore.ApplyIfConfigured();
    }
}
