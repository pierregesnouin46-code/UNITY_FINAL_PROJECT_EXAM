using UnityEngine;
using UnityEngine.Events;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// Generic interactable used to test skill 14 (and usable by teammates without code):
    /// the UnityEvent "onInteract" can call any public method in the Inspector
    /// (open a door, play a sound, start a dialogue...).
    /// Highlights itself (emission / colour) while the player looks at it.
    /// </summary>
    public class SimpleInteractable : MonoBehaviour, IInteractable, IInteractableHighlight
    {
        [SerializeField] private string prompt = "Press";
        [SerializeField] private bool singleUse;
        [SerializeField] private float cooldown = 0.5f;
        [SerializeField] private Color highlightColor = new(1f, 0.8f, 0.2f);
        [Tooltip("Toggle between two colours on each use (visual test).")]
        [SerializeField] private bool toggleColorOnUse = true;
        [SerializeField] private Color usedColor = new(0.2f, 0.9f, 0.4f);

        public UnityEvent onInteract;

        public string InteractionPrompt => used && singleUse ? "Already used" : prompt;

        private Renderer rend;
        private MaterialPropertyBlock block;
        private Color baseColor;
        private bool used, toggled, highlighted;
        private float nextUseTime;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit
        private static readonly int ColorId = Shader.PropertyToID("_Color");         // Built-in Standard
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            rend = GetComponentInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            if (rend != null)
            {
                Material m = rend.sharedMaterial;
                baseColor = m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId)
                          : m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;
                rend.sharedMaterial.EnableKeyword("_EMISSION");
            }
        }

        public bool CanInteract(PlayerInteractor interactor) => !(singleUse && used) && Time.time >= nextUseTime;

        public void Interact(PlayerInteractor interactor)
        {
            used = true;
            nextUseTime = Time.time + cooldown;
            if (toggleColorOnUse) toggled = !toggled;
            Refresh();
            onInteract?.Invoke();
        }

        public void SetHighlighted(bool value)
        {
            highlighted = value;
            Refresh();
        }

        private void Refresh()
        {
            if (rend == null) return;
            rend.GetPropertyBlock(block);
            Color c = toggled ? usedColor : baseColor;
            block.SetColor(BaseColorId, c);
            block.SetColor(ColorId, c);
            block.SetColor(EmissionId, highlighted ? highlightColor * 0.6f : Color.black);
            rend.SetPropertyBlock(block);
        }
    }
}
