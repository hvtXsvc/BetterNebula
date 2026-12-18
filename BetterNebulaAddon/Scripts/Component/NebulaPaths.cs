using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BepInEx;

namespace BetterNebula.Scripts.Component;

public static class NebulaPaths
{
    public static string NebulaPluginPath = Path.Combine(Paths.PluginPath,"..","nebula");
    public static string AddonsPath = Path.Combine(Paths.GameRootPath,"Addons");
}
