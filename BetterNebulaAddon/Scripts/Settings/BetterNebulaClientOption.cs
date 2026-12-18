using System;
using System.Collections.Generic;
using Nebula.Modules;

namespace BetterNebula.Settings;

public sealed class BetterNebulaClientOption
{
    private static readonly List<BetterNebulaClientOption> all = new();

    public int Order { get; }

    public string Key { get; }

    public string Category { get; }

    public Func<string> Name { get; }
    public Func<string> Value { get; }
    public Action OnClick { get; }

    public Func<bool>? Visible { get; private set; }

    public string? DetailText { get; private set; }

    private BetterNebulaClientOption(string key, int order, string category, Func<string> name, Func<string> value, Action onClick)
    {
        Key = key;
        Order = order;
        Category = category;
        Name = name;
        Value = value;
        OnClick = onClick;
    }

    public bool IsVisible => Visible == null || Visible();

    public BetterNebulaClientOption SetVisible(Func<bool>? visible)
    {
        Visible = visible;
        return this;
    }

    public BetterNebulaClientOption SetDetail(string? detail)
    {
        DetailText = detail;
        return this;
    }

    public static IReadOnlyList<BetterNebulaClientOption> All => all;

    public static BetterNebulaClientOption Register(
        string key, int order, string category, Func<string> name, Func<string> value, Action onClick)
    {
        var option = new BetterNebulaClientOption(key, order, category, name, value, onClick);
        all.Add(option);
        return option;
    }

    public static BetterNebulaClientOption Register(
        ClientOption option,
        int order,
        string category,
        string? displayName = null,
        Func<string>? displayValue = null,
        Func<bool>? visible = null)
    {
        option.ShowOnClientSetting = false;

        var registered = Register(
            option.RawKey,
            order,
            category,
            () => displayName ?? option.DisplayName,
            displayValue ?? (() => option.DisplayValue),
            option.Increment);

        if (visible != null) registered.SetVisible(visible);
        try
        {
            registered.SetDetail(option.DisplayDetail);
        }
        catch
        {
        }

        return registered;
    }

    public static List<BetterNebulaClientOption> SortedVisible()
    {
        var list = new List<BetterNebulaClientOption>();
        foreach (var option in all)
        {
            if (option.IsVisible) list.Add(option);
        }

        list.Sort((a, b) => a.Order.CompareTo(b.Order));
        return list;
    }
}
