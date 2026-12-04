using System;
using System.Reflection;
using PerfectRandom.Sulfur.Core.Units;
using PerfectRandom.Sulfur.Core.World;
using UnityEngine;

namespace SulfurMP.Players
{
    public class ReviveInteractable : Interactable
    {
        private static readonly FieldInfo ShowGenericInteractIconField =
            typeof(Interactable).GetField("showGenericInteractIcon",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo ShowCustomTextField =
            typeof(Interactable).GetField("showCustomText",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CustomTextField =
            typeof(Interactable).GetField("customText",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        private RemotePlayer _remotePlayer;
        private static bool _configurationErrorLogged;

        private void Awake()
        {
            _remotePlayer = GetComponent<RemotePlayer>();
            if (_remotePlayer == null)
            {
                Plugin.Log.LogError("ReviveInteractable: RemotePlayer component is missing");
                return;
            }

            if (ShowGenericInteractIconField == null ||
                ShowCustomTextField == null ||
                CustomTextField == null)
            {
                if (!_configurationErrorLogged)
                {
                    Plugin.Log.LogError("ReviveInteractable: Could not configure the game's interaction prompt");
                    _configurationErrorLogged = true;
                }
                return;
            }

            ShowGenericInteractIconField.SetValue(this, true);
            ShowCustomTextField.SetValue(this, true);
            CustomTextField.SetValue(this, $"Revive {_remotePlayer.PlayerName}");
        }

        public override bool CanInteract()
        {
            return _remotePlayer != null &&
                ReviveManager.Instance != null &&
                ReviveManager.Instance.CanRevive(_remotePlayer.SteamId) &&
                base.CanInteract();
        }

        public override bool OnInteract(Player player)
        {
            if (_remotePlayer != null && ReviveManager.Instance != null)
                ReviveManager.Instance.RequestRevive(_remotePlayer.SteamId);

            return true;
        }

        public void EnsureRegistered()
        {
            Type interactionManagerType =
                typeof(Interactable).Assembly.GetType("PerfectRandom.Sulfur.Core.InteractionManager");
            if (interactionManagerType == null)
            {
                Plugin.Log.LogError("ReviveInteractable: InteractionManager type is unavailable");
                return;
            }

            var instanceProperty = interactionManagerType.GetProperty(
                "Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            var interactionManager = instanceProperty?.GetValue(null);
            if (interactionManager == null ||
                interactionManager is UnityEngine.Object unityObject && unityObject == null)
            {
                Plugin.Log.LogError("ReviveInteractable: InteractionManager instance is unavailable");
                return;
            }

            var removeInteractable = interactionManagerType.GetMethod(
                "RemoveInteractable", BindingFlags.Public | BindingFlags.Instance,
                null, new[] { typeof(Interactable) }, null);
            var addInteractable = interactionManagerType.GetMethod(
                "AddInteractable", BindingFlags.Public | BindingFlags.Instance,
                null, new[] { typeof(Interactable) }, null);
            if (removeInteractable == null || addInteractable == null)
            {
                Plugin.Log.LogError("ReviveInteractable: InteractionManager registration APIs are unavailable");
                return;
            }

            try
            {
                removeInteractable.Invoke(interactionManager, new object[] { this });
                addInteractable.Invoke(interactionManager, new object[] { this });
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"ReviveInteractable: Could not register revive interaction: {ex}");
            }
        }
    }
}
