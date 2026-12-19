/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Unda22.Graphics;
using Windows.Graphics;
using Windows.UI.ViewManagement;


namespace Unda22;

/// <summary>Publish the chosen scene and track visibility independently of the graphics worker.</summary>
internal sealed class PresentationSurface : IDisposable
{
   /// <summary>Own the swap chain worker for this surface.</summary>
   private readonly PanelRenderer _renderer;



   /// <summary>Send only the latest presentation data across threads.</summary>
   private readonly SceneFeed _feed = new();



   /// <summary>Respect the system animation preference.</summary>
   private readonly bool _reduced = !new UISettings().AnimationsEnabled;



   /// <summary>Check visibility against the owning window handle.</summary>
   private readonly nint _window;



   /// <summary>Use the same submitted timeline as the transport.</summary>
   private readonly PlayerViewModel _player;



   /// <summary>Allocate channel analysis only for the meter scene.</summary>
   private StereoVu? _vu;



   /// <summary>Retain the simulated needle positions between draws.</summary>
   private Vector2 _needles;



   /// <summary>Allocate frequency analysis only for the spectrum.</summary>
   private SpectrumMeter? _meter;



   /// <summary>Avoid analyzing the same submitted frame twice.</summary>
   private ulong? _meterPosition;



   /// <summary>Keep the most recent frequency bands for paused redraws.</summary>
   private SpectrumLevels _levels;



   /// <summary>Bound the frequency of window coverage checks.</summary>
   private long _nextVisibilityCheck;



   /// <summary>Connect the presentation window to the shared playback model.</summary>
   internal PresentationSurface(Window owner, SwapChainPanel panel, Action failure, PlayerViewModel player, PlayerScene choice)
   {
      _window = WinRT.Interop.WindowNative.GetWindowHandle(owner);
      _renderer = new PanelRenderer(panel, _feed, _reduced, bounds => SceneVisibility.Covered(_window, bounds),
         failure, ((App)Application.Current).Activity);
      _player = player;
      Select(choice);
   }



   /// <summary>Keep the same panel, worker and music clock across style changes.</summary>
   internal void Select(PlayerScene choice)
   {
      _meterPosition = null;
      _levels = default;
      _needles = default;
      _meter = choice == PlayerScene.Spectrum ? new SpectrumMeter(_player.Snapshot.SourceRate, _reduced) : null;
      _vu = choice == PlayerScene.StereoVu ? new StereoVu(_player.Snapshot.SourceRate, _reduced) : null;
      Publish(_player.Snapshot);
   }



   /// <summary>Expose draw counts for hidden-window verification.</summary>
   internal long Draws => _feed.Draws;



   /// <summary>Report the presentation state and dimensions together.</summary>
   internal (string State, int Width, int Height, int Rate) Presentation =>
      (PresentationState(), _renderer.Bounds.Width, _renderer.Bounds.Height, _feed.TargetRate);



   /// <summary>Describe the current presentation for diagnostics.</summary>
   private string PresentationState()
   {
      if(!_renderer.Active || SceneVisibility.Hidden(_window))
      {
         return "hidden";
      }
      return _feed.Covered ? "covered" : Draws == 0 ? "starting" : "visible";
   }



   /// <summary>Forward a submitted snapshot to the presentation feed.</summary>
   internal void Publish(PlaybackInfo info)
   {
      if(_renderer.Active && Environment.TickCount64 >= _nextVisibilityCheck)
      {
         _nextVisibilityCheck = Environment.TickCount64 + 250;
         _feed.Covered = SceneVisibility.Covered(_window, _renderer.Bounds);
      }
      if(_meterPosition != info.Position && !_feed.Covered)
      {
         if(_meter is not null && _player.ReadSamples(_meter.Samples))
         {
            _levels = _meter.Analyze(info.Position);
            _meterPosition = info.Position;
         }
         else if(_vu is not null && _player.ReadSamples(_vu.Samples))
         {
            _needles = _vu.Analyze(info.Position);
            _meterPosition = info.Position;
         }
      }
      _feed.Publish(info, _meter is null ? null : _levels, _vu is null ? null : _needles);
   }



   /// <summary>Start drawing relative to the selected display origin.</summary>
   internal void Start(PointInt32 origin) => _renderer.Start(origin);



   /// <summary>Suspend drawing while retaining the presentation owner.</summary>
   internal void Stop() => _renderer.Stop();



   /// <summary>Release the renderer with the presentation surface.</summary>
   public void Dispose() => _renderer.Dispose();
}
