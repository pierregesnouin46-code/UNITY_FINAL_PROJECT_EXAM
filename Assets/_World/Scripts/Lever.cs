using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.Events;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 5 - Interactive environment: a lever (switch).
    /// Implements IInteractable, so the golem pulls it with E (and the arm animation plays).
    /// The handle rotates, then onPulled is invoked (wired to StoneDoor.Open in the ruins).
    /// </summary>
    public class Lever : MonoBehaviour, IInteractable
    {
        [SerializeField] private Transform handle;
        [SerializeField] private Vector3 offRotation = new(-40f, 0f, 0f);
        [SerializeField] private Vector3 onRotation = new(40f, 0f, 0f);
        [SerializeField] private float pullDuration = 0.4f;
        [SerializeField] private bool singleUse = true;
        [SerializeField] private string prompt = "Pull the lever";
        public UnityEvent onPulled;

        public bool IsOn { get; private set; }
        public string InteractionPrompt => singleUse && IsOn ? "Lever (used)" : prompt;

        private bool busy;

        private void Awake()
        {
            if (handle != null) handle.localRotation = Quaternion.Euler(offRotation);
        }

        public bool CanInteract(PlayerInteractor interactor) => !busy && !(singleUse && IsOn);

        public void Interact(PlayerInteractor interactor) => StartCoroutine(Pull());

        private IEnumerator Pull()
        {
            busy = true;
            IsOn = !IsOn;
            AudioManager.Joue(Sfx.Levier);
            Quaternion from = Quaternion.Euler(IsOn ? offRotation : onRotation);
            Quaternion to = Quaternion.Euler(IsOn ? onRotation : offRotation);

            for (float t = 0f; t < 1f; t += Time.deltaTime / pullDuration)
            {
                if (handle != null) handle.localRotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            if (handle != null) handle.localRotation = to;

            onPulled?.Invoke();
            busy = false;
        }
    }
}
