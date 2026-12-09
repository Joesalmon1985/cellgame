// CellView glass: translucent bioluminescent spheres (instanced): water drops, glows, the thought bubbles of the need symbols,
// the possession halo. Alpha blended, no depth write, drawn after the solid things (V7). _MoteColor: rgb, a = strength (|a|).
Shader "CellView/Glass"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "CellViewCommon.cginc"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _MoteColor)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float4 col : TEXCOORD1; float3 nrm : TEXCOORD2; };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float4 wp = cv_near(mul(unity_ObjectToWorld, v.vertex), 0.0, 1.0, 0.45);   // U3: nothing pressed on the first-person lens
                o.wpos = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.col = UNITY_ACCESS_INSTANCED_PROP(Props, _MoteColor);
                o.nrm = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 vdir = normalize(_WorldSpaceCameraPos.xyz - i.wpos);
                float core = saturate(abs(dot(normalize(i.nrm), vdir)));
                float a = abs(i.col.a);
                float rim = 1.0 - core;
                float3 c = i.col.rgb * (0.55 + 0.9 * rim) * (0.6 + 0.5 * a);
                float alpha = saturate(a * 0.6) * (0.3 + 0.7 * rim);
                return fixed4(cv_fog(c, i.wpos), alpha);
            }
            ENDCG
        }
    }
}
