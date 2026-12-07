// CellView blob: one instanced soft body per living cell. Per-instance colour (_Color, alpha = glow).
// Breathing and wobble are cosmetic, phased by the instance's world position.
Shader "CellView/Blob"
{
    Properties
    {
        _Wet ("Wet highlight", Float) = 0.9
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "CellViewCommon.cginc"

            float _Wet;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 nrm : TEXCOORD1; float4 col : TEXCOORD2; float3 lpos : TEXCOORD3; };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 origin = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                float ph = dot(origin, float3(1.7, 0.0, 2.3));
                float t = _Time.y;
                float3 lp = v.vertex.xyz;
                // breathing and a travelling wobble (cosmetic)
                float breathe = 1.0 + 0.07 * sin(t * 2.3 + ph);
                lp *= breathe;
                lp += v.normal * 0.06 * sin(t * 3.1 + ph + lp.x * 6.0 + lp.z * 5.0);
                float4 wp = mul(unity_ObjectToWorld, float4(lp, 1));
                o.wpos = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.nrm = UnityObjectToWorldNormal(v.normal);
                o.col = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                o.lpos = v.vertex.xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.nrm);
                float3 albedo = i.col.rgb;
                // darker nucleus-like core seen from above, membrane lighter at the edge
                float core = saturate(1.0 - length(i.lpos.xz) * 2.2);
                albedo *= 1.0 - 0.35 * core * core;
                float3 c = cv_light(albedo, n, i.wpos, _Wet);
                float3 v = normalize(_WorldSpaceCameraPos.xyz - i.wpos);
                float rim = pow(1.0 - saturate(dot(n, v)), 2.0);
                c += i.col.rgb * (i.col.a * (0.5 + 0.5 * rim) + 0.25 * rim);
                return fixed4(cv_fog(c, i.wpos), 1);
            }
            ENDCG
        }
    }
}
