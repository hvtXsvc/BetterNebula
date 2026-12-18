using System;
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterNebula.Scripts.Settings;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using TMPro;
using UnityEngine;

namespace BetterNebula.Scripts.Patches;

[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.CoBegin))]
public static class IntroRoleTextPatch
{
    internal static bool Enabled
    {
        get => BetterNebulaGameplaySettings.IntroRoleText;
    }

    [HarmonyPostfix]
    public static void Postfix(IntroCutscene __instance)
    {
        if (!Enabled) return;
        if (__instance == null || __instance.RoleText == null) return;

        var roleText = __instance.RoleText;

        if (roleText.gameObject.activeSelf)
            roleText.gameObject.SetActive(false);

        var guard = roleText.GetComponent<IntroRoleFadeGuard>();
        guard = roleText.gameObject.AddComponent<IntroRoleFadeGuard>();

        guard.Init(__instance);
    }

    public static void Style(TextMeshPro? text)
    {
        if (text == null) return;

        text.fontWeight = FontWeight.Thin;

        Color color = text.color;
        text.SetOutlineColor(new Color(color.r * 0.9f,color.g * 0.9f,color.b * 0.9f,0.38f));
        text.SetOutlineThickness(0.17f);
    }

    public static void ZeroAlpha(TextMeshPro? text)
    {
        if (text == null) return;

        Color color = text.color;
        color.a = 0f;
        text.color = color;
    }

    public static void BeginFade(IntroCutscene intro)
    {
        if (intro == null || intro.RoleText == null || intro.YouAreText == null || intro.RoleBlurbText == null) return;

        var c = intro.YouAreText.color;
        Color color = new(c.r, c.g, c.b, 0);

        intro.StartCoroutine(Effects.Lerp(0.5f, new Action<float>((t) =>
        {
            if (intro == null) return;

            color.a = t;
            intro.YouAreText.color = color;
            intro.RoleText.color = color;
            intro.RoleBlurbText.color = color;
        })));
    }
}

public class IntroRoleFadeGuard : MonoBehaviour
{

    private IntroCutscene? intro;
    private bool applied;

    internal void Init(IntroCutscene value)
    {
        intro = value;

        if (isActiveAndEnabled)
            Apply();
    }

    private void OnEnable()
    {
        if (intro != null)
            Apply();
    }

    private void Apply()
    {
        if (applied || intro == null) return;
        if (intro.RoleText == null
            || intro.YouAreText == null
            || intro.RoleBlurbText == null)
            return;

        applied = true;

        IntroRoleTextPatch.Style(intro.RoleText);
        IntroRoleTextPatch.Style(intro.YouAreText);
        IntroRoleTextPatch.Style(intro.RoleBlurbText);

        IntroRoleTextPatch.ZeroAlpha(intro.RoleText);
        IntroRoleTextPatch.ZeroAlpha(intro.YouAreText);

        IntroRoleTextPatch.BeginFade(intro);
    }
}
