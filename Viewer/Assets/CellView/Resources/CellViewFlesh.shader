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
        _FlatOnly ("Embryo flattening only (fluid)", Float) = 0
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

            float _Wet, _Emit, _Wave, _Veins, _FlatOnly;
            // embryo growth (U2, EmbryoGrowth via LivingLandscape): x = how UNformed each organ region is (0 = formed, the default),
            // so its mound and pattern sink to plain tissue (mirrors WorldLayout.OrganFlatAt); y = how busily its residents are
            // building it (a weaving glow); z = how immature it still is (activity glow fainter). All 0 for the adult.
            float4 _CV_RegE[32];
            // territory (U2, Territory.Apply): r = ground grown, g = vessel laid, sampled per vertex; x of _CV_TerrOn = 1 while on.
            // Ground not grown sinks SinkDepth below plain tissue and melts into the background; channels not laid fill back
            // to the uncut ground (mirrors WorldLayout.Flat / ChannelFlatAt / HiddenAt)
            sampler2D _CV_Terr;
            float4 _CV_TerrRect, _CV_TerrOn;
            float4 _CV_Bg;         // camera background (rgb), a = 1 when set: the ground outside the body melts into it
            // living landscape (D5): per organ region, set by LivingLandscape from kernel-derived conditions
            float4 _CV_RegA[32];   // vitality 0..1, crowding 0..1, damage 0..1, activity 0..1
            float4 _CV_RegB[32];   // beat amplitude, beat phase (radians), breath amplitude, breath phase
            float _CV_Living;      // 1 = conditions set (0: neutral, as before)
            // organ personalities (V6 O), set by LivingLandscape from OrganLife: kind (OrganKind), activity x, y, z (kernel-derived)
            float4 _CV_RegC[32];
            float4 _CV_RegD[32];   // region centre x, z, radius, organ cycle phase (rate from the activity; the phase is cosmetic)

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float2 r1 : TEXCOORD0; float2 r2 : TEXCOORD1; float2 r3 : TEXCOORD2; float2 r4 : TEXCOORD3; float2 r5 : TEXCOORD4; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 nrm : TEXCOORD1; float4 col : COLOR; float4 cond : TEXCOORD2; float2 extra : TEXCOORD3; float4 org : TEXCOORD4; float outside : TEXCOORD5; float3 grow : TEXCOORD6; };

            // organ signature (mirrors OrganShapes.Static in OrganLife.cs): the static relief is baked into the terrain (WorldLayout),
            // so creatures stand on it; here only the pattern mask (y) and the activity-driven motion (x, height change) are made
            // placental villous tree (mirrors OrganShapes.Villi): three trunks forking twice towards the rim
            float villi(float r, float a)
            {
                float m = 0;
                for (int lv = 0; lv < 3; lv++)
                {
                    float n = 3.0 * exp2((float)lv);
                    float lo = lv == 0 ? 0.08 : (lv == 1 ? 0.36 : 0.66), hi = lv == 0 ? 0.46 : (lv == 1 ? 0.76 : 1.04);
                    float band = smoothstep(lo - 0.04, lo + 0.04, r) * (1.0 - smoothstep(hi - 0.06, hi + 0.02, r));
                    float d = r * abs(sin(a * n * 0.5)) / (n * 0.5);
                    float w = 0.075 - 0.02 * lv;
                    m = max(m, band * exp(-(d * d) / (w * w)));
                }
                return m;
            }

            float2 organShape(float kind, float2 u, float3 q, float4 C, float ph)
            {
                float r = length(u), a = atan2(u.y, u.x), body = saturate(1.2 - r);
                float h = 0, m = 0;
                if (kind < 0.5) return float2(0, 0);
                if (kind < 1.5) {          // heart: spiral muscle bands; the squeeze itself is in the vertex position
                    m = 0.5 + 0.5 * sin(a * 3.0 + r * 10.0);
                } else if (kind < 2.5) {   // lungs: the two lobes inflate with breath (BreathWorkPrev)
                    float lobes = exp(-dot(u - float2(-0.42, 0), u - float2(-0.42, 0)) * 5.0) + exp(-dot(u - float2(0.42, 0), u - float2(0.42, 0)) * 5.0);
                    m = (0.5 + 0.5 * sin(u.x * 30.0) * sin(u.y * 30.0)) * lobes;
                    h = lobes * 1.6 * C.y * sin(ph);
                } else if (kind < 3.5) {   // gut: folds ripple inward, the mouth works while food is in the lumen
                    m = 0.5 + 0.5 * sin(r * 16.0 - ph * 1.5);
                    h = body * 0.3 * m * (0.4 + C.z) - 0.9 * exp(-r * r * 22.0) * saturate(C.y + 0.1) * (0.5 + 0.5 * sin(ph * 2.0));
                } else if (kind < 4.5) {   // brain: folds (gyri)
                    m = abs(sin(u.x * 13.0 + 2.2 * sin(u.y * 9.0)) * sin(u.y * 11.0 + 2.0 * sin(u.x * 7.0)));
                } else if (kind < 5.5) {   // liver: nodules
                    m = saturate((0.5 + 0.5 * sin(u.x * 17.0) * sin(u.y * 17.0 + 1.3)) * 2.4 - 1.1);
                } else if (kind < 6.5) {   // kidneys: pores on two beans
                    float2 v1 = u - float2(-0.38, 0), v2 = u - float2(0.38, 0);
                    float bean = exp(-(v1.x * v1.x * 9.0 + v1.y * v1.y * 3.5)) + exp(-(v2.x * v2.x * 9.0 + v2.y * v2.y * 3.5));
                    m = saturate(sin(u.x * 40.0) * sin(u.y * 40.0) * 2.0 - 1.0) * bean;
                } else if (kind < 7.5) {   // fat: the dome swells and shrinks with the store (total StoredFat against design)
                    m = saturate((0.5 + 0.5 * sin(u.x * 12.0) * sin(u.y * 12.0)) * 2.0 - 0.6);
                    h = exp(-r * r * 2.2) * 1.6 * (saturate(C.y) - 0.5);   // within +-0.8 so the capillary fluid stays in its groove
                } else if (kind < 8.5) {   // marrow: calcified ridges round the nest
                    m = exp(-pow(r - 0.78, 2.0) * 45.0) * (0.75 + 0.25 * sin(a * 9.0));
                } else if (kind < 9.5) {   // skin: layered
                    m = smoothstep(0.75, 0.95, frac(cv_noise(q * 0.25) * 4.0));
                } else if (kind < 10.5) {  // pancreas: lobules
                    m = saturate((0.5 + 0.5 * sin(u.x * 22.0) * sin(u.y * 20.0 + 0.7)) * 2.4 - 1.0);
                } else if (kind < 11.5) {  // muscle: striated bundles bunch with Move work
                    m = 0.5 + 0.5 * sin(u.x * 26.0);
                    h = body * m * 0.35 * saturate(C.y) * (0.5 + 0.5 * sin(ph));
                } else if (kind < 12.5) {  // lymph: nodes
                    m = saturate((0.5 + 0.5 * sin(u.x * 9.0 + 0.4) * sin(u.y * 9.0)) * 2.8 - 1.3);
                } else if (kind < 13.5) {  // placenta: villous tree; it sags and slackens as it withers after the cord is cut (C.w)
                    m = villi(r, a);
                    h = -body * 0.5 * C.w * m * (1.0 - exp(-r * r * 14.0));   // the branches slump; the central plate and its pocket stay put
                } else {                   // nursery: round buds
                    m = saturate((0.5 + 0.5 * sin(u.x * 8.5 + 0.3) * sin(u.y * 8.5 + 1.1)) * 2.2 - 0.9);
                    h = body * 0.12 * m * sin(ph * 1.3 + u.x * 6.0);   // the buds swell gently
                }
                return float2(h, m);
            }
            // organ palette (multiplied into the region tint) and activity emission colour per kind
            float3 organTint(float kind)
            {
                if (kind < 0.5) return float3(1, 1, 1);
                if (kind < 1.5) return float3(1.05, 0.55, 0.55);   // heart: deep crimson muscle
                if (kind < 2.5) return float3(1.15, 0.95, 1.05);   // lungs: soft pink
                if (kind < 3.5) return float3(1.1, 0.9, 0.7);      // gut: warm ochre
                if (kind < 4.5) return float3(1.05, 0.95, 1.15);   // brain: pale lilac
                if (kind < 5.5) return float3(0.75, 0.5, 0.35);    // liver: dark liver-brown
                if (kind < 6.5) return float3(0.85, 0.6, 1.25);    // kidneys: plum
                if (kind < 7.5) return float3(1.25, 1.15, 0.8);    // fat: buttery yellow
                if (kind < 8.5) return float3(1.5, 1.4, 1.2);      // marrow: bone
                if (kind < 9.5) return float3(1.05, 0.95, 0.9);
                if (kind < 10.5) return float3(1.15, 1.05, 0.75);  // pancreas: pale gold
                if (kind < 11.5) return float3(1.2, 0.55, 0.5);    // muscle: red striated
                if (kind < 12.5) return float3(0.9, 0.95, 1.2);    // lymph: bluish
                if (kind < 13.5) return float3(1.3, 0.78, 0.72);   // placenta: rich rose-salmon
                return float3(1.15, 1.12, 0.98);                   // nursery: pearly, unfinished
            }

            v2f vert (appdata v)
            {
                v2f o;
                float4 wp = mul(unity_ObjectToWorld, v.vertex);
                float t = _Time.y;
                float flat = 0, flatCh = 0, hid = 0, build = 0;   // WorldLayout.OrganFlatAt / ChannelFlatAt / HiddenAt
                {
                    float a1 = v.r1.y, a2 = v.r2.y, as2 = a1 + a2;
                    if (as2 > 0.001)
                    {
                        int j1 = (int)(v.r1.x + 0.5), j2 = (int)(v.r2.x + 0.5);
                        flat = saturate(as2) * (_CV_RegE[j1].x * a1 + _CV_RegE[j2].x * a2) / as2;
                        build = saturate(as2) * (_CV_RegE[j1].y * a1 + _CV_RegE[j2].y * a2) / as2;
                    }
                    if (_CV_TerrOn.x > 0.5)
                    {
                        float2 tuv = (wp.xz - _CV_TerrRect.xy) * _CV_TerrRect.zw;
                        float4 tr = tex2Dlod(_CV_Terr, float4(tuv, 0, 0));
                        hid = 1.0 - smoothstep(0.3, 0.62, tr.r);                              // Territory.Lo, Hi
                        // U3: the vessel softened over the four neighbouring texels (mirrors Territory.VesselSoft): no stair-step edge
                        float vs = (2.0 * tr.g + tex2Dlod(_CV_Terr, float4(tuv + float2(_CV_TerrOn.y, 0), 0, 0)).g + tex2Dlod(_CV_Terr, float4(tuv - float2(_CV_TerrOn.y, 0), 0, 0)).g
                                  + tex2Dlod(_CV_Terr, float4(tuv + float2(0, _CV_TerrOn.z), 0, 0)).g + tex2Dlod(_CV_Terr, float4(tuv - float2(0, _CV_TerrOn.z), 0, 0)).g) / 6.0;
                        flatCh = saturate(max(v.r3.x, v.r4.y) * 4.0) * (1.0 - smoothstep(0.3, 0.62, vs));   // no lining or blood here yet (x WorldLayout.ChannelFlat)
                    }
                }
                wp.y = lerp(wp.y, v.r5.y, flatCh);                                      // the channel fills back to the uncut ground (WorldLayout.Uncut)
                wp.y = lerp(wp.y, v.r5.x, flat);                                        // the unformed organ sinks to plain tissue (WorldLayout.Plain)
                flat = max(flat, flatCh);
                wp.y += _Wave * (sin(wp.x * 0.7 + t * 1.7) + sin(wp.z * 0.9 - t * 1.3)) ;
                float yFlat = wp.y;
                float live = _CV_Living * (1.0 - step(0.5, _FlatOnly));
                float w1 = v.r1.y * live, w2 = v.r2.y * live, ws = w1 + w2;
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
                    // organ personality: the dominant region's own silhouette, driven by its kernel activity (OrganLife)
                    int id = w1 >= w2 ? i1 : i2;
                    float4 C = _CV_RegC[id], D = _CV_RegD[id];
                    if (C.x > 0.5 && D.z > 0.1)
                    {
                        float2 u = (q.xz - D.xy) / D.z;
                        float2 sh = organShape(C.x, u, q, C, D.w);
                        float k1 = saturate(max(w1, w2) / ws) * infl;
                        wp.y += sh.x * k1 * (0.4 + 0.6 * saturate(living * 1.5));
                        if (C.x < 1.5) wp.xz -= (q.xz - D.xy) * 0.06 * beat * saturate(1.2 - length(u));   // the heart squeezes inward on each beat
                        o.org = float4(C.x, sh.y * k1, id, 0);
                    }
                    else o.org = float4(0, 0, id, 0);
                }
                else o.org = float4(0, 0, 0, 0);
                wp.y = yFlat + (wp.y - yFlat) * (1.0 - flat);                           // an unformed organ has no relief or motion yet
                o.org.w = flat;
                wp.y = lerp(wp.y, v.r5.x - 3.2, hid);                                   // not grown yet: sunk below the body (Territory.SinkDepth)
                o.outside = v.r3.y;
                o.grow = float3(hid, build * (1.0 - flat * 0.5), _CV_TerrOn.x > 0.5 ? saturate(max(v.r3.x, v.r4.y) * 4.0) : 0.0);
                o.cond = float4(A.x, A.y, A.z, saturate(ws));
                o.extra = float2(A.w, B.x);
                o.wpos = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.nrm = normalize(lerp(UnityObjectToWorldNormal(v.normal), float3(0, 1, 0), saturate(flat * 1.5)));   // flattened ground is lit flat too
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
                // organ personality: palette, pattern shading and the glow of the organ's real activity (OrganLife via _CV_RegC)
                float3 orgEm = float3(0, 0, 0);
                if (i.org.x > 0.5)
                {
                    float kind = i.org.x, m = i.org.y * (1.0 - i.org.w); int id = (int)(i.org.z + 0.5);
                    float4 C = _CV_RegC[id], D = _CV_RegD[id];
                    float young = _CV_RegE[id].z;                                // U2: an organ just recognisable glows and moves less
                    C.yzw *= 1.0 - 0.65 * young;
                    albedo *= lerp(float3(1, 1, 1), organTint(kind), infl * (1.0 - 0.4 * young));
                    albedo *= 1.0 - 0.42 * m;                                    // pattern grooves (bands, folds, pores, ridges)
                    float pulseA = 0.5 + 0.5 * sin(D.w);
                    if (kind < 1.5) orgEm = float3(0.9, 0.1, 0.1) * m * C.y * pulseA * 0.35;                                  // heart: bands flush on the beat
                    else if (kind < 2.5) orgEm = float3(0.5, 0.6, 0.9) * m * C.y * 0.2;                                      // lungs: air in the sacs
                    else if (kind < 3.5) orgEm = float3(0.9, 0.75, 0.3) * m * C.z * 0.6;                                     // gut: nutrients pass inward
                    else if (kind < 4.5) orgEm = float3(0.5, 0.9, 1.0) * m * C.y * (0.4 + 0.6 * pow(saturate(sin(D.w * 3.0 + p.x * 0.4 + p.z * 0.3)), 6.0)) * 1.2;   // brain: pulses run along the folds
                    else if (kind < 5.5) orgEm = (float3(0.95, 0.85, 0.3) * C.y + float3(0.3, 0.9, 0.5) * C.z + float3(0.6, 0.4, 1.0) * C.w) * m * 0.9;   // liver: glycogen store / release / urea
                    else if (kind < 6.5) orgEm = float3(0.4, 0.7, 1.0) * m * C.y * (0.5 + 0.5 * sin(D.w * 2.0 + p.z * 0.8)) * 0.9;   // kidneys: fluid drawn through the pores
                    else if (kind < 7.5) { orgEm = float3(0.5, 0.4, 0.1) * m * saturate(C.y) * 0.25; albedo *= lerp(float3(0.62, 0.55, 0.55), float3(1.1, 1.05, 0.95), saturate(C.y)); }   // fat: buttery when full, grey and drawn when empty
                    else if (kind < 8.5) orgEm = float3(1.0, 0.7, 0.6) * (1.0 - m) * C.y * 0.8;                              // marrow: the nest glows on births
                    else if (kind < 9.5) orgEm = float3(1.0, 0.15, 0.1) * C.y * 0.5 * (0.5 + 0.5 * sin(_Time.y * 3.0));       // skin: inflamed flush on damage
                    else if (kind < 10.5) orgEm = float3(1.0, 0.85, 0.3) * m * C.y * 0.6;                                     // pancreas: insulin
                    else if (kind < 11.5) orgEm = float3(0.9, 0.2, 0.2) * m * C.y * 0.3;                                      // muscle: working bundles
                    else if (kind < 12.5) orgEm = float3(0.4, 0.6, 1.0) * m * saturate(C.y) * 0.4;                            // lymph: residents
                    else if (kind < 13.5)
                    {
                        // placenta: nourishment runs inward along the branches, brighter with the exchange surface; greying and slack once withered
                        float flow = 0.35 + 0.65 * pow(saturate(sin(length((p.xz - D.xy) / D.z) * 14.0 - D.w * 3.0)), 4.0);
                        orgEm = float3(1.0, 0.62, 0.38) * m * C.y * (0.3 + 0.7 * saturate(C.y)) * flow * 0.9 * (1.0 - C.w);
                        albedo = lerp(albedo, dot(albedo, float3(0.33, 0.33, 0.34)).xxx * float3(0.8, 0.74, 0.68), C.w * 0.85);
                    }
                    else orgEm = float3(0.85, 1.0, 0.7) * m * (0.1 + 0.9 * C.y) * (0.5 + 0.5 * sin(D.w * 2.0 + p.x * 0.7 + p.z * 0.5)) * 0.7;   // nursery: buds shimmer, flare with births
                }
                // embryo growth: an unformed organ is plain body tissue, without its palette, pattern or activity glow
                orgEm *= 1.0 - i.org.w;
                albedo = lerp(albedo, float3(0.30, 0.07, 0.12) * (0.85 + 0.3 * cv_noise(p * 0.08)) * (0.9 + 0.2 * cv_noise(p * 0.12 + 5.0)), i.org.w);   // = Landscape.BodyBase, mottled like the ground
                // vein network: thin dark-purple lines where a noise field crosses its middle
                float vn = cv_noise(p * 0.45) * 0.65 + cv_noise(p * 1.1) * 0.35;
                float vein = saturate(1 - abs(vn - 0.5) * 22) * _Veins;
                albedo = lerp(albedo, float3(0.25, 0.03, 0.18), vein * 0.55);
                float pulse = 0.75 + 0.25 * sin(_Time.y * 1.6 + p.x * 0.06 + p.z * 0.045);
                float3 emis = (i.col.rgb * 1.3 + float3(0.15, 0.0, 0.05)) * i.col.a * _Emit * pulse * glowK + float3(0.5, 0.05, 0.2) * vein * 0.12 * pulse * saturate(dot(i.col.rgb, float3(0.6, 0.3, 0.1)) * 5.0);
                emis *= 1.0 - i.org.w;                                                   // unformed tissue does not glow
                // U2 construction: residents weaving the organ, a drifting net of warm fibres over it while it is being built
                float build = i.grow.y;
                if (build > 0.001)
                {
                    float t2 = _Time.y;
                    float f1 = pow(saturate(1.0 - abs(sin(p.x * 1.7 + 1.6 * sin(p.z * 0.45 + t2 * 0.3)))), 10.0);
                    float f2 = pow(saturate(1.0 - abs(sin(p.z * 1.9 - 1.4 * sin(p.x * 0.5 - t2 * 0.25)))), 10.0);
                    float patch = smoothstep(0.35, 0.75, cv_noise(p * 0.22 + float3(0, t2 * 0.08, 0)));
                    float weave = saturate(f1 + f2) * (0.35 + 0.65 * patch);
                    albedo = lerp(albedo, float3(0.85, 0.62, 0.55), weave * build * 0.45);
                    orgEm += float3(1.0, 0.7, 0.55) * weave * build * 0.38 * (0.7 + 0.3 * sin(t2 * 2.0 + p.x * 0.3));
                }
                float3 c = cv_light(albedo, n, p, wet) + emis + orgEm;
                c = cv_fog(c, p);
                // U2 territory: ground not grown yet melts into the darkness; a faint living membrane glows at the growing edge
                float hid = i.grow.x;
                if (_FlatOnly > 0.5 && i.grow.z > 0.01)
                {
                    // U3: a channel's fluid ends on a smooth per-pixel contour of the vessel field, not on the vertex grid
                    float gv = tex2D(_CV_Terr, (p.xz - _CV_TerrRect.xy) * _CV_TerrRect.zw).g + 0.1 * (cv_noise(p * 0.8) - 0.5);
                    clip(gv - 0.5);
                }
                if (_CV_TerrOn.x > 0.5)
                {
                    // per pixel: the field sampled here, so the edge follows a smooth ragged contour, not the vertex grid
                    float gr = tex2D(_CV_Terr, (p.xz - _CV_TerrRect.xy) * _CV_TerrRect.zw).r + 0.16 * (cv_noise(p * 0.7) - 0.5);
                    hid = max(1.0 - smoothstep(0.3, 0.62, gr), hid * 0.6);
                }
                float edge = saturate(hid * (1.0 - hid) * 4.0) * (0.6 + 0.4 * cv_noise(p * 0.6 + float3(0, _Time.y * 0.4, 0)));
                c += float3(0.55, 0.16, 0.22) * edge * 0.35 * (1.0 - hid);
                c = lerp(c, _CV_Bg.rgb, saturate(max(i.outside, smoothstep(0.15, 0.85, hid + 0.12 * (cv_noise(p * 0.5) - 0.5)))) * _CV_Bg.a);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
