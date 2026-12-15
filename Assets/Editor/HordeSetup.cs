using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Horde.EditorTools
{
    // One-time project setup (base materials, post-processing profile, the single scene) and the
    // Web build. Both are menu items and can be run headless with -executeMethod.
    public static class HordeSetup
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string ProfilePath = "Assets/Settings/HordeVolume.asset";
        const string MatDir = "Assets/Resources/Mat";

        [MenuItem("Horde/Setup Project")]
        public static void Setup()
        {
            Directory.CreateDirectory(MatDir);
            AssetDatabase.Refresh();

            var lit = Mat("Lit", "Universal Render Pipeline/Lit");
            lit.SetFloat("_Smoothness", 0.1f);
            lit.enableInstancing = true;
            var em = Mat("LitEmissive", "Universal Render Pipeline/Lit");
            em.SetFloat("_Smoothness", 0.1f);
            em.EnableKeyword("_EMISSION");
            em.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            em.SetColor("_EmissionColor", Color.white);
            em.enableInstancing = true;
            var unlit = Mat("Unlit", "Universal Render Pipeline/Unlit");
            unlit.enableInstancing = true;
            Mat("PartAdd", "Legacy Shaders/Particles/Additive");
            Mat("PartAlpha", "Legacy Shaders/Particles/Alpha Blended");
            EditorUtility.SetDirty(lit);
            EditorUtility.SetDirty(em);
            EditorUtility.SetDirty(unlit);

            var profile = BuildProfile();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Haze;
            cam.fieldOfView = 30;
            cam.allowHDR = true;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(-60, 60, -140);
            camGo.transform.rotation = Quaternion.Euler(50, 35, 0);
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;

            var moon = new GameObject("Sun").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = Palette.Sun;
            moon.intensity = 1.55f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(47f, -58f, 0);

            var vol = new GameObject("Global Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;

            new GameObject("Game").AddComponent<Game>();

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = cam.backgroundColor;
            RenderSettings.fogDensity = 0.0019f;
            RenderSettings.skybox = null;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // Kept from before the game was SWARMED: the product name places the saves of the Windows build and
            // the Editor (PlayerPrefs under Horde\HORDE.EXE) and is never shown on the web, where the page names it.
            PlayerSettings.productName = "HORDE.EXE";
            PlayerSettings.companyName = "Horde";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            AssetDatabase.SaveAssets();
            Debug.Log("[Horde] Setup complete.");
        }

        static Material Mat(string name, string shader)
        {
            string path = MatDir + "/" + name + ".mat";
            var sh = Shader.Find(shader);
            if (sh == null)
            {
                Debug.LogError("[Horde] Shader not found: " + shader);
                sh = Shader.Find("Sprites/Default");
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = sh;
            return m;
        }

        static T Override<T>(VolumeProfile p) where T : VolumeComponent
        {
            var c = p.Add<T>(true);
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }

        // Muted overcast daylight with a light touch of grain.
        static VolumeProfile BuildProfile()
        {
            AssetDatabase.DeleteAsset(ProfilePath);
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, ProfilePath);
            Override<Tonemapping>(p).mode.value = TonemappingMode.ACES;
            var bloom = Override<Bloom>(p);
            bloom.intensity.value = 0.3f;
            bloom.threshold.value = 1.1f;
            bloom.scatter.value = 0.72f;
            var vig = Override<Vignette>(p);
            vig.intensity.value = 0.24f;
            vig.smoothness.value = 0.45f;
            var ca = Override<ColorAdjustments>(p);
            ca.saturation.value = -12f;
            ca.contrast.value = 12f;
            ca.postExposure.value = 0.1f;
            Override<WhiteBalance>(p).temperature.value = -4f;
            var grain = Override<FilmGrain>(p);
            grain.type.value = FilmGrainLookup.Thin1;
            grain.intensity.value = 0.16f;
            grain.response.value = 0.8f;
            Override<ChromaticAberration>(p).intensity.value = 0.04f;
            EditorUtility.SetDirty(p);
            AssetDatabase.SaveAssets();
            return p;
        }

        public static bool devBuild;

        [MenuItem("Horde/Build Web")]
        public static void BuildWeb()
        {
            const string outDir = "Builds/Web";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = System.Environment.GetEnvironmentVariable("HORDE_DEV") == "1" || devBuild ? BuildOptions.Development : BuildOptions.None
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.LogError("[Horde] Web build failed: " + report.summary.result);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            File.WriteAllText(Path.Combine(outDir, "index.html"), IndexHtml);
            Debug.Log("[Horde] Web build written to " + Path.GetFullPath(outDir));
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        // Full-window page instead of Unity's fixed-size default template.
        const string IndexHtml = @"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0, user-scalable=no"">
<title>INVASION</title>
<style>
html,body{margin:0;height:100%;background:#0B0F15;overflow:hidden;font-family:Arial,Helvetica,sans-serif}
#unity-canvas{width:100vw;height:100vh;display:block;background:#0B0F15;outline:none}
#load{position:fixed;inset:0;display:flex;flex-direction:column;align-items:center;justify-content:center;color:#E8B84A;letter-spacing:.5em;font-weight:bold}
#bar{width:280px;height:4px;background:#1C2126;margin-top:22px}
#fill{height:100%;width:0;background:#E8B84A}
</style>
</head>
<body>
<canvas id=""unity-canvas"" tabindex=""-1""></canvas>
<div id=""load""><div>INVASION</div><div id=""bar""><div id=""fill""></div></div></div>
<script src=""Build/Web.loader.js""></script>
<script>
createUnityInstance(document.querySelector('#unity-canvas'), {
  dataUrl: 'Build/Web.data',
  frameworkUrl: 'Build/Web.framework.js',
  codeUrl: 'Build/Web.wasm',
  streamingAssetsUrl: 'StreamingAssets',
  companyName: 'Horde',
  productName: 'HORDE.EXE', // the loader's cache name, not shown: kept from before the game was SWARMED
  productVersion: '0.1.0',
  devicePixelRatio: Math.min(window.devicePixelRatio || 1, 1.25)
}, function (p) { document.querySelector('#fill').style.width = (p * 100) + '%'; })
.then(function () { document.querySelector('#load').style.display = 'none'; document.querySelector('#unity-canvas').focus(); })
.catch(function (e) { document.querySelector('#load').firstChild.textContent = 'FAILED TO LOAD'; console.error(e); });
</script>
</body>
</html>
";
    }
}
