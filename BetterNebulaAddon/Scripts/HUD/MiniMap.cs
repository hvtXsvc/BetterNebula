using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AmongUs.GameOptions;
using BepInEx;
using BepInEx.Configuration;
using BetterNebula.Scripts.Component;
using BetterNebula.Settings;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Nebula.Modules;
using Nebula.Modules.Cosmetics;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Virial;
using Virial.Media;
using Nebula.Utilities;
using UnityEngine.UI;
using Virial.Attributes;
using Virial.Runtime;
using Color = UnityEngine.Color;
using Image = UnityEngine.UI.Image;

namespace BetterNebula.MiniMap;

[NebulaPreprocess(PreprocessPhase.PostLoadAddons)]
public static class MiniMapLoader
{

    private const ClientOption.ClientOptionType OptEnabled = (ClientOption.ClientOptionType)114518;

    private static readonly string[] SwitchSelections = { "options.switch.off", "options.switch.on" };

    static MiniMapLoader()
    {
        try
        {
            var option = new ClientOption(OptEnabled, "minimap", SwitchSelections, 1);
            BetterNebulaClientOption.Register(option, 200, "游戏");
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] minimap option register failed", e);
        }
    }

    internal static bool Enabled
    {
        get
        {
            try { return ClientOption.GetValue(OptEnabled) == 1; }
            catch { return true; }
        }
    }

    public static void Preprocess(NebulaPreprocessor preprocessor)
    {
    }

    private static readonly HashSet<string> Warned = new HashSet<string>();

    internal static Sprite? LoadSprite(string path)
    {
        try
        {
            var resource = NebulaAPI.AddonAsset.GetResource(path);
            if (resource == null)
            {
                WarnOnce("missing:" + path, "resource not found: " + path);
                return null;
            }
            var image = resource.AsImage(100f);
            if (image == null)
            {
                WarnOnce("image:" + path, "AsImage failed: " + path);
                return null;
            }
            var sprite = image.GetSprite();
            if (sprite == null) WarnOnce("sprite:" + path, "GetSprite failed: " + path);
            return sprite;
        }
        catch (Exception e)
        {
            WarnOnce("load:" + path, "load " + path + " failed: " + e.Message);
            return null;
        }
    }

    private static void WarnOnce(string key, string message)
    {
        if (!Warned.Add(key)) return;
        BNLog.Warn("[MiniMap] " + message);
    }
}

internal static class MiniMapBehaviour
{
    private sealed class MapSpec
    {
        internal readonly float OffX;
        internal readonly float OffY;
        internal readonly float Scale;
        internal readonly float Width;
        internal readonly float Height;

        internal MapSpec(float offX, float offY, float scale, float width, float height)
        {
            OffX = offX;
            OffY = offY;
            Scale = scale;
            Width = width;
            Height = height;
        }
    }

    private static readonly MapSpec SkeldSpec = new MapSpec(277f, 77f, 11.5f, 980f, 561f);
    private static readonly MapSpec MiraSpec = new MapSpec(115f, 240f, 9.25f, 760f, 554f);
    private static readonly MapSpec PolusSpec = new MapSpec(8f, 21f, 10f, 832f, 575f);
    private static readonly MapSpec AirshipSpec = new MapSpec(162f, 107f, 6f, 800f, 425f);
    private static readonly MapSpec FungleSpec = new MapSpec(213f, 140f, 7.66f, 851f, 560f);

    private const float MapAlpha = 0.6f;
    private const float TaskIconSize = 12f;
    private const float SelfIconSize = 21f;
    private const float TaskRefreshSeconds = 0.5f;
    private const float ButtonGap = 42f;
    private const int TaskIconCap = 64;
    private const float MapScale = 1.5f;
    private const float LayoutScanSeconds = 0.3f;

    private static ConfigFile? _config;
    private static ConfigEntry<bool>? _visibleEntry;
    private static bool _visible;

    private static float _nextLayoutScan;
    private static float _lockedCenterX = -1f;
    private static float _lockedTop = -1f;
    private static float _scanLostAt = -1f;
    private static float _smoothBottom = -1f;
    private static bool _scanFound;
    private static float _scanLeft;
    private static float _scanRight;
    private static float _scanTop;

    private static bool? _roleColorEnabled;
    private static float _roleColorCheckedAt;
    private static Sprite? _vanillaHere;
    private static bool _vanillaHereTried;

    private static Texture2D? _snapshot;
    private static Rect _snapshotRect;
    private static Vector2 _snapshotWorld;
    private static Vector2 _snapshotHere;
    private static float _snapshotScale;
    private static string _snapshotMap = "";
    private static float _mapOpenSince;

    private static readonly Dictionary<string, Sprite?> SpriteCache = new Dictionary<string, Sprite?>();

    private static GameObject? _root;
    private static Camera? _hudCamera;
    private static float _ppuWorld = 1f;
    private static Vector2 _mapCenterLocal;
    private static Vector2 _mapCenterWorld;
    private static float _camLocalDepth = 3f;
    private static Vector2 _mapSize;
    private static int _baseOrder = 500;
    private static string _killLayer = "Default";
    private static SpriteRenderer? _mapRenderer;
    private static SpriteRenderer? _roomRenderer;
    private static SpriteRenderer? _selfBody;
    private static SpriteRenderer? _selfVisor;
    private static SpriteRenderer? _selfShadow;
    private static SpriteRenderer? _selfOutline;
    private static Material? _selfHereMaterial;
    private static bool _selfHereReady;

    private static readonly List<SpriteRenderer> _taskIcons = new List<SpriteRenderer>(16);
    private static readonly List<Vector2> _taskPositions = new List<Vector2>(64);

    private static float _nextTaskRefresh;
    private static string _shownMap = "";
    private static bool _loggedError;
    private static bool _loggedLayout;
    private static bool _loggedSprite;

    internal static void Install()
    {
        if (_root != null && _mapRenderer != null) return;
        try
        {
            LoadConfig();

            try
            {
                KillButton? killButton = HudManager.Instance != null ? HudManager.Instance.KillButton : null;
                SpriteRenderer? killRenderer = killButton != null ? killButton.GetComponent<SpriteRenderer>() : null;
                if (killRenderer != null)
                {
                    _baseOrder = killRenderer.sortingOrder;
                    _killLayer = killRenderer.sortingLayerName;
                    BNLog.Info("[MiniMap] " + "kill button sortingLayer=" + _killLayer + " order=" + _baseOrder);
                }
            }
            catch
            {
            }

            _root = new GameObject("BetterNebula_MiniMap");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            EnsureUI();
            SetVisible(false);
            BNLog.Info("[MiniMap] mini map installed.");
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] install failed", e);
        }
    }

    internal static void Tick()
    {
        try
        {
            if (_root != null && (_hudCamera == null || _mapRenderer == null)) EnsureUI();

            if (_root != null && _hudCamera != null && _root.transform.parent != _hudCamera.transform)
            {
                _root.transform.SetParent(_hudCamera.transform, false);
                _root.transform.localPosition = UnityEngine.Vector3.zero;
                _root.transform.localRotation = UnityEngine.Quaternion.identity;
                _root.transform.localScale = UnityEngine.Vector3.one;
            }

            if (!MiniMapLoader.Enabled)
            {
                SetVisible(false);
                return;
            }

            if (IsChatClosed() && Input.GetKeyDown(KeyCode.M))
            {
                _visible = !_visible;
                PersistVisible();
            }

            bool inGame = TryGetContext(out ShipStatus? ship, out PlayerControl? me);

            if (!inGame || !_visible)
            {
                SetVisible(false);
                return;
            }

            if (MapBehaviour.Instance != null && MapBehaviour.Instance.IsOpen)
            {
                if (_mapOpenSince <= 0f) _mapOpenSince = Time.unscaledTime;
                if (Time.unscaledTime - _mapOpenSince > 0.4f) CaptureMapSnapshot();
                SetVisible(false);
                return;
            }
            _mapOpenSince = 0f;

            if (!TryGetMapSpec(ship!, out MapSpec spec, out string mapPath))
            {
                SetVisible(false);
                return;
            }

            Sprite? sprite = MapSprite(mapPath);
            if (!_loggedSprite)
            {
                _loggedSprite = true;
                BNLog.Info("[MiniMap] " + "update: sprite=" + (sprite != null) + " renderer=" + (_mapRenderer != null) + " root=" + (_root != null));
            }
            if (sprite == null && _snapshot == null)
            {
                SetVisible(false);
                return;
            }

            EnsureUI();
            if (_mapRenderer == null || _root == null) return;

            string mapKey = MapKeyOf(ship);
            bool useSnapshot = _snapshot != null && _snapshotMap == mapKey;

            Color roleColor = Color.white;
            bool tintMap = false;

            Sprite? drawSprite = sprite;
            if (drawSprite == null)
            {
                SetVisible(false);
                return;
            }

            if (_mapRenderer.sprite != drawSprite) _mapRenderer.sprite = drawSprite;
            _mapRenderer.color = new Color(1f, 1f, 1f, MapAlpha);
            _mapRenderer.enabled = true;

            bool mirror = !useSnapshot && IsMirrored(ship!);
            _mapRenderer.flipX = mirror;
            UpdateRoomTint(mapPath, mirror, tintMap, roleColor);

            float mapW = spec.Width * 0.25f * MapScale;
            float mapH = spec.Height * 0.25f * MapScale;
            if (mapPath.IndexOf("airship", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mapW *= 1.35f;
                mapH *= 1.35f;
            }
            if (useSnapshot && _snapshotRect.width > 1f)
            {
                mapH = mapW * (_snapshotRect.height / _snapshotRect.width);
            }
            if (mapW < 48f || mapH < 48f) return;

            Layout(mapW, mapH);
            bool comms = IsCommsSabotaged();
            UpdateSelf(me!, spec, mapW, mapH, mirror, useSnapshot, comms);
            UpdateTasks(me!, spec, mapW, mapH, mirror, comms);

            SetVisible(true);

            if (_shownMap != mapPath + (useSnapshot ? "#snap" : ""))
            {
                _shownMap = mapPath + (useSnapshot ? "#snap" : "");
                BNLog.Info("[MiniMap] " + "mini map shown: " + mapPath + " (" + (int)mapW + "x" + (int)mapH + ") snapshot=" + useSnapshot);
            }
        }
        catch (Exception e)
        {
            if (!_loggedError)
            {
                _loggedError = true;
                BNLog.Warn("[MiniMap] " + "update failed: " + e);
            }
        }
    }

    private static float _nextMetaCheck;
    private static bool _metaWidgetOpen;
    private static bool _metaLogged;

    private static void RefreshMetaWidgetState()
    {
        if (Time.unscaledTime < _nextMetaCheck) return;
        _nextMetaCheck = Time.unscaledTime + 0.25f;

        bool open = false;
        try
        {
            var transforms = UnityEngine.Resources.FindObjectsOfTypeAll<Transform>();
            if (transforms != null)
            {
                for (int i = 0; i < transforms.Length; i++)
                {
                    Transform? t = transforms[i];
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    string n = t.gameObject.name;
                    if (n.IndexOf("MetaWidget", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("MetaWindow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("GUIWindow", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        open = true;
                        if (!_metaLogged)
                        {
                            _metaLogged = true;
                            BNLog.Info("[MiniMap] " + "meta widget detected: " + n);
                        }
                        break;
                    }
                }
            }
        }
        catch
        {
        }

        _metaWidgetOpen = open;
    }

    private static bool TryGetContext(out ShipStatus? ship, out PlayerControl? me)
    {
        ship = null;
        me = null;
        try
        {
            ship = ShipStatus.Instance;
            if (ship == null) return false;
            if (AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == AmongUsClient.GameStates.Ended) return false;
            if (MeetingHud.Instance != null) return false;

            HudManager? hud = HudManager.Instance;
            if (hud != null && hud.IsIntroDisplayed) return false;

            if (GameManager.Instance != null && !GameManager.Instance.GameHasStarted) return false;

            PlayerControl? local = PlayerControl.LocalPlayer;
            if (local == null || local.Data == null) return false;

            me = local;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryGetMapSpec(ShipStatus ship, out MapSpec spec, out string mapPath)
    {
        spec = SkeldSpec;
        mapPath = "Maps/skeld.png";
        try
        {
            var baseObject = (Il2CppObjectBase)ship;
            if (baseObject.TryCast<SkeldShipStatus>() != null) { spec = SkeldSpec; mapPath = "Maps/skeld.png"; return true; }
            if (baseObject.TryCast<MiraShipStatus>() != null) { spec = MiraSpec; mapPath = "Maps/mira.png"; return true; }
            if (baseObject.TryCast<PolusShipStatus>() != null) { spec = PolusSpec; mapPath = "Maps/polus.png"; return true; }
            if (baseObject.TryCast<AirshipStatus>() != null) { spec = AirshipSpec; mapPath = "Maps/airship.png"; return true; }
            if (baseObject.TryCast<FungleShipStatus>() != null) { spec = FungleSpec; mapPath = "Maps/fungle_nos.png"; return true; }

            string typeName = ship.GetType().Name;
            if (typeName.Contains("Skeld")) { spec = SkeldSpec; mapPath = "Maps/skeld.png"; return true; }
            if (typeName.Contains("Mira")) { spec = MiraSpec; mapPath = "Maps/mira.png"; return true; }
            if (typeName.Contains("Polus")) { spec = PolusSpec; mapPath = "Maps/polus.png"; return true; }
            if (typeName.Contains("Airship")) { spec = AirshipSpec; mapPath = "Maps/airship.png"; return true; }
            if (typeName.Contains("Fungle")) { spec = FungleSpec; mapPath = "Maps/fungle_nos.png"; return true; }
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] map detect failed", e);
        }
        return false;
    }

    private static Sprite? MapSprite(string path)
    {
        if (SpriteCache.TryGetValue(path, out Sprite? cached) && cached != null) return cached;
        Sprite? sprite = MiniMapLoader.LoadSprite(path);
        if (sprite != null) SpriteCache[path] = sprite;
        return sprite;
    }

    private static bool IsMirrored(ShipStatus ship)
    {
        try
        {
            if (((Il2CppObjectBase)ship).TryCast<SkeldShipStatus>() == null) return false;
            return ship.transform.localScale.x < 0f;
        }
        catch
        {
            return false;
        }
    }

    private static void Layout(float mapW, float mapH)
    {
        if (_mapRenderer == null || _root == null) return;

        float ortho = _hudCamera != null && _hudCamera.orthographicSize > 0f ? _hudCamera.orthographicSize : 3f;
        _ppuWorld = Screen.height / (2f * ortho);
        if (_ppuWorld < 0.0001f) _ppuWorld = 1f;

        if (Time.unscaledTime >= _nextLayoutScan) RefreshButtonBounds();

        float centerX;
        float bottom;
        if (_lockedTop > 0f)
        {
            centerX = _lockedCenterX;
            bottom = _lockedTop + ButtonGap;
        }
        else
        {
            centerX = Screen.width * 0.11f;
            bottom = Screen.height * 0.34f;
        }

        float halfWidth = mapW * 0.5f;
        centerX = Mathf.Clamp(centerX, halfWidth + 4f, Mathf.Max(halfWidth + 4f, Screen.width - halfWidth - 4f));
        bottom = Mathf.Clamp(bottom, 4f, Mathf.Max(4f, Screen.height - mapH - 4f));

        if (_smoothBottom < 0f) _smoothBottom = bottom;
        _smoothBottom = Mathf.Lerp(_smoothBottom, bottom, Mathf.Clamp01(Time.deltaTime * 6f));

        Vector2 local = new Vector2(
            (centerX - Screen.width * 0.5f) / _ppuWorld,
            (_smoothBottom + mapH * 0.5f - Screen.height * 0.5f) / _ppuWorld);
        _mapCenterLocal = local;
        _mapCenterWorld = local;
        _mapRenderer.transform.localPosition = new Vector3(local.x, local.y, _camLocalDepth);

        Sprite? sprite = _mapRenderer.sprite;
        Texture2D? tex = sprite != null ? sprite.texture : null;
        float texW = tex != null && tex.width > 0 ? tex.width : mapW;
        float ppu = sprite != null && sprite.pixelsPerUnit > 0.01f ? sprite.pixelsPerUnit : 100f;
        float worldWidth = texW / ppu;
        float scale = (mapW / _ppuWorld) / worldWidth;
        _mapRenderer.transform.localScale = new Vector3(scale, scale, 1f);

        if (_roomRenderer != null)
        {
            _roomRenderer.transform.localPosition = new Vector3(local.x, local.y, _camLocalDepth - 0.01f);
            _roomRenderer.transform.localScale = _mapRenderer.transform.localScale;
        }

        _mapSize = new Vector2(mapW, mapH);

        if (!_loggedLayout)
        {
            _loggedLayout = true;
            BNLog.Info("[MiniMap] " + "sprite layout at " + (int)centerX + "," + (int)bottom + " size=" + (int)mapW + "x" + (int)mapH + " scale=" + scale);
        }
    }

    private static Vector2 ScreenToWorld(Vector2 screen)
    {
        if (_hudCamera == null) return Vector2.zero;
        Vector3 w = _hudCamera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 10f));
        return new Vector2(w.x, w.y);
    }

    private static void SetRendererScale(SpriteRenderer? renderer, float displayPixels)
    {
        if (renderer == null || renderer.sprite == null) return;
        float spriteW = renderer.sprite.rect.width > 0.01f
            ? renderer.sprite.rect.width
            : (renderer.sprite.texture != null && renderer.sprite.texture.width > 0 ? renderer.sprite.texture.width : displayPixels);
        float ppu = renderer.sprite.pixelsPerUnit > 0.01f ? renderer.sprite.pixelsPerUnit : 100f;
        float worldWidth = spriteW / ppu;
        float scale = (displayPixels / _ppuWorld) / worldWidth;
        renderer.transform.localScale = new Vector3(scale, scale, 1f);
    }

    private static void RefreshButtonBounds()
    {
        _nextLayoutScan = Time.unscaledTime + LayoutScanSeconds;
        _scanFound = false;

        float left = float.MaxValue;
        float right = float.MinValue;
        float top = float.MinValue;

        Camera? camera = null;
        try { if (HudManager.Instance != null) camera = HudManager.Instance.UICamera; } catch { }

        int total = 0;
        int candidates = 0;
        string sample = "";

        try
        {
            var rects = UnityEngine.Resources.FindObjectsOfTypeAll<RectTransform>();
            if (rects == null) return;
            for (int k = 0; k < rects.Length; k++)
            {
                try
                {
                    RectTransform? rect = rects[k];
                    if (rect == null || !rect.gameObject.activeInHierarchy) continue;
                    if (rect.gameObject.name.Contains("BetterNebula")) continue;
                    total++;

                    Vector2 size = rect.rect.size;
                    if (size.x < 12f || size.y < 12f) continue;

                    Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, rect.position);
                    if (screen.x <= 2f || screen.y <= 2f) continue;
                    if (screen.x > Screen.width * 0.45f || screen.y > Screen.height * 0.45f) continue;
                    candidates++;

                    if (sample.Length < 600)
                        sample += rect.gameObject.name + "@" + (int)screen.x + "," + (int)screen.y + "(" + (int)size.x + "x" + (int)size.y + ");";

                    float halfW = size.x * rect.lossyScale.x * 0.5f;
                    float halfH = size.y * rect.lossyScale.y * 0.5f;
                    left = Mathf.Min(left, screen.x - halfW);
                    right = Mathf.Max(right, screen.x + halfW);
                    top = Mathf.Max(top, screen.y + halfH);
                    _scanFound = true;
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        int killCount = 0;
        try
        {
            var kills = UnityEngine.Object.FindObjectsOfType<KillButton>();
            if (kills != null)
            {
                killCount = kills.Length;
                for (int k = 0; k < kills.Length; k++)
                {
                    KillButton? kb = kills[k];
                    if (kb == null || !kb.gameObject.activeInHierarchy) continue;
                    Vector2 sp = RectTransformUtility.WorldToScreenPoint(camera, kb.transform.position);
                    if (sp.x <= 2f || sp.y <= 2f) continue;
                    if (sp.x > Screen.width * 0.45f || sp.y > Screen.height * 0.45f) continue;

                    if (sample.Length < 900) sample += "K:" + sp.x.ToString("0") + "," + sp.y.ToString("0") + ";";
                    float hw = 55f;
                    float hh = 125f;
                    float cy = sp.y;
                    try
                    {
                        SpriteRenderer? sr = kb.GetComponent<SpriteRenderer>();
                        if (sr != null && sr.sprite != null)
                        {
                            Bounds b = sr.bounds;
                            Vector2 topPt = RectTransformUtility.WorldToScreenPoint(camera, new Vector3(b.center.x, b.max.y, b.center.z));
                            Vector2 bottomPt = RectTransformUtility.WorldToScreenPoint(camera, new Vector3(b.center.x, b.min.y, b.center.z));
                            Vector2 leftPt = RectTransformUtility.WorldToScreenPoint(camera, new Vector3(b.min.x, b.center.y, b.center.z));
                            Vector2 rightPt = RectTransformUtility.WorldToScreenPoint(camera, new Vector3(b.max.x, b.center.y, b.center.z));
                            hh = Mathf.Abs(topPt.y - bottomPt.y) * 0.5f;
                            hw = Mathf.Abs(rightPt.x - leftPt.x) * 0.5f;
                            cy = (topPt.y + bottomPt.y) * 0.5f;
                        }
                    }
                    catch
                    {
                    }

                    left = Mathf.Min(left, sp.x - hw);
                    right = Mathf.Max(right, sp.x + hw);
                    top = Mathf.Max(top, cy + hh);
                    _scanFound = true;
                }
            }
        }
        catch
        {
        }

        if (_scanFound)
        {
            _scanLeft = left;
            _scanRight = right;
            _scanTop = top;

            float cx = (left + right) * 0.5f;
            if (_lockedTop < 0f || Mathf.Abs(top - _lockedTop) > 25f || Mathf.Abs(cx - _lockedCenterX) > 60f)
            {
                _lockedTop = top;
                _lockedCenterX = cx;
            }
        }
        else
        {
            if (_scanLostAt < 0f)
            {
                _scanLostAt = Time.unscaledTime;
            }
            else if (Time.unscaledTime - _scanLostAt > 3f)
            {
                _lockedTop = -1f;
                _lockedCenterX = -1f;
            }
        }
        if (_scanFound) _scanLostAt = -1f;

        if (!_loggedLayout)
        {
            _loggedLayout = true;
            BNLog.Info("[MiniMap] " + "rect scan total=" + total + " left=" + candidates + " kills=" + killCount + " sample=" + sample);
        }
    }

    private static void LoadConfig()
    {
        try
        {
            _config = new ConfigFile(Path.Combine(Paths.ConfigPath, "BetterNebulaMiniMap.cfg"), true);
            _visibleEntry = _config.Bind("MiniMap", "Visible", false, "Show the mini map. Press M in game to toggle. Default hidden; once opened it stays open in later games.");
            _visible = _visibleEntry.Value;
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] config init failed", e);
        }
    }

    internal static bool Visible
    {
        get { return _visible; }
    }

    internal static void ToggleVisible()
    {
        _visible = !_visible;
        PersistVisible();
    }

    private static void PersistVisible()
    {
        try
        {
            if (_visibleEntry != null)
            {
                _visibleEntry.Value = _visible;
                if (_config != null) _config.Save();
            }
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] save config failed", e);
        }
    }

    private static bool IsChatClosed()
    {
        try
        {
            var chat = HudManager.Instance != null ? HudManager.Instance.Chat : null;
            return chat == null || !chat.IsOpenOrOpening;
        }
        catch
        {
            return true;
        }
    }

    private static bool TrySelfPosition(PlayerControl me, out Vector2 world)
    {
        world = Vector2.zero;
        try
        {
            world = me.GetTruePosition();
            return true;
        }
        catch
        {
            try
            {
                Vector3 position = me.transform.position;
                world = new Vector2(position.x, position.y);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static bool TryProject(MapSpec spec, float mapW, float mapH, bool mirror, Vector2 world, out Vector2 at)
    {
        float factor = 0.5f * (mapW / (spec.Width * 0.25f));
        float x = (spec.OffX + world.x * spec.Scale) * factor;
        float y = (spec.OffY - world.y * spec.Scale) * factor;
        if (mirror) x = mapW - x;
        at = new Vector2(x - mapW * 0.5f, mapH * 0.5f - y);
        return x >= -2f && x <= mapW + 2f && y >= -2f && y <= mapH + 2f;
    }

    private static void UpdateSelf(PlayerControl me, MapSpec spec, float mapW, float mapH, bool mirror, bool useSnapshot, bool hideSelf)
    {
        if (_selfBody == null || _selfVisor == null || _selfShadow == null) return;

        bool ok;
        Vector2 at = default;
        if (useSnapshot)
        {
            ok = TryProjectSnapshot(me, out at);
        }
        else
        {
            ok = TrySelfPosition(me, out Vector2 world) && TryProject(spec, mapW, mapH, mirror, world, out at);
        }

        if (!ok || hideSelf)
        {
            _selfBody.enabled = false;
            _selfVisor.enabled = false;
            _selfShadow.enabled = false;
            if (_selfOutline != null) _selfOutline.enabled = false;
            return;
        }

        float selfX = _mapCenterWorld.x + at.x / _ppuWorld;
        float selfY = _mapCenterWorld.y + at.y / _ppuWorld;
        int colorId = ResolveColorId(me);

        if (EnsureSelfHerePoint())
        {
            _selfShadow.enabled = false;
            _selfVisor.enabled = false;
            if (_selfOutline != null) _selfOutline.enabled = false;

            _selfBody.enabled = true;
            _selfBody.transform.localPosition = new Vector3(selfX, selfY, _camLocalDepth - 0.04f);
            _selfBody.color = Color.white;
            try
            {
                PlayerMaterial.SetColors(colorId, (Renderer)_selfBody);
            }
            catch
            {
            }
            SetRendererScale(_selfBody, SelfIconSize);
            return;
        }

        Color body = PlayerColor(colorId);
        Color shadow = ShadowColor(colorId, body);
        Color visor = VisorColor(colorId);

        _selfShadow.enabled = true;
        _selfShadow.transform.localPosition = new Vector3(selfX, selfY, _camLocalDepth - 0.03f);
        _selfShadow.color = shadow;
        SetRendererScale(_selfShadow, SelfIconSize);

        _selfBody.enabled = true;
        _selfBody.transform.localPosition = new Vector3(selfX, selfY, _camLocalDepth - 0.04f);
        _selfBody.color = body;
        SetRendererScale(_selfBody, SelfIconSize);

        _selfVisor.enabled = true;
        _selfVisor.transform.localPosition = new Vector3(selfX, selfY, _camLocalDepth - 0.05f);
        _selfVisor.color = visor;
        SetRendererScale(_selfVisor, SelfIconSize);

        if (_selfOutline != null)
        {
            _selfOutline.enabled = true;
            _selfOutline.transform.localPosition = new Vector3(selfX, selfY, _camLocalDepth - 0.06f);
            _selfOutline.color = new Color(0f, 0f, 0f, 0.85f);
            SetRendererScale(_selfOutline, SelfIconSize);
        }
    }

    private static bool EnsureSelfHerePoint()
    {
        if (_selfBody == null) return false;
        if (_selfHereReady && _selfHereMaterial != null && _selfBody.sprite != null && _selfBody.sharedMaterial == _selfHereMaterial)
        {
            return true;
        }
        try
        {
            ShipStatus? ship = ShipStatus.Instance;
            SpriteRenderer? herePoint = ship != null && ship.MapPrefab != null ? ship.MapPrefab.HerePoint : null;
            if (herePoint == null || herePoint.sprite == null || herePoint.sharedMaterial == null) return false;

            _selfHereMaterial = new Material(herePoint.sharedMaterial);
            _selfBody.sprite = herePoint.sprite;
            _selfBody.material = _selfHereMaterial;
            _selfBody.color = Color.white;
            _selfBody.maskInteraction = SpriteMaskInteraction.None;
            _selfHereReady = true;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int ResolveColorId(PlayerControl me)
    {
        int colorId = -1;
        try
        {
            var outfit = me.CurrentOutfit;
            if (outfit != null) colorId = outfit.ColorId;
        }
        catch
        {
        }

        if (colorId < 0)
        {
            try
            {
                var data = me.Data;
                if (data != null && data.DefaultOutfit != null) colorId = data.DefaultOutfit.ColorId;
            }
            catch
            {
            }
        }

        if (colorId < 0)
        {
            try { colorId = me.PlayerId; } catch { colorId = 0; }
        }
        return colorId;
    }

    private static Color VisorColor(int colorId)
    {
        try
        {
            if (colorId >= 0 && colorId < DynamicPalette.VisorColors.Length)
            {
                Color visor = (Color)DynamicPalette.VisorColors[colorId];
                if (visor.a > 0.01f) return visor;
            }
        }
        catch
        {
        }
        return new Color(0.78f, 0.88f, 0.96f, 1f);
    }

    private static Color ShadowColor(int colorId, Color body)
    {
        try
        {
            if (colorId >= 0 && colorId < DynamicPalette.ShadowColors.Length)
            {
                Color shadow = (Color)DynamicPalette.ShadowColors[colorId];
                if (shadow.a > 0.01f) return shadow;
            }
            if (colorId >= 0 && colorId < Palette.ShadowColors.Length) return Palette.ShadowColors[colorId];
        }
        catch
        {
        }
        return new Color(body.r * 0.55f, body.g * 0.55f, body.b * 0.55f, 1f);
    }

    private static void UpdateTasks(PlayerControl me, MapSpec spec, float mapW, float mapH, bool mirror, bool hideTasks)
    {
        if (hideTasks)
        {
            _taskPositions.Clear();
            for (int i = 0; i < _taskIcons.Count; i++) { if (_taskIcons[i] != null) _taskIcons[i].enabled = false; }
            return;
        }

        float now = Time.unscaledTime;
        if (now >= _nextTaskRefresh)
        {
            _nextTaskRefresh = now + TaskRefreshSeconds;
            _taskPositions.Clear();
            CollectTasks(me);
        }

        int used = 0;
        for (int i = 0; i < _taskPositions.Count && used < TaskIconCap; i++)
        {
            if (!TryProject(spec, mapW, mapH, mirror, _taskPositions[i], out Vector2 at)) continue;
            SpriteRenderer icon = TaskIcon(used);
            icon.enabled = true;
            icon.transform.localPosition = new Vector3(
                _mapCenterLocal.x + at.x / _ppuWorld,
                _mapCenterLocal.y + at.y / _ppuWorld,
                _camLocalDepth - 0.02f);
            SetRendererScale(icon, TaskIconSize);
            used++;
        }

        for (int i = used; i < _taskIcons.Count; i++) { if (_taskIcons[i] != null) _taskIcons[i].enabled = false; }
    }

    private static void CollectTasks(PlayerControl me)
    {
        if (!IsCrew(me)) return;
        try
        {
            var tasks = me.myTasks;
            if (tasks == null) return;
            for (int i = 0; i < tasks.Count; i++)
            {
                try
                {
                    PlayerTask? task = tasks[i];
                    if (task == null || task.IsComplete) continue;
                    if (((Il2CppObjectBase)task).TryCast<SabotageTask>() != null) continue;
                    if (!CollectTaskPositions(task)) continue;
                }
                catch
                {
                }
            }
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] collect tasks failed", e);
        }
    }

    private static bool CollectTaskPositions(PlayerTask task)
    {
        bool added = false;
        try
        {
            var locations = task.Locations;
            if (locations != null && locations.Count > 0)
            {
                for (int i = 0; i < locations.Count; i++) _taskPositions.Add(locations[i]);
                added = true;
            }
        }
        catch
        {
        }

        if (added) return true;

        try
        {
            var consoles = task.FindValidConsolesPositions();
            if (consoles != null)
            {
                for (int i = 0; i < consoles.Count; i++) _taskPositions.Add(consoles[i]);
                added = true;
            }
        }
        catch
        {
        }
        return added;
    }

    private static bool IsCommsSabotaged()
    {
        try
        {
            ShipStatus? ship = ShipStatus.Instance;
            if (ship == null) return false;
            var systems = ship.Systems;
            if (systems == null) return false;
            if (!systems.ContainsKey(SystemTypes.Comms)) return false;
            HudOverrideSystemType? comms = systems[SystemTypes.Comms].TryCast<HudOverrideSystemType>();
            return comms != null && comms.IsActive;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsCrew(PlayerControl me)
    {
        try
        {
            var data = me.Data;
            if (data == null) return false;
            RoleBehaviour? role = data.Role;
            return role != null && !role.IsImpostor;
        }
        catch
        {
            return false;
        }
    }

    private static bool RoleColorEnabled()
    {
        float now = Time.unscaledTime;
        if (_roleColorEnabled.HasValue && now - _roleColorCheckedAt < 2f) return _roleColorEnabled.Value;
        _roleColorCheckedAt = now;

        bool enabled = false;
        try
        {
            FieldInfo? field = typeof(ClientOption).GetField("AllOptions", BindingFlags.NonPublic | BindingFlags.Static);
            if (field?.GetValue(null) is System.Collections.IDictionary all)
            {
                foreach (System.Collections.DictionaryEntry entry in all)
                {
                    if (entry.Value is not ClientOption option) continue;
                    string shown = Language.Translate("config.client." + option.RawKey) ?? "";
                    if (shown.Contains("地图") && (shown.Contains("职业") || shown.Contains("颜色")))
                    {
                        enabled = option.Value == 1;
                        break;
                    }
                }
            }
        }
        catch
        {
        }

        _roleColorEnabled = enabled;
        return enabled;
    }

    private static Color PlayerColor(int colorId)
    {
        try
        {
            if (colorId >= 0 && colorId < DynamicPalette.PlayerColors.Length)
            {
                Color dynamicColor = (Color)DynamicPalette.PlayerColors[colorId];
                if (dynamicColor.a > 0.01f) return dynamicColor;
            }
            if (colorId >= 0 && colorId < Palette.PlayerColors.Length) return Palette.PlayerColors[colorId];
        }
        catch
        {
        }
        return Color.white;
    }

    private static void UpdateRoomTint(string mapPath, bool mirror, bool tint, Color roleColor)
    {
        if (_roomRenderer == null) return;
        try
        {
            Sprite? room = RoomSprite(mapPath);
            if (room == null || !tint)
            {
                _roomRenderer.enabled = false;
                return;
            }

            if (_roomRenderer.sprite != room) _roomRenderer.sprite = room;
            _roomRenderer.enabled = true;
            _roomRenderer.flipX = mirror;
            _roomRenderer.color = new Color(roleColor.r, roleColor.g, roleColor.b, 1f);
        }
        catch
        {
        }
    }

    private static Sprite? RoomSprite(string mapPath)
    {
        string path = mapPath.Replace("Maps/", "Maps/rooms/");
        if (SpriteCache.TryGetValue(path, out Sprite? sprite) && sprite != null) return sprite;
        sprite = MiniMapLoader.LoadSprite(path);
        if (sprite != null) SpriteCache[path] = sprite;
        return sprite;
    }

    private static string MapKeyOf(ShipStatus? ship)
    {
        try { return ship != null ? ship.GetType().Name : ""; } catch { return ""; }
    }

    private static void CaptureMapSnapshot()
    {
        try
        {
            MapBehaviour? mb = MapBehaviour.Instance;
            if (mb == null) mb = UnityEngine.Object.FindObjectOfType<MapBehaviour>();
            if (mb == null) return;

            string key = MapKeyOf(ShipStatus.Instance);
            if (_snapshot != null && _snapshotMap == key) return;

            RectTransform? rt = mb.GetComponent<RectTransform>();
            if (rt == null) return;

            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);

            string info = "vanilla map rect=" + rt.rect + " pos=" + rt.position;
            for (int i = 0; i < rt.childCount && i < 10; i++)
            {
                Transform child = rt.GetChild(i);
                RectTransform? crt = child.GetComponent<RectTransform>();
                info += " | " + child.name + (crt != null ? "(" + crt.rect + ")" : "(noRect)");
            }
            BNLog.Info("[MiniMap] " + info);

            Camera? cam = null;
            try { if (HudManager.Instance != null) cam = HudManager.Instance.UICamera; } catch { }

            Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            int x = Mathf.Clamp(Mathf.RoundToInt(bl.x), 0, Screen.width - 2);
            int y = Mathf.Clamp(Mathf.RoundToInt(bl.y), 0, Screen.height - 2);
            int w = Mathf.Clamp(Mathf.RoundToInt(tr.x - bl.x), 2, Screen.width - x);
            int h = Mathf.Clamp(Mathf.RoundToInt(tr.y - bl.y), 2, Screen.height - y);

            Texture2D full = ScreenCapture.CaptureScreenshotAsTexture();
            if (full == null) return;

            Texture2D snap = new Texture2D(w, h, TextureFormat.RGBA32, false);
            snap.ReadPixels(new Rect(x, y, w, h), 0, 0);
            snap.Apply();
            UnityEngine.Object.Destroy(full);

            PlayerControl? local = PlayerControl.LocalPlayer;
            if (local == null) return;

            SpriteRenderer? herePoint = mb.HerePoint;
            Vector2 world = local.GetTruePosition();
            Vector2 here = herePoint != null
                ? RectTransformUtility.WorldToScreenPoint(cam, herePoint.transform.position)
                : new Vector2(x + w * 0.5f, y + h * 0.5f);

            _snapshot = snap;
            _snapshotRect = new Rect(x, y, w, h);
            _snapshotWorld = world;
            _snapshotHere = here;
            float mapScale = ShipStatus.Instance != null ? ShipStatus.Instance.MapScale : 10f;
            _snapshotScale = mapScale * (Screen.height > 0 ? 1f : 1f);
            _snapshotMap = key;

            BNLog.Info("[MiniMap] " + "captured map snapshot " + w + "x" + h + " mapScale=" + mapScale);
        }
        catch (Exception e)
        {
            BNLog.Warn("[MiniMap] capture snapshot failed", e);
        }
    }

    private static bool TryProjectSnapshot(PlayerControl me, out Vector2 at)
    {
        at = default;
        if (_snapshot == null || _snapshotRect.width < 1f) return false;
        if (!TrySelfPosition(me, out Vector2 world)) return false;

        Vector2 here = _snapshotHere + (world - _snapshotWorld) * _snapshotScale;
        float nx = (here.x - _snapshotRect.xMin) / _snapshotRect.width;
        float ny = (here.y - _snapshotRect.yMin) / _snapshotRect.height;
        if (nx < -0.03f || nx > 1.03f || ny < -0.03f || ny > 1.03f) return false;

        Vector2 size = _mapSize;
        at = new Vector2((nx - 0.5f) * size.x, (ny - 0.5f) * size.y);
        return true;
    }

    private static Sprite? VanillaHereSprite()
    {
        if (_vanillaHereTried) return _vanillaHere;
        try
        {
            MapBehaviour? map = MapBehaviour.Instance;
            SpriteRenderer? point = map != null ? map.HerePoint : null;
            if (point != null)
            {
                _vanillaHere = point.sprite;
                if (_vanillaHere != null) _vanillaHereTried = true;
            }
        }
        catch
        {
        }
        return _vanillaHere;
    }

    private static SpriteRenderer TaskIcon(int index)
    {
        if (index < _taskIcons.Count && _taskIcons[index] != null) return _taskIcons[index];

        while (_taskIcons.Count <= index) _taskIcons.Add(null!);
        SpriteRenderer renderer = CreateRenderer("BetterNebula_Task" + index, 2);
        Sprite? sprite = MiniMapLoader.LoadSprite("Maps/icons/task.png");
        if (sprite != null) renderer.sprite = sprite;
        renderer.enabled = false;
        _taskIcons[index] = renderer;
        return renderer;
    }

    private static void EnsureUI()
    {
        if (_root != null && _mapRenderer != null) return;

        if (_root == null)
        {
            try
            {
                KillButton? killButton = HudManager.Instance != null ? HudManager.Instance.KillButton : null;
                SpriteRenderer? killRenderer = killButton != null ? killButton.GetComponent<SpriteRenderer>() : null;
                if (killRenderer != null)
                {
                    _baseOrder = killRenderer.sortingOrder;
                    _killLayer = killRenderer.sortingLayerName;
                    BNLog.Info("[MiniMap] " + "kill button sortingLayer=" + _killLayer + " order=" + _baseOrder);
                }
            }
            catch
            {
            }

            _root = new GameObject("BetterNebula_MiniMap");
            UnityEngine.Object.DontDestroyOnLoad(_root);
        }

        Camera? cam = null;
        try
        {
            cam = HudManager.Instance != null ? HudManager.Instance.UICamera : null;
        }
        catch
        {
            cam = null;
        }
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        if (_hudCamera != cam)
        {
            _hudCamera = cam;
            if (_root != null)
            {
                _root.transform.SetParent(cam.transform, false);
                _root.transform.localPosition = Vector3.zero;
                _root.transform.localRotation = Quaternion.identity;
                _root.transform.localScale = Vector3.one;
            }
        }

        float ortho = _hudCamera.orthographicSize > 0f ? _hudCamera.orthographicSize : 540f;
        _ppuWorld = Screen.height / (2f * ortho);
        if (_ppuWorld < 0.0001f) _ppuWorld = 1f;

        _root.transform.SetParent(_hudCamera.transform, false);
        _root.transform.localPosition = Vector3.zero;
        _root.transform.localRotation = Quaternion.identity;
        _root.transform.localScale = Vector3.one;
        _camLocalDepth = Mathf.Max(_hudCamera.nearClipPlane + 1f, 3f);

        if (_mapRenderer != null) return;
        try
        {
            SortingGroup? sg = _root.GetComponent<SortingGroup>();
            if (sg == null) sg = _root.AddComponent<SortingGroup>();
            sg.sortingLayerName = _killLayer;
            sg.sortingOrder = _baseOrder;
        }
        catch
        {
        }
        _taskIcons.Clear();
        _mapRenderer = CreateRenderer("BetterNebula_Map", 0);
        _roomRenderer = CreateRenderer("BetterNebula_Rooms", 1);
        _selfShadow = CreateRenderer("BetterNebula_Shadow", 3);
        _selfBody = CreateRenderer("BetterNebula_Self", 4);
        _selfVisor = CreateRenderer("BetterNebula_Visor", 5);
        _selfOutline = CreateRenderer("BetterNebula_Outline", 6);

        _selfShadow.sprite = MiniMapLoader.LoadSprite("Maps/icons/self_shadow.png");
        _selfBody.sprite = MiniMapLoader.LoadSprite("Maps/icons/self_body.png");
        _selfVisor.sprite = MiniMapLoader.LoadSprite("Maps/icons/self_visor.png");
        _selfOutline.sprite = MiniMapLoader.LoadSprite("Maps/icons/self_outline.png");
        _selfHereReady = false;
        _selfHereMaterial = null;

        BNLog.Info("[MiniMap] " + "sprite minimap created, ppu=" + _ppuWorld);
    }

    private static SpriteRenderer CreateRenderer(string name, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(_root!.transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerName = _killLayer;
        sr.sortingOrder = order;
        go.layer = 5;
        sr.enabled = false;
        return sr;
    }

    private static void SetVisible(bool visible)
    {
        try
        {
            if (_root != null) _root.SetActive(true);
            if (visible) return;

            if (_mapRenderer != null) _mapRenderer.enabled = false;
            if (_roomRenderer != null) _roomRenderer.enabled = false;
            if (_selfBody != null) _selfBody.enabled = false;
            if (_selfVisor != null) _selfVisor.enabled = false;
            if (_selfShadow != null) _selfShadow.enabled = false;
            if (_selfOutline != null) _selfOutline.enabled = false;
            for (int i = 0; i < _taskIcons.Count; i++)
            {
                if (_taskIcons[i] != null) _taskIcons[i].enabled = false;
            }
        }
        catch
        {
        }
    }

}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Start))]
public static class MiniMapHudPatch
{
    private static void Postfix(HudManager __instance)
    {
        MiniMapBehaviour.Install();
    }

}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class MiniMapHudUpdatePatch
{
    private static void Postfix(HudManager __instance)
    {
        MiniMapBehaviour.Tick();
    }
}
