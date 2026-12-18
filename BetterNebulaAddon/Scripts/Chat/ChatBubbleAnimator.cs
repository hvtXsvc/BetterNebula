using BetterNebula;
using BetterNebula.Scripts;
using BetterNebula.Scripts.Component;
using BetterNebula.Scripts.Patches;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace BetterNebula.Scripts.Patches;

internal static class ChatBubbleAnimator
{
    private struct Look
    {
        public float Slide;
        public float Rise;
        public float Dip;
        public float Pop;
        public float Speed;
        public float Steps;

        public Look(float slide, float rise, float dip, float pop, float speed, float steps)
        {
            Slide = slide;
            Rise = rise;
            Dip = dip;
            Pop = pop;
            Speed = speed;
            Steps = steps;
        }
    }

    private sealed class Entry
    {
        public float Start;
        public float Side;
        public Look Style;

        public Transform? Root;
        public Vector3 RootScale;

        public Transform? Avatar;
        public Vector3 AvatarScale;

        public SpriteRenderer? Bg;
        public float BgAlpha;
        public bool BgDone;

        public TMP_Text? NameText;
        public float NameAlpha;
        public float NameLast;
        public Transform? NameTr;
        public Vector3 NamePos;
        public bool NameDone;

        public TMP_Text? MsgText;
        public float MsgAlpha;
        public float MsgLast;
        public Transform? MsgTr;
        public Vector3 MsgPos;
        public bool MsgDone;
    }

    private sealed class Track
    {
        public Transform? T;
        public Vector3 LastLocal;
        public float AppliedX;
        public float AppliedY;
        public float EnterX;
        public float EnterY;
        public Entry? Enter;
    }

    private const int OpenMax = 9;

    private const float ViewH = 5f;

    private const float Span = 0.62f;

    private static readonly Look Others = new Look(0.30f, 0.16f, 0.060f, 0.35f, 1.00f, 8f);

    private static readonly Look Mine = new Look(0.10f, 0.30f, 0.050f, 0.45f, 1.15f, 8f);

    private static readonly Look Calm = new Look(0.14f, 0.10f, 0.025f, 0.60f, 1.40f, 4f);

    private static readonly Dictionary<int, Track> Tracks = new Dictionary<int, Track>(32);
    private static readonly List<int> Gone = new List<int>(8);

    private static int _unread;
    private static float _sync = -1f;
    private static bool _firstAnimated;
    private static int _lastTickFrame = -1;

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float Back(float t, float c)
    {
        float u = Mathf.Clamp01(t) - 1f;
        return 1f + (c + 1f) * u * u * u + c * u * u;
    }

    private static float Gait()
    {
        return ChatAnimationLoader.AnimationSpeed;
    }

    internal static void Register(ChatBubble bubble)
    {
        try
        {
            if (bubble == null) return;
            if (!ChatAnimationLoader.AnimationEnabled) return;

            if (bubble.gameObject.activeInHierarchy)
            {
                Begin(bubble, Time.unscaledTime, 0);
                if (!_firstAnimated)
                {
                    _firstAnimated = true;
        BNLog.Info("[ChatAnimation] first chat bubble animation started.");
                }
            }
            else if (_unread < 40)
            {

                _unread++;
            }
        }
        catch (Exception e)
        {
            BNLog.Warn("[ChatAnimation] register bubble failed", e);
        }
    }

    private static void Begin(ChatBubble bubble, float start, int mode)
    {
        if (bubble == null) return;

        Transform root = bubble.transform;
        int id = root.GetInstanceID();

        Tracks.TryGetValue(id, out Track? track);

        bool live = mode == 0;

        if (!live && track != null && track.Enter != null) return;

        if (track != null && track.Enter != null) Release(track);

        Transform? avatar = bubble.Player != null ? bubble.Player.transform : null;
        float side = (avatar != null && avatar.localPosition.x > 2f) ? 1f : -1f;

        Look style = side > 0f ? Mine : Others;
        if (mode == 2 || (live && Entering() >= 3)) style = Calm;

        if (ChatAnimationLoader.AnimationSpeed <= 0f) return;

        Vector3 rootScale = root.localScale;
        Vector3 avatarScale = avatar != null ? avatar.localScale : Vector3.one;

        SpriteRenderer? bg = bubble.Background;
        TMP_Text? name = bubble.NameText;
        TMP_Text? msg = bubble.TextArea;

        Entry entry = new Entry
        {
            Start = start,
            Side = side,
            Style = style,
            Root = root,
            RootScale = rootScale,
            Avatar = avatar,
            AvatarScale = avatarScale,
            Bg = bg,
            BgAlpha = bg != null ? bg.color.a : 1f,
            NameText = name,
            NameAlpha = ReadAlpha(name),
            NameLast = -1f,
            MsgText = msg,
            MsgAlpha = ReadAlpha(msg),
            MsgLast = -1f
        };

        if (name != null)
        {
            entry.NameTr = name.transform;
            entry.NamePos = entry.NameTr.localPosition;
        }

        if (msg != null)
        {
            entry.MsgTr = msg.transform;
            entry.MsgPos = entry.MsgTr.localPosition;
        }

        if (track == null || live)
        {
            track = new Track
            {
                T = root,
                LastLocal = root.localPosition
            };
            Tracks[id] = track;
        }

        track.Enter = entry;
        Animate(track, entry, Time.unscaledTime - start);
        Place(track);
    }

    private static int Entering()
    {
        int count = 0;
        foreach (KeyValuePair<int, Track> pair in Tracks)
        {
            if (pair.Value.Enter != null) count++;
        }
        return count;
    }

    internal static void Cascade(ChatController chat)
    {
        int unread = _unread;
        _unread = 0;

        if (chat == null) return;
        if (!ChatAnimationLoader.AnimationEnabled || !ChatAnimationLoader.CascadeEnabled) return;

        try
        {
            if (chat.chatBubblePool == null || chat.scroller == null || chat.scroller.Inner == null) return;

            var activeChildren = chat.chatBubblePool.activeChildren;
            if (activeChildren == null) return;

            float bottom = -1.85f - chat.scroller.Inner.localPosition.y - 0.4f;
            float top = bottom + ViewH;
            float first = Time.unscaledTime + OpenSync(chat);
            int placed = 0;

            for (int i = activeChildren.Count - 1; i >= 0 && placed < OpenMax; i--)
            {
                var item = activeChildren[i];
                if (item == null) continue;

                float y = item.transform.localPosition.y;
                if (y > top) break;
                if (y < bottom) continue;

                ChatBubble? bubble = item.TryCast<ChatBubble>();
                if (bubble == null || !bubble.gameObject.activeInHierarchy) continue;

                Begin(bubble, first + placed * 0.032f, (activeChildren.Count - 1 - i < unread) ? 1 : 2);
                placed++;
            }

            if (placed > 0)
            {
        BNLog.Info("[ChatAnimation] " + "chat opened: replay " + placed + " bubble(s), unread=" + unread + ".");
            }
        }
        catch (Exception e)
        {
            BNLog.Warn("[ChatAnimation] cascade failed", e);
        }
    }

    private static float OpenSync(ChatController chat)
    {
        if (_sync >= 0f) return _sync;

        float t = 0.02f;
        AnimationCurve? curve = chat.chatAnimationIn;
        if (curve != null)
        {
            while (t < 0.5f && curve.Evaluate(t) < 0.55f) t += 0.02f;
        }

        _sync = t * 0.8f;
        return _sync;
    }

    internal static void Before(ChatController chat)
    {
        if (chat == null) return;

        foreach (KeyValuePair<int, Track> pair in Tracks)
        {
            Transform? tr = pair.Value.T;
            if (tr != null) pair.Value.LastLocal = tr.localPosition;
        }
    }

    internal static void After()
    {
        Gone.Clear();

        foreach (KeyValuePair<int, Track> pair in Tracks)
        {
            Track track = pair.Value;

            if (track.T == null)
            {
                Gone.Add(pair.Key);
                continue;
            }

            Vector3 now = track.T.localPosition;
            if (Mathf.Abs(now.x - track.LastLocal.x) >= 0.0001f) track.AppliedX = 0f;
            if (Mathf.Abs(now.y - track.LastLocal.y) >= 0.0001f) track.AppliedY = 0f;

            if (!track.T.gameObject.activeInHierarchy)
            {
                Release(track);
                Gone.Add(pair.Key);
                continue;
            }

            Place(track);
        }

        for (int i = 0; i < Gone.Count; i++) Tracks.Remove(Gone[i]);
    }

    internal static void Tick(ChatController chat)
    {
        if (_lastTickFrame == Time.frameCount) return;
        _lastTickFrame = Time.frameCount;

        if (Tracks.Count == 0) return;

        if (chat == null || !ChatAnimationLoader.AnimationEnabled)
        {
            ReleaseAll();
            return;
        }

        try
        {
            if ((int)chat.State == 0)
            {
                ReleaseAll();
                return;
            }
        }
        catch
        {
            ReleaseAll();
            return;
        }

        float now = Time.unscaledTime;

        Gone.Clear();

        foreach (KeyValuePair<int, Track> pair in Tracks)
        {
            Track track = pair.Value;
            try
            {
                if (track.T == null || !Step(track, now))
                {
                    Gone.Add(pair.Key);
                }
            }
            catch
            {
                try { Release(track); } catch { }
                Gone.Add(pair.Key);
            }
        }

        for (int i = 0; i < Gone.Count; i++) Tracks.Remove(Gone[i]);
    }

    private static bool Step(Track track, float now)
    {
        Entry? enter = track.Enter;
        if (enter != null)
        {
            float t = now - enter.Start;

            if (t * enter.Style.Speed * Gait() >= Span)
            {
                Finish(enter);
                track.Enter = null;
                track.EnterX = 0f;
                track.EnterY = 0f;
            }
            else
            {
                Animate(track, enter, t);
            }
        }

        Place(track);

        return track.Enter != null;
    }

    private static void Release(Track track)
    {
        if (track.Enter != null) Finish(track.Enter);

        track.Enter = null;
        track.EnterX = 0f;
        track.EnterY = 0f;

        if (track.T != null) Place(track);
    }

    private static void ReleaseAll()
    {
        foreach (KeyValuePair<int, Track> pair in Tracks)
        {
            try { Release(pair.Value); } catch { }
        }
        Tracks.Clear();
    }

    private static void Place(Track track)
    {
        if (track.T == null) return;

        Vector3 local = track.T.localPosition;
        local.x -= track.AppliedX;
        local.y -= track.AppliedY;
        local.x += track.EnterX;
        local.y += track.EnterY;
        track.T.localPosition = local;
        track.AppliedX = track.EnterX;
        track.AppliedY = track.EnterY;
    }

    private static void Move(Transform? tr, Vector3 home, float dx)
    {
        if (tr == null) return;

        Vector3 local = tr.localPosition;
        tr.localPosition = new Vector3(home.x + dx, local.y, local.z);
    }

    private static void Finish(Entry entry)
    {
        if (entry.Root != null) entry.Root.localScale = entry.RootScale;
        if (entry.Avatar != null) entry.Avatar.localScale = entry.AvatarScale;

        if (entry.Bg != null)
        {
            Color color = entry.Bg.color;
            color.a = entry.BgAlpha;
            entry.Bg.color = color;
        }

        WriteAlpha(entry.NameText, entry.NameAlpha);
        WriteAlpha(entry.MsgText, entry.MsgAlpha);

        if (entry.NameTr != null) entry.NameTr.localPosition = entry.NamePos;
        if (entry.MsgTr != null) entry.MsgTr.localPosition = entry.MsgPos;
    }

    private static float ReadAlpha(TMP_Text? text)
    {
        return text != null ? text.color.a : 1f;
    }

    private static void WriteAlpha(TMP_Text? text, float alpha)
    {
        if (text == null) return;

        Color color = text.color;
        color.a = alpha;
        text.color = color;
    }

    private static bool Fade(TMP_Text? text, float baseAlpha, ref float last, float a, float steps)
    {
        float value = a >= 1f ? 1f : Mathf.Floor(Mathf.Clamp01(a) * steps) / steps;

        if (value != last)
        {
            last = value;
            Color color = text != null ? text.color : default;
            color.a = baseAlpha * value;
            if (text != null) text.color = color;
        }

        return value >= 1f;
    }

    private static void Animate(Track track, Entry entry, float t)
    {
        Look style = entry.Style;
        float num = t * style.Speed * Gait();

        float back = 1f - Back(num / 0.42f, 1.4f);
        track.EnterX = entry.Side * style.Slide * back;
        track.EnterY = -style.Rise * back;

        if (entry.Root != null)
        {
            float scale = 1f - style.Dip * back;
            entry.Root.localScale = new Vector3(
                entry.RootScale.x * scale,
                entry.RootScale.y * scale,
                entry.RootScale.z);
        }

        if (entry.Avatar != null)
        {
            float pop = style.Pop + (1f - style.Pop) * Back((num - 0.04f) / 0.42f, 2.4f);
            entry.Avatar.localScale = new Vector3(
                entry.AvatarScale.x * pop,
                entry.AvatarScale.y * pop,
                entry.AvatarScale.z);
        }

        if (entry.NameTr != null)
        {
            Move(entry.NameTr, entry.NamePos,
                entry.Side * style.Slide * 0.35f * (1f - Back((num - 0.03f) / 0.45f, 1.2f)));
        }

        if (entry.MsgTr != null)
        {
            Move(entry.MsgTr, entry.MsgPos,
                entry.Side * style.Slide * 0.55f * (1f - Back((num - 0.08f) / 0.5f, 1.2f)));
        }

        if (entry.Bg != null && !entry.BgDone)
        {
            float fade = Smooth(num / 0.2f);
            Color color = entry.Bg.color;
            color.a = entry.BgAlpha * fade;
            entry.Bg.color = color;
            entry.BgDone = fade >= 1f;
        }

        if (!entry.NameDone)
        {
            entry.NameDone = Fade(entry.NameText, entry.NameAlpha, ref entry.NameLast,
                Smooth((num - 0.04f) / 0.22f), style.Steps);
        }

        if (!entry.MsgDone)
        {
            entry.MsgDone = Fade(entry.MsgText, entry.MsgAlpha, ref entry.MsgLast,
                Smooth((num - 0.1f) / 0.22f), style.Steps);
        }
    }
}
