using UnityEngine;
using UnityEngine.UI;

namespace FinalProject.Combat
{
    /// <summary>
    /// Technique bar at the bottom of the screen (built in code with uGUI):
    /// one slot per technique with its key, its name, a radial cooldown overlay and the seconds left.
    /// The ultimate slot is bigger and pulses green when it is ready.
    /// </summary>
    public class AbilityHUD : MonoBehaviour
    {
        [SerializeField] private GolemAbilities abilities;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PlayerGun gun;

        private class Slot
        {
            public GolemAbilities.Technique Technique;
            public RectTransform Root;
            public Image Frame, Overlay;
            public Text Seconds, Icon;
            public float Flash;
        }

        private Slot[] slots;
        private Slot gunSlot;
        private Sprite white;
        private Font font;
        private Image healthFill;
        private Text healthText;
        private RawImage damageVignette;
        private Texture2D vignetteTexture;

        private void Start()
        {
            if (abilities == null) abilities = FindAnyObjectByType<GolemAbilities>();
            if (abilities == null) { enabled = false; return; }
            if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (gun == null) gun = FindAnyObjectByType<PlayerGun>();

            white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject("AbilityHUDCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            slots = new[]
            {
                MakeSlot(canvasGo.transform, abilities.fracture, new Vector2(-168f, 115f), 96f, "I"),
                MakeSlot(canvasGo.transform, abilities.whirlwind, new Vector2(-18f, 115f), 96f, "II"),
                MakeSlot(canvasGo.transform, abilities.ultimate, new Vector2(152f, 125f), 128f, "ULT")
            };
            gunSlot = MakeSlot(canvasGo.transform,
                new GolemAbilities.Technique { displayName = "M1911 Handgun", key = "LMB" },
                new Vector2(0f, 120f), 128f, "GUN");
            gunSlot.Root.gameObject.SetActive(false);
            MakeHealthBar(canvasGo.transform);
            MakeDamageVignette(canvasGo.transform);
            abilities.TechniqueUsed += t => { foreach (Slot s in slots) if (s.Technique == t) s.Flash = 1f; };
        }

        private void MakeDamageVignette(Transform parent)
        {
            const int size = 64;
            vignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            vignetteTexture.wrapMode = TextureWrapMode.Clamp;
            vignetteTexture.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float horizontal = Mathf.Abs((x + 0.5f) / size - 0.5f) * 2f;
                    float vertical = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                    float distance = Mathf.Sqrt(horizontal * horizontal + vertical * vertical) / 1.414f;
                    float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((distance - 0.25f) / 0.75f));
                    vignetteTexture.SetPixel(x, y, new Color(0.9f, 0.03f, 0.03f, fade * 0.8f));
                }
            }
            vignetteTexture.Apply();

            RectTransform rect = Rect("DamageVignette", parent, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            damageVignette = rect.gameObject.AddComponent<RawImage>();
            damageVignette.texture = vignetteTexture;
            damageVignette.color = new Color(1f, 1f, 1f, 0f);
            damageVignette.raycastTarget = false;
        }

        private void MakeHealthBar(Transform parent)
        {
            RectTransform root = Rect("PlayerHealth", parent, new Vector2(0f, 24f), new Vector2(430f, 30f));
            Image background = root.gameObject.AddComponent<Image>();
            background.color = new Color(0.07f, 0.12f, 0.09f, 0.95f);

            healthFill = Rect("Fill", root, Vector2.zero, new Vector2(422f, 22f), true).gameObject.AddComponent<Image>();
            healthFill.sprite = white;
            healthFill.color = new Color(0.25f, 0.85f, 0.4f);
            healthFill.type = Image.Type.Filled;
            healthFill.fillMethod = Image.FillMethod.Horizontal;

            healthText = Label(root, "HEALTH", 17, Vector2.zero, Color.white);
            healthText.rectTransform.sizeDelta = new Vector2(420f, 28f);
            healthText.fontStyle = FontStyle.Bold;
        }

        private Slot MakeSlot(Transform parent, GolemAbilities.Technique technique, Vector2 pos, float size, string glyph)
        {
            bool isUlt = glyph == "ULT";
            var slot = new Slot { Technique = technique };

            RectTransform root = Rect("Slot_" + glyph, parent, pos, new Vector2(size, size));
            slot.Root = root;
            slot.Frame = root.gameObject.AddComponent<Image>();
            slot.Frame.sprite = white;
            slot.Frame.color = isUlt ? new Color(0.2f, 0.9f, 0.45f, 0.9f) : new Color(0.55f, 0.6f, 0.55f, 0.85f);

            Image inner = Rect("Inner", root, Vector2.zero, new Vector2(size - 8f, size - 8f), true).gameObject.AddComponent<Image>();
            inner.sprite = white;
            inner.color = new Color(0.08f, 0.12f, 0.1f, 0.92f);

            Text icon = Label(root, glyph, isUlt ? 40 : 36, new Vector2(0f, 8f), new Color(0.55f, 1f, 0.7f));
            icon.fontStyle = FontStyle.Bold;
            slot.Icon = icon;
            Label(root, technique.key, 18, new Vector2(0f, -size * 0.32f), new Color(1f, 1f, 1f, 0.85f));
            // Name above the slot, wrapped on two lines so neighbouring names never overlap
            Text title = Label(root, technique.displayName, 16, new Vector2(0f, size * 0.5f + 22f), new Color(1f, 1f, 1f, 0.9f));
            title.rectTransform.sizeDelta = new Vector2(Mathf.Max(size + 20f, 124f), 42f);
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.alignment = TextAnchor.LowerCenter;
            title.lineSpacing = 0.9f;

            slot.Overlay = Rect("Cooldown", root, Vector2.zero, new Vector2(size - 8f, size - 8f), true).gameObject.AddComponent<Image>();
            slot.Overlay.sprite = white;
            slot.Overlay.type = Image.Type.Filled;
            slot.Overlay.fillMethod = Image.FillMethod.Radial360;
            slot.Overlay.fillOrigin = (int)Image.Origin360.Top;
            slot.Overlay.fillClockwise = false;
            slot.Overlay.color = new Color(0f, 0f, 0f, 0.7f);

            slot.Seconds = Label(root, "", isUlt ? 34 : 28, new Vector2(0f, 4f), Color.white);
            return slot;
        }

        private void Update()
        {
            if (slots == null) return;
            if (playerHealth != null)
            {
                healthFill.fillAmount = playerHealth.Health / playerHealth.MaxHealth;
                healthText.text = $"HEALTH  {Mathf.CeilToInt(playerHealth.Health)} / {Mathf.CeilToInt(playerHealth.MaxHealth)}";
                float timeSinceHit = Time.time - playerHealth.LastHitTime;
                float vignetteAlpha = Mathf.Clamp01(1f - timeSinceHit / 0.8f);
                damageVignette.color = new Color(1f, 1f, 1f, vignetteAlpha);
            }
            bool gunMode = gun != null && gun.Equipped;
            foreach (Slot s in slots) s.Root.gameObject.SetActive(!gunMode);
            gunSlot.Root.gameObject.SetActive(gunMode);
            if (gunMode)
            {
                float remaining = gun.ReloadRemaining;
                gunSlot.Overlay.fillAmount = remaining / gun.ReloadSeconds;
                gunSlot.Icon.enabled = remaining <= 0f;
                gunSlot.Icon.text = $"{gun.Ammo}/{gun.MagazineSize}";
                gunSlot.Seconds.text = remaining > 0f ? remaining.ToString("0.0") : "";
                gunSlot.Frame.color = remaining > 0f ? new Color(0.45f, 0.45f, 0.45f) : new Color(0.9f, 0.7f, 0.3f);
            }
            foreach (Slot s in slots)
            {
                float remaining = s.Technique.Remaining;
                s.Overlay.fillAmount = s.Technique.cooldown > 0f ? remaining / s.Technique.cooldown : 0f;
                s.Icon.enabled = remaining <= 0.05f; // glyph hidden while the seconds are shown
                s.Seconds.text = remaining > 0.05f ? (remaining >= 10f ? Mathf.CeilToInt(remaining).ToString() : remaining.ToString("0.0")) : "";
                s.Flash = Mathf.MoveTowards(s.Flash, 0f, Time.unscaledDeltaTime * 3f);

                bool isUlt = s.Technique == abilities.ultimate;
                float pulse = isUlt && s.Technique.Ready ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f) : 0f;
                Color baseColor = isUlt ? new Color(0.2f, 0.9f, 0.45f, 0.9f) : new Color(0.55f, 0.6f, 0.55f, 0.85f);
                Color ready = isUlt ? new Color(0.5f, 1f, 0.6f, 1f) : baseColor;
                s.Frame.color = Color.Lerp(Color.Lerp(baseColor, ready, pulse), Color.white, s.Flash);
                s.Frame.rectTransform.localScale = Vector3.one * (1f + 0.08f * s.Flash + 0.03f * pulse);
            }
        }

        private void OnDestroy()
        {
            if (vignetteTexture != null) Destroy(vignetteTexture);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size, bool centred = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, centred ? 0.5f : 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private Text Label(Transform parent, string text, int size, Vector2 pos, Color color)
        {
            RectTransform rt = Rect("Label", parent, pos, new Vector2(260f, size * 1.5f), true);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.text = text;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.raycastTarget = false;
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
            return t;
        }
    }
}
