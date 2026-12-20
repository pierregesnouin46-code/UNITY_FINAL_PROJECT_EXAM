using System;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.Events;

namespace FinalProject.World
{
    /// <summary>
    /// Level goal: awaken every crystal to open the sanctuary.
    ///  - listens to the Awakened event of each AwakenCrystal
    ///  - lights one rune on the sanctuary per awakened crystal (SKILL 37 - runtime emission change)
    ///  - when all are awake, fires onAllAwakened (the sanctuary gate is wired to it)
    /// The HUD (part 4) can read Progress / Total or listen to ProgressChanged.
    /// </summary>
    public class CrystalObjective : MonoBehaviour
    {
        public static CrystalObjective Instance { get; private set; }

        [SerializeField] private AwakenCrystal[] crystals;
        [Tooltip("One renderer per crystal, lit when the matching number of crystals is awake.")]
        [SerializeField] private Renderer[] runes;
        [ColorUsage(true, true)] [SerializeField] private Color runeColor = new(0.3f, 4f, 1.2f);
        public UnityEvent onAllAwakened;

        public int Progress { get; private set; }
        public int Total => crystals != null ? crystals.Length : 0;
        public bool IsComplete => Total > 0 && Progress >= Total;

        /// <summary>(awakened, total)</summary>
        public event Action<int, int> ProgressChanged;
        public event Action Completed;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            RefreshRunes();
        }

        private void OnEnable()
        {
            foreach (AwakenCrystal c in crystals)
                if (c != null) c.Awakened += OnCrystalAwakened;
        }

        private void OnDisable()
        {
            foreach (AwakenCrystal c in crystals)
                if (c != null) c.Awakened -= OnCrystalAwakened;
        }

        private void OnCrystalAwakened(AwakenCrystal crystal)
        {
            Progress = 0;
            foreach (AwakenCrystal c in crystals)
                if (c != null && c.IsAwake) Progress++;

            RefreshRunes();
            ProgressChanged?.Invoke(Progress, Total);
            Debug.Log($"[Objective] {crystal.CrystalName} awakened ({Progress}/{Total})");

            if (IsComplete)
            {
                CameraEffects.Shake(0.6f);
                onAllAwakened?.Invoke();
                Completed?.Invoke();
            }
        }

        private void RefreshRunes()
        {
            if (runes == null) return;
            for (int i = 0; i < runes.Length; i++)
            {
                if (runes[i] == null) continue;
                runes[i].GetPropertyBlock(block);
                block.SetColor(EmissionId, i < Progress ? runeColor : Color.black);
                runes[i].SetPropertyBlock(block);
            }
        }
    }
}
