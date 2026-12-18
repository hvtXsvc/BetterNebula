using System;
using Nebula;
using Nebula.Modules;
using Nebula.Utilities;
using TMPro;
using UnityEngine;
using VVector2 = Virial.Compat.Vector2;
using VVector3 = Virial.Compat.Vector3;

namespace BetterNebula.Scripts.Component;

public static class BetterNebulaDialog
{
    // 按 MetaUI 原生对话框的尺寸与字体整体等比放大。
    private const float Scale = 1.25f;

    // MetaUI.ShowConfirmDialog 的原生尺寸。
    private const float ConfirmWindowWidth = 3.5f;
    private const float ConfirmWindowHeight = 1.35f;
    private const float ConfirmBodyWidth = 3.3f;
    private const float ConfirmBodyHeight = 0.8f;

    // MetaUI.ShowYesOrNoDialog 的原生尺寸。
    private const float YesNoWindowWidth = 3.9f;
    private const float YesNoWindowHeight = 1.14f;
    private const float YesNoBodyWidth = 3.0f;
    private const float YesNoBodyHeight = 0.6f;
    private const float YesNoButtonWidth = 0.5f;
    private const float YesNoButtonGap = 0.3f;

    // MetaWidgetOld.Button 使用的 BoldAttr 原生数值。
    private const float ButtonWidth = 1.7f;
    private const float ButtonHeight = 0.3f;
    private const float ButtonTextMargin = 0.26f;

    // 进度窗口沿用 MetaUI 的字体与按钮规格，只为容纳标题、状态和进度条加高。
    private const float ProgressWindowWidth = 4.2f;
    private const float ProgressWindowHeight = 2.6f;
    private const float ProgressContentWidth = 3.6f;
    private const float ProgressTitleHeight = 0.7f;
    private const float ProgressStatusHeight = 0.55f;
    private const float ProgressBarWidth = 3.5f;
    private const float ProgressBarHeight = 0.2f;
    private const float ProgressFillHeight = 0.14f;
    private const float ProgressBarRowHeight = 0.22f;
    private const float ProgressPercentHeight = 0.3f;
    private const float ProgressGap = 0.05f;

    private static MetaScreen CreateWindow(float width, float height, bool canCancelClickOutside, bool showCloseButton)
    {
        return MetaScreen.GenerateWindow(
            new VVector2(width * Scale, height * Scale),
            null,
            VVector3.Zero,
            true,
            canCancelClickOutside,
            false,
            BackgroundSetting.Old,
            showCloseButton);
    }

    private static TextAttributeOld ScaledTextAttribute(TextAttributeOld source, float width, float height)
    {
        return new TextAttributeOld(source)
        {
            Size = new VVector2(width * Scale, height * Scale)
        }.EditFontSize(source.FontSize * Scale, source.FontMinSize * Scale, source.FontMaxSize * Scale);
    }

    private static MetaWidgetOld.Text CreateText(TextAttributeOld attribute, string text)
    {
        return new MetaWidgetOld.Text(attribute)
        {
            RawText = text,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        };
    }

    private static MetaWidgetOld.Button CreateButton(string translationKey, Action onClick, float width)
    {
        var attribute = ScaledTextAttribute(TextAttributeOld.BoldAttr, width, ButtonHeight);

        return new MetaWidgetOld.Button(onClick, attribute)
        {
            TranslationKey = translationKey,
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            TextMargin = ButtonTextMargin * Scale,
            TextHorizonotalExtraMargin = 0f
        };
    }

    public static void ShowYesNo(string body, Action? yesAction = null, Action? noAction = null, bool canCancelClickOutside = false)
    {
        MetaScreen? screen = null;
        void Close()
        {
            try { screen?.CloseScreen(); }
            catch { }
        }

        screen = CreateWindow(YesNoWindowWidth, YesNoWindowHeight, canCancelClickOutside, true);

        var page = new MetaWidgetOld();
        page.Append(CreateText(ScaledTextAttribute(TextAttributeOld.BoldAttr, YesNoBodyWidth, YesNoBodyHeight), body));

        var no = CreateButton(
            "ui.dialog.no",
            () =>
            {
                Close();
                noAction?.Invoke();
            },
            YesNoButtonWidth);

        var yes = CreateButton(
            "ui.dialog.yes",
            () =>
            {
                Close();
                yesAction?.Invoke();
            },
            YesNoButtonWidth);

        page.Append(new CombinedWidgetOld(
            no,
            new MetaWidgetOld.HorizonalMargin(YesNoButtonGap * Scale),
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

        screen = CreateWindow(ConfirmWindowWidth, ConfirmWindowHeight, canCancelClickOutside, showCloseButton);

        var page = new MetaWidgetOld();
        page.Append(CreateText(ScaledTextAttribute(TextAttributeOld.ContentAttr, ConfirmBodyWidth, ConfirmBodyHeight), body));

        var ok = CreateButton(
            "ui.dialog.ok",
            () =>
            {
                Close();
                onConfirm?.Invoke();
            },
            ButtonWidth);

        page.Append(ok);

        screen.SetWidget(page);
    }

    public sealed class ProgressDialog
    {
        private MetaScreen? screen;
        private TextMeshPro? statusText;
        private TextMeshPro? percentText;
        private SpriteRenderer? barFill;
        private readonly float barWidth;
        private readonly float barHeight;

        internal ProgressDialog(MetaScreen screen, TextMeshPro? statusText, TextMeshPro? percentText, SpriteRenderer? barFill, float barWidth, float barHeight)
        {
            this.screen = screen;
            this.statusText = statusText;
            this.percentText = percentText;
            this.barFill = barFill;
            this.barWidth = barWidth;
            this.barHeight = barHeight;
        }

        public void SetStatus(string status)
        {
            if (statusText != null) statusText.text = status;
        }

        public void SetProgress(float progress)
        {
            float clamped = Mathf.Clamp01(progress);
            if (percentText != null)
                percentText.text = $"{Mathf.RoundToInt(clamped * 100f)}%";
            if (barFill == null) return;

            float width = barWidth * clamped;
            barFill.size = new Vector2(width, barHeight);
            var localPosition = barFill.transform.localPosition;
            localPosition.x = -barWidth * 0.5f + width * 0.5f;
            barFill.transform.localPosition = localPosition;
            barFill.enabled = width > 0.001f;
        }

        public void Close()
        {
            try { screen?.CloseScreen(); }
            catch { }
            screen = null;
            statusText = null;
            percentText = null;
            barFill = null;
        }
    }

    public static ProgressDialog ShowProgress(string title, string initialStatus, Action onCancel)
    {
        var screen = CreateWindow(ProgressWindowWidth, ProgressWindowHeight, false, false);

        var page = new MetaWidgetOld();
        page.Append(CreateText(
            ScaledTextAttribute(TextAttributeOld.BoldAttr, ProgressContentWidth, ProgressTitleHeight),
            title));
        page.Append(new MetaWidgetOld.VerticalMargin(ProgressGap * Scale));

        TextMeshPro? statusText = null;
        page.Append(new MetaWidgetOld.Text(
            ScaledTextAttribute(TextAttributeOld.ContentAttr, ProgressContentWidth, ProgressStatusHeight))
        {
            RawText = initialStatus,
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            PostBuilder = text => statusText = text
        });
        page.Append(new MetaWidgetOld.VerticalMargin(ProgressGap * Scale));

        SpriteRenderer? barFill = null;
        page.Append(new MetaWidgetOld.CustomWidget(
            new VVector2(ProgressContentWidth * Scale, ProgressBarRowHeight * Scale),
            IMetaWidgetOld.AlignmentOption.Center,
            holder =>
            {
                var background = NebulaAsset.CreateSharpBackground(
                    new Vector2(ProgressBarWidth * Scale, ProgressBarHeight * Scale),
                    new Color(1f, 1f, 1f, 0.16f),
                    holder);
                background.sortingOrder = 8;

                var fill = NebulaAsset.CreateSharpBackground(
                    new Vector2(0f, ProgressFillHeight * Scale),
                    new Color(0.42f, 0.82f, 0.98f, 1f),
                    holder);
                fill.sortingOrder = 9;
                var fillPosition = fill.transform.localPosition;
                fillPosition.x = -ProgressBarWidth * Scale * 0.5f;
                fill.transform.localPosition = fillPosition;
                fill.enabled = false;
                barFill = fill;
            }));
        page.Append(new MetaWidgetOld.VerticalMargin(ProgressGap * Scale));

        TextMeshPro? percentText = null;
        page.Append(new MetaWidgetOld.Text(
            ScaledTextAttribute(TextAttributeOld.BoldAttr, ProgressContentWidth, ProgressPercentHeight))
        {
            RawText = "0%",
            Alignment = IMetaWidgetOld.AlignmentOption.Center,
            PostBuilder = text => percentText = text
        });
        page.Append(new MetaWidgetOld.VerticalMargin(ProgressGap * Scale));

        var cancel = CreateButton("ui.start.cancel", onCancel, ButtonWidth);
        page.Append(cancel);

        screen.SetWidget(page);
        var dialog = new ProgressDialog(screen, statusText, percentText, barFill, ProgressBarWidth * Scale, ProgressFillHeight * Scale);
        dialog.SetProgress(0f);
        return dialog;
    }
}
