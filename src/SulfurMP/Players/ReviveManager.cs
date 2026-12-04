using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using SulfurMP.Networking;
using SulfurMP.Networking.Messages;
using Steamworks;
using UnityEngine;

namespace SulfurMP.Players
{
    public class ReviveManager : MonoBehaviour
    {
        private const float NetworkRangeTolerance = 0.5f;

        public static ReviveManager Instance { get; private set; }

        private readonly HashSet<ulong> _pendingTargets = new HashSet<ulong>();

        private void Awake()
        {
            if (Instance != null)
            {
                Destroy(this);
                return;
            }

            Instance = this;
        }

        private void OnEnable()
        {
            NetworkEvents.OnMessageReceived += OnMessageReceived;
            NetworkEvents.OnPeerLeft += OnPeerLeft;
            NetworkEvents.OnDisconnected += OnDisconnected;
        }

        private void OnDisable()
        {
            NetworkEvents.OnMessageReceived -= OnMessageReceived;
            NetworkEvents.OnPeerLeft -= OnPeerLeft;
            NetworkEvents.OnDisconnected -= OnDisconnected;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public bool CanRevive(ulong targetSteamId)
        {
            var net = NetworkManager.Instance;
            var spectator = SpectatorManager.Instance;
            return net != null &&
                net.IsConnected &&
                spectator != null &&
                !spectator.IsLocalPlayerDead &&
                spectator.DeadPlayerCount == 1 &&
                spectator.IsPlayerDead(targetSteamId) &&
                !_pendingTargets.Contains(targetSteamId);
        }

        public bool RequestRevive(ulong targetSteamId)
        {
            var net = NetworkManager.Instance;
            if (net == null || !CanRevive(targetSteamId))
                return false;

            if (net.IsHost)
                return HandleHostReviveRequest(net.LocalSteamId, targetSteamId);

            net.SendToAll(new PlayerReviveRequestMessage
            {
                TargetSteamId = targetSteamId,
            });
            return true;
        }

        private void OnMessageReceived(CSteamID sender, NetworkMessage message)
        {
            var net = NetworkManager.Instance;
            if (net == null || !net.IsConnected)
                return;

            switch (message.Type)
            {
                case MessageType.PlayerReviveRequest:
                    if (net.IsHost)
                    {
                        var request = (PlayerReviveRequestMessage)message;
                        HandleHostReviveRequest(sender, request.TargetSteamId);
                    }
                    break;

                case MessageType.PlayerReviveApproval:
                    if (!net.IsHost && IsHost(sender))
                    {
                        HandleReviveApproval((PlayerReviveApprovalMessage)message);
                    }
                    break;

                case MessageType.PlayerReviveResult:
                    if (net.IsHost)
                    {
                        HandleReviveResult(sender, (PlayerReviveResultMessage)message);
                    }
                    break;
            }
        }

        private bool HandleHostReviveRequest(CSteamID requester, ulong targetSteamId)
        {
            var net = NetworkManager.Instance;
            var spectator = SpectatorManager.Instance;
            if (net == null || !net.IsHost || spectator == null)
                return false;

            if (requester != net.LocalSteamId && !IsConnectedPeer(requester))
                return false;

            if (requester.m_SteamID == targetSteamId ||
                spectator.IsPlayerDead(requester.m_SteamID) ||
                !spectator.IsPlayerDead(targetSteamId) ||
                spectator.DeadPlayerCount != 1 ||
                _pendingTargets.Contains(targetSteamId))
            {
                return false;
            }

            if (!TryGetInteractionRadius(out float interactionRadius) ||
                !TryGetPlayerPosition(requester.m_SteamID, out Vector3 requesterPosition) ||
                !TryGetPlayerPosition(targetSteamId, out Vector3 targetPosition))
            {
                return false;
            }

            float allowedDistance = interactionRadius + NetworkRangeTolerance;
            if (Vector3.Distance(requesterPosition, targetPosition) > allowedDistance)
                return false;

            _pendingTargets.Add(targetSteamId);

            if (targetSteamId == net.LocalSteamId.m_SteamID)
            {
                bool revived = TryReviveLocalPlayer();
                _pendingTargets.Remove(targetSteamId);
                if (revived)
                {
                    spectator.HandlePlayerDeath(net.LocalSteamId, new PlayerDeathMessage
                    {
                        SteamId = targetSteamId,
                        IsDead = false,
                    });
                }
                return revived;
            }

            if (!IsConnectedPeer(new CSteamID(targetSteamId)))
            {
                _pendingTargets.Remove(targetSteamId);
                return false;
            }

            net.SendMessage(new CSteamID(targetSteamId), new PlayerReviveApprovalMessage
            {
                TargetSteamId = targetSteamId,
            });
            return true;
        }

        private void HandleReviveApproval(PlayerReviveApprovalMessage message)
        {
            var net = NetworkManager.Instance;
            if (net == null ||
                message.TargetSteamId != net.LocalSteamId.m_SteamID)
            {
                return;
            }

            bool revived = IsLocalPlayerDown() && TryReviveLocalPlayer();
            net.SendToAll(new PlayerReviveResultMessage
            {
                TargetSteamId = message.TargetSteamId,
                Revived = revived,
            });
        }

        private void HandleReviveResult(CSteamID sender, PlayerReviveResultMessage message)
        {
            var net = NetworkManager.Instance;
            if (net == null ||
                message.TargetSteamId != sender.m_SteamID ||
                !_pendingTargets.Remove(message.TargetSteamId))
            {
                return;
            }

            if (!message.Revived)
            {
                Plugin.Log.LogWarning($"ReviveManager: Player {message.TargetSteamId} could not be revived");
                return;
            }

            var spectator = SpectatorManager.Instance;
            if (spectator == null || !spectator.IsPlayerDead(message.TargetSteamId))
            {
                Plugin.Log.LogWarning($"ReviveManager: Ignoring stale revive result for {message.TargetSteamId}");
                return;
            }

            spectator.HandlePlayerDeath(sender, new PlayerDeathMessage
            {
                SteamId = message.TargetSteamId,
                IsDead = false,
            });
        }

        private bool TryReviveLocalPlayer()
        {
            var spectator = SpectatorManager.Instance;
            if (spectator == null || !spectator.IsLocalPlayerDead)
                return false;

            var gameManager = LocalPlayerSync.GetGameManager();
            if (gameManager == null)
            {
                Plugin.Log.LogError("ReviveManager: Cannot revive without a GameManager");
                return false;
            }

            try
            {
                Type gameManagerType = gameManager.GetType();
                var playerUnitProperty = gameManagerType.GetProperty(
                    "PlayerUnit", BindingFlags.Public | BindingFlags.Instance);
                var unit = playerUnitProperty?.GetValue(gameManager);
                if (unit == null)
                {
                    Plugin.Log.LogError("ReviveManager: GameManager.PlayerUnit is unavailable");
                    return false;
                }

                Type unitType = unit.GetType();
                var statsProperty = unitType.GetProperty("Stats", BindingFlags.Public | BindingFlags.Instance);
                var stats = statsProperty?.GetValue(unit);
                if (stats == null)
                {
                    Plugin.Log.LogError("ReviveManager: Player unit stats are unavailable");
                    return false;
                }

                Type statsType = stats.GetType();
                var setStatus = FindStatusMethod(statsType);
                if (setStatus == null)
                {
                    Plugin.Log.LogError("ReviveManager: EntityStats.SetStatus API is unavailable");
                    return false;
                }

                Type attributeType = setStatus.GetParameters()[0].ParameterType;
                object currentHealthAttribute = Enum.Parse(attributeType, "Status_CurrentHealth");
                var getMaxStatusValue = statsType.GetMethod(
                    "GetMaxStatusValue", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { attributeType }, null);
                var setUnitStateField = unitType.GetField(
                    "unitState", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var setUnitState = setUnitStateField == null ? null : unitType.GetMethod(
                    "SetUnitState", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { setUnitStateField.FieldType }, null);
                var unitsProperty = gameManagerType.GetProperty(
                    "units", BindingFlags.Public | BindingFlags.Instance);
                var units = unitsProperty?.GetValue(gameManager) as IList;
                var playerBehaviour = unit as Behaviour;

                if (getMaxStatusValue == null || setUnitState == null ||
                    setUnitStateField == null || units == null || playerBehaviour == null)
                {
                    Plugin.Log.LogError("ReviveManager: Required player revive APIs are unavailable");
                    return false;
                }

                float maxHealth = Convert.ToSingle(getMaxStatusValue.Invoke(
                    stats, new[] { currentHealthAttribute }));
                if (maxHealth <= 0f)
                {
                    Plugin.Log.LogError($"ReviveManager: Invalid maximum health value: {maxHealth}");
                    return false;
                }

                object aliveState = Enum.Parse(setUnitStateField.FieldType, "Alive");
                object healthValue = maxHealth * 0.25f;

                setStatus.Invoke(stats, new[] { currentHealthAttribute, healthValue, false });
                setUnitState.Invoke(unit, new[] { aliveState });
                playerBehaviour.enabled = true;

                if (!units.Contains(unit))
                    units.Add(unit);

                RemoveFromKilledUnits(unit);
                RestorePlayerInteraction(unit);
                EndDeathEffects(gameManager);
                UnlockDeathController(gameManager);
                ResetGameTimeScale(gameManager);

                float currentHealth = Convert.ToSingle(
                    unitType.GetMethod("GetCurrentHealth", BindingFlags.Public | BindingFlags.Instance)
                        ?.Invoke(unit, null) ?? 0f);
                if (setUnitStateField.GetValue(unit).ToString() != "Alive" || currentHealth <= 0f)
                {
                    Plugin.Log.LogError(
                        $"ReviveManager: Revive verification failed (state={setUnitStateField.GetValue(unit)}, health={currentHealth})");
                    return false;
                }

                spectator.ExitSpectateMode();
                Plugin.Log.LogInfo($"ReviveManager: Revived local player at {currentHealth:0.##}/{maxHealth:0.##} health");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Failed to revive local player: {ex}");
                return false;
            }
        }

        private static MethodInfo FindStatusMethod(Type statsType)
        {
            foreach (var method in statsType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.Name != "SetStatus")
                    continue;

                var parameters = method.GetParameters();
                if (parameters.Length == 3 &&
                    parameters[0].ParameterType.IsEnum &&
                    parameters[1].ParameterType == typeof(float) &&
                    parameters[2].ParameterType == typeof(bool))
                {
                    return method;
                }
            }

            return null;
        }

        private static void RemoveFromKilledUnits(object unit)
        {
            try
            {
                Type unitManagerType = FindType("PerfectRandom.Sulfur.Core.Units.UnitManager");
                object unitManager = GetSingleton(unitManagerType);
                var killedUnitsProperty = unitManagerType?.GetProperty(
                    "KilledUnits", BindingFlags.Public | BindingFlags.Instance);
                var killedUnits = killedUnitsProperty?.GetValue(unitManager) as IList;
                if (killedUnits == null)
                {
                    Plugin.Log.LogWarning("ReviveManager: UnitManager.KilledUnits is unavailable");
                    return;
                }

                killedUnits.Remove(unit);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Could not remove revived player from KilledUnits: {ex}");
            }
        }

        private static void RestorePlayerInteraction(object unit)
        {
            try
            {
                var component = unit as Component;
                if (component == null)
                    return;

                Type interactableType = FindType("PerfectRandom.Sulfur.Core.World.Interactable");
                Type interactionManagerType = FindType("PerfectRandom.Sulfur.Core.InteractionManager");
                object interactionManager = GetSingleton(interactionManagerType);
                var interactable = interactableType == null
                    ? null
                    : component.GetComponent(interactableType);
                if (interactable == null)
                    return;
                if (interactionManager == null)
                {
                    Plugin.Log.LogError("ReviveManager: InteractionManager is unavailable");
                    return;
                }

                var addInteractable = interactionManagerType.GetMethod(
                    "AddInteractable", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { interactableType }, null);
                var removeInteractable = interactionManagerType.GetMethod(
                    "RemoveInteractable", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { interactableType }, null);
                if (addInteractable == null || removeInteractable == null)
                {
                    Plugin.Log.LogError("ReviveManager: InteractionManager registration APIs are unavailable");
                    return;
                }

                removeInteractable.Invoke(interactionManager, new[] { interactable });
                addInteractable.Invoke(interactionManager, new[] { interactable });
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Could not restore player interaction: {ex}");
            }
        }

        private static void EndDeathEffects(object gameManager)
        {
            try
            {
                var playerScriptProperty = gameManager.GetType().GetProperty(
                    "PlayerScript", BindingFlags.Public | BindingFlags.Instance);
                var playerScript = playerScriptProperty?.GetValue(gameManager);
                if (playerScript == null)
                {
                    Plugin.Log.LogWarning("ReviveManager: PlayerScript is unavailable; death effects may remain");
                    return;
                }

                var effectsField = playerScript.GetType().GetField(
                    "instance", BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static);
                if (effectsField == null)
                {
                    Plugin.Log.LogWarning("ReviveManager: Fullscreen death effects could not be located");
                    return;
                }

                var effects = effectsField.GetValue(effectsField.IsStatic ? null : playerScript);
                var endAllEffects = effects?.GetType().GetMethod(
                    "EndAllEffects", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (effects == null || endAllEffects == null)
                {
                    Plugin.Log.LogWarning("ReviveManager: Fullscreen death effects could not be cleared");
                    return;
                }

                endAllEffects.Invoke(effects, null);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Could not clear fullscreen death effects: {ex}");
            }
        }

        private static void UnlockDeathController(object gameManager)
        {
            try
            {
                var methods = gameManager.GetType().GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (var method in methods)
                {
                    if (method.Name != "ModifyControllerLock")
                        continue;

                    var parameters = method.GetParameters();
                    if (parameters.Length != 2 ||
                        !parameters[0].ParameterType.IsEnum ||
                        parameters[1].ParameterType != typeof(bool))
                    {
                        continue;
                    }

                    object cinematicLock;
                    try
                    {
                        cinematicLock = Enum.Parse(parameters[0].ParameterType, "Cinematic");
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }

                    method.Invoke(gameManager, new[] { cinematicLock, (object)false });
                    return;
                }

                Plugin.Log.LogError("ReviveManager: GameManager death controller lock API is unavailable");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Could not unlock the death controller: {ex}");
            }
        }

        private static void ResetGameTimeScale(object gameManager)
        {
            try
            {
                var setTimeScale = gameManager.GetType().GetMethod(
                    "SetTimeScale", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(float), typeof(float) }, null);
                if (setTimeScale == null)
                {
                    Plugin.Log.LogError("ReviveManager: GameManager.SetTimeScale API is unavailable");
                    return;
                }

                setTimeScale.Invoke(gameManager, new object[] { 1f, 0f });
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Could not reset game time scale: {ex}");
            }
        }

        private bool TryGetInteractionRadius(out float radius)
        {
            radius = 0f;
            Type interactionManagerType = FindType("PerfectRandom.Sulfur.Core.InteractionManager");
            object interactionManager = GetSingleton(interactionManagerType);
            var radiusField = interactionManagerType?.GetField(
                "interactionRadius", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (interactionManager == null || radiusField == null)
            {
                Plugin.Log.LogError("ReviveManager: SULFUR interaction range is unavailable");
                return false;
            }

            try
            {
                radius = Convert.ToSingle(radiusField.GetValue(interactionManager));
                if (radius > 0f)
                    return true;

                Plugin.Log.LogError($"ReviveManager: Invalid SULFUR interaction range: {radius}");
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveManager: Could not read SULFUR interaction range: {ex}");
                return false;
            }
        }

        private bool TryGetPlayerPosition(ulong steamId, out Vector3 position)
        {
            var net = NetworkManager.Instance;
            if (net != null && steamId == net.LocalSteamId.m_SteamID)
            {
                var gameManager = LocalPlayerSync.GetGameManager();
                var playerObject = LocalPlayerSync.GetPlayerObject(gameManager);
                if (playerObject != null)
                {
                    position = playerObject.transform.position;
                    return true;
                }
            }
            else
            {
                var replication = PlayerReplicationManager.Instance;
                if (replication != null &&
                    replication.RemotePlayers.TryGetValue(steamId, out var remote) &&
                    remote != null && remote.gameObject != null)
                {
                    position = remote.transform.position;
                    return true;
                }
            }

            position = Vector3.zero;
            return false;
        }

        private bool IsLocalPlayerDown()
        {
            var spectator = SpectatorManager.Instance;
            return spectator != null && spectator.IsLocalPlayerDead;
        }

        private bool IsHost(CSteamID sender)
        {
            var lobby = LobbyManager.Instance;
            return lobby != null &&
                lobby.HostSteamId != CSteamID.Nil &&
                sender == lobby.HostSteamId;
        }

        private static bool IsConnectedPeer(CSteamID steamId)
        {
            var net = NetworkManager.Instance;
            if (net == null)
                return false;

            foreach (var peer in net.ConnectedPeers)
            {
                if (peer == steamId)
                    return true;
            }

            return false;
        }

        private static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(fullName);
                if (type != null)
                    return type;
            }

            return null;
        }

        private static object GetSingleton(Type type)
        {
            if (type == null)
                return null;

            var instanceProperty = type.GetProperty(
                "Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            object instance = instanceProperty?.GetValue(null);
            if (instance is UnityEngine.Object unityObject && unityObject == null)
                return null;

            return instance;
        }

        private void OnPeerLeft(CSteamID peerId)
        {
            _pendingTargets.Remove(peerId.m_SteamID);
        }

        private void OnDisconnected(string reason)
        {
            _pendingTargets.Clear();
        }
    }
}
