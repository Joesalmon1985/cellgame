// CellView flesh: vertex-coloured wet tissue for the procedural landscape and its fluids (cosmetic).
// Lit by the _CV_* globals (Looks.SetGlobals), not by Unity lights. Vertex colour alpha = emissive mask.
Shader "CellView/Flesh"
{
    Properties
    {
        _Wet ("Wet highlight", Float) = 0.5
        _Emit ("Emission", Float) = 1
        _Wave ("Surface wave", Float) = 0
        _Veins ("Vein pattern", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CellViewCommon.cginc"

            float _Wet, _Emit, _Wave, _Veins;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 nrm : TEXCOORD1; float4 col : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                float4 wp = mul(unity_ObjectToWorld, v.vertex);
                float t = _Time.y;
                wp.y += _Wave * (sin(wp.x * 0.7 + t * 1.7) + sin(wp.z * 0.9 - t * 1.3)) ;
                o.wpos = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.nrm = UnityObjectToWorldNormal(v.normal);
                o.col = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.nrm);
                // fine wet bumps on the normal
                float3 p = i.wpos;
                float3 q = float3(p.x * 0.8 + p.z * 0.6, p.y, p.z * 0.8 - p.x * 0.6);   // rotated: hides the lattice
                float b1 = cv_noise(q * 1.3) + 0.5 * cv_noise(q * 2.9 + 7.1) - 0.75, b2 = cv_noise(q * 1.3 + 19.3) + 0.5 * cv_noise(q * 2.9 + 3.3) - 0.75;
                n = normalize(n + float3(b1, 0, b2) * 0.22);
                float3 albedo = i.col.rgb;
                // vein network: thin dark-purple lines where a noise field crosses its middle
                float vn = cv_noise(p * 0.45) * 0.65 + cv_noise(p * 1.1) * 0.35;
                float vein = saturate(1 - abs(vn - 0.5) * 22) * _Veins;
                albedo = lerp(albedo, float3(0.25, 0.03, 0.18), vein * 0.55);
                float pulse = 0.75 + 0.25 * sin(_Time.y * 1.6 + p.x * 0.06 + p.z * 0.045);
                float3 emis = (i.col.rgb * 1.3 + float3(0.15, 0.0, 0.05)) * i.col.a * _Emit * pulse + float3(0.5, 0.05, 0.2) * vein * 0.12 * pulse * saturate(dot(i.col.rgb, float3(0.6, 0.3, 0.1)) * 5.0);
                float3 c = cv_light(albedo, n, p, _Wet) + emis;
                return fixed4(cv_fog(c, p), 1);
            }
            ENDCG
        }
    }
}
