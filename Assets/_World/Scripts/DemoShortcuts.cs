using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.World
{
    /// <summary>
    /// Demo / testing shortcuts for the oral exam (can be removed for the final build):
    ///   F5..F9  teleport the golem to each zone (start, river, ruins, forest, sanctuary)
    ///   F10     switch between noon and night (to show the day/night cycle and fireflies)
    ///   F11     forest: awaken every crystal (sanctuary gate + portal) / sky level: build the rune bridges
    /// Hold T to fast-forward time (DayNightCycle).
    /// </summary>
    public class DemoShortcuts : MonoBehaviour
    {
        [SerializeField] private PlayerController player;
        [SerializeField] private Vector3[] points;
        [SerializeField] private float[] yaws;

        private static readonly Key[] TeleportKeys = { Key.F5, Key.F6, Key.F7, Key.F8, Key.F9 };

        private void Awake()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || player == null) return;

            for (int i = 0; i < TeleportKeys.Length && i < points.Length; i++)
            {
                if (!kb[TeleportKeys[i]].wasPressedThisFrame) continue;
                float yaw = yaws != null && i < yaws.Length ? yaws[i] : 0f;
                player.Teleport(points[i], Quaternion.Euler(0f, yaw, 0f));
                ThirdPersonCameraRig rig = FindAnyObjectByType<ThirdPersonCameraRig>();
                if (rig != null) rig.SetYaw(yaw);
            }

            if (kb.f10Key.wasPressedThisFrame && DayNightCycle.Instance != null)
                DayNightCycle.Instance.SetTime(DayNightCycle.Instance.IsNight ? 0.45f : 0.92f);

            if (kb.f11Key.wasPressedThisFrame)
            {
                RuneBridge[] bridges = FindObjectsByType<RuneBridge>(FindObjectsInactive.Exclude);
                if (bridges.Length > 0)
                {
                    // Sky level: build every rune bridge (the Heart is left for the player)
                    foreach (RuneBridge bridge in bridges) bridge.Build();
                }
                else
                {
                    foreach (AwakenCrystal crystal in FindObjectsByType<AwakenCrystal>(FindObjectsInactive.Exclude))
                        if (!crystal.IsAwake) crystal.Interact(null);
                }
            }
        }
    }
}
