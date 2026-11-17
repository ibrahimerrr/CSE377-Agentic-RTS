#if UNITY_EDITOR
using CSE377.RTS.Combat;
using CSE377.RTS.Core;
using CSE377.RTS.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CSE377.RTS.Editor
{
    public static class RtsSceneBuilder
    {
        [MenuItem("CSE377 RTS/1. Setup M2 Playable RTS Scene")]
        public static void SetupM2Scene()
        {
            RtsGameManager existing = Object.FindFirstObjectByType<RtsGameManager>();
            GameObject root = existing != null ? existing.gameObject : new GameObject("CSE377_RTS_Systems");

            if (root.GetComponent<RtsGameManager>() == null) root.AddComponent<RtsGameManager>();
            if (root.GetComponent<FogOfWarManager>() == null) root.AddComponent<FogOfWarManager>();
            if (root.GetComponent<RtsPlayerController>() == null) root.AddComponent<RtsPlayerController>();
            if (root.GetComponent<RtsHudController>() == null) root.AddComponent<RtsHudController>();

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0f, 24f, -36f);
                cam.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[CSE377 RTS] M2 Playable RTS Scene setup complete and saved! Press Play to test.");
        }

        [MenuItem("CSE377 RTS/2. Configure Windowed Mode for Single-PC 2-Player Demo")]
        public static void ConfigureWindowedSettings()
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[CSE377 RTS] Configured Windowed 1280x720 + RunInBackground=true for Single-PC 2-Player testing.");
        }
    }
}
#endif
