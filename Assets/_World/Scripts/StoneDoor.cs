using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 5 - Interactive environment: a heavy stone door / gate.
    /// Open() slides (and optionally rotates) the door to its open pose with an AnimationCurve,
    /// plays a dust particle effect and shakes the camera. Used by the Lever (ruins)
    /// and by CrystalObjective (sanctuary gate).
    /// </summary>
    public class StoneDoor : MonoBehaviour
    {
        [SerializeField] private Transform door;
        [Tooltip("Local offset when open (e.g. (0,-4,0) sinks the door into the ground).")]
        [SerializeField] private Vector3 openOffset = new(0f, -4f, 0f);
        [SerializeField] private Vector3 openRotation = Vector3.zero;
        [SerializeField] private float duration = 2.5f;
        [SerializeField] private AnimationCurve curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private ParticleSystem dust;
        [SerializeField] private bool startOpen;

        public bool IsOpen { get; private set; }

        private Vector3 closedPos;
        private Quaternion closedRot;
        private Coroutine routine;

        private void Awake()
        {
            if (door == null) door = transform;
            closedPos = door.localPosition;
            closedRot = door.localRotation;
            if (startOpen) SetPose(1f);
            IsOpen = startOpen;
        }

        public void Open() => MoveTo(true);
        public void Close() => MoveTo(false);
        public void Toggle() => MoveTo(!IsOpen);

        private void MoveTo(bool open)
        {
            if (open == IsOpen) return;
            IsOpen = open;
            AudioManager.Joue(Sfx.StoneDoor);
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(Animate(open));
        }

        private IEnumerator Animate(bool open)
        {
            if (dust != null) dust.Play();
            CameraEffects.Shake(0.25f);

            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / duration;
                float k = curve.Evaluate(Mathf.Clamp01(t));
                SetPose(open ? k : 1f - k);
                yield return null;
            }
        }

        private void SetPose(float openAmount)
        {
            door.localPosition = closedPos + openOffset * openAmount;
            door.localRotation = closedRot * Quaternion.Euler(openRotation * openAmount);
        }
    }
}
