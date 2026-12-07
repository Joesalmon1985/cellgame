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
            // living landscape (D5): per organ region, set by LivingLandscape from kernel-derived conditions
            float4 _CV_RegA[32];   // vitality 0..1, crowding 0..1, damage 0..1, activity 0..1
            float4 _CV_RegB[32];   // beat amplitude, beat phase (radians), breath amplitude, breath phase
            float _CV_Living;      // 1 = conditions set (0: neutral, as before)

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float2 r1 : TEXCOORD0; float2 r2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 nrm : TEXCOORD1; float4 col : COLOR; float4 cond : TEXCOORD2; float2 extra : TEXCOORD3; };

            v2f vert (appdata v)
            {
                v2f o;
                float4 wp = mul(unity_ObjectToWorld, v.vertex);
                float t = _Time.y;
                wp.y += _Wave * (sin(wp.x * 0.7 + t * 1.7) + sin(wp.z * 0.9 - t * 1.3)) ;
                float w1 = v.r1.y * _CV_Living, w2 = v.r2.y * _CV_Living, ws = w1 + w2;
                float4 A = float4(1, 0, 0, 1), B = float4(0, 0, 0, 0);
                if (ws > 0.001)
                {
                    int i1 = (int)(v.r1.x + 0.5), i2 = (int)(v.r2.x + 0.5);
                    A = (_CV_RegA[i1] * w1 + _CV_RegA[i2] * w2) / ws;
                    B = (_CV_RegB[i1] * w1 + _CV_RegB[i2] * w2) / ws;
                    // beat / breath: amplitude-weighted sine of each region's own phase (no blending of phases)
                    float beat = _CV_RegB[i1].x * pow(saturate(sin(_CV_RegB[i1].y)), 3.0) * w1 + _CV_RegB[i2].x * pow(saturate(sin(_CV_RegB[i2].y)), 3.0) * w2;
                    float breath = _CV_RegB[i1].z * sin(_CV_RegB[i1].w) * w1 + _CV_RegB[i2].z * sin(_CV_RegB[i2].w) * w2;
                    float infl = saturate(ws);
                    float3 q = wp.xyz;
                    float lumps = saturate(cv_noise(q * 0.42) * 2.2 - 1.0);            // organic growth lumps
                    float fine = saturate(cv_noise(q * 1.1 + 5.0) * 2.0 - 0.9);
                    float living = A.x;
                    wp.y += infl * (A.y * (0.7 + 2.6 * lumps)                          // crowded: swelling and extra growth
                                  + living * 0.35 * fine                                 // thriving: small growths
                                  - (1.0 - living) * 0.6 * (0.5 + lumps)                 // barren: sunken, shrunk
                                  + beat * 1.2 + breath * 0.8                            // heart beat, lung breath (kernel work)
                                  + living * A.w * 0.12 * sin(t * 1.3 + q.x * 0.2 + q.z * 0.15));   // slow living swell
                }
                o.cond = float4(A.x, A.y, A.z, saturate(ws));
                o.extra = float2(A.w, B.x);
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
                float vit = i.cond.x, crowd = i.cond.y, dmg = i.cond.z, infl = i.cond.w, act = i.extra.x;
                float wet = _Wet;
                float glowK = 1.0;
                if (infl > 0.001)
                {
                    // thriving: richer, more saturated; barren: pale, dry, grey-beige with cracks; damage: dark necrotic patches
                    float grey = dot(albedo, float3(0.33, 0.33, 0.34));
                    float3 rich = lerp(float3(grey, grey, grey), albedo, 1.35) * (1.05 + 0.15 * crowd);
                    float3 barren = float3(0.46, 0.40, 0.36) * (0.8 + 0.4 * cv_noise(p * 0.7));
                    float crack = saturate(1 - abs(cv_noise(p * 0.9 + 3.0) - 0.5) * 16) * (1.0 - vit);
                    barren *= 1.0 - 0.6 * crack;
                    float3 lived = lerp(barren, rich, smoothstep(0.0, 1.0, vit));
                    float nec = step(1.0 - dmg * 0.7, cv_noise(p * 0.35 + 11.0)) * saturate(dmg * 3.0);
                    lived = lerp(lived, float3(0.12, 0.05, 0.06), nec * 0.8);
                    albedo = lerp(albedo, lived, infl);
                    wet = lerp(wet, lerp(0.05, wet * 1.3, vit), infl);
                    glowK = lerp(1.0, (0.15 + 1.1 * vit) * (0.5 + 0.5 * act), infl);
                }
                // vein network: thin dark-purple lines where a noise field crosses its middle
                float vn = cv_noise(p * 0.45) * 0.65 + cv_noise(p * 1.1) * 0.35;
                float vein = saturate(1 - abs(vn - 0.5) * 22) * _Veins;
                albedo = lerp(albedo, float3(0.25, 0.03, 0.18), vein * 0.55);
                float pulse = 0.75 + 0.25 * sin(_Time.y * 1.6 + p.x * 0.06 + p.z * 0.045);
                float3 emis = (i.col.rgb * 1.3 + float3(0.15, 0.0, 0.05)) * i.col.a * _Emit * pulse * glowK + float3(0.5, 0.05, 0.2) * vein * 0.12 * pulse * saturate(dot(i.col.rgb, float3(0.6, 0.3, 0.1)) * 5.0);
                float3 c = cv_light(albedo, n, p, wet) + emis;
                return fixed4(cv_fog(c, p), 1);
            }
            ENDCG
        }
    }
}
