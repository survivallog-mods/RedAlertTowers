Shader "EG/StudioLit"
{
    // 给作者生成的核电站模型用的专用材质：不取场景里的灯，主光方向和强度烘在材质里（照着原图预览的摄影棚灯光）；
    // 环境光另乘一个取自场景环境光（SH）的系数，所以游戏里的整体明暗还跟场景环境光有关。
    // 非金属面只算漫反射；金属面（模型自带的金属度贴图，弯管等约 12% 的面）底色压暗偏蓝，另加主光高光——
    // 原图预览里弯管的深蓝是金属反射暗环境的结果，这里用固定的高光近似，不取场景的反射。
    // 环境光取场景 SH 的亮度做系数：夜里变暗，但有下限。主 Pass 不带 LightMode 标签，在 URP 里按 SRPDefaultUnlit 渲染
    //（同 EG/UnlitOpaque，实机已验证这条路）；另有 DepthOnly 与 ShadowCaster 两个 Pass。光的颜色用 Vector 声明，按线性值给，不走 Color 属性的 sRGB 转换。
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _MaskTex ("Metallic (R) Roughness (G)", 2D) = "black" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        _KeyDir ("Key Light Direction (world, points to the light)", Vector) = (-0.5, 0.8, -0.4, 0)
        _KeyLight ("Key Light (linear)", Vector) = (0.60, 0.59, 0.58, 0)
        _AmbSky ("Ambient Sky (linear)", Vector) = (0.46, 0.48, 0.52, 0)
        _AmbGround ("Ambient Ground (linear)", Vector) = (0.18, 0.175, 0.17, 0)
        _MetalTint ("Metallic Base Tint (linear)", Vector) = (0.34, 0.36, 0.62, 0)
        _AmbFloor ("Ambient Floor (darkest the scene can make it)", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 nrm : TEXCOORD1;
                float3 wp : TEXCOORD2;
            };

            sampler2D _MainTex;
            sampler2D _BumpMap;
            sampler2D _MaskTex;
            float4 _MainTex_ST;
            float _BumpScale, _AmbFloor;
            float4 _KeyDir, _KeyLight, _AmbSky, _AmbGround, _MetalTint;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.nrm = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float nLenSq = dot(i.nrm, i.nrm);
                float3 N = nLenSq > 1e-12 ? i.nrm * rsqrt(nLenSq) : float3(0.0, 1.0, 0.0);
                // 网格没有切线：切线架由屏幕空间导数现算（镜像过的 UV 岛也成立）
                float3 dp1 = ddx(i.wp), dp2 = ddy(i.wp);
                float2 duv1 = ddx(i.uv), duv2 = ddy(i.uv);
                float3 dp2perp = cross(dp2, N);
                float3 dp1perp = cross(N, dp1);
                float3 T = dp2perp * duv1.x + dp1perp * duv2.x;
                float3 B = dp2perp * duv1.y + dp1perp * duv2.y;
                float maxTB = max(dot(T, T), dot(B, B));
                float3 n = N;
                if (maxTB > 1e-12)
                {
                    float invmax = rsqrt(maxTB);
                    half3 tn = UnpackNormal(tex2D(_BumpMap, i.uv));
                    tn.xy *= _BumpScale;
                    tn.z = sqrt(saturate(1.0 - dot(tn.xy, tn.xy)));
                    float3 perturbed = (T * tn.x + B * tn.y) * invmax + N * tn.z;
                    float pLenSq = dot(perturbed, perturbed);
                    if (pLenSq > 1e-12) n = perturbed * rsqrt(pLenSq);
                }

                // 场景亮度：取场景环境光在"朝上"方向的强度，设有下限（夜里变暗但不至于全黑）
                half3 shUp = ShadeSH9(half4(0.0h, 1.0h, 0.0h, 1.0h));
                float f = lerp(_AmbFloor, 1.0, saturate((shUp.r + shUp.g + shUp.b) * 0.5));

                // 主光：半兰伯特 + 软明暗过渡
                float3 keyDir = normalize(_KeyDir.xyz);
                float ndl = dot(n, keyDir) * 0.5 + 0.5;
                float key = smoothstep(0.12, 0.92, ndl);
                float hemi = n.y * 0.5 + 0.5;
                float3 amb = lerp(_AmbGround.rgb, _AmbSky.rgb, hemi) * lerp(_AmbFloor, 1.0, f);

                fixed4 c = tex2D(_MainTex, i.uv);
                half2 mk = tex2D(_MaskTex, i.uv).rg;
                float metal = mk.r;

                // 漫反射：金属的底色压暗偏蓝、且少吃主光
                float3 diffCol = c.rgb * lerp(float3(1, 1, 1), _MetalTint.rgb, metal);
                float3 col = diffCol * (amb + _KeyLight.rgb * key * f * lerp(1.0, 0.45, metal));

                // 金属高光：Blinn-Phong，粗糙度决定高光大小
                float3 viewVec = _WorldSpaceCameraPos - i.wp;
                float vLenSq = dot(viewVec, viewVec);
                float3 v = vLenSq > 1e-12 ? viewVec * rsqrt(vLenSq) : float3(0.0, 1.0, 0.0);
                float3 hVec = keyDir + v;
                float hLenSq = dot(hVec, hVec);
                float3 h = hLenSq > 1e-12 ? hVec * rsqrt(hLenSq) : keyDir;
                float shin = lerp(120.0, 10.0, mk.g);
                float ndh = saturate(dot(n, h));
                float spec = ndh > 1e-4 ? pow(ndh, shin) * metal * 1.6 : 0.0;
                col += _KeyLight.rgb * spec * f;

                return fixed4(saturate(col), c.a);
            }
            ENDCG
        }

        // 深度：URP 生成深度图时要有着色器自己出这个 Pass，否则依赖深度图的效果（环境光遮蔽等）看不到这件模型
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_d { float4 vertex : POSITION; };
            struct v2f_d { float4 pos : SV_POSITION; };

            v2f_d vert (appdata_d v)
            {
                v2f_d o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag (v2f_d i) : SV_Target { return 0; }
            ENDCG
        }

        // 投影：让模型像别的家具一样在地面、墙上留下影子
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct v2f_s { V2F_SHADOW_CASTER; };

            v2f_s vert (appdata_base v)
            {
                v2f_s o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            fixed4 frag (v2f_s i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
    FallBack Off
}
