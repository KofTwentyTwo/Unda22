// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT
// Blue Hour, adapted from the original Unda22 study.

cbuffer Scene : register(b0)
{
   float2 screen;
   float seconds;
   float arc;
   float bass;
   float pluck;
   float lead;
   float harmonic;
   float afterglow;
   float3 reserved;
};



// Derive deterministic grain and noise seeds entirely from coordinates.
float hash(float2 p)
{
   float3 p3 = frac(float3(p.xyx) * float3(.1031, .1030, .0973));
   p3 += dot(p3, p3.yzx + 33.33);
   return frac((p3.x + p3.y) * p3.z);
}



// Interpolate neighboring cells to form smooth ridge and water contours.
float terrainNoise(float2 x)
{
   float2 i = floor(x), f = frac(x);
   f = f * f * (3. - 2. * f);
   return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1.), f.x), f.y);
}



// Rotate each octave to keep the ridges free of visible grid lines.
float haze(float2 p)
{
   float a = .54, h = 0.;
   [unroll] for(int i = 0; i < 5; i++)
   {
      h += a * terrainNoise(p);
      p = float2(1.62 * p.x + 1.24 * p.y, 1.62 * p.y - 1.24 * p.x) + 7.37;
      a *= .5;
   }
   return h;
}



// Scatter points of light within a sparse cell field.
float stars(float2 x)
{
   float2 f = frac(x) - .5, id = floor(x);
   float2 r = float2(hash(id), hash(id + 25.3)) - .5;
   return smoothstep(.82, 1., hash(id + 314.4)) * exp(-length(f - .7 * r) * 58.);
}



// The full-screen triangle needs no meshes, sampled textures or input buffers.
float4 MainVS(uint id : SV_VertexID) : SV_POSITION
{
   return float4(id == 2 ? 3.0 : -1.0, id == 1 ? 3.0 : -1.0, 0.0, 1.0);
}



// Height-normalized coordinates preserve the circular silhouette on every monitor.
float4 MainPS(float4 position : SV_POSITION) : SV_TARGET
{
   float2 fragment = float2(position.x, screen.y - position.y);
   float stage = 2.0 * arc;
   float2 uv = fragment / screen;
   float asp = screen.x / screen.y;
   float horizon = .321 + .012 * arc;
   float pitch = stage * .5;
   float sy = .266 + .08 * pitch - .041 * (1. - smoothstep(1., 1.44, asp));
   float x = (uv.x - .5) * asp - .098 * min(1.5, max(0., asp - .93));
   float y = uv.y - horizon;
   float water = max(0., -y);
   float r = (.18 + .057 * pitch) * min(1., asp * 1.6) * lerp(.9, 1., smoothstep(1., 1.5, asp));
   float3 peach = float3(1.0, .275, .076);
   float3 cool = lerp(float3(.095, .31, .88), float3(.15, .48, .98), harmonic);
   float2 p = float2(x, y - sy);
   float radius = length(p), d = radius - r;
   float angle = atan2(p.y, p.x + .000001);
   float2 direction = p / max(radius, .001);
   float3 col = float3(.012, .021, .055);
   if(y > 0.)
   {
      float veil = haze(float2(x * 2., y * 4.) + float2(8.3 + stage * .24 + seconds * .002, 4.8 + harmonic * .11));
      float orbit = .41 + pitch * 2.55 + .13 * sin(seconds * .013);
      float hand = dot(direction, float2(cos(orbit), sin(orbit)));
      float light = .022 + .94 * pow(saturate(.5 + .5 * hand), 3.6 - 1.6 * arc);
      float glint = pluck * pow(saturate(.5 + .5 * cos(angle - orbit + .49)), 26.);
      light += .19 * glint + .21 * lead * pow(saturate(.5 + .5 * cos(angle - orbit - .7)), 14.);
      float edge = haze(direction * 9.5 + radius * 7. + seconds * .009);
      float filament = haze(direction * 31. + d * 4. + stage + seconds * .018);
      float irregular = .52 + 1.25 * edge * edge + .62 * filament * filament;
      float a = abs(d);
      float sky = exp(-max(d, 0.) * 5.);
      col += cool * (.15 + .09 * veil) * sky * (1. - light);
      col += float3(.32, .19, .265) * pow(veil, 3.) * sky;
      col += float3(.58, .67, .98) * (stars(p * 48.) * .95 + stars(p * 76.) * .58 + stars(p * 18.3) * .45);
      col += peach * (.32 + light) * sky * (.25 + veil * .54);
      col += float3(1.0, .37, .129) * exp(-abs(x) * 2.9) * exp(-y * 13.) * (1. + .8 * veil);
      col += lerp(cool, peach, smoothstep(-.75, .22, hand)) * irregular * exp(-a * 31.) * (.19 + light * .53);
      float3 night = float3(.009, .012, .025) + float3(.055, .049, .072) * exp(-y * 9.) + float3(.16, .056, .018) * exp(-a * 37.) * light;
      col = lerp(night, col, smoothstep(-.0007, .0007, d));
      float3 hot = lerp(float3(.31, .52, 1.), float3(1., .45, .17), smoothstep(-.8, .03, hand));
      col += hot * (exp(-a * 150.) * (light + .062) * 1.42 + exp(-a * 490.) * (.44 + 1.43 * light)) * irregular;
      col += float3(1., .91, .68) * (.5 + light * 3.) * exp(-a * 965.) * (.42 + edge);
      col += float3(1., .79, .48) * exp(-a * 47.) * pow(max(0., hand), 56.) * .66;
      [unroll] for(int i = 0; i < 5; i++)
      {
         float k = float(i);
         float h = haze(float2(x * (3.4 + k * .65) + k * 23. + arc * k * .018, 5.0 + k));
         float ridge = (.12 + k * .046) * (.24 + smoothstep(.09, .83, abs(x + .1))) * (h * .94 + .12);
         ridge += .022 - k * .012;
         float3 rock = lerp(float3(.35, .197, .24), float3(.018, .025, .051), .24 + k * .18);
         rock *= .43 + exp(-abs(x) * 4.2) * 1.46;
         rock += float3(.22, .071, .019) * exp(-abs(x) * 5.) * exp(-k * .77);
         col = lerp(col, rock, 1. - smoothstep(ridge - .001, ridge + .001, y));
      }
   }
   else
   {
      float z = .083 / (water + .025);
      float2 v = float2(x * z, z + seconds * .0035);
      v.y += .00065 * bass * sin(120. * water - 4. * seconds) + .00045 * sin(31. * x + seconds * .49);
      float f = terrainNoise(v * float2(13., 51.) + stage * .21 + float2(.042 * seconds, 0.));
      float q = terrainNoise(v * float2(30., 102.) + f * .55);
      float g = terrainNoise(v * float2(85., 251.) + q * .39);
      float amp = .75 * f + .46 * q + .21 * g;
      float wide = .14 + .22 * water + .044 * afterglow + .015 * bass;
      float ripple = exp(-abs(x + (.19 * (q - .5) + .06 * (g - .5))) * 3. / wide);
      float strip = smoothstep(.52, 1.12, amp);
      float wavering = x + (q - .5) * (.11 + .52 * water);
      float mirror = length(float2(wavering, water - sy)) - r;
      col += lerp(cool, peach, smoothstep(-.19, .12, wavering)) * .34 * exp(-abs(mirror) * 33.) * strip * strip * exp(-water * 5.);
      col += float3(.034, .055, .12) * strip * .63;
      col += float3(.97, .265, .11) * (.17 + strip * .89) * exp(-abs(x) * 6.6) * exp(-water * 6.);
      col += lerp(peach, float3(1., .74, .45), pow(strip, 4.)) * ripple * (.11 + strip * strip * (1.64 + .55 * afterglow)) * exp(-water * 5.);
      col += float3(.13, .15, .22) * strip * exp(-water * 11.);
   }
   col *= 1. - .49 * pow(abs(uv.x - .5) * 2., 2.);
   col = 1. - exp(-col * 1.32);
   col += .026 * (hash(fragment) - .5);
   return float4(saturate(col), 1.0);
}
