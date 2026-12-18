using BetterNebula.Scripts.Component;
using Color = Virial.Color;
using Virial;

namespace BetterNebula.Scripts.Patches;

[HarmonyPatch(typeof(GameData), nameof(GameData.ShowNotification))]
public static class PlayerLeftPatch
{
    [HarmonyPrefix]
    public static bool a(string playerName, DisconnectReasons reason)
    {
        Color color;
        try
        {
            var dp = GamePlayer.AllPlayers.FirstOrDefault(p => p.PlayerName == playerName);
            if (dp == null)
            {
                PlayerControl pc = null!;
                foreach (var p in PlayerControl.AllPlayerControls)
                {
                    if (p.Data.PlayerName == playerName)
                    {
                        pc = p;
                        break;
                    }
                }
                if (pc == null)
                {
                    BNLog.Error("[BetterNebula] PlayerLeftPatch:离开的玩家GamePlayer与pc均为null，回退默认红色。");
                    color = Color.Red;
                }
                else
                {
                    color = pc.Data.Color;
                }
            }
            else
            {
                color = dp.VanillaPlayer.Data.Color;
            }

        }
        catch (NullReferenceException)
        {
            color = Color.Red;
        }
        catch (Exception ex)
        {
            color = Color.Red;
            BNLog.Error("[BetterNebula] PlayerLeftPatch", ex);
        }

        return reason switch
        {
            DisconnectReasons.ExitGame or DisconnectReasons.IntentionalLeaving => Show(l("exit"), playerName, reason, color),
            DisconnectReasons.Hacking or DisconnectReasons.Banned => Show(l("ban"), playerName, reason, color),
            DisconnectReasons.Kicked => Show(l("kick"), playerName, reason, color),
            _ => Show(l("disconnect"), playerName, reason, color),
        };
    }
    static bool Show(string c, string pn, DisconnectReasons dr, Color col)
    {
        BNLog.Info($"[BetterNebula] {pn}离开了游戏。（{dr}）");
        string content = c.Replace("%NAME%", pn).Replace("%REA%", dr.ToString()).Replace("%COLOR%", ColorUtility.ToHtmlStringRGB(col.ToUnityColor()));
        if (DestroyableSingleton<HudManager>._instance)
        {
            DestroyableSingleton<HudManager>.Instance.Notifier.AddDisconnectMessage(content);
            return false;
        }
        return true;
    }
    static string l(string t) => Language.Translate($"notifier.disconnectmsg.{t}");

}
