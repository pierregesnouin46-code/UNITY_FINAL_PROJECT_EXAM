using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 14 - Interactive object handling using raycasts and proximity.
    ///
    /// Every frame the player looks for an IInteractable:
    ///  1. RAYCAST: a thin sphere-cast from the centre of the camera (what the player is aiming at).
    ///     The hit must be within "interactRange" of the player, and walls block the ray.
    ///  2. PROXIMITY fallback: if nothing is aimed at, the closest interactable in front of the
    ///     player inside a small sphere (OverlapSphere) is chosen.
    /// The focused object is highlighted and a prompt "[E] Open door" is shown.
    ///
    /// Pressing Interact plays the "Interact" animation (upper-body layer). The real effect happens
    /// when the hand touches the object: the animation event "InteractPoint" calls
    /// OnInteractAnimationPoint(). If no animation event arrives (no animation), a timeout runs it anyway.
    /// </summary>
    public class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Transform cameraTransform;

        [Header("Detection")]
        [SerializeField] private float interactRange = 2.5f;
        [SerializeField] private float rayRadius = 0.15f;
        [SerializeField] private float proximityRadius = 1.3f;
        [Tooltip("Minimum dot product between player forward and the object (0.3 ≈ 70° cone).")]
        [SerializeField] private float proximityMinDot = 0.3f;
        [SerializeField] private LayerMask detectionMask = ~0;

        [Header("Timing")]
        [Tooltip("If the animation event never comes, the interaction still happens after this delay.")]
        [SerializeField] private float animationEventTimeout = 0.8f;

        [Header("Debug prompt (replace with the team HUD)")]
        [SerializeField] private bool showPrompt = true;

        public IInteractable Current { get; private set; }
        public bool IsInteracting => pending != null;

        /// <summary>Focus changed (null = nothing). The HUD can listen to show/hide its prompt.</summary>
        public event Action<IInteractable> FocusChanged;
        /// <summary>Interaction started: the animator plays the interact animation.</summary>
        public event Action InteractionStarted;
        public event Action<IInteractable> InteractionPerformed;

        private readonly RaycastHit[] rayHits = new RaycastHit[16];
        private readonly Collider[] overlapHits = new Collider[16];
        private IInteractable pending;
        private Coroutine timeoutRoutine;
        private GUIStyle promptStyle;

        private Vector3 Chest => transform.position + Vector3.up * 1.2f;

        private void Awake()
        {
            if (input == null) input = GetComponent<PlayerInputReader>();
        }

        private void Start()
        {
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        }

        private void Update()
        {
            IInteractable found = FindByRaycast() ?? FindByProximity();
            SetFocus(found);

            if (input.InteractPressed && Current != null && pending == null && Current.CanInteract(this))
                BeginInteraction(Current);
        }

        // ------------------------------------------------------------------
        // Detection
        // ------------------------------------------------------------------
        private IInteractable FindByRaycast()
        {
            if (cameraTransform == null) return null;

            // The camera is behind the player, so the ray must be longer than the range.
            float cameraToPlayer = Vector3.Distance(cameraTransform.position, Chest);
            Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
            int count = Physics.SphereCastNonAlloc(ray, rayRadius, rayHits, cameraToPlayer + interactRange,
                                                   detectionMask, QueryTriggerInteraction.Collide);

            // Sort hits by distance (NonAlloc results are not sorted).
            Array.Sort(rayHits, 0, count, RaycastHitDistanceComparer.Instance);

            for (int i = 0; i < count; i++)
            {
                Collider col = rayHits[i].collider;
                if (col.transform.IsChildOf(transform)) continue; // ignore the player itself

                IInteractable interactable = col.GetComponentInParent<IInteractable>();
                if (interactable == null)
                {
                    if (col.isTrigger) continue; // invisible zones do not block the view
                    return null;                 // a wall blocks the ray
                }

                Vector3 point = rayHits[i].point == Vector3.zero ? col.bounds.center : rayHits[i].point;
                return Vector3.Distance(Chest, point) <= interactRange ? interactable : null;
            }
            return null;
        }

        private IInteractable FindByProximity()
        {
            int count = Physics.OverlapSphereNonAlloc(Chest, proximityRadius, overlapHits,
                                                      detectionMask, QueryTriggerInteraction.Collide);
            IInteractable best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider col = overlapHits[i];
                if (col.transform.IsChildOf(transform)) continue;
                IInteractable interactable = col.GetComponentInParent<IInteractable>();
                if (interactable == null) continue;

                Vector3 toObject = col.bounds.center - Chest;
                toObject.y = 0f;
                if (Vector3.Dot(transform.forward, toObject.normalized) < proximityMinDot) continue;

                float score = toObject.sqrMagnitude;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = interactable;
                }
            }
            return best;
        }

        private void SetFocus(IInteractable target)
        {
            if (ReferenceEquals(target, Current)) return;

            if (Current is IInteractableHighlight oldHighlight && (Current as UnityEngine.Object) != null)
                oldHighlight.SetHighlighted(false);

            Current = target;

            if (Current is IInteractableHighlight newHighlight)
                newHighlight.SetHighlighted(true);

            FocusChanged?.Invoke(Current);
        }

        // ------------------------------------------------------------------
        // Interaction flow (synchronised with the animation)
        // ------------------------------------------------------------------
        private void BeginInteraction(IInteractable target)
        {
            pending = target;
            InteractionStarted?.Invoke();
            timeoutRoutine = StartCoroutine(TimeoutRoutine());
        }

        /// <summary>Called by PlayerAnimationEvents when the "InteractPoint" animation event fires.</summary>
        public void OnInteractAnimationPoint()
        {
            ExecutePending();
        }

        private IEnumerator TimeoutRoutine()
        {
            yield return new WaitForSeconds(animationEventTimeout);
            ExecutePending();
        }

        private void ExecutePending()
        {
            if (pending == null) return;
            if (timeoutRoutine != null) StopCoroutine(timeoutRoutine);

            IInteractable target = pending;
            pending = null;
            if ((target as UnityEngine.Object) == null) return; // destroyed meanwhile

            target.Interact(this);
            InteractionPerformed?.Invoke(target);
        }

        // ------------------------------------------------------------------
        private void OnGUI()
        {
            if (!showPrompt || Current == null || input == null || !input.GameplayEnabled) return;

            promptStyle ??= new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            string key = input.Actions.FindAction("Interact").GetBindingDisplayString();
            string text = Current.CanInteract(this) ? $"[{key}]  {Current.InteractionPrompt}" : Current.InteractionPrompt;
            float width = Mathf.Max(320f, promptStyle.CalcSize(new GUIContent(text)).x + 40f);
            GUI.Box(new Rect(Screen.width / 2f - width / 2f, Screen.height * 0.72f, width, 44), text, promptStyle);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(Chest, proximityRadius);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(Chest, interactRange);
        }

        private class RaycastHitDistanceComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly RaycastHitDistanceComparer Instance = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
