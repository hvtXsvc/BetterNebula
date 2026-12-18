using HarmonyLib;
using Nebula.Modules;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BetterNebula.Scripts.Patches;

internal static class CancelStartGameHelper
{
    private static readonly Color InactiveFillColor = new(1f, 0.02f, 0.02f, 1f);
    private static readonly Color InactiveShineColor = new(1f, 0.85f, 0.74f, 0.44f);
    private static readonly Color ActiveFillColor = new(1f, 0.42f, 0.40f, 1f);
    private static readonly Color ActiveShineColor = new(1f, 0.95f, 0.92f, 0.50f);

    private static int managerId;
    private static PassiveButton? cancelButton;
    private static Vector3 gameStartTextBasePos;
    private static bool hasBasePos;

    private static string CancelLabel()
    {
        try
        {
            string translated = Language.Translate("ui.start.cancel");
            if (!string.IsNullOrEmpty(translated) && !translated.StartsWith("*"))
                return translated;
        }
        catch
        {
        }
        return "取消";
    }

    private static void StyleButtonLayer(GameObject? layerObj, Color fillColor, Color shineColor)
    {
        if (layerObj == null) return;

        Transform layerTr = layerObj.transform;
        Vector3 lp = layerTr.localPosition;
        layerTr.localPosition = new Vector3(lp.x, lp.y, 0.6f);
        layerTr.localScale = new Vector3(0.985f, 0.97f, 1f);

        SpriteRenderer? sr = layerObj.GetComponent<SpriteRenderer>();
        if (sr != null) sr.color = fillColor;

        Transform? shine = layerTr.Find("Shine");
        if (shine != null)
        {
            shine.gameObject.SetActive(true);
            Vector3 sp = shine.localPosition;
            shine.localPosition = new Vector3(sp.x, sp.y, -0.2f);
            SpriteRenderer? shineSr = shine.GetComponent<SpriteRenderer>();
            if (shineSr != null) shineSr.color = shineColor;
        }

        Transform? icon = layerTr.Find("Icon");
        if (icon != null) icon.gameObject.SetActive(false);
    }

    internal static void EnsureSetup(GameStartManager gsm)
    {
        if (gsm == null || gsm.StartButton == null) return;
        int id = gsm.GetInstanceID();
        if (id == managerId && cancelButton != null) return;

        managerId = id;
        cancelButton = null;
        hasBasePos = false;

        try
        {
            if (gsm.GameStartText != null)
            {
                gameStartTextBasePos = gsm.GameStartText.transform.localPosition;
                hasBasePos = true;
            }

            Transform parent = gsm.StartButton.transform.parent != null
                ? gsm.StartButton.transform.parent
                : gsm.transform;

            var btn = UnityEngine.Object.Instantiate(gsm.StartButton, parent);
            btn.name = "CancelButton";

            Vector3 startPos = gsm.StartButton.transform.localPosition;
            btn.transform.localPosition = new Vector3(startPos.x - 0.01f, startPos.y, startPos.z);

            TextMeshPro? buttonText = btn.buttonText;
            if (buttonText != null)
            {
                var translator = buttonText.GetComponent<TextTranslatorTMP>();
                if (translator != null) UnityEngine.Object.Destroy(translator);
                buttonText.text = CancelLabel();
            }

            StyleButtonLayer(btn.inactiveSprites, InactiveFillColor, InactiveShineColor);
            StyleButtonLayer(btn.activeSprites, ActiveFillColor, ActiveShineColor);

            Transform? glyph = btn.transform.Find("StartButtonGlyph");
            if (glyph != null) glyph.gameObject.SetActive(false);

            btn.activeTextColor = Color.white;
            btn.inactiveTextColor = Color.white;
            btn.SetButtonEnableState(true);

            btn.OnClick = new Button.ButtonClickedEvent();
            btn.OnClick.AddListener((UnityAction)(() =>
            {
                try
                {
                    if (gsm != null && gsm.startState == GameStartManager.StartingStates.Countdown)
                    {
                        gsm.ResetStartState();
                    }
                }
                catch
                {
                }
            }));

            btn.gameObject.SetActive(false);
            cancelButton = btn;
        }
        catch
        {
        }
    }

    internal static void SyncState(GameStartManager gsm)
    {
        if (gsm == null || AmongUsClient.Instance == null) return;
        EnsureSetup(gsm);

        bool amHost = AmongUsClient.Instance.AmHost;
        bool counting = amHost && gsm.startState == GameStartManager.StartingStates.Countdown;

        try
        {
            if (cancelButton != null)
            {
                if (cancelButton.gameObject.activeSelf != counting)
                {
                    cancelButton.gameObject.SetActive(counting);
                }

                if (counting)
                {
                    cancelButton.SetButtonEnableState(true);
                    if (cancelButton.buttonText != null)
                    {
                        string label = CancelLabel();
                        if (cancelButton.buttonText.text != label)
                            cancelButton.buttonText.text = label;
                        cancelButton.buttonText.color = Color.white;
                    }
                }
            }

            if (counting && gsm.StartButton != null && gsm.StartButton.gameObject.activeSelf)
            {
                gsm.StartButton.gameObject.SetActive(false);
            }

            if (gsm.GameStartText != null && hasBasePos)
            {
                Vector3 pos = gsm.GameStartText.transform.localPosition;
                if (counting)
                {
                    gsm.GameStartText.transform.localPosition = new Vector3(pos.x, 2f, pos.z);
                }
                else
                {
                    gsm.GameStartText.transform.localPosition = gameStartTextBasePos;
                }
            }
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Start))]
public static class CancelStartInitPatch
{
    [HarmonyPostfix]
    public static void Postfix(GameStartManager __instance)
    {
        CancelStartGameHelper.EnsureSetup(__instance);
    }
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ReallyBegin), typeof(bool))]
public static class CancelStartReallyBeginPatch
{
    [HarmonyPostfix]
    public static void Postfix(GameStartManager __instance)
    {
        CancelStartGameHelper.SyncState(__instance);
    }
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Update))]
public static class CancelStartUpdatePatch
{
    [HarmonyPostfix]
    public static void Postfix(GameStartManager __instance)
    {
        CancelStartGameHelper.SyncState(__instance);
    }
}

[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ResetStartState))]
public static class CancelStartResetPatch
{
    [HarmonyPostfix]
    public static void Postfix(GameStartManager __instance)
    {
        CancelStartGameHelper.SyncState(__instance);
    }
}
