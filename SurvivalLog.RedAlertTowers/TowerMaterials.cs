using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.RedAlertTowers;

/// <summary>两座塔的运行时材质：拿游戏自己的 URP Lit 着色器（干净默认值），按本 mod 写死的参数现场建。
/// 只借着色器本身，不从场景材质复制任何属性——此前「抄场景里第一个 Lit」，抄到谁取决于玩家场景里碰巧有什么：
/// 抄到带自发光的整塔发黄（2026-12-18 玩家反馈），抄到本 mod 的光棱玻璃后线圈塔身中段丢失（2026-12-19 实机），
/// 抄到带金属贴图的则代码里的金属度 / 光滑度从不生效（一清掉夜里镜组发黑，2026-12-19 实机）。观感只由两座塔各自的参数决定。</summary>
internal static class TowerMaterials
{
    private const string LitShaderName = "Universal Render Pipeline/Lit";

    private static Shader _lit;
    private static bool _traced, _failTraced;

    /// <summary>一份材质参数。贴图槽为 null 就不设，保持着色器默认（底图白、法线平、AO 白）。</summary>
    internal readonly struct Spec
    {
        internal Spec(string name, Color baseColor, float metallic, float smoothness,
            Texture albedo = null, Texture normal = null, Texture occlusion = null)
        {
            Name = name;
            BaseColor = baseColor;
            Metallic = metallic;
            Smoothness = smoothness;
            Albedo = albedo;
            Normal = normal;
            Occlusion = occlusion;
        }

        internal readonly string Name;
        internal readonly Color BaseColor;
        internal readonly float Metallic, Smoothness;
        internal readonly Texture Albedo, Normal, Occlusion;
    }

    /// <summary>按参数建一份不透明的 URP Lit 材质。着色器拿不到返回 null（调用方保留模型包的占位材质）。</summary>
    internal static Material Create(in Spec s)
    {
        var shader = ResolveLit();
        if (shader == null) return null;
        var m = new Material(shader) { name = s.Name };
        m.SetFloat("_Surface", 0f);                                 // 不透明面：写法不变，不靠模板也不靠着色器默认值
        m.SetFloat("_SrcBlend", 1f);
        m.SetFloat("_DstBlend", 0f);
        m.SetFloat("_ZWrite", 1f);
        m.renderQueue = 2000;
        if (s.Albedo != null) m.SetTexture("_BaseMap", s.Albedo);
        if (s.Normal != null)
        {
            m.SetTexture("_BumpMap", s.Normal);
            m.EnableKeyword("_NORMALMAP");
        }
        if (s.Occlusion != null)
        {
            m.SetTexture("_OcclusionMap", s.Occlusion);
            m.EnableKeyword("_OCCLUSIONMAP");
        }
        m.SetColor("_BaseColor", s.BaseColor);
        m.SetFloat("_Metallic", s.Metallic);
        m.SetFloat("_Smoothness", s.Smoothness);
        return m;
    }

    /// <summary>游戏的 URP Lit 着色器：先按名查；IL2CPP 下 URP 着色器多在加密包里、按名常查不到，就从场景里任一 Lit 材质
    /// 借着色器对象（只借着色器，不碰它的任何属性）。着色器随场景卸载被回收后（_lit 变空）下次建材质时重找。</summary>
    private static Shader ResolveLit()
    {
        if (_lit != null) return _lit;
        var shader = Shader.Find(LitShaderName);
        var via = "Shader.Find";
        if (shader == null)
        {
            var rs = Object.FindObjectsOfType<Renderer>();
            for (var i = 0; i < rs.Length; i++)
            {
                var mat = rs[i] != null ? rs[i].sharedMaterial : null;
                var sh = mat != null ? mat.shader : null;
                if (sh == null || sh.name != LitShaderName) continue;
                shader = sh;
                via = "scene material " + mat.name;
                break;
            }
        }
        if (shader != null)
        {
            _lit = shader;
            if (!_traced)
            {
                _traced = true;
                RedAlertTowersPlugin.Trace("[Lit] shader ok via " + via);
            }
        }
        else if (!_failTraced)
        {
            _failTraced = true;
            RedAlertTowersPlugin.Trace("[Lit] shader not found（保留模型包占位材质，可能显示异常）");
        }
        return shader;
    }
}
