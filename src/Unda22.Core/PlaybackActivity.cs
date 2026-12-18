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



   /// <summary>Explain known Windows audio failures without inferring which endpoint was selected.</summary>
   private static string OutputAdvice(int error) => unchecked((uint)error) switch
   {
      0x88890004 => "The output changed or became unavailable. Check the selected device.",
      0x88890008 => "The output cannot use this audio format. Check the format in Windows Sound settings.",
      0x8889000A => "Another app is using the device. Close that app or select a different output.",
      0x88890010 => "Check that the Windows Audio service is running.",
      0x80070490 => "Check that Windows has a default output.",
      _ => "Check your audio output.",
   };



   /// <summary>Interrupting playback for sleep sets Lost without a failing HRESULT.</summary>
   private void ReportLoss(PlaybackInfo info)
   {
      _recovering = true;
      if(info.DeviceError < 0)
      {
         log.Error($"Audio · Output lost (0x{info.DeviceError:X8}) at frame {info.Position}. {OutputAdvice(info.DeviceError)} Press Play to retry.");
      }
      else
      {
         log.Info($"Audio · Output interrupted at frame {info.Position}. {PlayerViewModel.OutputAdvice}");
      }
   }



   /// <summary>Loss and stream teardown are separate observations. Only a fresh attempt or a changed fault warrants another report.</summary>
   private void ObserveTransport(PlaybackInfo previous, PlaybackInfo info, bool playRequested)
   {
      if(info.State == PlaybackState.Lost)
      {
         if(playRequested || previous.State != PlaybackState.Lost || previous.DeviceError != info.DeviceError)
         {
            ReportLoss(info);
         }
         return;
      }

      // The old endpoint may still be active on a fast retry. Wait for a new stream or submitted audio.
      bool playing = info.State == PlaybackState.Playing && info.Active != 0;
      bool newStream = playing && (previous.Active == 0 || previous.MixRate != info.MixRate ||
         previous.MixChannels != info.MixChannels || previous.MixBits != info.MixBits);
      bool recovered = _recovering && (newStream || (playing && info.Position > previous.Position));
      if(_last is null || previous.State != info.State || previous.Active != info.Active || recovered)
      {
         bool starting = info.State == PlaybackState.Playing && (!playing || (_recovering && !recovered));
         string state = starting ? "Starting" : info.State.ToString();
         log.Info($"Transport · {state} at frame {info.Position}.");
      }
      if(newStream || recovered)
      {
         string action = recovered ? "recovered" : "active";
         _recovering = false;
         log.Info($"Audio · Shared WASAPI {action}. Windows mix {info.MixRate} Hz, {info.MixChannels} channels, {info.MixBits} bits.");
      }
   }



   internal void Observe(PlaybackInfo info, double volume, long now, bool playRequested = false)
   {
      PlaybackInfo previous = _last.GetValueOrDefault();
      if(_last is null)
      {
         log.Info($"Audio · Blue Hour synth ready at {info.SourceRate} Hz, stereo float. Volume {volume:0}%.");
         _reported = _gain = volume;
      }
      ObserveTransport(previous, info, playRequested);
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
      if(ListeningNotes.Changed(previous, info) || (previous.Position == 0 && info.Position > 0))
      {
         var notes = ListeningNotes.From(info);
         string location = info.Held != 0 ? $"Frame {info.Position}" : $"Phrase {1 + ListeningNotes.Bar(info) / 8}";
         log.Info($"Score · {location} · {notes.Now}. Next · {notes.Next}.");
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
