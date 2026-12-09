// CellView mote: a small bioluminescent spark (instanced), used while a creature dissolves into motes and reforms elsewhere
// (V6 M5: only where no route exists or the journey cannot finish in time). Emissive, fogged like the rest.
Shader "CellView/Mote"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+20" }
        Pass
        {
            Cull Off
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "CellViewCommon.cginc"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _MoteColor)   // rgb glow colour, a brightness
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
                float3 c = i.col.rgb * i.col.a * (0.6 + 0.9 * core);
                return fixed4(cv_fog(c, i.wpos), 1);
            }
            ENDCG
        }
    }
}
