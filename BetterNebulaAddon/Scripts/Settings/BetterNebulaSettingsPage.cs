using System;
using System.Collections.Generic;
using System.Linq;
using BetterNebula.Scripts.Component;
using Nebula;
using Nebula.Modules;
using Nebula.Utilities;
using Virial;
using UnityEngine;
using UnityEngine.Rendering;
using VVector2 = Virial.Compat.Vector2;
using VVector3 = Virial.Compat.Vector3;

namespace BetterNebula.Settings;

public static class BetterNebulaSettingsPage
{
    private const int Columns = 3;
    private const int Rows = 6;
    private const int PerPage = Columns * Rows;
    private const float RowHeight = 0.52f;

    private const int PanelOrder = 32760;

    private static MetaScreen? screen;
    private static int page;

    public static bool IsOpen => screen != null;

    public static void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public static void Close()
    {
        try
        {
            screen?.CloseScreen();
        }
        catch
        {
        }

        screen = null;
        page = 0;
    }

    public static void Open()
    {
        try
        {
            Transform? parent = HudManager.InstanceExists
                ? HudManager.Instance.transform
                : (Camera.main != null ? Camera.main.transform : null);
            if (parent == null) return;

            screen = MetaScreen.GenerateWindow(
                new Vector2(6.6f, 4.7f),
                parent,
                new VVector3(0f, 0f, -750f),
                true,
                false,
                false,
                true);

            var window = screen.transform.parent;

            screen.transform.localPosition = new Vector3(0f, 0f, -0.5f);

            var clickGuard = window?.Find("ClickGuard");
            if (clickGuard != null)
            {
                clickGuard.localPosition = new Vector3(0f, 0f, 0.5f);
            }

            var closeBtn = window?.Find("CloseButton");
            if (closeBtn != null)
            {
                var cp = closeBtn.localPosition;
                closeBtn.localPosition = new Vector3(cp.x, cp.y, -0.5f);
                var closeRenderer = closeBtn.GetComponent<SpriteRenderer>();
                if (closeRenderer != null) closeRenderer.sortingOrder = PanelOrder + 1;
            }

            var sorting = screen.GetComponent<SortingGroup>();
            if (sorting != null)
            {
                sorting.enabled = true;
                sorting.sortingOrder = PanelOrder;
            }

            var background = window?.Find("Background")?.GetComponent<SpriteRenderer>();
            if (background != null) background.sortingOrder = PanelOrder - 1;

            var blackScreen = window?.Find("BlackScreen")?.GetComponent<SpriteRenderer>();
            if (blackScreen != null) blackScreen.sortingOrder = PanelOrder - 2;

            Build();
        }
        catch (Exception e)
        {
            try
            {
                BNLog.Error("[BetterNebula] settings page open failed", e);
            }
            catch
            {
            }

            screen = null;
        }
    }

    public static void RefreshIfOpen()
    {
        if (IsOpen) Build();
    }

    private static void Build()
    {
        if (screen == null) return;

        var options = BetterNebulaClientOption.SortedVisible();
        int pageCount = Math.Max(1, (options.Count + PerPage - 1) / PerPage);
        page = Math.Clamp(page, 0, pageCount - 1);

        var widget = new MetaWidgetOld();

        widget.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(6f, 0.4f)
        }.EditFontSize(1.5f, 1.2f, 1.6f))
        {
            RawText = "更好的星云舰",
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        widget.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(1f, 0.26f)
        }.EditFontSize(1.2f, 1f, 1.3f))
        {
            RawText = $"{page + 1}/{pageCount}",
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        widget.Append(new MetaWidgetOld.VerticalMargin(0.08f));

        var buttonAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(1.9f, 0.34f)
        }.EditFontSize(1.45f, 0.75f, 1.55f);

        widget.Append(
            options.Skip(page * PerPage).Take(PerPage),
            option => new MetaWidgetOld.Button(() =>
            {
                option.OnClick();

                try
                {
                    NebulaManager.Instance.StartDelayAction(0f, RefreshIfOpen);
                }
                catch
                {
                    RefreshIfOpen();
                }
            }, buttonAttr)
            {
                TextMargin = 0.14f,
                RawText = option.Name() + " : " + option.Value(),
                PostBuilder = (button, _, _) =>
                {
                    var detail = option.DetailText;
                    if (!string.IsNullOrEmpty(detail)) button.SetRawOverlay(detail);
                }
            },
            Columns, Rows, 0, RowHeight, fixedHeight: true);

        widget.Append(new MetaWidgetOld.VerticalMargin(0.16f));

        var bottom = new List<MetaWidgetOld.Button>();
        if (page > 0)
        {
            bottom.Add(new MetaWidgetOld.Button(() => { page--; Build(); }, buttonAttr)
            {
                TextMargin = 0.14f,
                RawText = "<",
                Alignment = IMetaWidgetOld.AlignmentOption.Center
            });
        }

        if (page < pageCount - 1)
        {
            bottom.Add(new MetaWidgetOld.Button(() => { page++; Build(); }, buttonAttr)
            {
                TextMargin = 0.14f,
                RawText = ">",
                Alignment = IMetaWidgetOld.AlignmentOption.Center
            });
        }

        bottom.Add(new MetaWidgetOld.Button(Close, buttonAttr)
        {
            TextMargin = 0.14f,
            RawText = "关闭",
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        widget.Append(bottom, b => b, 3, -1, 0, RowHeight, false, IMetaWidgetOld.AlignmentOption.Center);

        screen.SetWidget(widget);
    }
}
