/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using KofTwentyTwo.AppKit.Logging;


namespace Unda22.Core;

/// <summary>Report player transitions on the control thread without logging every audio observation.</summary>
internal sealed class PlaybackActivity(IActivityLog log)
{
   /// <summary>Last observed snapshot for transition detection.</summary>
   private PlaybackInfo? _last;



   /// <summary>Most recent volume requested by the player.</summary>
   private double _gain;



   /// <summary>Last volume already included in the log.</summary>
   private double _reported;



   /// <summary>Deadline for coalescing slider movement.</summary>
   private long _settles;



   /// <summary>Keep recovery distinct from initial activation.</summary>
   private bool _recovering;



   /// <summary>Correlate events from the same stream lifetime.</summary>
   private int _stream;



   /// <summary>Throttle routine queue observations.</summary>
   private long _nextBuffer;



   /// <summary>Identify this local performance independently of the output stream.</summary>
   internal void DescribeSession(ulong seed) =>
      log.Info($"Music · Blue Hour · Flow · 120 BPM · F♯ minor · 4/4 · 8 bars per phrase · local synthesis · seed {seed}.");



   /// <summary>Log stream transitions separately from routine queue samples.</summary>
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



   /// <summary>Interrupting playback for sleep sets Lost without a failing HRESULT.</summary>
   private void ReportLoss(PlaybackInfo info)
   {
      _recovering = true;
      if(info.DeviceError < 0)
      {
         log.Error($"Audio · Output lost (0x{info.DeviceError:X8}) at frame {info.Position}. {OutputRecovery.For(info.DeviceError).Detail}");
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



   /// <summary>Compare snapshots so polling does not flood the activity log.</summary>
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



   /// <summary>Associate changes in the written cues with the submitted phrase.</summary>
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



   /// <summary>Report the final volume after a drag or before shutdown.</summary>
   internal void FlushGain(double volume)
   {
      if(volume != _reported)
      {
         _reported = volume;
         log.Info(volume == 0 ? "Volume · Muted." : $"Volume · {volume:0}%.");
      }
   }
}
