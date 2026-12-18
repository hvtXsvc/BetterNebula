using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AmongUs.GameOptions;
using BetterNebula.Scripts.Component;
using BetterNebula.Settings;
using HarmonyLib;
using InnerNet;
using Nebula.Behavior;
using Nebula.Modules;
using Nebula.Patches;
using Nebula.Utilities;
using UnityEngine;
using Virial;
using Virial.Attributes;
using Virial.Runtime;

namespace BetterNebula.Lobby;

[NebulaPreprocess(PreprocessPhase.PostFixStructure)]
public static class Loader
{
	private static IEnumerator Preprocess(NebulaPreprocessor preprocessor)
	{
		AutoStartGame.Register();
		yield break;
	}
}

[HarmonyPatch(typeof(GameStartManager), "Update")]
internal static class AutoStartGameUpdatePatch
{
	[HarmonyPostfix]
	public static void Postfix(GameStartManager __instance)
	{
		AutoStartGame.OnUpdate(__instance);
	}
}

[HarmonyPatch(typeof(LobbyBehaviour), "Start")]
internal static class AutoStartGameLobbyPatch
{
	[HarmonyPostfix]
	public static void Postfix()
	{
		AutoStartGame.ResetForLobby();
	}
}

public static class AutoStartGame
{
	public const int ClientOptionId = 114516;

	private const string ClientOptionName = "autoStartGame";

	public const int AutoKickClientOptionId = 114517;

	private const string AutoKickOptionName = "autoKickMismatched";

	private const float FirstCheckDelay = 3f;

	private const float CheckInterval = 0.5f;

	private const float StableSeconds = 2f;

	private const float StartCountdownSeconds = 5f;

	private const float NotifyDelaySeconds = 3f;

	private const float KickDelaySeconds = 10f;

	private static float lobbyStartedAt = -1f;
	private static float lastCheckAt = -1f;
	private static float lastKickCheckAt = -1f;
	private static float certifiedSince = -1f;
	private static string? lastReason;
	private static bool triggered;

	private sealed class PendingKick
	{
		public float notifyAt;
		public float kickAt;
		public bool notified;
		public string name = "";
		public string reason = "";
	}

	private static readonly Dictionary<int, PendingKick> pendingKicks = new Dictionary<int, PendingKick>();

	public static bool IsEnabled =>
		ClientOption.GetValue((ClientOption.ClientOptionType)ClientOptionId) != 0;

	public static bool IsAutoKickEnabled =>
		ClientOption.GetValue((ClientOption.ClientOptionType)AutoKickClientOptionId) != 0;

	public static void Register()
	{
		var startOption = new ClientOption(
			(ClientOption.ClientOptionType)ClientOptionId,
			ClientOptionName,
			new string[2] { "options.switch.off", "options.switch.on" },
			0);

		var kickOption = new ClientOption(
			(ClientOption.ClientOptionType)AutoKickClientOptionId,
			AutoKickOptionName,
			new string[2] { "options.switch.off", "options.switch.on" },
			0);

		BetterNebulaClientOption.Register(startOption, 300, "游戏");
		BetterNebulaClientOption.Register(kickOption, 301, "游戏");

		MoveToFrontOfAddons();
	}

	private static void MoveToFrontOfAddons()
	{
		try
		{
			FieldInfo? field = typeof(ClientOption).GetField(
				"AllOptions",
				BindingFlags.NonPublic | BindingFlags.Static);
			if (field?.GetValue(null) is not IDictionary all) return;

			object startKey = (ClientOption.ClientOptionType)ClientOptionId;
			object kickKey = (ClientOption.ClientOptionType)AutoKickClientOptionId;
			if (!all.Contains(startKey)) return;

			object? startValue = all[startKey];
			object? kickValue = all.Contains(kickKey) ? all[kickKey] : null;

			List<DictionaryEntry> builtins = new List<DictionaryEntry>();
			List<DictionaryEntry> addons = new List<DictionaryEntry>();
			foreach (DictionaryEntry entry in all)
			{
				if (Equals(entry.Key, startKey) || Equals(entry.Key, kickKey)) continue;

				if (Enum.IsDefined(typeof(ClientOption.ClientOptionType), entry.Key))
				{
					builtins.Add(entry);
				}
				else
				{
					addons.Add(entry);
				}
			}

			all.Clear();
			foreach (DictionaryEntry entry in builtins) all.Add(entry.Key, entry.Value);
			all.Add(startKey, startValue);
			if (kickValue != null) all.Add(kickKey, kickValue);
			foreach (DictionaryEntry entry in addons) all.Add(entry.Key, entry.Value);
		}
		catch
		{
		}
	}

	public static void ResetForLobby()
	{
		lobbyStartedAt = Time.time;
		lastCheckAt = -1f;
		lastKickCheckAt = -1f;
		certifiedSince = -1f;
		lastReason = null;
		triggered = false;
		pendingKicks.Clear();
	}

	public static void OnUpdate(GameStartManager __instance)
	{
		if (__instance == null || !AmongUsClient.Instance) return;
		if (!AmongUsClient.Instance.AmHost) return;

		if (IsAutoKickEnabled) KickUncertifiedPlayers();

		if (!IsEnabled) return;

		float now = Time.time;
		if (lobbyStartedAt < 0f)
		{
			lobbyStartedAt = now;
			return;
		}
		if (now - lobbyStartedAt < FirstCheckDelay) return;

		if (triggered) return;

		if (__instance.startState != (GameStartManager.StartingStates)0) return;

		if (lastCheckAt > 0f && now - lastCheckAt < CheckInterval) return;
		lastCheckAt = now;

		int maxPlayers = GetMaxPlayers();
		if (maxPlayers <= 0)
		{
			certifiedSince = -1f;
			Report("等待房间人数上限同步");
			return;
		}

		int playerCount = GameData.Instance ? GameData.Instance.PlayerCount : 0;
		if (playerCount < maxPlayers)
		{
			certifiedSince = -1f;
			Report($"等待满员（{playerCount}/{maxPlayers}）");
			return;
		}

		if (!CheckAllPlayersReady(out string readyReason))
		{
			certifiedSince = -1f;
			Report("玩家数据未就绪 — " + readyReason);
			return;
		}

		if (!CheckAllCertified(out string reason))
		{
			certifiedSince = -1f;
			Report("版本不匹配 — " + reason);
			return;
		}

		if (!GameStartManagerUpdatePatch.LastChecked)
		{
			certifiedSince = -1f;
			Report("等待 NOS 开始条件（可能有人暂离）");
			return;
		}

		if (certifiedSince < 0f)
		{
			certifiedSince = now;
			Report("等待全员认证稳定");
			return;
		}
		if (now - certifiedSince < StableSeconds) return;

		lastReason = null;
		triggered = true;
		BNLog.Info($"[AutoStartGame] start countdown ({playerCount} players, all certified)");

		__instance.startState = (GameStartManager.StartingStates)1;
		__instance.countDownTimer = StartCountdownSeconds;
		if (__instance.StartButton != null)
		{
			__instance.StartButton.gameObject.SetActive(false);
		}
	}

	private static void KickUncertifiedPlayers()
	{
		float now = Time.time;
		if (lastKickCheckAt > 0f && now - lastKickCheckAt < CheckInterval) return;
		lastKickCheckAt = now;

		if (pendingKicks.Count > 0)
		{
			List<int> resolved = new List<int>();
			foreach (int id in pendingKicks.Keys)
			{
				PlayerControl? p = FindPlayerByClientId(id);
				if (p == null || p.Data == null || p.Data.Disconnected
					|| p.gameObject.GetComponent<UncertifiedPlayer>() == null)
				{
					resolved.Add(id);
				}
			}
			foreach (int id in resolved) pendingKicks.Remove(id);
		}

		foreach (PlayerControl player in PlayerControl.AllPlayerControls)
		{
			if (player == null || player.Data == null || player.Data.Disconnected) continue;
			if (player.AmHost()) continue;

			UncertifiedPlayer? uncertified = player.gameObject.GetComponent<UncertifiedPlayer>();
			if (uncertified == null) continue;
			if (uncertified.State == UncertifiedReason.Waiting) continue;

			string name = player.Data.PlayerName ?? "?";
			string reason = Describe(uncertified.State);
			int clientId = player.OwnerId;

			if (!pendingKicks.TryGetValue(clientId, out PendingKick? pending))
			{
				pending = new PendingKick
				{
					notifyAt = now + NotifyDelaySeconds,
					kickAt = now + KickDelaySeconds,
					notified = false,
					name = name,
					reason = reason,
				};
				pendingKicks[clientId] = pending;
		BNLog.Info($"[AutoStartGame] schedule kick {name} (client {clientId}) reason: {reason}");
			}

			if (!pending.notified && now >= pending.notifyAt)
			{
				pending.notified = true;
				BroadcastReason(
					Format("autostartgame.notify.kick",
						("{player}", pending.name),
						("{reason}", pending.reason),
						("{seconds}", ((int)KickDelaySeconds).ToString())));
		BNLog.Info($"[AutoStartGame] notify {pending.name} (client {clientId}) reason: {pending.reason}");
			}

			if (now >= pending.kickAt)
			{
				pendingKicks.Remove(clientId);
				AmongUsClient.Instance.KickPlayer(clientId, false);
		BNLog.Info($"[AutoStartGame] kick {pending.name} (client {clientId}) reason: {pending.reason}");
			}
		}
	}

	private static PlayerControl? FindPlayerByClientId(int clientId)
	{
		foreach (PlayerControl player in PlayerControl.AllPlayerControls)
		{
			if (player != null && player.OwnerId == clientId) return player;
		}
		return null;
	}

	private static string Format(string key, params (string token, string value)[] replacements)
	{
		string text = Language.Translate(key);
		foreach ((string token, string value) in replacements)
		{
			text = text.Replace(token, value);
		}
		return text;
	}

	private static void BroadcastReason(string text)
	{
		try
		{
			if (PlayerControl.LocalPlayer != null)
			{
				PlayerControl.LocalPlayer.RpcSendChat(text.Replace("<br>", "\n"));
			}
		}
		catch
		{
		}
	}

	private static int GetMaxPlayers()
	{
		try
		{
			if (GameManager.Instance != null && GameManager.Instance.LogicOptions != null)
			{
				return GameManager.Instance.LogicOptions.MaxPlayers;
			}
			if (GameOptionsManager.Instance != null && GameOptionsManager.Instance.CurrentGameOptions != null)
			{
				return GameOptionsManager.Instance.CurrentGameOptions.MaxPlayers;
			}
		}
		catch
		{
		}
		return 0;
	}

	public static bool CheckAllPlayersReady(out string reason)
	{
		reason = string.Empty;
		if (!GameData.Instance)
		{
			reason = "玩家数据尚未同步";
			return false;
		}

		int loaded = 0;
		foreach (PlayerControl player in PlayerControl.AllPlayerControls)
		{
			if (player == null || player.Data == null) continue;
			if (player.Data.Disconnected) continue;
			if (player.Data.IsIncomplete)
			{
				reason = (player.Data.PlayerName ?? "?") + " 数据未同步";
				return false;
			}
			loaded++;
		}

		int expected = GameData.Instance.PlayerCount;
		if (loaded < expected)
		{
			reason = $"玩家尚未全部加载（{loaded}/{expected}）";
			return false;
		}

		return true;
	}

	public static bool CheckAllCertified(out string reason)
	{
		reason = string.Empty;
		if (!GameData.Instance)
		{
			reason = "玩家数据尚未同步";
			return false;
		}

		foreach (PlayerControl player in PlayerControl.AllPlayerControls)
		{
			if (player == null || player.Data == null || player.Data.Disconnected) continue;
			if (player.AmHost()) continue;

			UncertifiedPlayer? uncertified = player.gameObject.GetComponent<UncertifiedPlayer>();
			if (uncertified == null) continue;

			reason = (player.Data.PlayerName ?? "?") + "（" + Describe(uncertified.State) + "）";
			return false;
		}

		return true;
	}

	private static string Describe(UncertifiedReason state)
	{
		string key = state switch
		{
			UncertifiedReason.Waiting => "waiting",
			UncertifiedReason.UnmatchedEpoch => "unmatchedEpoch",
			UncertifiedReason.UnmatchedBuild => "unmatchedBuild",
			UncertifiedReason.UnmatchedAddon => "unmatchedAddon",
			UncertifiedReason.Uncertified => "uncertified",
			UncertifiedReason.UnmatchedVanilla => "unmatchedVanilla",
			_ => "unknown",
		};
		return Language.Translate("autostartgame.reason." + key);
	}

	private static void Report(string reason)
	{
		if (reason == lastReason) return;
		lastReason = reason;
		BNLog.Info("[AutoStartGame] " + reason);
	}

	private static bool IsChinese()
	{
		string language = Language.GetCurrentLanguage();
		return language == "SChinese" || language == "TChinese";
	}
}
