using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using AmongUs.InnerNet.GameDataMessages;
using BetterNebula.Scripts.Settings;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace BetterNebula.Scripts.Patches;

internal static class FreeChatRichInputHelper
{
    private static readonly HashSet<int> ChatBoxIds = new();
    private static readonly Dictionary<int, SelectionState> States = new();
    private static readonly Color SelectionColor = new(0.22f, 0.44f, 0.80f, 0.65f);
    private static readonly Regex SizeTagRegex = new(@"</?size(?:\s*=[^>]*)?>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static Sprite? whiteQuadSprite;
    private static bool bypassFilter;

    internal sealed class SelectionState
    {
        public FreeChatInputField? Field;
        public int Anchor = -1;
        public bool Dragging;
        public int LastMouseDownFrame = -1;
        public int LastMouseHitIndex;
        public float LastClickTime = -10f;
        public Vector2 LastClickScreen;
        public int ClickCount;
        public float ShiftRepeatTimer;
        public Transform? HighlightRoot;
        public readonly List<SpriteRenderer> HighlightPool = new();

        public bool HasSelection(int caret, int textLen)
        {
            if (Anchor < 0) return false;
            int a = Mathf.Clamp(Anchor, 0, textLen);
            int c = Mathf.Clamp(caret, 0, textLen);
            return a != c;
        }

        public void ClearSelection()
        {
            Anchor = -1;
            Dragging = false;
            HideHighlights();
        }

        public void HideHighlights()
        {
            for (int i = 0; i < HighlightPool.Count; i++)
            {
                if (HighlightPool[i] != null) HighlightPool[i].gameObject.SetActive(false);
            }
        }
    }

    internal static bool IsUnlocked => bypassFilter || BetterNebulaGameplaySettings.UnlockChatBox;

    internal static string StripSizeTags(string text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        if (text.IndexOf('<') < 0) return text;

        string cur = text;
        for (int pass = 0; pass < 4; pass++)
        {
            string next = SizeTagRegex.Replace(cur, string.Empty);
            if (string.Equals(next, cur, StringComparison.Ordinal)) break;
            cur = next;
        }
        return cur;
    }

    internal static void Register(FreeChatInputField? field)
    {
        if (field == null || field.textArea == null) return;
        int id = field.textArea.GetInstanceID();
        ChatBoxIds.Add(id);
        var state = GetState(field.textArea);
        state.Field = field;
        ApplyMode(field.textArea);
    }

    internal static void Register(TextBoxTMP? box)
    {
        if (box == null) return;
        int id = box.GetInstanceID();
        ChatBoxIds.Add(id);
        var state = GetState(box);
        if (state.Field == null)
        {
            try { state.Field = box.GetComponentInParent<FreeChatInputField>(); } catch { }
        }
        ApplyMode(box);
    }

    internal static bool IsChatBox(TextBoxTMP? box)
    {
        if (box == null) return false;
        int id = box.GetInstanceID();
        if (ChatBoxIds.Contains(id)) return true;

        try
        {
            var field = box.GetComponentInParent<FreeChatInputField>();
            if (field != null)
            {
                ChatBoxIds.Add(id);
                GetState(box).Field = field;
                ApplyMode(box);
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    internal static SelectionState GetState(TextBoxTMP box)
    {
        int id = box.GetInstanceID();
        if (!States.TryGetValue(id, out var state))
        {
            state = new SelectionState();
            States[id] = state;
        }
        return state;
    }

    internal static bool IsChatActive()
    {
        try
        {
            var chat = HudManager.InstanceExists ? HudManager.Instance.Chat : null;
            return chat != null && chat.IsOpenOrOpening && !QuickChatCustomPhrasesUI.IsEditorOpen;
        }
        catch
        {
            return false;
        }
    }

    internal static void ApplyMode(TextBoxTMP? box)
    {
        if (box == null) return;
        try
        {
            bool unlocked = BetterNebulaGameplaySettings.UnlockChatBox;
            box.AllowSymbols = true;
            box.AllowEmail = unlocked;
            box.AllowPaste = unlocked;
            box.allowAllCharacters = unlocked;
            if (box.outputText != null)
            {
                box.outputText.richText = !unlocked;
            }
        }
        catch
        {
        }
    }

    internal static void RefreshActiveChatBox()
    {
        try
        {
            var chat = HudManager.Instance != null ? HudManager.Instance.Chat : null;
            var box = chat != null && chat.freeChatField != null ? chat.freeChatField.textArea : null;
            if (box != null)
            {
                ApplyMode(box);
                if (box.outputText != null)
                {
                    box.outputText.ForceMeshUpdate(true, true);
                }
                UpdateHighlights(box, GetState(box));
            }
        }
        catch
        {
        }
    }

    internal static void SendRaw(ChatController chat, string text)
    {
        if (chat == null || chat.freeChatField == null || chat.freeChatField.textArea == null) return;
        Register(chat.freeChatField);
        bypassFilter = true;
        try
        {
            chat.freeChatField.textArea.SetText(text, "");
            chat.SendChat();
        }
        finally
        {
            bypassFilter = false;
            ApplyMode(chat.freeChatField.textArea);
        }
    }

    internal static void ClearSelection(TextBoxTMP? box)
    {
        if (box == null) return;
        if (States.TryGetValue(box.GetInstanceID(), out var state))
        {
            state.ClearSelection();
        }
    }

    internal static int ClampToCodePoint(string s, int index)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        index = Mathf.Clamp(index, 0, s.Length);
        if (index > 0 && index < s.Length && char.IsLowSurrogate(s[index]) && char.IsHighSurrogate(s[index - 1]))
        {
            index--;
        }
        return index;
    }

    internal static int StepLeft(string s, int pos)
    {
        pos = ClampToCodePoint(s, pos);
        if (pos <= 0) return 0;
        pos--;
        if (pos > 0 && char.IsLowSurrogate(s[pos]) && char.IsHighSurrogate(s[pos - 1])) pos--;
        return pos;
    }

    internal static int StepRight(string s, int pos)
    {
        pos = ClampToCodePoint(s, pos);
        if (pos >= s.Length) return s.Length;
        if (char.IsHighSurrogate(s[pos]) && pos + 1 < s.Length && char.IsLowSurrogate(s[pos + 1])) return pos + 2;
        return pos + 1;
    }

    internal static void ReplaceRange(TextBoxTMP box, SelectionState state, int start, int end, string insertText)
    {
        string old = box.text ?? "";
        start = ClampToCodePoint(old, start);
        end = ClampToCodePoint(old, end);
        if (end < start) (start, end) = (end, start);

        string cleanInsert = (insertText ?? "").Replace("\r", "").Replace("\n", "");
        string next = old.Substring(0, start) + cleanInsert + old.Substring(end);
        int limit = box.characterLimit;
        if (limit > 0 && next.Length > limit)
        {
            int allowed = Mathf.Max(0, limit - (old.Length - (end - start)));
            if (allowed < cleanInsert.Length)
            {
                cleanInsert = TruncateClean(cleanInsert, allowed);
                next = old.Substring(0, start) + cleanInsert + old.Substring(end);
            }
        }

        int targetCaret = ClampToCodePoint(next, start + cleanInsert.Length);
        state.ClearSelection();
        box.SetText(next, "");
        int finalLen = box.text != null ? box.text.Length : 0;
        box.caretPos = ClampToCodePoint(box.text ?? "", Mathf.Min(targetCaret, finalLen));
        SetPipeSafe(box);
        UpdateHighlights(box, state);
    }

    internal static string TruncateClean(string s, int maxLen)
    {
        if (maxLen <= 0 || string.IsNullOrEmpty(s)) return "";
        if (s.Length <= maxLen) return s;
        int len = maxLen;
        if (len > 0 && char.IsHighSurrogate(s[len - 1])) len--;
        return s.Substring(0, Mathf.Max(0, len));
    }

    internal static Camera? GetUiCamera()
    {
        if (HudManager.InstanceExists && HudManager.Instance.UICamera != null)
            return HudManager.Instance.UICamera;
        return Camera.main;
    }

    internal static Vector3 ScreenToWorld2D(Camera cam, Vector3 screenPos)
    {
        return cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, cam.nearClipPlane));
    }

    internal static bool IsOverSubmitButton(FreeChatInputField? field, Vector2 world2D)
    {
        if (field == null) return false;
        try
        {
            var btn = field.submitButton;
            if (btn == null || !btn.gameObject.activeInHierarchy) return false;
            var cols = btn.GetComponentsInChildren<Collider2D>(false);
            if (cols != null)
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null && cols[i].enabled && cols[i].OverlapPoint(world2D))
                        return true;
                }
            }
        }
        catch
        {
        }
        return false;
    }

    internal static bool IsOverTextArea(TextBoxTMP box, FreeChatInputField? field, Vector2 world2D)
    {
        if (IsOverSubmitButton(field, world2D)) return false;

        try
        {
            if (box.colliders != null)
            {
                for (int i = 0; i < box.colliders.Length; i++)
                {
                    var c = box.colliders[i];
                    if (c != null && c.enabled && c.OverlapPoint(world2D))
                        return true;
                }
            }
        }
        catch
        {
        }

        try
        {
            if (box.outputText != null)
            {
                var rt = box.outputText.rectTransform;
                Vector3 local = box.outputText.transform.InverseTransformPoint(
                    new Vector3(world2D.x, world2D.y, box.outputText.transform.position.z));
                Rect r = rt.rect;
                if (local.x >= r.xMin - 0.14f && local.x <= r.xMax + 0.10f &&
                    local.y >= r.yMin - 0.18f && local.y <= r.yMax + 0.18f)
                {
                    return true;
                }
            }
        }
        catch
        {
        }

        try
        {
            if (field != null && field.Background != null)
            {
                Bounds b = field.Background.bounds;
                if (world2D.x >= b.min.x && world2D.x <= b.max.x &&
                    world2D.y >= b.min.y && world2D.y <= b.max.y)
                {
                    return true;
                }
            }
        }
        catch
        {
        }

        return false;
    }

    internal static bool IsMousePressInsideChatBox(TextBoxTMP box, SelectionState state)
    {
        if (!IsChatActive()) return false;
        if (!Input.GetMouseButton(0) && !Input.GetMouseButtonDown(0)) return false;
        if (state.Dragging) return true;

        var cam = GetUiCamera();
        if (cam == null) return false;
        Vector3 w = ScreenToWorld2D(cam, Input.mousePosition);
        return IsOverTextArea(box, state.Field, new Vector2(w.x, w.y));
    }

    internal static int HitTestCharIndex(TextBoxTMP box, Camera cam, Vector3 screenPos, Vector3 worldPos)
    {
        string text = box.text ?? "";
        if (text.Length == 0 || box.outputText == null) return 0;

        var output = box.outputText;
        var info = output.textInfo;
        if (info == null || info.lineCount <= 0 || info.characterCount <= 0)
        {
            output.ForceMeshUpdate(true, true);
            info = output.textInfo;
        }
        if (info == null || info.lineCount <= 0 || info.characterCount <= 0) return text.Length;

        Vector3 local = output.transform.InverseTransformPoint(
            new Vector3(worldPos.x, worldPos.y, output.transform.position.z));

        int lineCount = info.lineCount;
        int charCount = info.characterCount;
        var lines = info.lineInfo;
        var chars = info.characterInfo;

        try
        {
            int rawIdx = TMP_TextUtilities.GetCursorIndexFromPosition(output, screenPos, cam, out CaretPosition side);
            if (rawIdx >= 0 && rawIdx < charCount)
            {
                var ci = chars[rawIdx];
                if (local.y <= lines[0].ascender + 0.12f && local.y >= lines[lineCount - 1].descender - 0.12f)
                {
                    int strIdx = side == CaretPosition.Right
                        ? ci.index + Mathf.Max(1, ci.stringLength)
                        : ci.index;
                    return ClampToCodePoint(text, Mathf.Clamp(strIdx, 0, text.Length));
                }
            }
        }
        catch
        {
        }

        int bestLine = 0;
        if (local.y >= lines[0].ascender)
        {
            bestLine = 0;
        }
        else if (local.y <= lines[lineCount - 1].descender)
        {
            bestLine = lineCount - 1;
        }
        else
        {
            float bestDist = float.MaxValue;
            for (int l = 0; l < lineCount; l++)
            {
                var li = lines[l];
                if (local.y <= li.ascender && local.y >= li.descender)
                {
                    bestLine = l;
                    break;
                }
                float midY = (li.ascender + li.descender) * 0.5f;
                float d = Mathf.Abs(local.y - midY);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestLine = l;
                }
            }
        }

        var line = lines[bestLine];
        int first = Mathf.Clamp(line.firstCharacterIndex, 0, charCount - 1);
        int last = Mathf.Clamp(line.lastCharacterIndex, first, charCount - 1);

        for (int k = first; k <= last; k++)
        {
            var ci = chars[k];
            float left = ci.origin;
            float right = ci.xAdvance > left ? ci.xAdvance : ci.topRight.x;
            float mid = (left + right) * 0.5f;
            if (local.x < mid)
            {
                return ClampToCodePoint(text, ci.index);
            }
        }

        var lastCi = chars[last];
        int afterLast = lastCi.index + Mathf.Max(1, lastCi.stringLength);
        return ClampToCodePoint(text, Mathf.Min(afterLast, text.Length));
    }

    internal static void SelectWordAt(string text, int index, out int start, out int end)
    {
        if (string.IsNullOrEmpty(text))
        {
            start = 0;
            end = 0;
            return;
        }

        int pos = Mathf.Clamp(index, 0, text.Length - 1);
        int cat = CharCategory(text[pos]);
        start = pos;
        while (start > 0 && CharCategory(text[start - 1]) == cat) start--;
        end = pos + 1;
        while (end < text.Length && CharCategory(text[end]) == cat) end++;
        start = ClampToCodePoint(text, start);
        end = ClampToCodePoint(text, end);
    }

    private static int CharCategory(char c)
    {
        if (char.IsWhiteSpace(c)) return 0;
        if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_') return 1;
        if (c >= 0x4E00 && c <= 0x9FFF) return 2;
        return 3;
    }

    internal static void SetPipeSafe(TextBoxTMP box)
    {
        if (box == null || box.Pipe == null) return;
        try
        {
            box.SetPipePosition();
            return;
        }
        catch
        {
        }

        try
        {
            var output = box.outputText;
            var info = output != null ? output.textInfo : null;
            if (output == null || info == null || info.characterCount <= 0 || info.lineCount <= 0)
            {
                box.Pipe.transform.localPosition = new Vector3(0f, box.caretYOffset, box.Pipe.transform.localPosition.z);
                return;
            }

            string text = box.text ?? "";
            int target = ClampToCodePoint(text, box.caretPos);
            int charCount = info.characterCount;
            var chars = info.characterInfo;

            int ciIdx = charCount;
            for (int k = 0; k < charCount; k++)
            {
                if (chars[k].index >= target)
                {
                    ciIdx = k;
                    break;
                }
            }

            float x;
            int lineNum;
            if (ciIdx <= 0)
            {
                x = chars[0].origin;
                lineNum = chars[0].lineNumber;
            }
            else if (ciIdx >= charCount)
            {
                var prev = chars[charCount - 1];
                x = prev.xAdvance > prev.origin ? prev.xAdvance : prev.topRight.x;
                lineNum = prev.lineNumber;
            }
            else
            {
                var prev = chars[ciIdx - 1];
                var next = chars[ciIdx];
                if (prev.lineNumber == next.lineNumber)
                {
                    x = prev.xAdvance > prev.origin ? prev.xAdvance : prev.topRight.x;
                    lineNum = prev.lineNumber;
                }
                else
                {
                    x = next.origin;
                    lineNum = next.lineNumber;
                }
            }

            float y = box.caretYOffset;
            if (info.lineCount == 2)
            {
                y = Mathf.Abs(lineNum - 1) * (box.caretYOffset * 2f);
            }
            else if (info.lineCount > 2)
            {
                lineNum = Mathf.Clamp(lineNum, 0, info.lineCount - 1);
                var li = info.lineInfo[lineNum];
                y = (li.ascender + li.descender) * 0.5f;
            }

            Vector3 local = box.Pipe.transform.localPosition;
            box.Pipe.transform.localPosition = new Vector3(x - 0.01f, y, local.z);
        }
        catch
        {
        }
    }

    internal static void UpdateHighlights(TextBoxTMP box, SelectionState state)
    {
        if (box == null || box.outputText == null || !box.hasFocus || !box.gameObject.activeInHierarchy)
        {
            state.HideHighlights();
            return;
        }

        string text = box.text ?? "";
        if (!state.HasSelection(box.caretPos, text.Length))
        {
            state.HideHighlights();
            return;
        }

        try
        {
            var output = box.outputText;
            var info = output.textInfo;
            if (info == null || info.characterCount <= 0 || info.lineCount <= 0)
            {
                output.ForceMeshUpdate(true, true);
                info = output.textInfo;
            }
            if (info == null || info.characterCount <= 0 || info.lineCount <= 0)
            {
                state.HideHighlights();
                return;
            }

            int selStart = Mathf.Min(Mathf.Clamp(state.Anchor, 0, text.Length), Mathf.Clamp(box.caretPos, 0, text.Length));
            int selEnd = Mathf.Max(Mathf.Clamp(state.Anchor, 0, text.Length), Mathf.Clamp(box.caretPos, 0, text.Length));

            EnsureHighlightRoot(box, state);
            if (state.HighlightRoot == null) return;

            var bg = state.Field != null ? state.Field.Background : box.Background;
            int sortLayer = output.sortingLayerID;
            int sortOrder = (bg != null && bg.sortingLayerID == sortLayer && bg.sortingOrder < output.sortingOrder)
                ? output.sortingOrder - 1
                : output.sortingOrder;

            int charCount = info.characterCount;
            int lineCount = info.lineCount;
            var chars = info.characterInfo;
            var lines = info.lineInfo;

            int quadIndex = 0;
            for (int l = 0; l < lineCount; l++)
            {
                var li = lines[l];
                if (li.characterCount <= 0) continue;

                int first = Mathf.Clamp(li.firstCharacterIndex, 0, charCount - 1);
                int last = Mathf.Clamp(li.lastCharacterIndex, first, charCount - 1);

                bool hasSpan = false;
                float minX = 0f;
                float maxX = 0f;

                for (int k = first; k <= last; k++)
                {
                    var ci = chars[k];
                    int cStart = ci.index;
                    int cEnd = cStart + Mathf.Max(1, ci.stringLength);
                    if (cEnd <= selStart || cStart >= selEnd) continue;

                    float left = ci.origin;
                    float right = ci.xAdvance > left ? ci.xAdvance : ci.topRight.x;
                    if (!hasSpan)
                    {
                        minX = left;
                        maxX = right;
                        hasSpan = true;
                    }
                    else
                    {
                        if (left < minX) minX = left;
                        if (right > maxX) maxX = right;
                    }
                }

                if (!hasSpan) continue;

                float width = Mathf.Max(0.03f, maxX - minX);
                float top = li.ascender + 0.02f;
                float bot = li.descender - 0.02f;
                float height = Mathf.Max(0.06f, top - bot);

                var sr = GetOrCreateQuad(state, quadIndex++, output.gameObject.layer);
                sr.sortingLayerID = sortLayer;
                sr.sortingOrder = sortOrder;
                sr.color = SelectionColor;
                sr.transform.localPosition = new Vector3((minX + maxX) * 0.5f, (top + bot) * 0.5f, 0.02f);
                sr.transform.localScale = new Vector3(width, height, 1f);
                sr.gameObject.SetActive(true);
            }

            for (int i = quadIndex; i < state.HighlightPool.Count; i++)
            {
                if (state.HighlightPool[i] != null) state.HighlightPool[i].gameObject.SetActive(false);
            }
        }
        catch
        {
            state.HideHighlights();
        }
    }

    private static void EnsureHighlightRoot(TextBoxTMP box, SelectionState state)
    {
        if (state.HighlightRoot != null) return;
        var go = new GameObject("BN_SelectionHighlights");
        go.layer = box.outputText.gameObject.layer;
        go.transform.SetParent(box.outputText.transform, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        state.HighlightRoot = go.transform;
    }

    private static Sprite GetWhiteQuadSprite()
    {
        if (whiteQuadSprite != null) return whiteQuadSprite;
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.SetPixel(0, 0, Color.white);
        tex.Apply(false, true);
        whiteQuadSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        whiteQuadSprite.hideFlags = HideFlags.HideAndDontSave;
        return whiteQuadSprite;
    }

    private static SpriteRenderer GetOrCreateQuad(SelectionState state, int index, int layer)
    {
        while (state.HighlightPool.Count <= index)
        {
            var go = new GameObject("Sel_" + state.HighlightPool.Count);
            go.layer = layer;
            go.transform.SetParent(state.HighlightRoot!, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetWhiteQuadSprite();
            sr.color = SelectionColor;
            go.SetActive(false);
            state.HighlightPool.Add(sr);
        }
        return state.HighlightPool[index];
    }
}

[HarmonyPatch(typeof(FreeChatInputField), nameof(FreeChatInputField.Awake))]
public static class FreeChatInputAwakePatch
{
    [HarmonyPostfix]
    public static void Postfix(FreeChatInputField __instance)
    {
        if (__instance != null && __instance.textArea != null)
        {
            FreeChatRichInputHelper.Register(__instance);
        }
    }
}

[HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.SetText), typeof(string), typeof(string))]
public static class TextBoxSetTextRichPatch
{
    [HarmonyPrefix]
    public static bool Prefix(TextBoxTMP __instance, string input, string inputCompo)
    {
        if (!FreeChatRichInputHelper.IsChatBox(__instance)) return true;

        bool unlocked = FreeChatRichInputHelper.IsUnlocked;
        if (__instance.outputText != null)
        {
            __instance.outputText.richText = !BetterNebulaGameplaySettings.UnlockChatBox;
        }

        if (!unlocked) return true;

        try
        {
            string oldText = __instance.text ?? "";
            string oldCompo = __instance.compoText ?? "";
            string src = input ?? "";
            string compo = inputCompo ?? "";

            bool hitEnter = false;
            int caret = __instance.caretPos + (src.Length - oldText.Length);
            var sb = new StringBuilder(src.Length);

            for (int idx = 0; idx < src.Length; idx++)
            {
                char ch = src[idx];
                if (ch == '\r' || ch == '\n')
                {
                    hitEnter = true;
                    caret--;
                    continue;
                }

                if (ch == '\b')
                {
                    if (sb.Length > 0)
                    {
                        char removed = sb[sb.Length - 1];
                        sb.Length--;
                        caret--;
                        if (char.IsLowSurrogate(removed) && sb.Length > 0 && char.IsHighSurrogate(sb[sb.Length - 1]))
                        {
                            sb.Length--;
                            caret--;
                        }
                    }
                    caret--;
                    continue;
                }

                if (ch < ' ' || ch == '\u007f')
                {
                    caret--;
                    continue;
                }

                if (__instance.ForceUppercase)
                {
                    ch = char.ToUpperInvariant(ch);
                }

                sb.Append(ch);
            }

            if (__instance.characterLimit > 0 && sb.Length > __instance.characterLimit)
            {
                int origLen = sb.Length;
                int limit = __instance.characterLimit;
                if (limit > 0 && char.IsHighSurrogate(sb[limit - 1])) limit--;
                sb.Length = Mathf.Max(0, limit);
                caret -= origLen - sb.Length;
            }

            string result = sb.ToString();
            caret = FreeChatRichInputHelper.ClampToCodePoint(result, Mathf.Clamp(caret, 0, result.Length));
            __instance.caretPos = caret;

            if (!string.Equals(result, oldText, StringComparison.Ordinal) ||
                !string.Equals(compo, oldCompo, StringComparison.Ordinal))
            {
                __instance.text = result;
                __instance.compoText = compo;

                string display = result;
                if (__instance.Hidden)
                {
                    display = new string('*', result.Length);
                }
                if (compo.Length > 0)
                {
                    int insertAt = Mathf.Clamp(caret, 0, display.Length);
                    display = display.Insert(insertAt, compo);
                }

                if (__instance.outputText != null)
                {
                    __instance.outputText.richText = !BetterNebulaGameplaySettings.UnlockChatBox;
                    __instance.outputText.text = display;
                    __instance.outputText.ForceMeshUpdate(true, true);
                }

                if (__instance.keyboard != null)
                {
                    __instance.keyboard.text = result;
                }

                __instance.OnChange?.Invoke();

                if (__instance.characterLimit > 0 && result.Length == __instance.characterLimit && __instance.SendOnFullChars)
                {
                    __instance.OnEnter?.Invoke();
                    __instance.LoseFocus();
                }
            }

            if (hitEnter)
            {
                __instance.OnEnter?.Invoke();
            }

            FreeChatRichInputHelper.SetPipeSafe(__instance);
            FreeChatRichInputHelper.UpdateHighlights(__instance, FreeChatRichInputHelper.GetState(__instance));
            return false;
        }
        catch
        {
            return true;
        }
    }
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSendChat), typeof(string))]
public static class PlayerControlRpcSendChatRichPatch
{
    [HarmonyPrefix]
    public static bool Prefix(PlayerControl __instance, ref string chatText, ref bool __result)
    {
        if (!FreeChatRichInputHelper.IsUnlocked) return true;
        if (string.IsNullOrEmpty(chatText) || chatText.IndexOf('<') < 0) return true;

        chatText = FreeChatRichInputHelper.StripSizeTags(chatText);
        if (string.IsNullOrWhiteSpace(chatText))
        {
            __result = false;
            return false;
        }

        if (chatText.IndexOf('<') < 0) return true;

        try
        {
            if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmClient &&
                HudManager.Instance != null && HudManager.Instance.Chat != null)
            {
                HudManager.Instance.Chat.AddChat(__instance, chatText, true);
            }

            if (AmongUsClient.Instance != null)
            {
                var msg = new RpcSendChatMessage(__instance.NetId, chatText);
                AmongUsClient.Instance.LateBroadcastReliableMessage(msg.Cast<IGameDataMessage>());
            }

            __result = true;
            return false;
        }
        catch
        {
            return true;
        }
    }
}

[HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.LoseFocus))]
public static class TextBoxLoseFocusSelectionPatch
{
    [HarmonyPrefix]
    public static bool Prefix(TextBoxTMP __instance)
    {
        if (!FreeChatRichInputHelper.IsChatBox(__instance)) return true;
        var state = FreeChatRichInputHelper.GetState(__instance);
        if (FreeChatRichInputHelper.IsMousePressInsideChatBox(__instance, state))
        {
            return false;
        }
        state.ClearSelection();
        return true;
    }
}

[HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.GiveFocus))]
public static class TextBoxGiveFocusCaretPatch
{
    [HarmonyPostfix]
    public static void Postfix(TextBoxTMP __instance)
    {
        if (!FreeChatRichInputHelper.IsChatBox(__instance)) return;
        var state = FreeChatRichInputHelper.GetState(__instance);
        if (state.LastMouseDownFrame == Time.frameCount)
        {
            string curText = __instance.text ?? "";
            __instance.caretPos = FreeChatRichInputHelper.ClampToCodePoint(curText, state.LastMouseHitIndex);
            FreeChatRichInputHelper.SetPipeSafe(__instance);
            FreeChatRichInputHelper.UpdateHighlights(__instance, state);
        }
    }
}

[HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.Clear))]
public static class TextBoxClearSelectionPatch
{
    [HarmonyPostfix]
    public static void Postfix(TextBoxTMP __instance)
    {
        if (FreeChatRichInputHelper.IsChatBox(__instance))
        {
            FreeChatRichInputHelper.ClearSelection(__instance);
        }
    }
}

[HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.Update))]
public static class TextBoxMouseAndSelectionPatch
{
    [HarmonyPrefix]
    public static bool Prefix(TextBoxTMP __instance)
    {
        if (__instance == null || !__instance.enabled) return true;
        if (!FreeChatRichInputHelper.IsChatBox(__instance)) return true;

        var state = FreeChatRichInputHelper.GetState(__instance);

        try
        {
            if (!FreeChatRichInputHelper.IsChatActive())
            {
                state.ClearSelection();
                return true;
            }

            var cam = FreeChatRichInputHelper.GetUiCamera();

            if (cam != null && Input.GetMouseButtonDown(0))
            {
                Vector3 mouseScreen = Input.mousePosition;
                Vector3 world = FreeChatRichInputHelper.ScreenToWorld2D(cam, mouseScreen);
                Vector2 world2D = new(world.x, world.y);

                if (FreeChatRichInputHelper.IsOverTextArea(__instance, state.Field, world2D))
                {
                    string curText = __instance.text ?? "";
                    int hit = FreeChatRichInputHelper.HitTestCharIndex(__instance, cam, mouseScreen, world);
                    state.LastMouseDownFrame = Time.frameCount;
                    state.LastMouseHitIndex = hit;

                    if (!__instance.hasFocus)
                    {
                        __instance.GiveFocus();
                    }

                    float now = Time.unscaledTime;
                    if (now - state.LastClickTime <= 0.35f &&
                        Vector2.Distance(state.LastClickScreen, new Vector2(mouseScreen.x, mouseScreen.y)) <= 10f)
                    {
                        state.ClickCount++;
                    }
                    else
                    {
                        state.ClickCount = 1;
                    }
                    state.LastClickTime = now;
                    state.LastClickScreen = new Vector2(mouseScreen.x, mouseScreen.y);

                    bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    if (state.ClickCount == 2 && curText.Length > 0)
                    {
                        FreeChatRichInputHelper.SelectWordAt(curText, hit, out int ws, out int we);
                        state.Anchor = ws;
                        __instance.caretPos = we;
                        state.LastMouseHitIndex = we;
                        state.Dragging = false;
                    }
                    else if (state.ClickCount >= 3 && curText.Length > 0)
                    {
                        state.Anchor = 0;
                        __instance.caretPos = curText.Length;
                        state.LastMouseHitIndex = curText.Length;
                        state.Dragging = false;
                    }
                    else if (shiftHeld)
                    {
                        if (state.Anchor < 0) state.Anchor = Mathf.Clamp(__instance.caretPos, 0, curText.Length);
                        __instance.caretPos = hit;
                        state.Dragging = true;
                    }
                    else
                    {
                        state.Anchor = hit;
                        __instance.caretPos = hit;
                        state.Dragging = true;
                    }

                    __instance.pipeBlinkTimer = 0f;
                    if (__instance.Pipe != null) __instance.Pipe.enabled = true;
                    FreeChatRichInputHelper.SetPipeSafe(__instance);
                    FreeChatRichInputHelper.UpdateHighlights(__instance, state);
                    return false;
                }
                else
                {
                    state.ClearSelection();
                }
            }

            if (state.Dragging)
            {
                if (Input.GetMouseButton(0) && cam != null)
                {
                    if (!__instance.hasFocus) __instance.GiveFocus();
                    Vector3 mouseScreen = Input.mousePosition;
                    Vector3 world = FreeChatRichInputHelper.ScreenToWorld2D(cam, mouseScreen);
                    int hit = FreeChatRichInputHelper.HitTestCharIndex(__instance, cam, mouseScreen, world);
                    if (__instance.caretPos != hit)
                    {
                        __instance.caretPos = hit;
                        __instance.pipeBlinkTimer = 0f;
                        if (__instance.Pipe != null) __instance.Pipe.enabled = true;
                        FreeChatRichInputHelper.SetPipeSafe(__instance);
                    }
                    FreeChatRichInputHelper.UpdateHighlights(__instance, state);
                    return false;
                }
                else
                {
                    state.Dragging = false;
                    string curText = __instance.text ?? "";
                    if (!state.HasSelection(__instance.caretPos, curText.Length))
                    {
                        state.Anchor = -1;
                        state.HideHighlights();
                    }
                }
            }

            if (!__instance.hasFocus)
            {
                state.HideHighlights();
                return true;
            }

            string text = __instance.text ?? "";
            bool hasSel = state.HasSelection(__instance.caretPos, text.Length);
            int selStart = hasSel ? Mathf.Min(Mathf.Clamp(state.Anchor, 0, text.Length), Mathf.Clamp(__instance.caretPos, 0, text.Length)) : 0;
            int selEnd = hasSel ? Mathf.Max(Mathf.Clamp(state.Anchor, 0, text.Length), Mathf.Clamp(__instance.caretPos, 0, text.Length)) : 0;

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (ctrl)
            {
                if (Input.GetKeyDown(KeyCode.A))
                {
                    if (text.Length > 0)
                    {
                        state.Anchor = 0;
                        __instance.caretPos = text.Length;
                        FreeChatRichInputHelper.SetPipeSafe(__instance);
                        FreeChatRichInputHelper.UpdateHighlights(__instance, state);
                    }
                    return false;
                }

                if (Input.GetKeyDown(KeyCode.C))
                {
                    if (hasSel)
                    {
                        ClipboardHelper.PutClipboardString(text.Substring(selStart, selEnd - selStart));
                        return false;
                    }
                    if (BetterNebulaGameplaySettings.UnlockChatBox && text.Length > 0)
                    {
                        ClipboardHelper.PutClipboardString(text);
                        return false;
                    }
                }

                if (Input.GetKeyDown(KeyCode.X))
                {
                    if (hasSel)
                    {
                        ClipboardHelper.PutClipboardString(text.Substring(selStart, selEnd - selStart));
                        FreeChatRichInputHelper.ReplaceRange(__instance, state, selStart, selEnd, "");
                        return false;
                    }
                    if (BetterNebulaGameplaySettings.UnlockChatBox && text.Length > 0)
                    {
                        ClipboardHelper.PutClipboardString(text);
                        FreeChatRichInputHelper.ReplaceRange(__instance, state, 0, text.Length, "");
                        return false;
                    }
                }

                if (Input.GetKeyDown(KeyCode.V) && (__instance.AllowPaste || BetterNebulaGameplaySettings.UnlockChatBox))
                {
                    string clip = ClipboardHelper.GetClipboardString();
                    if (!string.IsNullOrEmpty(clip))
                    {
                        int repStart = hasSel ? selStart : Mathf.Clamp(__instance.caretPos, 0, text.Length);
                        int repEnd = hasSel ? selEnd : repStart;
                        FreeChatRichInputHelper.ReplaceRange(__instance, state, repStart, repEnd, clip);
                    }
                    return false;
                }
            }

            if (Input.GetKeyDown(KeyCode.Delete))
            {
                if (hasSel)
                {
                    FreeChatRichInputHelper.ReplaceRange(__instance, state, selStart, selEnd, "");
                    return false;
                }
                int pos = FreeChatRichInputHelper.ClampToCodePoint(text, __instance.caretPos);
                if (pos < text.Length)
                {
                    int nextPos = FreeChatRichInputHelper.StepRight(text, pos);
                    FreeChatRichInputHelper.ReplaceRange(__instance, state, pos, nextPos, "");
                    return false;
                }
            }

            if (Input.GetKeyDown(KeyCode.Home))
            {
                if (shift)
                {
                    if (!hasSel) state.Anchor = Mathf.Clamp(__instance.caretPos, 0, text.Length);
                }
                else
                {
                    state.ClearSelection();
                }
                __instance.caretPos = 0;
                FreeChatRichInputHelper.SetPipeSafe(__instance);
                FreeChatRichInputHelper.UpdateHighlights(__instance, state);
                return false;
            }

            if (Input.GetKeyDown(KeyCode.End))
            {
                if (shift)
                {
                    if (!hasSel) state.Anchor = Mathf.Clamp(__instance.caretPos, 0, text.Length);
                }
                else
                {
                    state.ClearSelection();
                }
                __instance.caretPos = text.Length;
                FreeChatRichInputHelper.SetPipeSafe(__instance);
                FreeChatRichInputHelper.UpdateHighlights(__instance, state);
                return false;
            }

            bool leftDown = Input.GetKeyDown(KeyCode.LeftArrow);
            bool rightDown = Input.GetKeyDown(KeyCode.RightArrow);
            bool leftHold = Input.GetKey(KeyCode.LeftArrow);
            bool rightHold = Input.GetKey(KeyCode.RightArrow);

            if (shift && (leftHold || rightHold))
            {
                bool step = leftDown || rightDown;
                if (!step)
                {
                    state.ShiftRepeatTimer += Time.deltaTime;
                    if (state.ShiftRepeatTimer > 0.16f)
                    {
                        state.ShiftRepeatTimer = 0f;
                        step = true;
                    }
                }
                else
                {
                    state.ShiftRepeatTimer = -0.15f;
                }

                if (step)
                {
                    if (!hasSel) state.Anchor = Mathf.Clamp(__instance.caretPos, 0, text.Length);
                    __instance.caretPos = leftHold
                        ? FreeChatRichInputHelper.StepLeft(text, __instance.caretPos)
                        : FreeChatRichInputHelper.StepRight(text, __instance.caretPos);
                    if (!state.HasSelection(__instance.caretPos, text.Length))
                    {
                        state.Anchor = -1;
                    }
                    FreeChatRichInputHelper.SetPipeSafe(__instance);
                    FreeChatRichInputHelper.UpdateHighlights(__instance, state);
                }
                return false;
            }
            else
            {
                state.ShiftRepeatTimer = 0f;
            }

            if (hasSel && (leftDown || rightDown))
            {
                __instance.caretPos = leftDown ? selStart : selEnd;
                state.ClearSelection();
                FreeChatRichInputHelper.SetPipeSafe(__instance);
                return false;
            }

            if (hasSel)
            {
                string inputStr = Input.inputString ?? "";
                string compoStr = Input.compositionString ?? "";

                if (Input.GetKeyDown(KeyCode.Backspace) || inputStr.IndexOf('\b') >= 0)
                {
                    string extra = inputStr.Replace("\b", "").Replace("\r", "").Replace("\n", "");
                    FreeChatRichInputHelper.ReplaceRange(__instance, state, selStart, selEnd, extra);
                    return false;
                }

                bool hasPrintable = false;
                for (int i = 0; i < inputStr.Length; i++)
                {
                    char c = inputStr[i];
                    if (c != '\r' && c != '\n' && c != '\b')
                    {
                        hasPrintable = true;
                        break;
                    }
                }

                if (hasPrintable || compoStr.Length > 0)
                {
                    FreeChatRichInputHelper.ReplaceRange(__instance, state, selStart, selEnd, "");
                }
            }
        }
        catch
        {
        }

        return true;
    }

    [HarmonyPostfix]
    public static void Postfix(TextBoxTMP __instance)
    {
        if (__instance == null || !FreeChatRichInputHelper.IsChatBox(__instance)) return;
        try
        {
            var state = FreeChatRichInputHelper.GetState(__instance);
            if (!__instance.hasFocus)
            {
                state.HideHighlights();
                return;
            }

            string text = __instance.text ?? "";
            if (state.HasSelection(__instance.caretPos, text.Length))
            {
                FreeChatRichInputHelper.UpdateHighlights(__instance, state);
            }
            else
            {
                state.HideHighlights();
            }
        }
        catch
        {
        }
    }
}
