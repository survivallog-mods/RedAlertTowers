using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace EGAssets
{
    /// <summary>作者生成的核电站 3D 模型（GLB，经 nuclear_glb.py 转成 reactor.mesh + 贴图）打成游戏用 AssetBundle（redalert_nuclear_reactor）。
    /// 材质是专用的 EG/StudioLit：主光烘在材质里、金属面按模型自带的金属度贴图画成深色底 + 高光，不取场景的灯和反射。
    /// 模型已在 nuclear_glb.py 里转好坐标、摆正朝向、缩放到占地 3.0 m、落到地面 y=0。</summary>
    internal static class NuclearReactorGlbBundle
    {
        internal const string BundleName = "redalert_nuclear_reactor";
        private const string Dir = "Assets/NuclearReactorGlb";
        private const string Ext = "Assets/NuclearReactorExternal/glb";
        private const string PrefabName = "NuclearReactorGlb";

        /// <summary>贴图导入参数：文件名 → (是否法线贴图, 是否线性数据, 最大边长)。底色保持原尺寸——缩了会糊。</summary>
        private static readonly Dictionary<string, Tuple<bool, bool, int>> Textures = new Dictionary<string, Tuple<bool, bool, int>>
        {
            { "basecolor.jpg", Tuple.Create(false, false, 4096) },
            { "normal.jpg", Tuple.Create(true, false, 1024) },
            { "mask.jpg", Tuple.Create(false, true, 512) },            // R = 金属度、G = 粗糙度
        };

        internal static Mesh LoadMesh(string path)
        {
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (new string(r.ReadChars(4)) != "NRMX") throw new Exception("不是核电站网格文件: " + path);
                var nv = (int)r.ReadUInt32();
                var ni = (int)r.ReadUInt32();
                var pos = new Vector3[nv];
                var nrm = new Vector3[nv];
                var uv = new Vector2[nv];
                for (var v = 0; v < nv; v++)
                {
                    pos[v] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var nr = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    nrm[v] = nr.sqrMagnitude < 1e-8f ? Vector3.up : nr;
                    uv[v] = new Vector2(r.ReadSingle(), r.ReadSingle());
                }
                var idx = new int[ni];
                for (var i = 0; i < ni; i++) idx[i] = (int)r.ReadUInt32();
                var mesh = new Mesh { name = PrefabName, indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(pos);
                mesh.SetNormals(nrm);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(idx, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        internal static void Build()
        {
            var bin = Path.GetFullPath(Path.Combine(Application.dataPath, "NuclearReactorExternal", "glb", "reactor.mesh"));
            if (!File.Exists(bin)) throw new Exception("网格缺失，先跑 python -I _tools/nuclear_glb.py：" + bin);
            if (!AssetDatabase.IsValidFolder(Dir))
            {
                AssetDatabase.CreateFolder("Assets", "NuclearReactorGlb");
            }
            AssetDatabase.Refresh();
            foreach (var kv in Textures) ConfigureTexture(Ext + "/" + kv.Key, kv.Value.Item1, kv.Value.Item2, kv.Value.Item3);

            var meshPath = Dir + "/" + PrefabName + ".asset";
            AssetDatabase.DeleteAsset(meshPath);
            var builtMesh = LoadMesh(bin);
            AssetDatabase.CreateAsset(builtMesh, meshPath);
            var matPath = Dir + "/NR_Glb.mat";
            AssetDatabase.DeleteAsset(matPath);
            var shader = Shader.Find("EG/StudioLit");
            if (shader == null) throw new Exception("EG/StudioLit shader 缺失");
            var m = new Material(shader) { name = "NR_Glb" };
            m.SetTexture("_MainTex", Tex("basecolor.jpg"));
            m.SetTexture("_BumpMap", Tex("normal.jpg"));
            m.SetTexture("_MaskTex", Tex("mask.jpg"));
            AssetDatabase.CreateAsset(m, matPath);

            var prefabPath = Dir + "/" + PrefabName + ".prefab";
            AssetDatabase.DeleteAsset(prefabPath);
            var root = new GameObject(PrefabName);
            var model = new GameObject("Model");                       // 官方家电、两座塔同形的「根 → Model」
            model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            model.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();

            MarkBundle(meshPath);
            MarkBundle(matPath);
            MarkBundle(prefabPath);
            foreach (var t in Textures.Keys) MarkBundle(Ext + "/" + t);

            var outFull = Path.GetFullPath("BundleOutput");
            Directory.CreateDirectory(outFull);
            var manifest = BuildPipeline.BuildAssetBundles(outFull, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
            if (manifest == null) throw new Exception("BuildAssetBundles 失败");
            var bundlePath = Path.Combine(outFull, BundleName);
            if (!File.Exists(bundlePath)) throw new Exception("bundle 未生成: " + bundlePath);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            var b = mesh.bounds;
            Debug.Log("[EGAssets] bundle=" + bundlePath + " size=" + new FileInfo(bundlePath).Length
                      + " verts=" + mesh.vertexCount + " tris=" + mesh.triangles.Length / 3 + " bounds=" + b.size.ToString("F2") + " minY=" + b.min.y.ToString("F3"));
        }

        internal static Texture2D Tex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Ext + "/" + file);

        private static void ConfigureTexture(string path, bool isNormal, bool linear, int maxSize)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) throw new Exception("贴图未导入: " + path);
            ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !(isNormal || linear);
            ti.maxTextureSize = maxSize;
            if (isNormal)
            {
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.crunchedCompression = false;
            }
            else
            {
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.crunchedCompression = true;
                ti.compressionQuality = 85;
            }
            ti.wrapMode = TextureWrapMode.Repeat;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.aniso = 16;                                     // 弧面上的细条纹：不开各向异性过滤会被糊成一团灰
            ti.SetTextureSettings(settings);
            ti.SaveAndReimport();
        }

        private static void MarkBundle(string path)
        {
            var ai = AssetImporter.GetAtPath(path);
            if (ai == null) throw new Exception("无 importer: " + path);
            ai.assetBundleName = BundleName;
            ai.SaveAndReimport();
        }
    }

    /// <summary>批处理入口（作者生成的核电站 3D 模型）：Unity.exe -batchmode -quit -projectPath _tools/EGAssets
    /// -executeMethod EGAssets.EGNuclearReactorGlb.&lt;方法&gt;。</summary>
    public static class EGNuclearReactorGlb
    {
        private const string PrefabPath = "Assets/NuclearReactorGlb/NuclearReactorGlb.prefab";
        private const int W = 1280, H = 720;
        private const float GamePitch = 40f, GameFov = 43f;      // 实机标定值（同 EGPrismSelfTest）

        /// <summary>reactor.mesh + 贴图 → 网格 / 材质 / prefab → AssetBundle（BundleOutput/redalert_nuclear_reactor）。</summary>
        public static void BuildBundle()
        {
            Run(NuclearReactorGlbBundle.Build);
        }

        /// <summary>按游戏相机出预览图（_candidates/nuclear-reactor/glb/）：正对（游戏里的角度，带 1.7 m 人形参照）、图标源图、
        /// 左 40°、右 40°、俯视。模型材质自带主光、不取场景的灯（场景灯只照地面和参照物）。</summary>
        public static void Review()
        {
            Run(() =>
            {
                EGUrp.Ensure();
                var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "_candidates", "nuclear-reactor", "glb"));
                Directory.CreateDirectory(dir);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (prefab == null) throw new Exception("prefab 缺失，先 BuildBundle");
                Shot(prefab, 0f, GamePitch, true, Path.Combine(dir, "view_game.png"));
                Shot(prefab, 0f, GamePitch, false, Path.Combine(dir, "view_icon.png"), withGround: false); // 图标源图：游戏角度、无地面、无参照物
                Shot(prefab, -40f, GamePitch, false, Path.Combine(dir, "view_left40.png"));
                Shot(prefab, 40f, GamePitch, false, Path.Combine(dir, "view_right40.png"));
                Shot(prefab, 30f, 62f, false, Path.Combine(dir, "view_top.png"));
                Debug.Log("[EGAssets] review -> " + dir);
            });
        }

        /// <summary>yaw = 模型绕竖轴的偏转（等于从另一个方位看它），pitch = 相机俯角。</summary>
        private static void Shot(GameObject prefab, float yaw, float pitch, bool withHuman, string outFile, bool withGround = true)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.80f, 0.80f, 0.81f);
            RenderSettings.ambientEquatorColor = new Color(0.58f, 0.58f, 0.59f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.28f, 0.29f);
            RenderSettings.fog = false;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new Exception("URP Lit shader 缺失");

            GameObject ground = null;
            if (withGround)
            {
                ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                UnityEngine.Object.DestroyImmediate(ground.GetComponent<Collider>());
                ground.transform.localScale = Vector3.one * 0.6f;
                var gm = new Material(lit) { name = "ground" };
                gm.SetColor("_BaseColor", new Color(0.30f, 0.31f, 0.33f));
                gm.SetFloat("_Smoothness", 0.25f);
                ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
            }

            var sun = new GameObject("Sun").AddComponent<Light>();            // 只照地面和参照物：模型材质自带光照、不投影
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(52f, -34f, 0f);

            var inst = UnityEngine.Object.Instantiate(prefab);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (withHuman)
            {
                var human = GameObject.CreatePrimitive(PrimitiveType.Capsule);     // 高 2 m 的胶囊缩成 1.7 m
                UnityEngine.Object.DestroyImmediate(human.GetComponent<Collider>());
                human.transform.position = new Vector3(-2.4f, 0.85f, -1.0f);
                human.transform.localScale = new Vector3(0.5f, 0.85f, 0.5f);
                var hm = new Material(lit) { name = "human" };
                hm.SetColor("_BaseColor", new Color(0.75f, 0.72f, 0.68f));
                human.GetComponent<MeshRenderer>().sharedMaterial = hm;
            }

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = GameFov;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 200f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            var fwd = cam.transform.forward;
            var b = default(Bounds);
            var has = false;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (ground != null && r.gameObject == ground) continue;
                if (has) b.Encapsulate(r.bounds);
                else { b = r.bounds; has = true; }
            }
            var tan = Mathf.Tan(GameFov * 0.5f * Mathf.Deg2Rad);
            var aspect = W / (float)H;
            var dist = 0f;
            for (var i = 0; i < 8; i++)
            {
                var d = Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                dist = Mathf.Max(dist, Vector3.Dot(d, fwd) + Mathf.Abs(Vector3.Dot(d, cam.transform.up)) / (tan * 0.84f),
                    Vector3.Dot(d, fwd) + Mathf.Abs(Vector3.Dot(d, cam.transform.right)) / (tan * aspect * 0.84f));
            }
            cam.transform.position = b.center - fwd * dist;

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            rt.Create();
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(outFile, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
        }

        private static void Run(Action action)
        {
            try
            {
                action();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[EGAssets] FAILED: " + e);
                EditorApplication.Exit(1);
            }
        }
    }
}
