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
      ulong length = info.SourceRate == 96000 ? 1536000u : 768000u;
      if(info.Held != previous.Held || info.Position / length != previous.Position / length || (previous.Position == 0 && info.Position > 0))
      {
         log.Info($"Score · Phrase {1 + info.Position / length}. {ListeningNotes.From(info).Now}.");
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
