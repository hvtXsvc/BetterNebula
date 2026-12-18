using System;
using System.Reflection;
using BetterNebula.Scripts.Cosmetics;
using Nebula;
using Nebula.Behavior;
using Nebula.Modules;
using Nebula.Modules.Cosmetics;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Virial;
using Virial.Utilities;
using VColor = Virial.Color;
using VVector2 = Virial.Compat.Vector2;
using VVector3 = Virial.Compat.Vector3;

namespace BetterNebula.Scripts.Patches;

[HarmonyPatch(typeof(NebulaPlayerTab), nameof(NebulaPlayerTab.Start))]
public static class OutfitPresetTabPatch
{
    static void Postfix(NebulaPlayerTab __instance)
    {
        // 保留旧对象名，避免与独立的 NebulaOutfits / 旧版 FinerNebula 同时安装时出现两个按钮。
        if (__instance.transform.Find("FinerNebulaOutfitButton") != null) return;

        var attribute = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(1.4f, 0.26f)
        };

        var button = new MetaWidgetOld.Button(OutfitPresetUI.Open, attribute)
        {
            RawText = "套装"
        };

        button.PostBuilder = (passive, _, _) =>
            passive.gameObject.name = "FinerNebulaOutfitButton";

        button.Generate(__instance.gameObject, new Vector2(0.9f, 2.25f), out _);
    }
}

internal static class OutfitPresetUI
{
    private const int PopupOrder = 30000;

    private static MetaScreen? listScreen;
    private static MetaScreen? confirmScreen;
    private static MetaScreen? editScreen;
    private static MetaScreen? nameScreen;
    private static Variable<MetaWidgetOld.ScrollView.InnerScreen>? listScrollRef;

    private static Transform? Parent
    {
        get
        {
            if (PlayerCustomizationMenu.Instance != null)
                return PlayerCustomizationMenu.Instance.transform;

            if (HudManager.Instance != null)
                return HudManager.Instance.transform;

            return null;
        }
    }

    public static void Open()
    {
        CloseAll();
        OpenList();
    }

    private static void OpenList()
    {
        OutfitPresetStore.Save();

        var parent = Parent;
        if (parent == null) return;

        listScreen = MetaScreen.GenerateWindow(
            new(6.0f, 4.0f),
            parent,
            VVector3.Zero,
            true,
            false,
            false,
            true);

        listScreen.SetWidget(BuildListPage());
        TuneScroller();
    }

    private static MetaWidgetOld BuildListPage()
    {
        var page = new MetaWidgetOld();

        page.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(5.4f, 0.36f),
            Alignment = TextAlignmentOptions.Center
        }.EditFontSize(1.5f, 1.2f, 1.6f))
        {
            RawText = "套装",
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.08f));

        var inner = new MetaWidgetOld();
        for (int i = 0; i < 6; i++)
            inner.Append(BuildSlotButton(i));

        listScrollRef = new Variable<MetaWidgetOld.ScrollView.InnerScreen>();
        page.Append(new MetaWidgetOld.ScrollView(
            new VVector2(5.4f, 2.8f),
            inner,
            true)
        {
            Alignment = IMetaWidgetOld.AlignmentOption.Left,
            ScrollerTag = "BetterNebulaOutfits",
            InnerRef = listScrollRef
        });

        return page;
    }

    private static MetaWidgetOld.Button BuildSlotButton(int index)
    {
        var preset = OutfitPresetStore.Slots[index];
        string label = string.IsNullOrEmpty(preset.Name)
            ? $"空槽位 {index + 1}"
            : preset.HasOutfit ? preset.Name : $"{preset.Name}（空）";

        var attribute = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(5.0f, 0.5f),
            Alignment = TextAlignmentOptions.Left
        }.EditFontSize(1.3f, 1.05f, 1.35f);

        var button = new MetaWidgetOld.Button(() =>
        {
            if (OutfitPresetStore.Slots[index].HasOutfit)
                OpenConfirm(index);
        }, attribute)
        {
            RawText = label,
            Alignment = IMetaWidgetOld.AlignmentOption.Left,
            TextMargin = 0.05f,
            TextHorizonotalExtraMargin = 0f
        };

        button.PostBuilder = (passive, _, text) =>
        {
            OutfitPreview.Create(
                passive.transform,
                new Vector3(-2.2f, 0f, -0.35f),
                0.35f,
                preset);

            text.alignment = TextAlignmentOptions.Left;
            text.rectTransform.sizeDelta = new Vector2(3.7f, 0.35f);
            text.transform.localPosition = new Vector3(0.5f, 0f, -0.2f);

            passive.OnMouseOver.AddListener(() =>
            {
                ShowTooltip(passive, BuildSlotTooltip(index));
            });

            passive.OnMouseOut.AddListener(() =>
            {
                NebulaManager.Instance.HideHelpWidgetIf(passive);
            });

            var extra = passive.gameObject.AddComponent<ExtraPassiveBehaviour>();
            extra.OnRightClicked += () => OpenEdit(index);
        };

        return button;
    }

    private static void TuneScroller()
    {
        try
        {
            var inner = listScrollRef?.Value;
            if (inner == null) return;

            var field = typeof(MetaWidgetOld.ScrollView.InnerScreen).GetField(
                "scroller",
                BindingFlags.Instance | BindingFlags.NonPublic);

            if (field?.GetValue(inner) is not Scroller scroller) return;

            scroller.ScrollWheelSpeed = 0.25f;
            scroller.DragScrollSpeed = 0.03f;
        }
        catch
        {
        }
    }

    private static void ShowTooltip(PassiveButton button, MetaWidgetOld widget)
    {
        NebulaManager.Instance.SetHelpWidget(button, widget);

        try
        {
            var popup = NebulaManager.Instance.MouseOverPopup;

            var group = popup.transform.Find("Group");
            var sorting = group?.GetComponent<SortingGroup>();
            if (sorting != null)
                sorting.sortingOrder = PopupOrder;

            var background = popup.transform.Find("Background")?.GetComponent<SpriteRenderer>();
            if (background != null)
                background.sortingOrder = PopupOrder - 1;
        }
        catch
        {
        }
    }

    private static MetaWidgetOld.Button DialogButton(string label, Action action, bool red = false)
    {
        var attribute = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(1.3f, 0.32f)
        }.EditFontSize(1.05f, 0.85f, 1.15f);

        if (red)
            attribute.Color = VColor.Red;

        return new MetaWidgetOld.Button(action, attribute)
        {
            RawText = label,
            TextMargin = 0.06f,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        };
    }

    private static MetaWidgetOld BuildSlotTooltip(int index)
    {
        var preset = OutfitPresetStore.Slots[index];
        var widget = new MetaWidgetOld();

        widget.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(3.2f, 0.3f),
            Alignment = TextAlignmentOptions.Left
        })
        {
            RawText = string.IsNullOrEmpty(preset.Name)
                ? $"空槽位 {index + 1}"
                : preset.Name,
            Alignment = IMetaWidgetOld.AlignmentOption.Left
        });

        widget.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.NormalAttr)
        {
            Size = new VVector2(3.2f, 0.45f),
            Alignment = TextAlignmentOptions.Left
        })
        {
            RawText = preset.HasOutfit ? "左键穿戴\n右键编辑" : "空槽位\n右键编辑",
            Alignment = IMetaWidgetOld.AlignmentOption.Left
        });

        return widget;
    }

    private static void OpenConfirm(int index)
    {
        var preset = OutfitPresetStore.Slots[index];
        if (!preset.HasOutfit) return;

        CloseConfirm();

        var parent = Parent;
        if (parent == null) return;

        confirmScreen = MetaScreen.GenerateWindow(
            new(3.8f, 2.8f),
            parent,
            VVector3.Zero,
            true,
            false,
            false,
            true);

        var page = new MetaWidgetOld();
        page.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(3.4f, 0.34f),
            Alignment = TextAlignmentOptions.Center
        }.EditFontSize(1.4f, 1.15f, 1.5f))
        {
            RawText = $"确定装扮“{preset.Name}”吗？",
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));
        page.Append(new MetaWidgetOld.CustomWidget(
            new VVector2(1.1f, 1.0f),
            IMetaWidgetOld.AlignmentOption.Center,
            parent => OutfitPreview.Create(
                parent,
                new Vector3(0f, 0f, -0.3f),
                0.58f,
                preset)));

        var cancel = DialogButton("取消", () => CloseConfirm());
        var confirm = DialogButton("确定", () =>
        {
            OutfitPresetCapture.Apply(preset);
            CloseConfirm();
            CloseList();
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));
        page.Append(new CombinedWidgetOld(
            0.4f,
            IMetaWidgetOld.AlignmentOption.Center,
            cancel,
            new MetaWidgetOld.HorizonalMargin(0.12f),
            confirm));

        confirmScreen.SetWidget(page);
    }

    private static void OpenEdit(int index)
    {
        CloseEdit();

        var parent = Parent;
        if (parent == null) return;

        var preset = OutfitPresetStore.Slots[index];

        editScreen = MetaScreen.GenerateWindow(
            new(3.6f, 3.2f),
            parent,
            VVector3.Zero,
            true,
            false,
            false,
            true);

        var page = new MetaWidgetOld();
        page.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(3.2f, 0.36f),
            Alignment = TextAlignmentOptions.Center
        }.EditFontSize(1.3f, 1.1f, 1.4f))
        {
            RawText = string.IsNullOrEmpty(preset.Name) ? $"空槽位 {index + 1}" : preset.Name,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));
        page.Append(new MetaWidgetOld.CustomWidget(
            new VVector2(1.2f, 1.1f),
            IMetaWidgetOld.AlignmentOption.Center,
            parent => OutfitPreview.Create(
                parent,
                new Vector3(0f, 0f, -0.3f),
                0.55f,
                preset)));

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));

        var update = DialogButton("更新", () => UpdateSlot(index));
        var rename = DialogButton("重命名", () => RenameSlot(index));

        page.Append(new CombinedWidgetOld(
            0.4f,
            IMetaWidgetOld.AlignmentOption.Center,
            update,
            new MetaWidgetOld.HorizonalMargin(0.08f),
            rename));

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));

        var delete = DialogButton("删除", () => DeleteSlot(index), true);

        page.Append(new CombinedWidgetOld(
            0.4f,
            IMetaWidgetOld.AlignmentOption.Center,
            delete));

        editScreen.SetWidget(page);
    }

    private static void UpdateSlot(int index)
    {
        var preset = OutfitPresetStore.Slots[index];

        if (string.IsNullOrEmpty(preset.Name))
        {
            OpenNameInput(index, "命名并保存套装", name =>
            {
                preset.Name = name;
                OutfitPresetCapture.Capture(preset);
                OutfitPresetStore.Save();
                CloseEdit();
                RefreshList();
            });
            return;
        }

        OutfitPresetCapture.Capture(preset);
        OutfitPresetStore.Save();
        CloseEdit();
        RefreshList();
    }

    private static void RenameSlot(int index)
    {
        var preset = OutfitPresetStore.Slots[index];

        OpenNameInput(index, "重命名套装", name =>
        {
            preset.Name = name;
            OutfitPresetStore.Save();
            CloseEdit();
            RefreshList();
        });
    }

    private static void DeleteSlot(int index)
    {
        OutfitPresetStore.Slots[index].Reset();
        OutfitPresetStore.Save();
        CloseEdit();
        RefreshList();
    }

    private static void OpenNameInput(int index, string title, Action<string> onDone)
    {
        CloseNameInput();

        var parent = Parent;
        if (parent == null) return;

        var preset = OutfitPresetStore.Slots[index];
        var field = new Variable<TextField>();

        nameScreen = MetaScreen.GenerateWindow(
            new(4.2f, 1.9f),
            parent,
            VVector3.Zero,
            true,
            false,
            false,
            true);

        var page = new MetaWidgetOld();
        page.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(3.6f, 0.3f),
            Alignment = TextAlignmentOptions.Center
        }.EditFontSize(0.95f, 0.8f, 1.05f))
        {
            RawText = title,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));
        page.Append(new MetaWidgetOld.TextInput(1, 1.8f, new VVector2(3.2f, 0.3f))
        {
            TextFieldRef = field,
            DefaultText = preset.Name,
            Hint = "输入套装名称",
            TextPredicate = c => c is not '<' and not '>'
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.06f));

        var cancel = new MetaWidgetOld.Button(() => CloseNameInput(), new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(0.9f, 0.26f)
        })
        {
            RawText = "取消",
            TextMargin = 0.05f
        };

        var confirm = new MetaWidgetOld.Button(() =>
        {
            string name = field.Value?.Text?.Trim() ?? "";
            if (name.Length == 0) return;
            if (name.Length > 20) name = name[..20];

            CloseNameInput();
            onDone(name);
        }, new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(0.9f, 0.26f)
        })
        {
            RawText = "确定",
            TextMargin = 0.05f
        };

        page.Append(new CombinedWidgetOld(
            0.3f,
            IMetaWidgetOld.AlignmentOption.Center,
            cancel,
            new MetaWidgetOld.HorizonalMargin(0.12f),
            confirm));

        nameScreen.SetWidget(page);
    }

    private static void RefreshList()
    {
        CloseList();
        OpenList();
    }

    private static void CloseAll()
    {
        CloseConfirm();
        CloseEdit();
        CloseNameInput();
        CloseList();
    }

    private static void CloseList()
    {
        listScreen?.CloseScreen();
        listScreen = null;
    }

    private static void CloseConfirm()
    {
        confirmScreen?.CloseScreen();
        confirmScreen = null;
    }

    private static void CloseEdit()
    {
        editScreen?.CloseScreen();
        editScreen = null;
    }

    private static void CloseNameInput()
    {
        nameScreen?.CloseScreen();
        nameScreen = null;
    }
}
