/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Logging;


namespace Unda22.Core;

public sealed partial class PlayerViewModel
{
   private Journey? _session;



   public PlayerViewModel(Journey session, uint rate, IActivityLog? log, double lastAudibleVolume)
      : this(() => NativePlayer.Recover(session, rate), session.Gain, log, lastAudibleVolume)
   {
      _session = session;
      _activity?.DescribeSession(session.Seed);
   }



   public StudioTone Requested => _session?.Requested ?? StudioTone.Original;
   public int Minutes => _session?.Minutes ?? 0;
   public bool StudioPending => _output is NativePlayer native && native.ActiveTone() != Requested;
   public bool Finished => Minutes > 0 && Snapshot.Position >= (ulong)Minutes * 60 * Snapshot.SourceRate;



   public void ApplyStudio(StudioTone tone, int minutes)
   {
      ArgumentNullException.ThrowIfNull(tone);
      if(_output is not NativePlayer native || _session is null)
      {
         throw new InvalidOperationException("Audio unavailable.");
      }
      native.Configure(tone, minutes, Snapshot.SourceRate);
      _session = _session with { Requested = tone, Minutes = minutes };
   }



   public Journey Checkpoint()
   {
      if(_output is not NativePlayer native || _session is null)
      {
         throw new InvalidOperationException("No session available.");
      }
      return Finished ? Journey.Fresh(Volume) with { Active = Requested, Requested = Requested } : native.Capture(_session, Volume);
   }



   public void NewJourney(StudioStore store)
   {
      ArgumentNullException.ThrowIfNull(store);
      if(!HasEngine)
      {
         throw new InvalidOperationException("Audio unavailable.");
      }
      Journey fresh = Journey.Fresh(Volume) with { Active = Requested, Requested = Requested };
      var replacement = NativePlayer.Recover(fresh, Snapshot.SourceRate);
      IPlayer? retired;
      try
      {
         replacement.SetVolume((float)(Volume / 100));
         store.Save(fresh);
         lock(_transport)
         {
            retired = _output;
            _output = replacement;
            _session = fresh;
            _mediaArmed = false;
         }
      }
      catch
      {
         replacement.Dispose();
         throw;
      }
      retired?.Dispose();
      _activity?.DescribeSession(fresh.Seed);
      Refresh();
   }
}
