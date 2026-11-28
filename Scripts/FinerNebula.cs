global using GamePlayer = Virial.Game.Player;
global using HarmonyLib;
global using Nebula.Game;
global using Nebula.Modules;
global using System;
global using System.Collections.Generic;
global using System.Linq;
global using System.Text;
global using System.Threading.Tasks;
global using UnityEngine;
global using Virial.Assignable;
global using System.Collections;
global using System.Runtime.CompilerServices;
global using Virial.Attributes;
global using Virial.Runtime;

namespace FinerNebula;

[NebulaPreprocess(PreprocessPhase.PostFixStructure)]
public static class FinerNebula
{
    static bool initialized;

    internal static void Initialize()
    {
        if (initialized) return;
        initialized = true;

        new Harmony("hvtXsvc.FinerNebula").PatchAll(typeof(FinerNebula).Assembly);


    }

    public static IEnumerator Preprocess(NebulaPreprocessor preprocessor)
    {
        yield return preprocessor?.SetLoadingText("Loading FinerNebula");
        Initialize();
    }
}
