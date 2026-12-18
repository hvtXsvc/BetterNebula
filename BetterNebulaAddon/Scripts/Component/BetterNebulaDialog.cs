using System;
using Nebula.Modules;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using VVector2 = Virial.Compat.Vector2;
using VVector3 = Virial.Compat.Vector3;

namespace BetterNebula.Scripts.Component;

public static class BetterNebulaDialog
{
    // MetaUI original sizes:
    // Yes/No:  3.90 x 1.14  -> 9.75  x 2.85
    // Confirm: 3.50 x 1.35  -> 8.75  x 3.375
    private const float Scale = 2.5f;

    public static void ShowYesNo(string body, Action? yesAction = null, Action? noAction = null, bool canCancelClickOutside = false)
    {
        MetaScreen? screen = null;
        void Close()
        {
            try { screen?.CloseScreen(); }
            catch { }
        }

        screen = MetaScreen.GenerateWindow(
            new VVector2(3.9f * Scale, 1.14f * Scale),
            null,
            VVector3.Zero,
            true,
            canCancelClickOutside);

        var page = new MetaWidgetOld();

        var bodyAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Alignment = (TextAlignmentOptions)514,
            Size = new VVector2(3f * Scale, 0.6f * Scale)
        }.EditFontSize(1.8f * Scale, 1f * Scale, 2f * Scale);

        page.Append(new MetaWidgetOld.Text(bodyAttr)
        {
            RawText = body,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        var buttonAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(1.2f * Scale, 0.3f * Scale)
        }.EditFontSize(1.8f * Scale, 1f * Scale, 2f * Scale);

        var no = new MetaWidgetOld.Button(
            () =>
            {
                Close();
                noAction?.Invoke();
            },
            buttonAttr)
        {
            TranslationKey = "ui.dialog.no",
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            TextMargin = 0.26f * Scale,
            TextHorizonotalExtraMargin = 0f
        };

        var yes = new MetaWidgetOld.Button(
            () =>
            {
                Close();
                yesAction?.Invoke();
            },
            buttonAttr)
        {
            TranslationKey = "ui.dialog.yes",
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            TextMargin = 0.26f * Scale,
            TextHorizonotalExtraMargin = 0f
        };

        page.Append(new CombinedWidgetOld(
            0.4f * Scale,
            IMetaWidgetOld.AlignmentOption.Center,
            no,
            new MetaWidgetOld.HorizonalMargin(0.3f * Scale),
            yes));

        screen.SetWidget(page);
    }

    public static void ShowConfirm(string body, Action? onConfirm = null, bool canCancelClickOutside = true, bool showCloseButton = true)
    {
        MetaScreen? screen = null;
        void Close()
        {
            try { screen?.CloseScreen(); }
            catch { }
        }

        screen = MetaScreen.GenerateWindow(
            new VVector2(3.5f * Scale, 1.35f * Scale),
            null,
            VVector3.Zero,
            true,
            canCancelClickOutside,
            false,
            BackgroundSetting.Old,
            showCloseButton);

        var page = new MetaWidgetOld();

        var bodyAttr = new TextAttributeOld(TextAttributeOld.ContentAttr)
        {
            Size = new VVector2(3.3f * Scale, 0.8f * Scale),
            Alignment = TextAlignmentOptions.TopLeft
        }.EditFontSize(1.5f * Scale, 0.5f * Scale, 1.5f * Scale);

        page.Append(new MetaWidgetOld.Text(bodyAttr)
        {
            RawText = body,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        var ok = new MetaWidgetOld.Button(
            () =>
            {
                Close();
                onConfirm?.Invoke();
            },
            new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(1.7f * Scale, 0.3f * Scale)
            }.EditFontSize(1.8f * Scale, 1f * Scale, 2f * Scale))
        {
            TranslationKey = "ui.dialog.ok",
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            TextMargin = 0.26f * Scale,
            TextHorizonotalExtraMargin = 0f
        };

        page.Append(new CombinedWidgetOld(
            0.4f * Scale,
            IMetaWidgetOld.AlignmentOption.Center,
            ok));

        screen.SetWidget(page);
    }
}
