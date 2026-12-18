global using HarmonyLib;
global using Nebula.Game;
global using Nebula.Modules;
global using System;
global using System.Collections;
global using System.Collections.Generic;
global using System.Linq;
global using System.Runtime.CompilerServices;
global using System.Text;
global using System.Threading.Tasks;
global using UnityEngine;
global using Virial.Assignable;
global using Virial.Attributes;
global using Virial.Runtime;
global using GamePlayer = Virial.Game.Player;
using BetterNebula.Scripts.AutoUpdate;
using BetterNebula.Scripts.Component;
using BetterNebula.Scripts.Online;
using BetterNebula.Scripts.Patches;
using BetterNebula.Scripts.Presence;
using BetterNebula.Scripts.Settings;
using Il2CppInterop.Runtime.Injection;

namespace BetterNebula;

[NebulaPreprocess(PreprocessPhase.PostFixStructure)]
public static class BetterNebulaAddon
{
    static bool initialized;
    public const string AddonVersion = "0.7.5";
    internal static void Initialize()
    {
        if (initialized) return;
        initialized = true;

        BNLog.Init();

        new Harmony("hvtXsvc.BetterNebula").PatchAll(typeof(BetterNebulaAddon).Assembly);

        RegisterAllMonoBehaviourInIL2CPP();
        BetterNebulaPresence.Initialize();
        BetterNebulaGameplaySettings.Register();
    }

    public static IEnumerator Preprocess(NebulaPreprocessor preprocessor)
    {
        yield return preprocessor?.SetLoadingText("Loading BetterNebula");
        Initialize();
    }
    static void RegisterAllMonoBehaviourInIL2CPP()
    {
        ClassInjector.RegisterTypeInIl2Cpp<VersionFetcher>();
        ClassInjector.RegisterTypeInIl2Cpp<PresenceBehaviour>();
        ClassInjector.RegisterTypeInIl2Cpp<DeadPlayerStatisticsBehaviour>();
        ClassInjector.RegisterTypeInIl2Cpp<FpsLimitEnforcerBehaviour>();
        ClassInjector.RegisterTypeInIl2Cpp<ImsLookupBehaviour>();
        ClassInjector.RegisterTypeInIl2Cpp<LookupButtonHider>();
        ClassInjector.RegisterTypeInIl2Cpp<IntroRoleFadeGuard>();
    }
}
