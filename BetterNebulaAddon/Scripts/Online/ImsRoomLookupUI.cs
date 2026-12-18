using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterNebula.Scripts.Component;
using Il2CppInterop.Runtime.Injection;
using Nebula;
using Nebula.Modules;
using Nebula.Modules.GUIWidget;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using Virial;
using Virial.Media;
using Virial.Text;
using VColor = Virial.Color;
using VVector2 = Virial.Compat.Vector2;
using VSize = Virial.Compat.Size;
using VVector3 = Virial.Compat.Vector3;
using GUI = Nebula.Modules.GUIWidget.NebulaGUIWidgetEngine;

namespace BetterNebula.Scripts.Online;

internal static class ImsRoomLookupUI
{
    private static MetaScreen? screen;
    private static GameObject? hiddenButton;
    private static int currentTab;

    private static List<ImsRoom> imsRooms = [];
    private static List<ImsRoom> starRooms = [];
    private static bool imsLoading;
    private static bool starLoading;
    private static bool imsFailed;
    private static bool starFailed;
    private static bool imsLoaded;
    private static bool starLoaded;
    private static float nextAutoRefreshAt;

    private static List<ImsRoom> Rooms => currentTab == 0 ? imsRooms : starRooms;
    private static bool Loading => currentTab == 0 ? imsLoading : starLoading;
    private static bool Failed => currentTab == 0 ? imsFailed : starFailed;

    internal static void Open(Transform parent, GameObject? sourceButton = null)
    {
        if (screen != null)
        {
            Close();
            return;
        }

        currentTab = 0;
        imsRooms = [];
        starRooms = [];
        imsLoading = true;
        starLoading = false;
        imsFailed = false;
        starFailed = false;
        imsLoaded = false;
        starLoaded = false;

        try
        {
            hiddenButton = sourceButton;
            if (hiddenButton == null)
            {
                var source = parent.Find("BN_RoomLookupButton");
                hiddenButton = source != null ? source.gameObject : null;
            }
            if (hiddenButton != null) hiddenButton.SetActive(false);

            screen = MetaScreen.GenerateWindow(
                new VVector2(7.4f, 4.5f),
                null,
                VVector3.Zero,
                true,
                false,
                false,
                true);

            var window = screen.transform.parent;
            if (window != null)
            {
                CenterWindow(window);
                if (hiddenButton != null)
                {
                    var hider = window.gameObject.AddComponent<LookupButtonHider>();
                    hider.SourceButton = hiddenButton;
                }
            }

            Fetch();
            nextAutoRefreshAt = Time.unscaledTime + 10f;
            screen.StartCoroutine(CoAutoRefresh().WrapToIl2Cpp());
        }
        catch
        {
            if (hiddenButton != null) hiddenButton.SetActive(true);
            hiddenButton = null;
            Close();
        }
    }

    private static IEnumerator CoAutoRefresh()
    {
        while (screen != null)
        {
            yield return new WaitForSecondsRealtime(1f);
            if (screen == null) yield break;
            if (Time.unscaledTime < nextAutoRefreshAt) continue;

            nextAutoRefreshAt = Time.unscaledTime + 10f;
            if (currentTab == 0 ? imsLoading : starLoading) continue;
            Fetch();
        }
    }

    private static void CenterWindow(Transform window)
    {
        try
        {
            var camera = Camera.main;
            if (camera == null) return;

            float depth = Mathf.Abs(camera.transform.position.z - window.position.z);
            Vector3 center = camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, depth));
            window.position = new Vector3(center.x, center.y, window.position.z);
        }
        catch
        {
        }
    }

    private static void Close()
    {
        if (hiddenButton != null) hiddenButton.SetActive(true);
        hiddenButton = null;

        try { screen?.CloseScreen(); }
        catch { }
        screen = null;
    }

    private static void Fetch()
    {
        if (screen == null) return;

        nextAutoRefreshAt = Time.unscaledTime + 10f;

        bool star = currentTab == 1;
        if (star)
        {
            starLoading = true;
            starFailed = false;
        }
        else
        {
            imsLoading = true;
            imsFailed = false;
        }
        Build();

        ImsRoomLookupService.Fetch(star, result =>
        {
            if (screen == null) return;

            if (star)
            {
                starLoading = false;
                starFailed = !result.Success;
                if (result.Success)
                {
                    starRooms = result.Rooms;
                    starLoaded = true;
                }
            }
            else
            {
                imsLoading = false;
                imsFailed = !result.Success;
                if (result.Success)
                {
                    imsRooms = result.Rooms;
                    imsLoaded = true;
                }
            }
            Build();
        });
    }

    private static void SelectTab(int index)
    {
        if (currentTab == index) return;

        currentTab = index;
        Build();

        bool star = index == 1;
        bool needsFetch = star ? (!starLoaded && !starLoading) : (!imsLoaded && !imsLoading);
        if (needsFetch) Fetch();
    }

    private static void Build()
    {
        if (screen == null) return;

        try
        {
            int before = screen.transform.childCount;
            for (int i = before - 1; i >= 0; i--)
            {
                var child = screen.transform.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.DestroyImmediate(child);
            }

            var page = new MetaWidgetOld();

            var titleAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(6.4f, 0.46f),
                Alignment = TextAlignmentOptions.Center
            }.EditFontSize(2.0f, 1.7f, 2.1f);

            page.Append(new MetaWidgetOld.Text(titleAttr)
            {
                RawText = Language.Translate("ims.title"),
                Alignment = IMetaWidgetOld.AlignmentOption.Center
            });
            page.Append(new MetaWidgetOld.VerticalMargin(0.05f));

            var tabAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(1.1f, 0.28f),
                Alignment = TextAlignmentOptions.Center
            }.EditFontSize(1.25f, 1.05f, 1.3f);

            MetaWidgetOld.Button MakeTab(string key, int index)
            {
                return new MetaWidgetOld.Button(() => SelectTab(index), tabAttr)
                {
                    RawText = Language.Translate(key),
                    Alignment = IMetaWidgetOld.AlignmentOption.Center,
                    Color = currentTab == index ? new VColor(255, 230, 102) : null,
                    TextMargin = 0.12f,
                    TextHorizonotalExtraMargin = 0f
                };
            }

            page.Append(new CombinedWidgetOld(
                0.32f,
                IMetaWidgetOld.AlignmentOption.Center,
                MakeTab("ims.tab.ims", 0),
                new MetaWidgetOld.HorizonalMargin(0.12f),
                MakeTab("ims.tab.star", 1)));
            page.Append(new MetaWidgetOld.VerticalMargin(0.04f));

            page.Append(BuildRoomPage(currentTab == 1));
            page.Append(new MetaWidgetOld.VerticalMargin(0.03f));

            var refresh = new MetaWidgetOld.Button(Fetch, new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(1.05f, 0.28f),
                Alignment = TextAlignmentOptions.Center
            })
            {
                RawText = Language.Translate("ims.refresh"),
                Alignment = IMetaWidgetOld.AlignmentOption.Center,
                TextMargin = 0.08f
            };
            page.Append(refresh);

            screen.SetWidget(page);
            BNLog.Info($"[BetterNebulaIMS] BUILD_AFTER children={screen.transform.childCount}");
        }
        catch (Exception e)
        {
            BNLog.Info("[BetterNebulaIMS] " + "UI build failed: " + e.Message);
        }
    }

    private static IMetaWidgetOld BuildRoomPage(bool star)
    {
        var inner = new MetaWidgetOld();

        if (Loading && Rooms.Count == 0)
        {
            inner.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(6.0f, 0.4f),
                Alignment = TextAlignmentOptions.Center
            })
            {
                RawText = Language.Translate("ims.loading"),
                Alignment = IMetaWidgetOld.AlignmentOption.Center
            });
        }
        else if (Rooms.Count == 0)
        {
            inner.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(6.0f, 0.4f),
                Alignment = TextAlignmentOptions.Center
            })
            {
                RawText = Language.Translate(star ? "ims.star.empty" : "ims.empty"),
                Alignment = IMetaWidgetOld.AlignmentOption.Center
            });
        }
        else
        {
            var rowAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(5.9f, 0.62f),
                Alignment = TextAlignmentOptions.Left
            }.EditFontSize(1.15f, 1.0f, 1.2f);

            foreach (var room in Rooms)
            {
                string state = room.State switch
                {
                    "waiting" => Language.Translate("ims.state.waiting"),
                    "playing" => Language.Translate("ims.state.playing"),
                    "started" => Language.Translate("ims.state.playing"),
                    "Starting" => Language.Translate("ims.state.waiting"),
                    "Started" => Language.Translate("ims.state.playing"),
                    "Ended" => Language.Translate("ims.state.ended"),
                    _ => string.IsNullOrEmpty(room.State) ? Language.Translate("ims.state.waiting") : room.State
                };
                string note = string.IsNullOrEmpty(room.Note)
                    ? Language.Translate("ims.note.none")
                    : room.Note;
                string host = string.IsNullOrEmpty(room.Host) ? "-" : room.Host;
                string coloredState = room.State switch
                {
                    "waiting" => $"<color=#FF5555>{state}</color>",
                    "playing" => $"<color=#55FF55>{state}</color>",
                    "started" => $"<color=#55FF55>{state}</color>",
                    "Starting" => $"<color=#FF5555>{state}</color>",
                    "Started" => $"<color=#55FF55>{state}</color>",
                    "Ended" => $"<color=#FF5555>{state}</color>",
                    _ => state
                };

                string line =
                    $"<b>{room.Code}</b>    {room.Players}/{room.Max}    {coloredState}" +
                    $"<br>{Language.Translate("ims.row.host")}{host}    " +
                    $"{Language.Translate("ims.note")}{note}";

                var row = new MetaWidgetOld.Button(
                    () => ClipboardHelper.PutClipboardString(room.Code),
                    rowAttr)
                {
                    RawText = line,
                    Alignment = IMetaWidgetOld.AlignmentOption.Left,
                    TextMargin = 0.05f,
                    TextHorizonotalExtraMargin = 0f
                };

                row.PostBuilder = (passive, _, text) =>
                {
                    text.alignment = TextAlignmentOptions.Left;
                    text.rectTransform.sizeDelta = new Vector2(5.8f, 0.58f);
                    text.transform.localPosition = new Vector3(0f, 0f, -0.2f);

                    passive.OnMouseOver.AddListener(() =>
                    {
                        var hint = GUI.API.RawText(
                            GUIAlignment.Center,
                            new TextAttribute(GUI.API.GetAttribute(AttributeAsset.OverlayContent))
                            {
                                Size = new VSize(2.2f, 0.3f)
                            },
                            Language.Translate("ims.copy.hint"));
                        NebulaManager.Instance.SetHelpWidget(passive, hint);
                    });
                    passive.OnMouseOut.AddListener(() =>
                        NebulaManager.Instance.HideHelpWidgetIf(passive));
                };

                inner.Append(row);
                inner.Append(new MetaWidgetOld.VerticalMargin(0.03f));
            }
        }

        return new MetaWidgetOld.ScrollView(
            new VVector2(6.2f, 2.55f),
            inner,
            true)
        {
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            ScrollerTag = star ? "BetterNebulaStarRooms" : "BetterNebulaImsRooms"
        };
    }
}

internal sealed class LookupButtonHider : MonoBehaviour
{

    internal GameObject? SourceButton;

    private void Update()
    {
        try
        {
            if (SourceButton != null && SourceButton.activeSelf)
                SourceButton.SetActive(false);
        }
        catch
        {
        }
    }

    private void OnDestroy()
    {
        try
        {
            if (SourceButton != null) SourceButton.SetActive(true);
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(EnterCodeManager), nameof(EnterCodeManager.OnEnable))]
internal static class EnterCodeLookupButtonPatch
{
    [HarmonyPostfix]
    private static void Postfix(EnterCodeManager __instance)
    {
        try
        {
            if (__instance.transform.Find("BN_RoomLookupButton") != null) return;

            var buttonAttr = new TextAttribute(GUI.API.GetAttribute(AttributeAsset.OptionsButtonMedium))
            {
                Size = new VSize(1.4f, 0.34f)
            };

            GameObject? createdButton = null;
            var widget = new GUIButton(
                GUIAlignment.Center,
                buttonAttr,
                GUI.API.RawTextComponent(Language.Translate("ims.button")))
            {
                OnClick = _ => ImsRoomLookupUI.Open(__instance.transform, createdButton),
                TextMargin = 0.08f
            };

            var go = widget.Instantiate(new VSize(10f, 10f), out _);
            if (go == null) return;

            go.name = "BN_RoomLookupButton";
            go.transform.SetParent(__instance.transform, false);
            createdButton = go;

            Vector3 local = __instance.BackButton != null
                ? __instance.transform.InverseTransformPoint(__instance.BackButton.transform.position)
                : new Vector3(-3.8f, 2.1f, 0f);
            local += new Vector3(1.75f, 0f, -0.1f);
            go.transform.localPosition = local;
        }
        catch (Exception e)
        {
            BNLog.Info("[BetterNebulaIMS] " + "button build failed: " + e.Message);
        }
    }
}
