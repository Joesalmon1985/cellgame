// CellView creature: one instanced low-poly creature mesh per cell type (CreatureKit). Per-vertex weights (see VA in CreatureKit.cs)
// and per-instance parameters (CreatureLook in CreatureRenderer.cs) drive all life: breathing, gait, tendril wave, sac
// inflation, belly swell, face (brow, lids, mouth corners, jaw), need gestures, actions, collapse and dissolve.
// Which parameters are kernel data and which are cosmetic is documented where they are computed (CreatureLook.FromKernel).
Shader "CellView/Creature"
{
    Properties
    {
        _Wet ("Wet highlight", Float) = 0.55
        _Facet ("Facet amount", Float) = 0.55
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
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

            float _Wet, _Facet;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Overlay)   // rgb overlay colour, a strength (overlay colour mode hook)
                UNITY_DEFINE_INSTANCED_PROP(float4, _P0)        // inflation, swell, pallor, phase
                UNITY_DEFINE_INSTANCED_PROP(float4, _P1)        // action kind, action progress (-1 none), gait motion 0..1, selected
                UNITY_DEFINE_INSTANCED_PROP(float4, _P2)        // gait kind, dissolve, flash, lineage pattern (0 none, 1 stripes, 2 spots, 3 rings)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Face)      // brow lift, brow inner (+ worry, - furrow), lid droop, mouth corner
                UNITY_DEFINE_INSTANCED_PROP(float4, _Need)      // worst need id, severity 0..1, slump 0..1, satisfied 0..1
                UNITY_DEFINE_INSTANCED_PROP(float4, _Glow)      // organ glow rgb, eye brightness
                UNITY_DEFINE_INSTANCED_PROP(float4, _P3)        // V6: gait phase (radians, advances with ground covered), transit dissolve 0..1, death cause (Cause), brood 0..1 (alive) / plug (dead)
                UNITY_DEFINE_INSTANCED_PROP(float4, _P4)        // V6: work strength 0..1 (heart: real pump work), -, -, -
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR;
                float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; float2 uv3 : TEXCOORD3;
                float2 uv4 : TEXCOORD4; float2 uv5 : TEXCOORD5; float2 uv6 : TEXCOORD6; float2 uv7 : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 nrm : TEXCOORD1; float4 col : TEXCOORD2;
                float3 em : TEXCOORD3; float4 misc : TEXCOORD4; float3 lpos : TEXCOORD5; float4 tint : TEXCOORD6; float4 ovl : TEXCOORD7;
            };

            float isk(float a, float k) { return abs(a - k) < 0.5 ? 1.0 : 0.0; }

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float4 P0 = UNITY_ACCESS_INSTANCED_PROP(Props, _P0);
                float4 P1 = UNITY_ACCESS_INSTANCED_PROP(Props, _P1);
                float4 P2 = UNITY_ACCESS_INSTANCED_PROP(Props, _P2);
                float4 F  = UNITY_ACCESS_INSTANCED_PROP(Props, _Face);
                float4 N  = UNITY_ACCESS_INSTANCED_PROP(Props, _Need);
                float4 G  = UNITY_ACCESS_INSTANCED_PROP(Props, _Glow);
                float4 P3 = UNITY_ACCESS_INSTANCED_PROP(Props, _P3);
                float4 P4 = UNITY_ACCESS_INSTANCED_PROP(Props, _P4);

                float prog = P1.y, kind = prog >= 0 ? P1.x : 0;
                // remains are lifeless: every idle motion is frozen (time stops for them), only the death sequence moves
                float dk = isk(kind, 14);
                float rt = _Time.y, ph = P0.w;
                float t = lerp(rt, ph * 3.0, dk);
                float env = prog >= 0 ? sin(saturate(prog) * 3.14159) : 0;
                float slump = N.z, lively = 1.0 - 0.6 * slump;
                float tt = t * lively + ph;
                float oxy = isk(N.x, 2) * N.y, energy = isk(N.x, 1) * N.y, nutr = isk(N.x, 3) * N.y;
                float hyd = isk(N.x, 4) * N.y, waste = isk(N.x, 5) * N.y, integ = isk(N.x, 6) * N.y;

                float3 p = v.vertex.xyz, n = normalize(v.normal);
                float leg = v.uv0.x, arm = v.uv0.y, sac = v.uv1.x, glowM = v.uv1.y, tend = v.uv2.x, headW = v.uv2.y;
                float belly = v.uv3.x, eyeM = v.uv3.y, jaw = v.uv4.x, drop = v.uv4.y, brow = v.uv5.x, lid = v.uv5.y;
                float corner = v.uv6.x, chest = v.uv6.y, ear = v.uv7.x;
                float aArm = abs(arm), sArm = sign(arm);

                // breathing; heaving when short of oxygen, panting when dry
                float brate = 1.7 + 5.0 * oxy + 3.0 * hyd;
                float breath = sin(t * brate + ph);
                p += n * (0.007 + 0.035 * oxy + 0.01 * hyd) * breath * (chest + 0.25);
                // oxygen sacs inflate with the cell's O2 (P0.x)
                p += n * sac * (P0.x * 1.15 - 0.35);
                // belly / organ swell (fat store, glycogen), pulses while metabolising or storing, hollow when underfed
                float bellyAmt = P0.y * 0.8 - nutr * 0.55;
                bellyAmt += (isk(kind, 3) + isk(kind, 4)) * 0.3 * sin(saturate(prog) * 18.85) * env;
                bellyAmt += isk(kind, 5) * 0.35 * env + isk(kind, 13) * 0.25 * env;   // store: hug; skipped export: keeps it (swallows)
                p += n * belly * bellyAmt;
                // shrivelled and wrinkled when dry
                p -= n * hyd * (0.012 + 0.012 * sin(dot(v.vertex.xyz, float3(41.0, 37.0, 53.0))));

                // gait: walkers swing legs and arms, swimmers paddle and bob, anchored ones only sway
                float gk = P2.x;
                float swim = isk(gk, 1), anchored = gk >= 2.5 ? 1.0 : 0.0, crawl = isk(gk, 2);
                float amp = P1.z * (1.0 - anchored);
                float gph = P3.x + ph;          // V6: limbs move with the ground covered, not with time (no foot sliding)
                float limp = 1.0 - 0.7 * integ * step(leg, 0.0);
                p.z += leg * amp * 0.14 * sin(gph) * limp;
                p.y += abs(leg) * amp * 0.055 * max(0.0, sin(gph + (leg > 0 ? 0.0 : 3.14159))) * limp;
                p.z += -arm * amp * 0.10 * sin(gph) * (1.0 - swim);
                p.y += aArm * swim * 0.07 * sin(t * 5.0 + ph + sArm);
                p.z += aArm * 0.025 * sin(tt * 1.3 + sArm * 1.7);                          // idle arm sway (cosmetic)
                p.y += (1.0 - swim) * amp * 0.035 * abs(sin(gph)) - integ * amp * 0.03 * max(0.0, sin(gph));
                p.y += swim * 0.04 * sin(t * 2.0 + ph);
                p.y += (1.0 - slump) * 0.008 * sin(tt * 2.2);                                // lively bounce when well (cosmetic)

                // tendrils, feelers and fibres wave; they reach out while signalling or connecting
                float tw = tend * (1.0 + 2.0 * (isk(kind, 7) + isk(kind, 8)) * env + 1.5 * isk(kind, 4) * env) * lively * (1.0 - dk);   // signal/connect reach out; synthesise spins fibres
                p.x += tw * 0.07 * sin(tt * 1.7 + v.vertex.y * 5.0 + ph);
                p.z += tw * 0.06 * cos(tt * 1.3 + v.vertex.x * 6.0);

                // head: idle look-around, droops with low energy; ears droop when distressed, perk when well
                p.x += headW * 0.02 * sin(tt * 0.6);
                p.y -= headW * (0.05 * energy + 0.025 * slump);
                p.y += ear * (0.025 * (1.0 - slump) - 0.09 * slump - 0.05 * energy);

                // face: brows (lift, inner worry or furrow), upper lids, mouth corners, jaw
                float inner = 1.0 - saturate((abs(v.vertex.x) - 0.03) / 0.1);
                p.y += brow * (0.02 * F.x + 0.028 * F.y * (inner * 2.0 - 1.0));
                p.y -= lid * F.z * 0.05;
                p.y += corner * F.w * 0.045;
                float gasp = oxy * (0.55 + 0.45 * sin(t * brate + ph));
                float pant = hyd * 0.35 * (0.5 + 0.5 * sin(t * 9.0));
                float open = saturate(gasp + pant + isk(kind, 1) * env * step(prog, 0.55) + isk(kind, 9) * env * 1.2 + N.w * 0.0);
                p.y -= jaw * open * 0.075; p.z -= jaw * open * 0.015;

                // actions
                p.z += aArm * (0.17 * isk(kind, 1) + 0.12 * isk(kind, 2) + 0.2 * isk(kind, 9)) * env;                 // reach / push / lunge
                p.y += aArm * (0.08 * isk(kind, 1) + 0.13 * isk(kind, 6) + 0.07 * isk(kind, 13) + 0.05 * isk(kind, 9)) * env;   // flex, shrug
                p.x -= arm * (0.09 * isk(kind, 5) + 0.12 * isk(kind, 10) + 0.09 * nutr) * (env + nutr);                // hug belly, hands together, clutch belly
                p.x += arm * 0.05 * isk(kind, 13) * env;                                                                // palms out
                p.y -= headW * 0.035 * isk(kind, 13) * env;                                                             // shrug: head sinks
                p.y += headW * 0.03 * isk(kind, 7) * env;                                                               // signal: head up
                p.z += 0.2 * isk(kind, 9) * env;                                                                        // defend: lunge
                // divide (L1): the mother swells, stretches along her flank axis (x) and forms a waist in the middle
                // D posture from the real record of specialist work (P4.w = CreaturePopulation.Generous, -1 = no record):
                // generous creatures stand tall and open-handed, palms out; free riders hunch over their belly, arms wrapped round it
                float hasRec = P4.w >= 0.0 ? 1.0 : 0.0;
                float gen = saturate(P4.w) * hasRec, mean = (1.0 - saturate(P4.w)) * hasRec;
                p.x += arm * 0.07 * gen; p.y += aArm * 0.05 * gen; p.z += aArm * 0.05 * gen;      // arms open, held out
                p.y += headW * 0.025 * gen;                                                         // chin up
                p.x -= arm * 0.13 * mean; p.z += aArm * 0.07 * mean; p.y -= aArm * 0.04 * mean;    // arms wrapped round the belly
                p.z += v.vertex.y * 0.14 * mean; p.y -= headW * 0.05 * mean; p.y *= 1.0 - 0.08 * mean;   // hunched, head down
                // V6.3: no stretching or pinching of the mother's own mesh (it tore the head): she swells smoothly, the flank facing
                // the bud (P4.yz, local x/z) rounds out under the arm line, the head and face are masked out; the daughter instance
                // grows as a rounded bud on that flank and separates (CreaturePopulation), so the waist is the gap between two bodies
                float dv = isk(kind, 11) * smoothstep(0.0, 0.35, saturate(prog)) * (1.0 - smoothstep(0.75, 1.0, saturate(prog)));
                float faceM = saturate(headW * 3.0 + eyeM + abs(brow) * 4.0 + lid * 4.0 + jaw * 4.0 + abs(corner) * 4.0 + ear * 4.0);
                float bodyM = 1.0 - faceM;
                float2 bd = P4.yz;
                float facing = dot(bd, bd) > 0.01 ? saturate(dot(normalize(n.xz + 1e-4), bd)) : 0.0;
                p += n * dv * bodyM * (0.035 + 0.11 * facing * facing * saturate(0.6 - v.vertex.y * 0.4));
                p.y += dv * 0.012 * sin(t * 2.2 + ph);
                // contraction work (Move on the own pool: heart beat, breathing, muscle): the whole body squeezes, by real work strength
                float sq = isk(kind, 6) * env * (0.35 + 0.65 * saturate(P4.x));
                p.xz *= 1.0 - 0.16 * sq; p.y *= 1.0 + 0.08 * sq;
                // droplet in front of the mouth: expelled while transporting out, oozed while repairing
                float dsize = saturate(env * 1.6) * (isk(kind, 2) + isk(kind, 10));
                float trav = isk(kind, 2) * prog * 0.4 + isk(kind, 10) * prog * 0.12;
                p += drop > 0 ? (-n * drop * (1.0 - dsize) + float3(0, -0.06, 1) * trav) : float3(0, 0, 0);

                // waste: queasy sway; integrity: flinching
                p.x += v.vertex.y * waste * 0.12 * sin(t * 1.4 + ph);
                float flinch = integ * pow(saturate(sin(t * 2.3 + ph)), 14.0);
                p.x -= flinch * 0.05 * v.vertex.y; p.y -= flinch * 0.03;
                // slump: lean forward and sag
                p.z += v.vertex.y * slump * 0.16; p.y *= 1.0 - 0.09 * slump;
                // death: collapse and spread (sinking is in the instance matrix)
                // V6 dissolve-and-reform: the body contracts into a glowing knot while it dissolves into motes
                float transit = saturate(P3.y);
                p *= 1.0 - 0.45 * transit;
                // death by cause (L4; P3.z = kernel Cause, prog = collapse 0..1)
                float dead = dk * saturate(prog);
                float cz = P3.z;
                float cAge = isk(cz, 7), cNut = isk(cz, 3), cEn = isk(cz, 1), cOx = isk(cz, 2), cHy = isk(cz, 4), cWa = isk(cz, 5);
                float cInj = isk(cz, 6) + isk(cz, 8), cRem = isk(cz, 9), cPa = isk(cz, 10);
                float nz = cv_noise(v.vertex.xyz * 9.0);
                p -= n * dead * (0.06 * cNut * (belly + 0.4) + 0.05 * cHy * (0.6 + nz));        // thin / shrivelled
                p *= 1.0 - dead * (0.22 * cHy + 0.12 * cNut + 0.3 * cRem + 0.2 * cPa);
                p += n * dead * cInj * 0.12 * nz;                                                    // ruptures
                p.x += dk * cWa * 0.05 * sin(rt * 31.0 + v.vertex.y * 7.0) * (1.0 - dead * 0.7);   // convulses
                p.z += v.vertex.y * dead * (0.3 * cEn + 0.12 * cAge);                                  // slumps forward
                p.y -= jaw * dead * cOx * 0.09;                                                        // last gasp
                float drop2 = dead * (0.72 - 0.35 * cAge);                                              // ageing sits down, the rest collapse
                p.y *= 1.0 - drop2; p.xz *= 1.0 + 0.4 * dead * (1.0 - cAge * 0.6);

                float4 wp = cv_near(mul(unity_ObjectToWorld, float4(p, 1)), 0.5, 0.8, 1.0);   // U3: nothing pressed on the first-person lens
                o.wpos = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.nrm = UnityObjectToWorldNormal(n);
                o.col = v.color;
                o.lpos = v.vertex.xyz;
                float flash = P2.z;
                float brood = P3.w * (1.0 - dk);
                o.em = glowM * G.rgb + eyeM * v.color.rgb * G.a * 1.3 + flash * (glowM * 1.6 + 0.2 + eyeM) * float3(0.75, 0.9, 1.0)
                     + transit * float3(0.55, 0.95, 0.8) * 1.4
                     + (belly + 0.15) * brood * float3(0.55, 0.22, 0.3) * (0.6 + 0.4 * sin(rt * 1.3 + ph));   // brood: warm belly glow
                o.em *= 1.0 - dk;
                // tints from need: bluish when short of oxygen, sickly green with waste
                float3 tc = oxy > waste ? float3(0.45, 0.55, 1.0) : float3(0.55, 0.85, 0.35);
                o.tint = float4(tc, saturate(oxy + waste) * 0.45);
                if (dk > 0.5)
                {
                    // remains: blue after oxygen lack, sickly green after waste, dark after pathogen destruction
                    float3 dc = cOx > 0.5 ? float3(0.4, 0.5, 1.1) : cWa > 0.5 ? float3(0.55, 0.85, 0.3) : cPa > 0.5 ? float3(0.35, 0.3, 0.3) : float3(1, 1, 1);
                    o.tint = float4(dc, (cOx + cWa + cPa) * 0.7 * saturate(prog * 2.0));
                }
                o.misc = float4(max(P2.y, transit), P1.w, P0.z, P2.w);
                o.ovl = UNITY_ACCESS_INSTANCED_PROP(Props, _Overlay);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                if (i.misc.x > 0.001) clip(cv_noise(i.lpos * 11.0) - i.misc.x * 1.05 + 0.03);
                float3 vn = normalize(i.nrm);
                float3 fn = normalize(cross(ddy(i.wpos), ddx(i.wpos)));
                if (dot(fn, vn) < 0) fn = -fn;
                float3 n = normalize(lerp(vn, fn, _Facet));
                float3 vdir = normalize(_WorldSpaceCameraPos.xyz - i.wpos);
                if (dot(n, vdir) < -0.2) n = -n;   // back faces (Cull Off)
                float skin = i.col.a;
                float3 albedo = i.col.rgb;
                albedo = lerp(albedo, i.ovl.rgb, i.ovl.a * saturate(skin + 0.3));
                // lineage pattern on the skin (overlay mode lineage): stripes, spots or rings in a darker and lighter shade
                if (i.misc.w > 0.5)
                {
                    float pk = i.misc.w;
                    float pat = pk < 1.5 ? step(0.5, frac(i.lpos.y * 9.0 + i.lpos.x * 2.0))
                              : pk < 2.5 ? step(0.62, cv_noise(i.lpos * 14.0))
                              : step(0.5, frac(length(i.lpos.xz) * 12.0));
                    albedo = lerp(albedo, albedo * (pat > 0.5 ? 0.6 : 1.2), skin * 0.8);
                }
                albedo = lerp(albedo, albedo * i.tint.rgb * 1.6, i.tint.a * skin);
                float grey = dot(albedo, float3(0.35, 0.45, 0.2));
                albedo = lerp(albedo, float3(grey, grey, grey) * 0.9 + float3(0.14, 0.13, 0.15), saturate(i.misc.z) * 0.75 * saturate(skin + 0.2));
                float3 c = cv_light(albedo, n, i.wpos, _Wet);
                c += i.em;
                float rim = pow(1.0 - saturate(abs(dot(n, vdir))), 2.0);
                c += i.misc.y * rim * float3(1.0, 0.9, 0.45) * (1.6 + 0.8 * sin(_Time.y * 6.0));
                c += i.misc.y * float3(0.08, 0.07, 0.03);
                return fixed4(cv_fog(c, i.wpos), 1);
            }
            ENDCG
        }
    }
}
