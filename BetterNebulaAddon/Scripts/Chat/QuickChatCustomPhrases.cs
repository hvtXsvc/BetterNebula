using System;
using System.Collections.Generic;
using System.IO;
using AmongUs.Data;
using AmongUs.QuickChat;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using InnerNet;
using Nebula;
using Nebula.Behavior;
using Nebula.Modules;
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

[Serializable]
public sealed class QuickPhraseFile
{
    [JsonSerializableField]
    public List<string> Phrases = [];
}

internal static class QuickPhraseStore
{
    private static QuickPhraseFile? file;

    public static string ConfigPath =>
        Path.Combine(Application.persistentDataPath, "BetterNebulaQuickPhrases.json");

    public static List<string> Phrases
    {
        get
        {
            EnsureLoaded();
            return file!.Phrases;
        }
    }

    private static void EnsureLoaded()
    {
        if (file != null) return;

        try
        {
            file = File.Exists(ConfigPath)
                ? JsonStructure.Deserialize<QuickPhraseFile>(File.ReadAllText(ConfigPath))
                : new QuickPhraseFile();
        }
        catch
        {
            file = new QuickPhraseFile();
        }

        file ??= new QuickPhraseFile();
        file.Phrases ??= [];
    }

    public static void Save()
    {
        EnsureLoaded();
        try
        {
            string? dir = Path.GetDirectoryName(ConfigPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, file!.Serialize());
        }
        catch
        {
        }
    }

    public static void Add(string text)
    {
        string trimmed = text.Trim();
        if (trimmed.Length == 0) return;
        Phrases.Add(trimmed);
        Save();
    }

    public static void Update(int index, string text)
    {
        if (index < 0 || index >= Phrases.Count) return;
        string trimmed = text.Trim();
        if (trimmed.Length == 0) return;
        Phrases[index] = trimmed;
        Save();
    }

    public static void Remove(int index)
    {
        if (index < 0 || index >= Phrases.Count) return;
        Phrases.RemoveAt(index);
        Save();
    }
}

[HarmonyPatch(typeof(QuickChatMenuPhrasesPage), nameof(QuickChatMenuPhrasesPage.ShowTagPage), typeof(float), typeof(Il2CppReferenceArray<QuickChatTag>))]
public static class QuickChatFavoritesShowPatch
{
    [HarmonyPostfix]
    public static void Postfix(QuickChatMenuPhrasesPage __instance)
    {
        QuickChatCustomPhrasesUI.OnShowTagPage(__instance);
    }
}

[HarmonyPatch(typeof(QuickChatMenuPhrasesPage), nameof(QuickChatMenuPhrasesPage.Hide))]
public static class QuickChatFavoritesHidePatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        QuickChatCustomPhrasesUI.ClearCustomButtons();
    }
}

internal static class QuickChatCustomPhrasesUI
{
    private const float RowHeight = 0.44f;
    private const float RowGap = 0.10f;
    private const int DialogOrder = 32750;

    private static readonly List<GameObject> spawnedButtons = new();
    private static QuickChatMenuPhrasesPage? activePage;
    private static MetaScreen? editorScreen;

    internal static bool IsEditorOpen => editorScreen != null;

    internal static void OnShowTagPage(QuickChatMenuPhrasesPage page)
    {
        ClearCustomButtons();
        activePage = null;

        try
        {
            if (page == null) return;
            if (!IsFavoritePage(page)) return;

            activePage = page;
            BuildCustomButtons(page);
        }
        catch
        {
        }
    }

    private static bool IsFavoritePage(QuickChatMenuPhrasesPage page)
    {
        try
        {
            var favTag = page.Menu?.Data?.Tags?.Favorite;
            var tags = page.Tags;
            if (favTag == null || tags == null || tags.Length == 0) return false;
            for (int i = 0; i < tags.Length; i++)
            {
                if (tags[i] == favTag) return true;
            }
        }
        catch
        {
        }
        return false;
    }

    internal static void ClearCustomButtons()
    {
        for (int i = 0; i < spawnedButtons.Count; i++)
        {
            try
            {
                if (spawnedButtons[i] != null) UnityEngine.Object.Destroy(spawnedButtons[i]);
            }
            catch
            {
            }
        }
        spawnedButtons.Clear();
    }

    private static void RefreshActivePage()
    {
        if (activePage == null || !activePage.gameObject.activeInHierarchy) return;
        ClearCustomButtons();
        BuildCustomButtons(activePage);
    }

    private static void BuildCustomButtons(QuickChatMenuPhrasesPage page)
    {
        Transform? container = page.phraseButtonTemplate != null ? page.phraseButtonTemplate.transform.parent : null;
        if (container == null) return;

        float contentWidth = Mathf.Max(1.6f, page.Width - 0.24f);
        float y = 0f;

        try
        {
            var dyn = page.dynamicButtons;
            if (dyn != null && dyn.Length > 0)
            {
                var last = dyn[dyn.Length - 1];
                if (last != null)
                {
                    y = last.transform.localPosition.y - last.Height - RowGap;
                }
            }
        }
        catch
        {
        }

        CreateButton(
            container,
            "BN_AddPhrase",
            new Vector3(contentWidth * 0.5f, y - RowHeight * 0.5f, -5f),
            new Vector2(contentWidth, RowHeight),
            "+ 添加自定义短语",
            TextAlignmentOptions.Center,
            UnityEngine.Color.white,
            () => OpenEditor(-1));
        y -= RowHeight + RowGap;

        var phrases = QuickPhraseStore.Phrases;

        for (int i = 0; i < phrases.Count; i++)
        {
            int index = i;
            string phrase = phrases[i];

            var sendBtn = CreateButton(
                container,
                "BN_Phrase_" + i,
                new Vector3(contentWidth * 0.5f, y - RowHeight * 0.5f, -5f),
                new Vector2(contentWidth, RowHeight),
                phrase,
                TextAlignmentOptions.Left,
                UnityEngine.Color.white,
                () => SendCustomPhrase(phrase),
                disableRichText: true);

            if (sendBtn != null)
            {
                var extra = sendBtn.gameObject.AddComponent<ExtraPassiveBehaviour>();
                extra.OnRightClicked += () => OpenEditor(index);
            }

            y -= RowHeight + RowGap;
        }

        try
        {
            if (page.scroller != null)
            {
                page.scroller.SetSize(page.Width, page.Height);
                page.scroller.SetContentHeight(Mathf.Abs(y) + 0.1f);
            }
        }
        catch
        {
        }
    }

    private static PassiveButton? CreateButton(
        Transform parent,
        string name,
        Vector3 localPos,
        Vector2 size,
        string label,
        TextAlignmentOptions alignment,
        UnityEngine.Color tint,
        Action onClick,
        bool disableRichText = false)
    {
        try
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = VanillaAsset.TextButtonSprite;
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.tileMode = SpriteTileMode.Continuous;
            sr.size = size;
            sr.color = tint;

            var collider = go.AddComponent<BoxCollider2D>();
            collider.size = size;
            collider.isTrigger = true;

            var text = UnityEngine.Object.Instantiate(VanillaAsset.StandardTextPrefab, go.transform);
            text.transform.localPosition = new Vector3(0f, 0f, -0.1f);
            text.rectTransform.sizeDelta = new Vector2(Mathf.Max(0.2f, size.x - 0.18f), Mathf.Max(0.2f, size.y - 0.08f));
            text.alignment = alignment;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.85f;
            text.fontSizeMax = 1.45f;
            text.fontSize = 1.35f;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = !disableRichText;
            text.color = tint;
            text.sortingOrder = 15;
            text.text = label;

            var button = go.SetUpButton(withSound: true, sr, new VColor(tint.r, tint.g, tint.b, tint.a));
            button.OnClick.AddListener((UnityEngine.Events.UnityAction)onClick);

            spawnedButtons.Add(go);
            return button;
        }
        catch
        {
            return null;
        }
    }

    private static void SendCustomPhrase(string phrase)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(phrase)) return;

            var local = PlayerControl.LocalPlayer;
            var chat = HudManager.Instance != null ? HudManager.Instance.Chat : null;
            if (local == null || chat == null) return;

            float remain = 3f - chat.timeSinceLastMessage;
            if (remain > 0f)
            {
                if (chat.sendRateMessageText != null)
                {
                    chat.sendRateMessageText.gameObject.SetActive(true);
                    chat.sendRateMessageText.text = DestroyableSingleton<TranslationController>.Instance.GetString(
                        StringNames.ChatRateLimit,
                        new Il2CppReferenceArray<Il2CppSystem.Object>(new Il2CppSystem.Object[] { Mathf.CeilToInt(remain) }));
                }
                return;
            }

            if (DataManager.Settings.Multiplayer.ChatMode == QuickChatModes.FreeChatOrQuickChat && chat.freeChatField != null)
            {
                if (chat.quickChatMenu != null && chat.quickChatMenu.IsOpen)
                {
                    chat.quickChatMenu.CloseImmediately();
                }

                FreeChatRichInputHelper.SendRaw(chat, phrase);
                return;
            }

            local.RpcSendChat(phrase);
            chat.timeSinceLastMessage = 0f;
        }
        catch
        {
        }
    }

    private static void CloseEditor()
    {
        try
        {
            TextField.LoseAllFocus();
            editorScreen?.CloseScreen();
        }
        catch
        {
        }
        editorScreen = null;
    }

    private static void OpenEditor(int editIndex)
    {
        CloseEditor();

        var hud = HudManager.Instance;
        if (hud == null) return;

        bool isEdit = editIndex >= 0 && editIndex < QuickPhraseStore.Phrases.Count;
        string initial = isEdit ? QuickPhraseStore.Phrases[editIndex] : "";

        editorScreen = MetaScreen.GenerateWindow(
            new Vector2(5.2f, 2.5f),
            hud.transform,
            new VVector3(0f, 0f, -760f),
            true,
            false,
            false,
            true);

        var window = editorScreen.transform.parent;
        editorScreen.transform.localPosition = new Vector3(0f, 0f, -0.5f);

        var clickGuard = window?.Find("ClickGuard");
        if (clickGuard != null) clickGuard.localPosition = new Vector3(0f, 0f, 0.5f);

        var closeBtn = window?.Find("CloseButton");
        if (closeBtn != null)
        {
            var cp = closeBtn.localPosition;
            closeBtn.localPosition = new Vector3(cp.x, cp.y, -0.5f);
            var closeSr = closeBtn.GetComponent<SpriteRenderer>();
            if (closeSr != null) closeSr.sortingOrder = DialogOrder + 1;
        }

        var sorting = editorScreen.GetComponent<SortingGroup>();
        if (sorting != null)
        {
            sorting.enabled = true;
            sorting.sortingOrder = DialogOrder;
        }

        var bg = window?.Find("Background")?.GetComponent<SpriteRenderer>();
        if (bg != null) bg.sortingOrder = DialogOrder - 1;

        var black = window?.Find("BlackScreen")?.GetComponent<SpriteRenderer>();
        if (black != null) black.sortingOrder = DialogOrder - 2;

        var field = new Variable<TextField>();
        var page = new MetaWidgetOld();

        page.Append(new MetaWidgetOld.Text(new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(4.6f, 0.34f),
            Alignment = TextAlignmentOptions.Center
        }.EditFontSize(1.4f, 1.1f, 1.5f))
        {
            RawText = isEdit ? "编辑自定义短语" : "添加自定义短语",
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.08f));

        page.Append(new MetaWidgetOld.TextInput(2, 1.35f, new VVector2(4.5f, 0.72f))
        {
            TextFieldRef = field,
            DefaultText = initial,
            Hint = "输入短语内容",
            TextPredicate = c => c != '\r' && c != '\n'
        });

        page.Append(new MetaWidgetOld.VerticalMargin(0.12f));

        var btnAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
        {
            Size = new VVector2(1.1f, 0.30f)
        }.EditFontSize(1.15f, 0.9f, 1.25f);

        var buttons = new List<IMetaParallelPlacableOld>();
        buttons.Add(new MetaWidgetOld.Button(CloseEditor, btnAttr)
        {
            RawText = "取消",
            TextMargin = 0.08f,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        if (isEdit)
        {
            var redAttr = new TextAttributeOld(TextAttributeOld.BoldAttr)
            {
                Size = new VVector2(1.1f, 0.30f),
                Color = VColor.Red
            }.EditFontSize(1.15f, 0.9f, 1.25f);

            buttons.Add(new MetaWidgetOld.HorizonalMargin(0.12f));
            buttons.Add(new MetaWidgetOld.Button(() =>
            {
                QuickPhraseStore.Remove(editIndex);
                CloseEditor();
                RefreshActivePage();
            }, redAttr)
            {
                RawText = "删除",
                TextMargin = 0.08f,
                Alignment = IMetaWidgetOld.AlignmentOption.Center
            });
        }

        buttons.Add(new MetaWidgetOld.HorizonalMargin(0.12f));
        buttons.Add(new MetaWidgetOld.Button(() =>
        {
            string val = field.Value?.Text?.Trim() ?? "";
            if (val.Length > 100) val = val.Substring(0, 100);
            if (val.Length > 0)
            {
                if (isEdit) QuickPhraseStore.Update(editIndex, val);
                else QuickPhraseStore.Add(val);
            }
            CloseEditor();
            RefreshActivePage();
        }, btnAttr)
        {
            RawText = "保存",
            TextMargin = 0.08f,
            Alignment = IMetaWidgetOld.AlignmentOption.Center
        });

        page.Append(new CombinedWidgetOld(0.38f, IMetaWidgetOld.AlignmentOption.Center, buttons.ToArray()));
        editorScreen.SetWidget(page);

        try
        {
            field.Value?.GainFocus();
        }
        catch
        {
        }
    }
}
