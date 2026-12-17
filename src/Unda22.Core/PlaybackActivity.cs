/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using KofTwentyTwo.AppKit.Logging;


namespace Unda22.Core;

/// <summary>Report player transitions on the control thread without logging every audio observation.</summary>
internal sealed class PlaybackActivity(IActivityLog log)
{
   private PlaybackInfo? _last;
   private double _gain;
   private double _reported;
   private long _settles;
   private bool _recovering;
   private int _stream;
   private long _nextBuffer;



   /// <summary>Identify this local performance independently of the output stream.</summary>
   internal void DescribeSession(ulong seed) =>
      log.Info($"Music · Blue Hour · Flow · 120 BPM · F♯ minor · 4/4 · 8 bars per phrase · local synthesis · seed {seed}.");



   private void ObserveStream(PlaybackInfo previous, PlaybackInfo info, long now)
   {
      bool opened = previous.Active == 0 && info.Active != 0;
      if(opened)
      {
         ++_stream;
         log.Info($"Stream {_stream} · Opened shared WASAPI output, event driven, 30 ms requested. Source {info.SourceRate} Hz, stereo 32-bit float.");
      }
      bool closed = previous.Active != 0 && info.Active == 0;
      if(closed)
      {
         log.Info($"Stream {_stream} · Output closed at frame {info.Position}. Transport {info.State}.");
      }
      if(opened || closed || (info.Active != 0 && now >= _nextBuffer) || previous.Underruns < info.Underruns)
      {
         _nextBuffer = now + 30000;
         double buffered = info.BufferedFrames * 1000.0 / info.SourceRate;
         log.Info($"Buffer · Stream {_stream} · {info.BufferedFrames} source frames ({buffered:0.##} ms) queued, 2000 ms target. " +
            $"Position {info.Position / (double)info.SourceRate:0.00} s · {info.LateRenders} late renders · {info.Underruns} underruns.");
      }
   }



   internal void Observe(PlaybackInfo info, double volume, long now)
   {
      PlaybackInfo previous = _last.GetValueOrDefault();
      if(_last is null)
      {
         log.Info($"Audio · Blue Hour synth ready at {info.SourceRate} Hz, stereo float. Volume {volume:0}%.");
         _reported = _gain = volume;
      }
      if(_last is null || previous.State != info.State || previous.Active != info.Active || previous.DeviceError != info.DeviceError)
      {
         if(info.State == PlaybackState.Lost)
         {
            _recovering = true;
            log.Error($"Audio · Output lost (0x{info.DeviceError:X8}). Check the device and press Play to resume.");
         }
         else
         {
            string state = info.State == PlaybackState.Playing && info.Active == 0 ? "Starting" : info.State.ToString();
            log.Info($"Transport · {state} at frame {info.Position}.");
         }
      }
      if(info.State == PlaybackState.Playing && info.Active != 0 && (previous.Active == 0 || previous.MixRate != info.MixRate || previous.MixBits != info.MixBits ||
         previous.MixChannels != info.MixChannels || previous.State == PlaybackState.Lost))
      {
         string action = _recovering ? "recovered" : "active";
         _recovering = false;
         log.Info($"Audio · Shared WASAPI {action}. Windows mix {info.MixRate} Hz, {info.MixChannels} channels, {info.MixBits} bits.");
      }
      if(previous.LateRenders < info.LateRenders || previous.Underruns < info.Underruns)
      {
         log.Warning($"Audio · {info.LateRenders} late renders and {info.Underruns} underruns so far at frame {info.Position}.");
      }
      ObserveStream(previous, info, now);
      ObserveScore(previous, info);
      if(volume != _gain)
      {
         _gain = volume;
         _settles = now + 300;
      }
      if(now >= _settles)
      {
         FlushGain(volume);
      }
      _last = info;
   }



   private void ObserveScore(PlaybackInfo previous, PlaybackInfo info)
   {
      if(previous.Pending != info.Pending)
      {
         log.Info(info.Pending == PhraseRequest.None ? $"Score · {previous.Pending} request cleared." : $"Score · Queued {info.Pending}.");
      }
      ulong phrase = ListeningNotes.Bar(info) / 8;
      if(info.Held != previous.Held || info.Answering != previous.Answering || info.PhraseOrigin != previous.PhraseOrigin
         || ListeningNotes.Bar(info) / 4 != ListeningNotes.Bar(previous) / 4 || (previous.Position == 0 && info.Position > 0))
      {
         var notes = ListeningNotes.From(info);
         log.Info($"Score · Phrase {1 + phrase} · {notes.Now}. Next · {notes.Next}.");
      }
   }



   internal void FlushGain(double volume)
   {
      if(volume != _reported)
      {
         _reported = volume;
         log.Info(volume == 0 ? "Volume · Muted." : $"Volume · {volume:0}%.");
      }
   }
}
