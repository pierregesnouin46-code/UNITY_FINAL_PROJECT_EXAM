using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 15 - Configurable controls.
    ///
    /// Runtime menu (F1 by default) listing every keyboard/mouse binding of the
    /// PlayerControls asset. Clicking a binding starts an interactive rebind
    /// (InputAction.PerformInteractiveRebinding): the next key/button pressed
    /// becomes the new binding. Bindings already used by another action are refused.
    /// Overrides are saved as JSON in PlayerPrefs by PlayerInputReader.
    ///
    /// The UI is generated from code so the menu always matches the actions in the asset.
    /// Another menu (pause / settings) can open it with Open().
    /// </summary>
    public class RebindMenu : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader input;

        [Tooltip("Actions that are not shown (mouse axes cannot be rebound to a single key).")]
        [SerializeField] private string[] hiddenActions = { "Look", "Zoom" };

        private const string KeyboardMouseGroup = "Keyboard&Mouse";

        private GameObject root;
        private Text statusText;
        private readonly List<(InputAction action, int bindingIndex, Text label)> rows = new();
        private InputActionRebindingExtensions.RebindingOperation currentRebind;

        public bool IsOpen => root != null && root.activeSelf;

        private void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        private void Start()
        {
            BuildUI();
            root.SetActive(false);
        }

        private void Update()
        {
            // F1 read from the action AND directly from the keyboard (safety net: the menu must always open)
            bool keyF1 = Keyboard.current != null && (Keyboard.current.f1Key.wasPressedThisFrame || Keyboard.current.mKey.wasPressedThisFrame); // M = backup key
            if (keyF1 && input != null && !input.OpenControlsPressed)
                Debug.Log($"[RebindMenu] F1 seen on the keyboard but not by the action: {input.DescribeOpenControls()}");
            if (input != null && (input.OpenControlsPressed || keyF1) && currentRebind == null)
            {
                if (IsOpen) Close(); else Open();
            }
        }

        public void Open()
        {
            RefreshAllLabels();
            root.SetActive(true);
            input.SetGameplayEnabled(false);
            SetStatus("Click a binding, then press the new key. Esc cancels.");
        }

        public void Close()
        {
            currentRebind?.Cancel();
            root.SetActive(false);
            input.SetGameplayEnabled(true);
        }

        // ------------------------------------------------------------------
        // Rebinding
        // ------------------------------------------------------------------
        private void StartRebind(InputAction action, int bindingIndex, Text label)
        {
            if (currentRebind != null) return;

            action.Disable(); // an action must be disabled while it is being rebound
            label.text = "...";
            SetStatus($"Press a key for \"{BindingName(action, bindingIndex)}\" (Esc = cancel)");

            currentRebind = action.PerformInteractiveRebinding(bindingIndex)
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(op =>
                {
                    FinishRebind();
                    if (IsDuplicate(action, bindingIndex, out string otherAction))
                    {
                        action.RemoveBindingOverride(bindingIndex); // revert
                        SetStatus($"Already used by \"{otherAction}\". Binding restored.");
                    }
                    else
                    {
                        input.SaveBindingOverrides();
                        SetStatus("Saved.");
                    }
                    RefreshAllLabels();
                })
                .OnCancel(op =>
                {
                    FinishRebind();
                    SetStatus("Cancelled.");
                    RefreshAllLabels();
                });

            currentRebind.Start();
        }

        private void FinishRebind()
        {
            currentRebind?.Dispose();
            currentRebind = null;
        }

        /// <summary>True if another binding of the map already uses the same control path.</summary>
        private bool IsDuplicate(InputAction action, int bindingIndex, out string otherAction)
        {
            string newPath = action.bindings[bindingIndex].effectivePath;
            foreach (InputBinding binding in action.actionMap.bindings)
            {
                if (binding.isComposite) continue;
                if (binding.id == action.bindings[bindingIndex].id) continue;
                if (binding.effectivePath == newPath)
                {
                    otherAction = binding.action;
                    return true;
                }
            }
            otherAction = null;
            return false;
        }

        private void ResetAll()
        {
            input.ResetAllBindings();
            RefreshAllLabels();
            SetStatus("Default controls restored.");
        }

        private void RefreshAllLabels()
        {
            foreach (var row in rows)
                row.label.text = row.action.GetBindingDisplayString(row.bindingIndex);
        }

        private static string BindingName(InputAction action, int index)
        {
            InputBinding b = action.bindings[index];
            return b.isPartOfComposite ? $"{action.name} {b.name}" : action.name;
        }

        private void SetStatus(string msg)
        {
            if (statusText != null) statusText.text = msg;
        }

        // ------------------------------------------------------------------
        // UI generation (uGUI built from code)
        // ------------------------------------------------------------------
        private void BuildUI()
        {
            EnsureEventSystem();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Canvas
            root = new GameObject("RebindMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            // Background panel
            RectTransform panel = CreateRect("Panel", root.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(700, 900);
            panel.gameObject.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 0.95f);
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(30, 30, 25, 25);
            layout.spacing = 6;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;

            CreateText(panel, "CONTROLS", font, 40, TextAnchor.MiddleCenter, 60);

            // One row per keyboard/mouse binding
            InputActionMap map = input.Actions.FindActionMap("Player");
            foreach (InputAction action in map.actions)
            {
                if (System.Array.IndexOf(hiddenActions, action.name) >= 0) continue;
                if (action.name == "OpenControls") continue; // the menu key itself is never rebindable

                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding binding = action.bindings[i];
                    if (binding.isComposite) continue;
                    if (!InputBinding.MaskByGroup(KeyboardMouseGroup).Matches(binding)) continue;
                    // For Move we only expose the first composite (WASD), not the arrow keys.
                    if (binding.isPartOfComposite && !IsFirstComposite(action, i)) continue;

                    CreateRow(panel, font, action, i);
                    if (!binding.isPartOfComposite) break; // one binding per simple action
                }
            }

            statusText = CreateText(panel, "", font, 22, TextAnchor.MiddleCenter, 50);
            statusText.color = new Color(1f, 0.85f, 0.4f);

            RectTransform buttons = CreateRect("Buttons", panel);
            var h = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 20;
            h.childForceExpandWidth = true;
            buttons.gameObject.AddComponent<LayoutElement>().preferredHeight = 55;
            CreateButton(buttons, font, "Reset defaults", ResetAll);
            CreateButton(buttons, font, "Close (F1)", Close);
        }

        private static bool IsFirstComposite(InputAction action, int bindingIndex)
        {
            // Walk back to the composite that owns this part, then check it is the first composite.
            int compositeIndex = bindingIndex;
            while (compositeIndex > 0 && !action.bindings[compositeIndex].isComposite) compositeIndex--;
            for (int i = 0; i < compositeIndex; i++)
                if (action.bindings[i].isComposite) return false;
            return true;
        }

        private void CreateRow(Transform parent, Font font, InputAction action, int bindingIndex)
        {
            RectTransform row = CreateRect(BindingName(action, bindingIndex), parent);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 44;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;

            Text name = CreateText(row, BindingName(action, bindingIndex), font, 24, TextAnchor.MiddleLeft, 44);
            var nameLayout = name.GetComponent<LayoutElement>();
            nameLayout.minWidth = nameLayout.preferredWidth = 280;
            nameLayout.flexibleWidth = 0;

            Text label = null;
            Button button = CreateButton(row, font, "", () => StartRebind(action, bindingIndex, label));
            var buttonLayout = button.gameObject.AddComponent<LayoutElement>();
            buttonLayout.minWidth = buttonLayout.preferredWidth = 300;
            buttonLayout.flexibleWidth = 1;
            label = button.GetComponentInChildren<Text>();
            rows.Add((action, bindingIndex, label));
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static Text CreateText(Transform parent, string content, Font font, int size, TextAnchor anchor, float height)
        {
            RectTransform rt = CreateRect("Text", parent);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.text = content;
            rt.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return text;
        }

        private static Button CreateButton(Transform parent, Font font, string caption, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rt = CreateRect("Button", parent);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = new Color(0.22f, 0.25f, 0.32f);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            Text text = CreateText(rt, caption, font, 22, TextAnchor.MiddleCenter, 0);
            var textRect = (RectTransform)text.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            return button;
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }
}
