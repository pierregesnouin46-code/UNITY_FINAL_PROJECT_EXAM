using UnityEngine;
using UnityEngine.UI;

namespace FinalProject.Combat
{
    public sealed class EnemyHealthBar : MonoBehaviour
    {
        private static Sprite white;
        private EnemyOrcWarrior orcWarrior;
        private EnemyCatfish catfish;
        private EnemyWildBoar boar;
        private EnemyLizard lizard;
        private EnemyWolfBoss wolf;
        private Canvas canvas;
        private Image fill;
        private Text label;

        private void Start()
        {
            orcWarrior = GetComponent<EnemyOrcWarrior>();
            catfish = GetComponent<EnemyCatfish>();
            boar = GetComponent<EnemyWildBoar>();
            lizard = GetComponent<EnemyLizard>();
            wolf = GetComponent<EnemyWolfBoss>();
            if (white == null)
                white = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));

            var root = new GameObject("EnemyHealthBar", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            CharacterController body = GetComponent<CharacterController>();
            root.transform.localPosition = Vector3.up * (body != null ? body.center.y + body.height * 0.5f + 0.2f : 2.2f);
            root.transform.localScale = Vector3.one * 0.01f;
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(160f, 26f);
            canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            RectTransform background = MakeRect("Background", rootRect);
            Image backgroundImage = background.gameObject.AddComponent<Image>();
            backgroundImage.sprite = white;
            backgroundImage.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);

            RectTransform fillRect = MakeRect("Fill", background);
            fillRect.offsetMin = new Vector2(3f, 3f);
            fillRect.offsetMax = new Vector2(-3f, -3f);
            fill = fillRect.gameObject.AddComponent<Image>();
            fill.sprite = white;
            fill.color = new Color(0.85f, 0.2f, 0.16f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;

            RectTransform labelRect = MakeRect("Value", background);
            label = labelRect.gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 15;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
        }

        private void Update()
        {
            if (canvas == null) return;
            float health = orcWarrior != null ? orcWarrior.Health : catfish != null ? catfish.Health : boar != null ? boar.Health : lizard != null ? lizard.Health : wolf != null ? wolf.Health : 0f;
            float maxHealth = orcWarrior != null ? orcWarrior.MaxHealth : catfish != null ? catfish.MaxHealth : boar != null ? boar.MaxHealth : lizard != null ? lizard.MaxHealth : wolf != null ? wolf.MaxHealth : 1f;
            canvas.enabled = health > 0f;
            fill.fillAmount = health / maxHealth;
            label.text = $"{Mathf.CeilToInt(health)} / {Mathf.CeilToInt(maxHealth)}";
        }

        private void LateUpdate()
        {
            if (canvas != null && Camera.main != null)
                canvas.transform.rotation = Camera.main.transform.rotation;
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }
    }
}
