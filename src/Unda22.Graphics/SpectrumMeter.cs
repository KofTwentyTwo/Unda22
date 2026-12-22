/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Unda22.Core;


namespace Unda22.Graphics;

/// <summary>Analyze a Hann-windowed stereo master independently of the audio workers.</summary>
public sealed class SpectrumMeter
{
   // Both windows span 85.33 ms. Each FFT bin is 11.71875 Hz.



   /// <summary>Transform bin boundaries of the displayed bands.</summary>
   private static ReadOnlySpan<int> Edges => [2, 4, 5, 6, 8, 10, 13, 17, 22, 29, 37, 48, 63, 82, 107, 139, 181, 236, 307, 400, 521, 679, 885, 1153, 1502];



   /// <summary>Working frequency bins for the current transform.</summary>
   private readonly Complex[] _bins;



   /// <summary>Precomputed phase factors for the transform.</summary>
   private readonly Complex[] _roots;



   /// <summary>Taper the sample edges before analysis.</summary>
   private readonly double[] _window;



   /// <summary>Reuse the transform permutation across frames.</summary>
   private readonly int[] _indices;



   /// <summary>Interleaved samples obtained from submitted audio.</summary>
   private readonly float[] _stereo;



   /// <summary>Smoothed display amplitude per band.</summary>
   private readonly float[] _levels = new float[24];



   /// <summary>Peak marker height per band.</summary>
   private readonly float[] _peaks = new float[24];



   /// <summary>Time remaining before each peak starts falling.</summary>
   private readonly float[] _holds = new float[24];



   /// <summary>Convert frequency boundaries to native sample bins.</summary>
   private readonly uint _rate;



   /// <summary>Honor reduced motion during meter updates.</summary>
   private readonly bool _reduced;



   /// <summary>Retain the previous observation for smoothing.</summary>
   private ulong? _previous;



   /// <summary>Reuse the previous spectrum when playback has not advanced.</summary>
   private SpectrumLevels _last;



   /// <summary>Precompute the transform once per visual session, only for the meter.</summary>
   public SpectrumMeter(uint rate, bool reduced)
   {
      int size = rate == 96000 ? 8192 : 4096;
      _rate = rate == 96000 ? 96000u : 48000u;
      _reduced = reduced;
      _bins = new Complex[size];
      _roots = new Complex[size / 2];
      _window = new double[size];
      _indices = new int[size];
      _stereo = new float[size * 2];
      for(int i = 0; i < size; ++i)
      {
         double angle = 2 * Math.PI * i / size;
         _window[i] = 0.5 - 0.5 * Math.Cos(angle);
         _indices[i] = (_indices[i / 2] >> 1) | ((i & 1) * size / 2);
         if(i < _roots.Length)
         {
            _roots[i] = Complex.FromPolarCoordinates(1, -angle);
         }
      }
   }



   /// <summary>Interleaved pre-gain stereo samples ending at the observed position.</summary>
   public Span<float> Samples => _stereo;



   /// <summary>Expose the smoothed band value used by the shader.</summary>
   internal float Level(int band) => _levels[band];



   /// <summary>Keep the peak marker independent of the falling band.</summary>
   internal float Peak(int band) => _peaks[band];



   /// <summary>Clock attack, release and the peak marker from music time, so pause freezes the display.</summary>
   public SpectrumLevels Analyze(ulong position)
   {
      if(_previous == position)
      {
         return _last;
      }
      float delta = _previous is { } prior && position > prior ? (position - prior) / (float)_rate : 2f;
      _previous = position;
      Transform();
      Span<float> values = stackalloc float[24];
      for(int band = 0; band < values.Length; ++band)
      {
         double power = 0;
         for(int k = Edges[band]; k < Edges[band + 1]; ++k)
         {
            power += MagnitudeSquared(_bins[k]) + MagnitudeSquared(_bins[^k]);
         }
         // Hann power gain is 3/8. Full-scale equal-channel sinusoids read 0 dB.
         double mean = power / (0.375 * _bins.Length * _bins.Length);
         float db = (float)(10 * Math.Log10(Math.Max(mean, 1e-12)));
         float target = Math.Clamp((db + 74) / 68, 0, 1);
         Update(band, target, delta);
         values[band] = MathF.Round(_levels[band] * 255) + 256 * MathF.Round(_peaks[band] * 255);
      }
      _last = new SpectrumLevels(new Vector4(values), new Vector4(values[4..]), new Vector4(values[8..]),
         new Vector4(values[12..]), new Vector4(values[16..]), new Vector4(values[20..]));
      return _last;
   }



   /// <summary>Compute spectral power without taking a square root.</summary>
   private static double MagnitudeSquared(Complex value) => value.Real * value.Real + value.Imaginary * value.Imaginary;



   /// <summary>Advance attack, falloff and peak hold by elapsed time.</summary>
   private void Update(int band, float target, float elapsed)
   {
      float level = _levels[band];
      float speed = target > level ? (_reduced ? 5 : 65) : (_reduced ? 3 : 9);
      level += (target - level) * (1 - MathF.Exp(-speed * elapsed));
      _levels[band] = level;
      if(level >= _peaks[band])
      {
         _peaks[band] = level;
         _holds[band] = 0.32f;
      }
      else
      {
         float fall = Math.Max(0, elapsed - _holds[band]);
         _holds[band] = Math.Max(0, _holds[band] - elapsed);
         _peaks[band] = Math.Max(level, _peaks[band] - fall * 0.85f);
      }
   }



   /// <summary>Use one complex FFT for both channels. Summing mirrored bin powers cancels cross terms.</summary>
   private void Transform()
   {
      int size = _bins.Length;
      for(int i = 0; i < size; ++i)
      {
         _bins[_indices[i]] = new Complex(_stereo[2 * i] * _window[i], _stereo[2 * i + 1] * _window[i]);
      }
      for(int half = 1; half < size; half *= 2)
      {
         int stride = size / (2 * half);
         for(int start = 0; start < size; start += half * 2)
         {
            for(int i = 0; i < half; ++i)
            {
               Complex even = _bins[start + i];
               Complex odd = _bins[start + i + half] * _roots[i * stride];
               _bins[start + i] = even + odd;
               _bins[start + i + half] = even - odd;
            }
         }
      }
   }
}
