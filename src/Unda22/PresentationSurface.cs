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
   private readonly PanelRenderer _renderer;
   private readonly SceneFeed _feed = new();
   private readonly bool _reduced = !new UISettings().AnimationsEnabled;
   private readonly nint _window;
   private readonly PlayerViewModel _player;
   private StereoVu? _vu;
   private Vector2 _needles;
   private SpectrumMeter? _meter;
   private ulong? _meterPosition;
   private SpectrumLevels _levels;
   private long _nextVisibilityCheck;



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



   internal long Draws => _feed.Draws;



   internal (string State, int Width, int Height, int Rate) Presentation =>
      (PresentationState(), _renderer.Bounds.Width, _renderer.Bounds.Height, _feed.TargetRate);



   private string PresentationState()
   {
      if(!_renderer.Active || SceneVisibility.Hidden(_window))
      {
         return "hidden";
      }
      return _feed.Covered ? "covered" : Draws == 0 ? "starting" : "visible";
   }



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



   internal void Start(PointInt32 origin) => _renderer.Start(origin);



   internal void Stop() => _renderer.Stop();



   public void Dispose() => _renderer.Dispose();
}
