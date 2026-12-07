using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace EGAssets
{
    /// <summary>把体素复刻的核子反应炉打成游戏用 AssetBundle（redalert_nuclear_reactor）：
    /// 读 nuclear_voxel.py 写出的二进制（NuclearReactorExternal/NuclearReactorVoxelQuads.bin）→ 网格 → 挂到根下 → prefab → bundle。
    /// 网格只有位置和顶点色（没有法线和 UV），材质是工程自带的 EG/UnlitOpaque 顶点色——颜色里已经带着原版的光照。
    /// 另带一个特效材质 Fx_NuclearGlow（EG/GlowQuad 加色面片，堆芯辉光用；不在 prefab 里，运行时由 mod 侧克隆后改色）。
    /// 根在原点、正面朝 +Z、地面 y=0，与线圈 / 光棱塔的约定一致；安装缩放由 mod 侧定。</summary>
    internal static class NuclearReactorVoxelBundle
    {
        internal const string BundleName = "redalert_nuclear_reactor";
        private const string Dir = "Assets/NuclearReactorBundle";
        private const string PrefabName = "NuclearReactorVoxel";

        /// <summary>二进制：'NRVX' + uint32 面数，然后每个面 4 个顶点（float32 x y z + uint8 r g b a），三角形固定 (0,1,2)(0,2,3)。</summary>
        internal static Mesh LoadMesh(string path)
        {
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (new string(r.ReadChars(4)) != "NRVX") throw new Exception("不是体素网格文件: " + path);
                var n = (int)r.ReadUInt32();
                var pos = new Vector3[n * 4];
                var col = new Color32[n * 4];
                var idx = new int[n * 6];
                for (var v = 0; v < n * 4; v++)
                {
                    pos[v] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    col[v] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                }
                for (var q = 0; q < n; q++)
                {
                    var o = q * 4;
                    idx[q * 6] = o; idx[q * 6 + 1] = o + 1; idx[q * 6 + 2] = o + 2;
                    idx[q * 6 + 3] = o; idx[q * 6 + 4] = o + 2; idx[q * 6 + 5] = o + 3;
                }
                var mesh = new Mesh { name = PrefabName, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(pos);
                mesh.SetColors(col);
                mesh.SetTriangles(idx, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        internal static void Build()
        {
            var bin = Path.GetFullPath(Path.Combine(Application.dataPath, "NuclearReactorExternal", "NuclearReactorVoxelQuads.bin"));
            if (!File.Exists(bin)) throw new Exception("体素网格缺失，先跑 python -I _tools/nuclear_voxel.py mesh：" + bin);

            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "NuclearReactorBundle");
            AssetDatabase.Refresh();

            var meshPath = Dir + "/" + PrefabName + ".asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(LoadMesh(bin), meshPath);
            var matPath = Dir + "/NR_Voxel.mat";
            AssetDatabase.DeleteAsset(matPath);
            var shader = Shader.Find("EG/UnlitOpaque");
            if (shader == null) throw new Exception("EG/UnlitOpaque shader 缺失");
            AssetDatabase.CreateAsset(new Material(shader) { name = "NR_Voxel", color = Color.white }, matPath);
            var fxMatPath = Dir + "/Fx_NuclearGlow.mat";
            AssetDatabase.DeleteAsset(fxMatPath);
            var glowShader = Shader.Find("EG/GlowQuad");
            if (glowShader == null) throw new Exception("EG/GlowQuad shader 缺失");
            var fxMat = new Material(glowShader) { name = "Fx_NuclearGlow" };
            fxMat.SetColor("_Color", new Color(0.49f, 1f, 0.37f, 0.35f));
            fxMat.SetFloat("_Power", 2.4f);
            AssetDatabase.CreateAsset(fxMat, fxMatPath);

            var root = new GameObject(PrefabName);
            var model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            model.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            var prefabPath = Dir + "/" + PrefabName + ".prefab";
            AssetDatabase.DeleteAsset(prefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();

            MarkBundle(meshPath);
            MarkBundle(matPath);
            MarkBundle(fxMatPath);
            MarkBundle(prefabPath);

            var outFull = Path.GetFullPath("BundleOutput");
            Directory.CreateDirectory(outFull);
            var manifest = BuildPipeline.BuildAssetBundles(outFull,
                BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            if (manifest == null) throw new Exception("BuildAssetBundles 失败");
            var bundlePath = Path.Combine(outFull, BundleName);
            if (!File.Exists(bundlePath)) throw new Exception("bundle 未生成: " + bundlePath);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            var b = mesh.bounds;
            Debug.Log("[EGAssets] bundle=" + bundlePath + " size=" + new FileInfo(bundlePath).Length
                      + " tris=" + mesh.triangles.Length / 3 + " bounds=" + b.size.ToString("F2") + " minY=" + b.min.y.ToString("F3"));
        }

        private static void MarkBundle(string path)
        {
            var ai = AssetImporter.GetAtPath(path);
            if (ai == null) throw new Exception("无 importer: " + path);
            ai.assetBundleName = BundleName;
            ai.SaveAndReimport();
        }
    }

    /// <summary>批处理入口（体素核子反应炉）：Unity.exe -batchmode -quit -projectPath _tools/EGAssets -executeMethod EGAssets.EGNuclearReactorVoxel.&lt;方法&gt;。</summary>
    public static class EGNuclearReactorVoxel
    {
        private const string PrefabPath = "Assets/NuclearReactorBundle/NuclearReactorVoxel.prefab";

        /// <summary>体素二进制 → 网格 / 材质 → prefab → AssetBundle（BundleOutput/redalert_nuclear_reactor）。</summary>
        public static void BuildBundle()
        {
            Run(NuclearReactorVoxelBundle.Build);
        }

        /// <summary>出正面审核图（_candidates/nuclear-reactor/review/unity_front.png），与原图同俯角、逐像素对照用。
        /// EGIcon 的相机在 -Z 侧，yaw 180° 是正面；pitch 26.57° 是原版 SHP 的俯角。
        /// 只出正面：可见性删面后背面和偏左的角度已经没有面，玩家也看不到，出了只会误导。</summary>
        public static void Review()
        {
            Run(() =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (prefab == null) throw new Exception("prefab 缺失");
                var repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
                var dir = Path.Combine(repo, "_candidates", "nuclear-reactor", "review");
                Directory.CreateDirectory(dir);
                EGIcon.Render(prefab, null, Path.Combine(dir, "unity_front.png"), 1024, 180f, 26.57f);
            });
        }

        /// <summary>按游戏相机出图（game_*.png，1280×720）：透视、竖向视野 43°、俯角 40°，取自 EGPrismSelfTest 的实机标定值。
        /// 游戏视角不能转、家具不能转，玩家只看得到模型的正面和一个侧面。yaw 是模型绕竖轴的偏转：180° 正对相机，
        /// 比 180° 大是相机偏到模型右前。主视角定为偏右 30°（nuclear_voxel.py 的 VIEW_AZ），可见性删面只保留
        /// 这个方向看得到的面；另外三张用来核对：15° / 45° 仍在可见范围内，画面不应有洞；偏左 30° 在范围外，会露洞。</summary>
        public static void GameView()
        {
            Run(() =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (prefab == null) throw new Exception("prefab 缺失");
                var repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
                var dir = Path.Combine(repo, "_candidates", "nuclear-reactor", "review");
                Directory.CreateDirectory(dir);
                GameShot(prefab, 210f, Path.Combine(dir, "game_right30.png"));
                GameShot(prefab, 195f, Path.Combine(dir, "game_right15.png"));
                GameShot(prefab, 225f, Path.Combine(dir, "game_right45.png"));
                GameShot(prefab, 150f, Path.Combine(dir, "game_left30.png"));
            });
        }

        private const int GameW = 1280, GameH = 720;
        private const float GamePitch = 40f, GameFov = 43f;

        /// <summary>透视相机对准包围盒中心，距离取到所有角点都落进画面 82% 的范围；透明底。</summary>
        private static void GameShot(GameObject prefab, float yaw, string outFile)
        {
            EGUrp.Ensure();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var inst = UnityEngine.Object.Instantiate(prefab);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var cam = new GameObject("GameCam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = GameFov;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 200f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.transform.rotation = Quaternion.Euler(GamePitch, 0f, 0f);
            var fwd = cam.transform.forward;
            var b = default(Bounds);
            var has = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                if (has) b.Encapsulate(r.bounds);
                else { b = r.bounds; has = true; }
            }
            var tan = Mathf.Tan(GameFov * 0.5f * Mathf.Deg2Rad);
            var aspect = GameW / (float)GameH;
            var dist = 0f;
            for (var i = 0; i < 8; i++)
            {
                var d = Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                dist = Mathf.Max(dist, Vector3.Dot(d, fwd) + Mathf.Abs(Vector3.Dot(d, cam.transform.up)) / (tan * 0.82f),
                    Vector3.Dot(d, fwd) + Mathf.Abs(Vector3.Dot(d, cam.transform.right)) / (tan * aspect * 0.82f));
            }
            cam.transform.position = b.center - fwd * dist;

            var rt = new RenderTexture(GameW, GameH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            rt.Create();
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(GameW, GameH, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, GameW, GameH), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(outFile, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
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
