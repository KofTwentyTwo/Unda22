/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Unda22.Graphics;
using Windows.UI.ViewManagement;


namespace Unda22;

/// <summary>Keep the optional graphics dependency outside the overlay's load and fallback paths.</summary>
internal sealed class OverlayScene : IDisposable
{
   /// <summary>Publish only the latest snapshot to the overlay.</summary>
   private readonly SceneFeed _feed = new();



   /// <summary>Own the overlay presentation worker.</summary>
   private readonly PanelRenderer _renderer;



   /// <summary>Measure progress independently of UI refresh frequency.</summary>
   private readonly DispatcherQueueTimer _clock;



   /// <summary>Read the current submitted music state.</summary>
   private readonly Func<PlaybackInfo> _snapshot;



   /// <summary>Avoid work while the overlay is hidden.</summary>
   private readonly Func<bool> _visible;



   /// <summary>Honor the Windows animation preference.</summary>
   private readonly bool _reduced = !new UISettings().AnimationsEnabled;



   /// <summary>Anchor animation to the start of the overlay.</summary>
   private readonly long _start = Environment.TickCount64;



   /// <summary>Notify the owner when rendering can be shown.</summary>
   private Action? _ready;



   /// <summary>Track playback transitions during the overlay.</summary>
   private bool _playing;



   /// <summary>Connect the overlay panel to current playback and visibility.</summary>
   internal OverlayScene(SwapChainPanel panel, Func<PlaybackInfo> snapshot, Func<bool> visible, Action ready, Action failure, IActivityLog log)
   {
      _snapshot = snapshot;
      _visible = visible;
      _ready = ready;
      _renderer = new PanelRenderer(panel, _feed, _reduced, _ => false, failure, log);
      _clock = panel.DispatcherQueue.CreateTimer();
      _clock.Interval = TimeSpan.FromMilliseconds(40);
      _clock.Tick += Tick;
      _clock.Start();
   }



   /// <summary>Animate a silent sky between sets without starting the audio engine.</summary>
   private void Tick(DispatcherQueueTimer sender, object args)
   {
      if(!_visible())
      {
         _renderer.Stop();
         return;
      }
      PlaybackInfo music = _snapshot();
      bool playing = !_reduced && music.State == PlaybackState.Playing && music.Active != 0;
      if(_playing != playing)
      {
         // A silent preview and a live set have independent sample positions.
         _renderer.Stop();
         _playing = playing;
      }
      if(!playing)
      {
         ulong elapsed = _reduced ? 0 : (ulong)(Environment.TickCount64 - _start);
         music = new PlaybackInfo { Position = elapsed * 48, SourceRate = 48000, MusicalEvent = 112u << 24 };
      }
      _feed.Publish(music);
      _renderer.Start(default);
      if(_ready is { } ready && _feed.Draws > 0)
      {
         _ready = null;
         ready();
      }
   }



   /// <summary>End the overlay render loop when its owner closes.</summary>
   public void Dispose()
   {
      _clock.Stop();
      _clock.Tick -= Tick;
      _renderer.Dispose();
   }
}
