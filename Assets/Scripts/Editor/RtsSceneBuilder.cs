#if UNITY_EDITOR
using System.Diagnostics;
using System.IO;
using System.Linq;
using CSE377.RTS.AI;
using CSE377.RTS.Combat;
using CSE377.RTS.Core;
using CSE377.RTS.Networking;
using CSE377.RTS.UI;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CSE377.RTS.Editor
{
    public static class RtsSceneBuilder
    {
        private const string BuildExeRelativePath = "Builds/RTS_Player2.exe";
        private const string ResourcesDir = "Assets/Resources";
        private const string BaseMatPath = "Assets/Resources/RTS_URP_BaseMaterial.mat";

        [MenuItem("CSE377 RTS/1. Setup RTS Scene (M2 + M3 + M4/M5 AI)")]
        public static void SetupM2Scene()
        {
            Material baseMat = EnsureBuildSafeUrpMaterial();

            RtsGameManager existing = Object.FindFirstObjectByType<RtsGameManager>();
            GameObject root = existing != null ? existing.gameObject : new GameObject("CSE377_RTS_Systems");

            if (root.GetComponent<RtsGameManager>() == null) root.AddComponent<RtsGameManager>();
            if (root.GetComponent<RtsNetworkManager>() == null) root.AddComponent<RtsNetworkManager>();
            if (root.GetComponent<PhotonFusionBridge>() == null) root.AddComponent<PhotonFusionBridge>();
            if (root.GetComponent<FogOfWarManager>() == null) root.AddComponent<FogOfWarManager>();
            if (root.GetComponent<RtsPlayerController>() == null) root.AddComponent<RtsPlayerController>();
            if (root.GetComponent<RtsHudController>() == null) root.AddComponent<RtsHudController>();
            if (root.GetComponent<AiCommanderPanel>() == null) root.AddComponent<AiCommanderPanel>();

            // Place a tiny static mesh referencing RTS_URP_BaseMaterial in the scene so Unity's URP
            // shader stripping includes the directional light + shadow variants in Standalone .exe builds.
            Transform anchor = root.transform.Find("URP_ShaderVariantAnchor");
            if (anchor == null)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "URP_ShaderVariantAnchor";
                cube.transform.SetParent(root.transform, false);
                cube.transform.position = new Vector3(0f, -10f, 0f);
                cube.transform.localScale = new Vector3(0.05f, 0.05f, 0.05f);
                anchor = cube.transform;
            }
            if (baseMat != null && anchor.TryGetComponent<Renderer>(out Renderer r))
            {
                r.sharedMaterial = baseMat;
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0f, 24f, -36f);
                cam.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[CSE377 RTS] RTS Scene setup complete with URP Build-Safe Material!");
        }

        private static Material EnsureBuildSafeUrpMaterial()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesDir))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(BaseMatPath);
            if (mat == null)
            {
                Material pipelineDefault = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
                    ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultMaterial
                    : null;

                if (pipelineDefault != null)
                {
                    mat = new Material(pipelineDefault)
                    {
                        name = "RTS_URP_BaseMaterial",
                        enableInstancing = true
                    };
                }
                else
                {
                    Shader urpShader = Shader.Find("Universal Render Pipeline/Lit");
                    if (urpShader == null) urpShader = Shader.Find("Universal Render Pipeline/Simple Lit");
                    if (urpShader == null) urpShader = Shader.Find("Standard");

                    mat = new Material(urpShader)
                    {
                        name = "RTS_URP_BaseMaterial",
                        enableInstancing = true
                    };
                }

                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.25f);
                AssetDatabase.CreateAsset(mat, BaseMatPath);
                AssetDatabase.SaveAssets();
            }

            return mat;
        }

        [MenuItem("CSE377 RTS/2. Configure Windowed Mode (1600x900 Resizable)")]
        public static void ConfigureWindowedSettings()
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[CSE377 RTS] Configured Resizable Windowed 1600x900 + RunInBackground=true.");
        }

        [MenuItem("CSE377 RTS/3. Build & Launch Player 2 (.exe) for M3 Multiplayer")]
        public static void BuildAndLaunchPlayer2()
        {
            SetupM2Scene();
            ConfigureWindowedSettings();

            string currentScenePath = EditorSceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(currentScenePath))
            {
                currentScenePath = "Assets/Scenes/SampleScene.unity";
            }

            if (!EditorBuildSettings.scenes.Any(s => s.path == currentScenePath))
            {
                var list = EditorBuildSettings.scenes.ToList();
                list.Insert(0, new EditorBuildSettingsScene(currentScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
            }

            Directory.CreateDirectory("Builds");
            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = new[] { currentScenePath },
                locationPathName = BuildExeRelativePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log("[CSE377 RTS] Building Standalone Player 2 (.exe)...");
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result == BuildResult.Succeeded)
            {
                CopyPhotonLocalConfigToBuilds();
                Debug.Log($"[CSE377 RTS] Build succeeded: {Path.GetFullPath(BuildExeRelativePath)}. Launching Player 2...");
                LaunchExistingPlayer2();
            }
            else
            {
                Debug.LogError($"[CSE377 RTS] Build failed: {report.summary.result}");
            }
        }

        private static void CopyPhotonLocalConfigToBuilds()
        {
            string srcConfig = Path.GetFullPath("PhotonAppSettings.local.json");
            if (File.Exists(srcConfig))
            {
                Directory.CreateDirectory("Builds");
                string dstConfig = Path.GetFullPath(Path.Combine("Builds", "PhotonAppSettings.local.json"));
                File.Copy(srcConfig, dstConfig, overwrite: true);
            }
        }

        [MenuItem("CSE377 RTS/4. Launch Existing Player 2 (.exe)")]
        public static void LaunchExistingPlayer2()
        {
            CopyPhotonLocalConfigToBuilds();
            string fullPath = Path.GetFullPath(BuildExeRelativePath);
            if (!File.Exists(fullPath))
            {
                Debug.LogWarning($"[CSE377 RTS] {fullPath} not found. Please run '3. Build & Launch Player 2 (.exe)' first.");
                return;
            }

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = fullPath,
                Arguments = "--player2 -screen-fullscreen 0 -screen-width 1600 -screen-height 900",
                UseShellExecute = true
            };
            Process.Start(psi);
            Debug.Log("[CSE377 RTS] Launched Player 2 (.exe)! Press Play in Unity Editor to connect as Player 1 (Host).");
        }

        [MenuItem("CSE377 RTS/5. Start Python AI Gateway & MCP Server (M4/M5)")]
        public static void StartPythonAiGatewayFromMenu()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string scriptPath = Path.Combine(projectRoot, "ai", "gateway_server.py");
            if (!File.Exists(scriptPath))
            {
                Debug.LogError($"[CSE377 RTS] Could not find {scriptPath}");
                return;
            }

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"\"{scriptPath}\"",
                WorkingDirectory = projectRoot,
                UseShellExecute = true
            };
            Process.Start(psi);
            Debug.Log("[CSE377 RTS] Started Python AI Gateway & MCP Server on http://127.0.0.1:8765!");
        }
    }
}
#endif
