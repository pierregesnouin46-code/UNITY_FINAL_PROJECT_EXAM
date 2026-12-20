using UnityEditor;
using UnityEditor.SceneManagement;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// The Play button always starts the game at level 1 (ForestLevel), whatever scene is open in the editor
    /// (by default Unity plays the open scene: after building level 2, Play started in level 2).
    /// Menu "Tools/Forest Level/Always Play From Level 1" switches this on/off (on by default),
    /// e.g. to test SkyLevel directly.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromLevel1
    {
        private const string Level1 = "Assets/_World/Scenes/ForestLevel.unity";
        private const string MenuPath = "Tools/Forest Level/Always Play From Level 1";
        private const string PrefKey = "FinalProject.PlayFromLevel1";

        static PlayFromLevel1()
        {
            EditorApplication.delayCall += Apply;
        }

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        private static void Apply()
        {
            EditorSceneManager.playModeStartScene = Enabled ? AssetDatabase.LoadAssetAtPath<SceneAsset>(Level1) : null;
        }

        [MenuItem(MenuPath, priority = 100)]
        private static void Toggle()
        {
            Enabled = !Enabled;
            Apply();
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }
    }
}
