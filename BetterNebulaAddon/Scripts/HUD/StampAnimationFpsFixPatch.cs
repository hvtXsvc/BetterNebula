using System.Reflection;
using Nebula.Modules.Cosmetics;

namespace BetterNebula.Scripts.Patches;

[HarmonyPatch]
public static class StampAnimationFpsFixPatch
{
    private const float LegacyOneFpsFallback = 60f;

    private sealed class AnimState
    {
        public readonly CosmicStamp Stamp;
        public readonly SpriteRenderer Renderer;
        public readonly SpriteRenderer? ExRenderer;
        public float Time;
        public int Index;

        public AnimState(CosmicStamp stamp, SpriteRenderer renderer, SpriteRenderer? exRenderer)
        {
            Stamp = stamp;
            Renderer = renderer;
            ExRenderer = exRenderer;
        }
    }

    private static readonly ConditionalWeakTable<object, AnimState> States = new();

    private static bool resolved;
    private static MethodInfo? targetMethod;
    private static FieldInfo? thisField;
    private static FieldInfo? rendererField;
    private static FieldInfo? exRendererField;
    private static FieldInfo? localsField;
    private static FieldInfo? stampField;

    private static MethodInfo? ResolveTarget()
    {
        if (resolved) return targetMethod;
        resolved = true;

        const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags AnyNested = BindingFlags.Public | BindingFlags.NonPublic;

        try
        {
            Type? stateMachineType = FindCoUpdateStateMachine(typeof(StampHelpers), AnyNested);
            if (stateMachineType == null) return null;

            MethodInfo? moveNext = stateMachineType.GetMethod("MoveNext", AnyInstance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (moveNext == null) return null;

            FieldInfo[] smFields = stateMachineType.GetFields(AnyInstance);
            Type ownerType = stateMachineType;
            thisField = null;

            for (int i = 0; i < smFields.Length; i++)
            {
                FieldInfo f = smFields[i];
                if (f.Name.Contains("4__this", StringComparison.Ordinal))
                {
                    thisField = f;
                    ownerType = f.FieldType;
                    break;
                }
            }

            FieldInfo[] ownerFields = ownerType.GetFields(AnyInstance);
            for (int i = 0; i < ownerFields.Length; i++)
            {
                FieldInfo f = ownerFields[i];
                if (f.FieldType == typeof(SpriteRenderer))
                {
                    if (f.Name == "exRenderer")
                    {
                        exRendererField = f;
                    }
                    else if (f.Name == "renderer" || rendererField == null)
                    {
                        rendererField = f;
                    }
                }
                else if (f.FieldType == typeof(CosmicStamp))
                {
                    localsField = null;
                    stampField = f;
                }
            }

            if (stampField == null)
            {
                for (int i = 0; i < ownerFields.Length; i++)
                {
                    FieldInfo outerField = ownerFields[i];
                    FieldInfo[] innerFields = outerField.FieldType.GetFields(AnyInstance);
                    for (int j = 0; j < innerFields.Length; j++)
                    {
                        if (innerFields[j].FieldType == typeof(CosmicStamp))
                        {
                            localsField = outerField;
                            stampField = innerFields[j];
                            break;
                        }
                    }
                    if (stampField != null) break;
                }
            }

            if (rendererField == null || stampField == null) return null;

            targetMethod = moveNext;
            return targetMethod;
        }
        catch
        {
            return null;
        }
    }

    private static Type? FindCoUpdateStateMachine(Type root, BindingFlags nestedFlags)
    {
        Type[] nested = root.GetNestedTypes(nestedFlags);
        for (int i = 0; i < nested.Length; i++)
        {
            Type t = nested[i];
            if (typeof(IEnumerator).IsAssignableFrom(t) &&
                t.Name.Contains("GetStampWidget", StringComparison.Ordinal) &&
                t.Name.Contains("CoUpdate", StringComparison.Ordinal))
            {
                return t;
            }

            Type? deeper = FindCoUpdateStateMachine(t, nestedFlags);
            if (deeper != null) return deeper;
        }
        return null;
    }

    private static float ResolveEffectiveFps(CosmicStamp stamp, CosmicImage image, int index, int length)
    {
        float fps = stamp.GetFPS(index, image);
        if (fps <= 0f || float.IsNaN(fps) || float.IsInfinity(fps))
        {
            return length > 1 ? LegacyOneFpsFallback : 1f;
        }

        bool hasCurve = image.FPSCurve != null && image.FPSCurve.Count > 0;
        if (!hasCurve && length > 2 && fps <= 1f)
        {
            return LegacyOneFpsFallback;
        }

        return fps;
    }

    [HarmonyPrepare]
    public static bool Prepare()
    {
        return ResolveTarget() != null;
    }

    [HarmonyTargetMethod]
    public static MethodBase TargetMethod()
    {
        return ResolveTarget()!;
    }

    [HarmonyPrefix]
    public static bool Prefix(object __instance, ref bool __result)
    {
        if (__instance == null || rendererField == null || stampField == null) return true;

        if (!States.TryGetValue(__instance, out AnimState? state))
        {
            object? owner = thisField != null ? thisField.GetValue(__instance) : __instance;
            if (owner == null) return true;

            var renderer = rendererField.GetValue(owner) as SpriteRenderer;
            var exRenderer = exRendererField?.GetValue(owner) as SpriteRenderer;
            object? stampOwner = localsField != null ? localsField.GetValue(owner) : owner;
            var stamp = stampOwner != null ? stampField.GetValue(stampOwner) as CosmicStamp : null;

            if (renderer == null || stamp == null) return true;

            state = new AnimState(stamp, renderer, exRenderer);
            States.Add(__instance, state);
        }

        if (!state.Renderer)
        {
            __result = false;
            return false;
        }

        CosmicImage? image = state.Stamp.Image;
        if (image != null)
        {
            int length = Math.Max(1, image.GetLength());
            float frameInterval = 1f / ResolveEffectiveFps(state.Stamp, image, state.Index, length);

            state.Time += Time.deltaTime;
            if (state.Time >= frameInterval)
            {
                int steps = 0;
                while (state.Time >= frameInterval && steps < 4)
                {
                    state.Time -= frameInterval;
                    state.Index = (state.Index + 1) % length;
                    steps++;
                    frameInterval = 1f / ResolveEffectiveFps(state.Stamp, image, state.Index, length);
                }
                if (state.Time >= frameInterval)
                {
                    state.Time = 0f;
                }

                Sprite? mainSprite = image.GetSprite(state.Index);
                if (mainSprite != null)
                {
                    state.Renderer.sprite = mainSprite;
                }

                if (state.ExRenderer)
                {
                    Sprite? exSprite = image.GetExSprite(state.Index);
                    if (exSprite != null)
                    {
                        state.ExRenderer.sprite = exSprite;
                    }
                }
            }
        }

        __result = true;
        return false;
    }
}
