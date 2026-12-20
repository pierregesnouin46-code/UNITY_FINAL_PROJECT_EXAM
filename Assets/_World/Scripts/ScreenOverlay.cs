using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FinalProject.World
{
    /// <summary>
    /// Persistent screen overlay (survives scene loads with DontDestroyOnLoad):
    ///  - fade to black / from black,
    ///  - level title card ("ISLES OF AZUR'THAL"),
    ///  - scene loading behind the black screen (multi-scene flow: forest -> sky level).
    /// Created on demand by code: no prefab needed.
    /// </summary>
    public class ScreenOverlay : MonoBehaviour
    {
        private static ScreenOverlay instance;

        private Image fade, flash;
        private Text title, subtitle, footer;
        private CanvasGroup titleGroup;
        private bool loading;

        public static ScreenOverlay Instance
        {
            get
            {
                if (instance == null) Create();
                return instance;
            }
        }

        public static bool IsLoading => instance != null && instance.loading;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => instance = null;

        private static void Create()
        {
            var go = new GameObject("ScreenOverlay");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ScreenOverlay>();
            instance.Build();
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            fade = NewRect("Fade", transform).gameObject.AddComponent<Image>();
            Stretch(fade.rectTransform);
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.raycastTarget = false;

            flash = NewRect("Flash", transform).gameObject.AddComponent<Image>();
            Stretch(flash.rectTransform);
            flash.color = Color.clear;
            flash.raycastTarget = false;

            RectTransform titleRoot = NewRect("Title", transform);
            Stretch(titleRoot);
            titleGroup = titleRoot.gameObject.AddComponent<CanvasGroup>();
            titleGroup.alpha = 0f;
            title = NewText("Main", titleRoot, font, 84, new Vector2(0f, 60f), new Color(0.85f, 0.8f, 1f));
            subtitle = NewText("Sub", titleRoot, font, 34, new Vector2(0f, -30f), new Color(0.75f, 0.95f, 0.9f));
            footer = NewText("Footer", titleRoot, font, 26, new Vector2(0f, -150f), new Color(1f, 1f, 1f, 0.8f));
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        /// <summary>Fades to black, loads the scene, fades back in and shows its title.</summary>
        public void LoadScene(string sceneName, string titleText = null, string subtitleText = null)
        {
            if (loading) return;
            StartCoroutine(LoadRoutine(sceneName, titleText, subtitleText));
        }

        public void ShowTitle(string main, string sub, float holdSeconds, string footerText = "")
        {
            StopCoroutine(nameof(TitleRoutine));
            StartCoroutine(TitleRoutine(main, sub, footerText, holdSeconds));
        }

        /// <summary>Title that stays on screen (end of the game).</summary>
        public void ShowPersistentTitle(string main, string sub, string footerText, float backgroundAlpha)
        {
            StopAllCoroutines();
            title.text = main;
            subtitle.text = sub;
            footer.text = footerText;
            StartCoroutine(FadeGroup(1f, 1.5f));
            StartCoroutine(FadeTo(backgroundAlpha, 2f));
        }

        /// <summary>Full-screen flash of light that fades out (impact of the golem's ultimate).</summary>
        public void Flash(Color color, float duration) => StartCoroutine(FlashRoutine(color, duration));

        private IEnumerator FlashRoutine(Color c, float duration)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                flash.color = new Color(c.r, c.g, c.b, c.a * (1f - t / duration));
                yield return null;
            }
            flash.color = Color.clear;
        }

        public void HideTitle()
        {
            StartCoroutine(FadeGroup(0f, 0.5f));
            StartCoroutine(FadeTo(0f, 0.5f));
        }

        // ------------------------------------------------------------------
        private IEnumerator LoadRoutine(string sceneName, string titleText, string subtitleText)
        {
            loading = true;
            SetPlayerInput(false);
            titleGroup.alpha = 0f;
            yield return FadeTo(1f, 1.1f);

            // Synchronous load behind the black screen: simpler and more stable in the editor than an
            // async load of a big terrain scene. Free the old scene's memory first.
            yield return null;
            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            yield return null; // the new scene runs Awake/Start
            yield return Resources.UnloadUnusedAssets();
            yield return null;

            SetPlayerInput(true);
            yield return FadeTo(0f, 1.4f);
            loading = false;
            if (!string.IsNullOrEmpty(titleText)) yield return TitleRoutine(titleText, subtitleText, "", 3.5f);
        }

        private IEnumerator TitleRoutine(string main, string sub, string footerText, float hold)
        {
            title.text = main;
            subtitle.text = sub;
            footer.text = footerText;
            yield return FadeGroup(1f, 1.2f);
            yield return new WaitForSeconds(hold);
            yield return FadeGroup(0f, 1.5f);
        }

        private IEnumerator FadeTo(float alpha, float duration)
        {
            float start = fade.color.a;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0f, 0f, 0f, Mathf.Lerp(start, alpha, t / duration));
                yield return null;
            }
            fade.color = new Color(0f, 0f, 0f, alpha);
        }

        private IEnumerator FadeGroup(float alpha, float duration)
        {
            float start = titleGroup.alpha;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                titleGroup.alpha = Mathf.Lerp(start, alpha, t / duration);
                yield return null;
            }
            titleGroup.alpha = alpha;
        }

        private static void SetPlayerInput(bool enabled)
        {
            var reader = FindAnyObjectByType<PlayerInputReader>();
            if (reader != null) reader.SetGameplayEnabled(enabled);
        }

        // ------------------------------------------------------------------
        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Text NewText(string name, Transform parent, Font font, int size, Vector2 pos, Color color)
        {
            RectTransform rt = NewRect(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1800f, size * 1.6f);
            rt.anchoredPosition = pos;
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            var shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(3f, -3f);
            return text;
        }
    }
}
