// Shared lighting for the CellView shaders: wrap diffuse, wet specular, rim light and distance fog from the _CV_* globals.
#ifndef CELLVIEW_COMMON_INCLUDED
#define CELLVIEW_COMMON_INCLUDED

float4 _CV_LightDir;
float4 _CV_LightColor;
float4 _CV_Ambient;
float4 _CV_RimColor;
float4 _CV_FogColor;
float4 _CV_Fog;   // x start, y end, z max amount
float4 _CV_Near;  // U3 first person: x on, y largest angular radius (radians)

// U3: in first person an instance near the eye shrinks about its centre so that it never subtends more than _CV_Near.y
// (a body pressed on the lens, a particle drifting past); very close ones collapse to nothing. Off (x = 0) elsewhere.
// lift: the mesh centre above its origin in object units (0 for motes, about half a body for creatures); rad: the mesh
// radius in object units
// cap: share of the largest angular radius for this kind (particles and symbols smaller than bodies)
float4 cv_near(float4 wp, float lift, float rad, float cap)
{
    if (_CV_Near.x < 0.5) return wp;
    float3 o = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
    float sx = length(unity_ObjectToWorld._m00_m10_m20), sy = length(unity_ObjectToWorld._m01_m11_m21), sz = length(unity_ObjectToWorld._m02_m12_m22);
    float s = max(sx, max(sy, sz));
    float3 c = o + float3(0, sy * lift, 0);
    float r = max(s * rad, 1e-4);
    float d = distance(c, _WorldSpaceCameraPos);
    float k = saturate(_CV_Near.y * cap * d / r);
    k = k < 0.12 ? 0.0 : k;
    wp.xyz = c + (wp.xyz - c) * k;
    return wp;
}

float cv_hash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float cv_noise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(cv_hash(i + float3(0,0,0)), cv_hash(i + float3(1,0,0)), f.x),
                     lerp(cv_hash(i + float3(0,1,0)), cv_hash(i + float3(1,1,0)), f.x), f.y),
                lerp(lerp(cv_hash(i + float3(0,0,1)), cv_hash(i + float3(1,0,1)), f.x),
                     lerp(cv_hash(i + float3(0,1,1)), cv_hash(i + float3(1,1,1)), f.x), f.y), f.z);
}

float3 cv_light(float3 albedo, float3 n, float3 wpos, float wet)
{
    float3 l = normalize(_CV_LightDir.xyz);
    float3 v = normalize(_WorldSpaceCameraPos.xyz - wpos);
    float wrap = saturate((dot(n, l) + 0.45) / 1.45);
    float3 diff = albedo * (_CV_Ambient.rgb + _CV_LightColor.rgb * wrap);
    float3 h = normalize(l + v);
    float spec = pow(saturate(dot(n, h)), 48.0) * wet;
    float rim = pow(1.0 - saturate(dot(n, v)), 3.0);
    // subsurface-like reddish back scatter
    float sss = pow(saturate(dot(v, -l) * 0.5 + 0.5), 4.0) * 0.25;
    float body = saturate(dot(albedo, float3(0.6, 0.3, 0.1)) * 5.0);   // near-black void gets no highlights
    return diff + _CV_LightColor.rgb * spec * body + _CV_RimColor.rgb * rim * 0.6 * albedo + albedo * float3(1.0, 0.25, 0.3) * sss;
}

float3 cv_fog(float3 c, float3 wpos)
{
    float d = distance(_WorldSpaceCameraPos.xyz, wpos);
    float f = saturate((d - _CV_Fog.x) / max(_CV_Fog.y - _CV_Fog.x, 1.0)) * _CV_Fog.z;
    return lerp(c, _CV_FogColor.rgb, f);
}

#endif
