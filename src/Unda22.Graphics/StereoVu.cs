/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;


namespace Unda22.Graphics;

/// <summary>Two rectified movements driven by submitted samples. A 0.2 peak sine reads 0 VU.</summary>
public sealed class StereoVu
{
   /// <summary>Reuse the stereo analysis window.</summary>
   private readonly float[] _samples;



   /// <summary>Convert frame counts to elapsed source time.</summary>
   private readonly uint _rate;



   /// <summary>Use the reduced-motion response when requested.</summary>
   private readonly bool _reduced;



   /// <summary>Current channel deflections.</summary>
   private Vector2 _level;



   /// <summary>Needle velocity carried into the next update.</summary>
   private Vector2 _velocity;



   /// <summary>Previous observation used to advance the response.</summary>
   private ulong? _previous;



   /// <summary>Retain 85 ms for a delayed observation without ever reading past the submitted frame.</summary>
   public StereoVu(uint rate, bool reduced)
   {
      _rate = rate == 96000 ? 96000u : 48000u;
      _samples = new float[_rate == 96000 ? 16384 : 8192];
      _reduced = reduced;
   }



   /// <summary>Most recent interleaved stereo history before the listener's gain ramp.</summary>
   public Span<float> Samples => _samples;



   /// <summary>Integrate only the new samples. On a long gap, settle to the latest available window.</summary>
   public Vector2 Analyze(ulong position)
   {
      if(_previous == position)
      {
         return _level;
      }
      ulong step = position >= _previous.GetValueOrDefault() ? position - _previous.GetValueOrDefault() : position;
      _previous = position;
      int frames = (int)Math.Min(step, (ulong)_samples.Length / 2);
      if(step > (ulong)frames)
      {
         _velocity = default;
         _level = Vector2.Min(Mean(0, frames), new Vector2(1.42f));
         return _level;
      }
      for(int i = _samples.Length / 2 - frames; i < _samples.Length / 2;)
      {
         int count = Math.Min((int)_rate / 1000, _samples.Length / 2 - i);
         Move(Mean(i, count), count / (float)_rate);
         i += count;
      }
      return _level;
   }



   /// <summary>Average the selected sample window separately for each channel.</summary>
   private Vector2 Mean(int start, int count)
   {
      Vector2 total = default;
      for(int i = start; i < start + count; ++i)
      {
         total += Vector2.Abs(new Vector2(_samples[i * 2], _samples[i * 2 + 1]));
      }
      return total * (MathF.PI / (0.4f * count));
   }



   /// <summary>Exact damped step response. Damping 0.8 and 13.1 rad/s give 99% travel in 300 ms.</summary>
   private void Move(Vector2 target, float seconds)
   {
      float omega = _reduced ? 7 : 13.1f;
      float damping = 0.8f * omega;
      float frequency = 0.6f * omega;
      float decay = MathF.Exp(-seconds * damping);
      float cosine = MathF.Cos(seconds * frequency);
      float sine = MathF.Sin(seconds * frequency) / frequency;
      target = Vector2.Min(target, new Vector2(1.42f));
      Vector2 offset = _level - target;
      _level = Vector2.Clamp(target + decay * (offset * cosine + (_velocity + damping * offset) * sine), Vector2.Zero, new Vector2(1.42f));
      _velocity = decay * (_velocity * cosine - (omega * omega * offset + damping * _velocity) * sine);
   }
}
