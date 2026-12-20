using System;
using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 33 - Animation events integrated with footsteps, landing and interactions.
    ///
    /// Must be on the SAME GameObject as the Animator (the character model), because Unity
    /// calls animation-event functions on that object. The events are stored in the clips
    /// (Mixamo FBX import settings -> Animation tab -> Events). MixamoImportPostprocessor
    /// adds them automatically on first import:
    ///   - "Footstep" (int 0 = left, 1 = right) on walk / run / strafe / crouch clips
    ///   - "Land" on the landing clip
    ///   - "InteractPoint" on Button Pushing, at the moment the hand touches the button
    ///
    /// What they do:
    ///   Footstep      -> plays a footstep sound (random clip + pitch), raises FootstepPlayed event
    ///                    (the audio teammate can plug spatial sound / surface detection here)
    ///   Land          -> landing sound + event
    ///   InteractPoint -> tells PlayerInteractor to apply the interaction NOW (gameplay timed
    ///                    with the animation instead of instantly on key press)
    ///
    /// Blend trees play several clips at once, so every clip fires its events.
    /// We ignore events from clips with a small blend weight and from the same foot fired twice
    /// in a short time, otherwise you would hear double footsteps.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class PlayerAnimationEvents : MonoBehaviour
    {
        [SerializeField] private PlayerInteractor interactor;
        [SerializeField] private PlayerController controller;

        [Header("Audio (optional - the audio teammate can replace this)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip[] footstepClips;
        [SerializeField] private AudioClip landClip;
        [Range(0f, 1f)] [SerializeField] private float footstepVolume = 0.5f;

        [Header("Filtering")]
        [Tooltip("Events from clips whose blend weight is lower are ignored.")]
        [SerializeField] private float minClipWeight = 0.35f;
        [SerializeField] private float minTimeBetweenSameFoot = 0.18f;

        /// <summary>Raised on each footstep: foot index (0 left / 1 right) and world position.</summary>
        public event Action<int, Vector3> FootstepPlayed;
        public event Action Landed;

        private readonly float[] lastStepTime = { -1f, -1f };

        private void Awake()
        {
            if (interactor == null) interactor = GetComponentInParent<PlayerInteractor>();
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
        }

        // ------------------------------------------------------------------
        // Functions called by the animation clips (names must match the events)
        // ------------------------------------------------------------------

        public void Footstep(AnimationEvent evt)
        {
            if (evt.animatorClipInfo.weight < minClipWeight) return;
            if (controller != null && !controller.IsGrounded) return;
            if (controller != null && controller.HorizontalVelocity.sqrMagnitude < 0.05f) return; // idle blend

            int foot = Mathf.Clamp(evt.intParameter, 0, 1);
            if (Time.time - lastStepTime[foot] < minTimeBetweenSameFoot) return;
            lastStepTime[foot] = Time.time;

            FootstepPlayed?.Invoke(foot, transform.position);

            if (audioSource != null && footstepClips != null && footstepClips.Length > 0)
            {
                audioSource.pitch = UnityEngine.Random.Range(0.9f, 1.1f);
                AudioClip clip = footstepClips[UnityEngine.Random.Range(0, footstepClips.Length)];
                audioSource.PlayOneShot(clip, footstepVolume);
            }
        }

        public void Land()
        {
            Landed?.Invoke();
            if (audioSource != null && landClip != null) audioSource.PlayOneShot(landClip);
        }

        public void InteractPoint()
        {
            if (interactor != null) interactor.OnInteractAnimationPoint();
        }
    }
}
