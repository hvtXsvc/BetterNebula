using System;
using BetterNebula.Settings;
using HarmonyLib;
using Nebula;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using VColor = Virial.Color;

namespace BetterNebula.Scripts.Patches;

public static class OptionsMenuTracker
{
    private const string EntryButtonName = "BN_BetterNebulaSettingsBtn";

    private static OptionsMenuBehaviour? activeMenu;
    private static bool hasBgSorting;
    private static int bgSortingLayerId;
    private static int bgSortingOrder;

    public static bool IsOpen
    {
        get
        {
            try
            {
                if (activeMenu != null && activeMenu.gameObject != null && activeMenu.gameObject.activeInHierarchy)
                    return true;
                if (HudManager.InstanceExists && HudManager.Instance.GameMenu != null && HudManager.Instance.GameMenu.IsOpen)
                {
                    activeMenu = HudManager.Instance.GameMenu;
                    CacheBackgroundSorting(activeMenu);
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }
    }

    public static bool TryGetBackgroundSorting(out int sortingLayerId, out int sortingOrder)
    {
        if (IsOpen && activeMenu != null)
        {
            if (!hasBgSorting) CacheBackgroundSorting(activeMenu);
            if (hasBgSorting)
            {
                sortingLayerId = bgSortingLayerId;
                sortingOrder = bgSortingOrder;
                return true;
            }
        }
        sortingLayerId = 0;
        sortingOrder = 0;
        return false;
    }

    internal static void Register(OptionsMenuBehaviour menu)
    {
        if (menu == null) return;
        activeMenu = menu;
        hasBgSorting = false;
        CacheBackgroundSorting(menu);
    }

    internal static void OnClosed(OptionsMenuBehaviour menu)
    {
        if (activeMenu == menu)
        {
            hasBgSorting = false;
        }
        if (BetterNebulaSettingsPage.IsOpen)
        {
            BetterNebulaSettingsPage.Close();
        }
    }

    private static void CacheBackgroundSorting(OptionsMenuBehaviour menu)
    {
        if (menu == null) return;
        try
        {
            SpriteRenderer? bg = menu.Background;
            if (bg == null)
            {
                Transform? bgTr = menu.transform.Find("Background");
                if (bgTr != null) bg = bgTr.GetComponent<SpriteRenderer>();
            }
            if (bg != null)
            {
                bgSortingLayerId = bg.sortingLayerID;
                bgSortingOrder = bg.sortingOrder;
                hasBgSorting = true;
            }
        }
        catch
        {
        }
    }

    internal static void EnsureEntryButton(OptionsMenuBehaviour menu)
    {
        if (menu == null) return;
        try
        {
            Transform? nebulaTab = menu.transform.Find("NebulaTab");
            if (nebulaTab == null) return;

            Vector2 btnSize = new(1.70f, 0.40f);
            float btnY = -2.28f;
            float btnZ = -10f;
            int sortLayer = 0;
            int sortOrder = 0;
            int btnLayer = 5;
            bool foundBottomRow = false;

            float lowestY = float.MaxValue;
            SpriteRenderer? lowestSr = null;
            var renderers = nebulaTab.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var sr = renderers[i];
                if (sr == null) continue;
                if (sr.gameObject.name == EntryButtonName) continue;
                if (sr.GetComponent<PassiveButton>() == null) continue;

                Vector3 localInTab = nebulaTab.InverseTransformPoint(sr.transform.position);
                if (localInTab.y < lowestY)
                {
                    lowestY = localInTab.y;
                    lowestSr = sr;
                }
            }

            if (lowestSr != null)
            {
                foundBottomRow = true;
                if (lowestSr.size.x > 0.5f && lowestSr.size.y > 0.15f)
                {
                    btnSize = lowestSr.size;
                }
                Vector3 localPos = nebulaTab.InverseTransformPoint(lowestSr.transform.position);
                float gap = Mathf.Max(btnSize.y + 0.08f, 0.50f);
                btnY = localPos.y - gap;
                btnZ = localPos.z;
                btnLayer = lowestSr.gameObject.layer;

                var refSg = lowestSr.GetComponent<SortingGroup>();
                if (refSg != null)
                {
                    sortLayer = refSg.sortingLayerID;
                    sortOrder = refSg.sortingOrder;
                }
                else
                {
                    sortLayer = lowestSr.sortingLayerID;
                    sortOrder = lowestSr.sortingOrder;
                }
            }

            Transform? existing = nebulaTab.Find(EntryButtonName);
            GameObject go;
            SpriteRenderer btnSr;
            BoxCollider2D col;
            SortingGroup sg;
            TextMeshPro label;

            if (existing == null)
            {
                go = new GameObject(EntryButtonName);
                go.layer = btnLayer;
                go.transform.SetParent(nebulaTab, false);
                go.transform.localScale = Vector3.one;

                btnSr = go.AddComponent<SpriteRenderer>();
                btnSr.sprite = VanillaAsset.TextButtonSprite;
                btnSr.drawMode = SpriteDrawMode.Sliced;
                btnSr.tileMode = SpriteTileMode.Continuous;
                btnSr.color = Color.white;
                btnSr.sortingOrder = 0;

                sg = go.AddComponent<SortingGroup>();

                col = go.AddComponent<BoxCollider2D>();
                col.isTrigger = true;

                label = UnityEngine.Object.Instantiate(VanillaAsset.StandardTextPrefab, go.transform);
                label.gameObject.layer = btnLayer;
                label.transform.localPosition = new Vector3(0f, 0f, -0.1f);
                label.alignment = TextAlignmentOptions.Center;
                label.fontStyle = FontStyles.Bold;
                label.enableAutoSizing = true;
                label.fontSizeMin = 0.9f;
                label.fontSizeMax = 1.55f;
                label.fontSize = 1.45f;
                label.enableWordWrapping = false;
                label.color = Color.white;
                label.sortingOrder = 15;
                label.text = "更好的星云舰";

                var passive = go.SetUpButton(withSound: true, btnSr, new VColor(1f, 1f, 1f, 1f));
                passive.OnClick.AddListener((UnityAction)(() =>
                {
                    BetterNebulaSettingsPage.Toggle();
                }));
            }
            else
            {
                go = existing.gameObject;
                go.layer = btnLayer;
                btnSr = go.GetComponent<SpriteRenderer>();
                col = go.GetComponent<BoxCollider2D>();
                sg = go.GetComponent<SortingGroup>() ?? go.AddComponent<SortingGroup>();
                label = go.GetComponentInChildren<TextMeshPro>(true);
            }

            go.transform.localPosition = new Vector3(0f, btnY, btnZ);

            if (sg != null && foundBottomRow)
            {
                sg.sortingLayerID = sortLayer;
                sg.sortingOrder = sortOrder;
            }

            if (btnSr != null)
            {
                btnSr.size = btnSize;
                btnSr.sortingOrder = 0;
            }

            if (col != null)
            {
                col.size = btnSize;
            }

            if (label != null)
            {
                label.gameObject.layer = btnLayer;
                label.rectTransform.sizeDelta = new Vector2(Mathf.Max(0.4f, btnSize.x - 0.16f), Mathf.Max(0.2f, btnSize.y - 0.06f));
                label.sortingOrder = 15;
            }
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.Start))]
public static class OptionsMenuStartSettingsPatch
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(OptionsMenuBehaviour __instance)
    {
        OptionsMenuTracker.Register(__instance);
        OptionsMenuTracker.EnsureEntryButton(__instance);
    }
}

[HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.OpenTabGroup), typeof(int))]
public static class OptionsMenuOpenTabSettingsPatch
{
    [HarmonyPostfix]
    public static void Postfix(OptionsMenuBehaviour __instance)
    {
        OptionsMenuTracker.Register(__instance);
        OptionsMenuTracker.EnsureEntryButton(__instance);
    }
}

[HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.Update))]
public static class OptionsMenuUpdateEscapePatch
{
    [HarmonyPrefix]
    public static bool Prefix(OptionsMenuBehaviour __instance)
    {
        if (BetterNebulaSettingsPage.IsOpen && Input.GetKeyUp(KeyCode.Escape))
        {
            BetterNebulaSettingsPage.Close();
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(OptionsMenuBehaviour), nameof(OptionsMenuBehaviour.OnDisable))]
public static class OptionsMenuCloseSettingsPatch
{
    [HarmonyPostfix]
    public static void Postfix(OptionsMenuBehaviour __instance)
    {
        OptionsMenuTracker.OnClosed(__instance);
    }
}
