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
using WinRT;


namespace Unda22;

/// <summary>One cancellable GPU worker for either a player panel or a full-screen window.</summary>
internal sealed class PresentationSurface : IDisposable
{
   private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;
   private readonly SwapChainPanel _panel;
   private readonly Action _failure;
   private readonly SceneFeed _feed = new();
   private readonly bool _reduced = !new UISettings().AnimationsEnabled;
   private readonly nint _window;
   private readonly PlayerViewModel _player;
   private StereoVu? _vu;
   private Vector2 _needles;
   private SpectrumMeter? _meter;
   private ulong? _meterPosition;
   private SpectrumLevels _levels;
   private CancellationTokenSource? _source;
   private long _nextVisibilityCheck;
   private RectInt32 _bounds;
   private SizeInt32 _pending;
   private long _resizeAfter;



   internal PresentationSurface(Window owner, SwapChainPanel panel, Action failure, PlayerViewModel player, PlayerScene choice)
   {
      _queue = owner.DispatcherQueue;
      _window = WinRT.Interop.WindowNative.GetWindowHandle(owner);
      _panel = panel;
      _failure = failure;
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
      (PresentationState(), _bounds.Width, _bounds.Height, _feed.TargetRate);



   private string PresentationState()
   {
      if(_source is null || SceneVisibility.Hidden(_window))
      {
         return "hidden";
      }
      return _feed.Covered ? "covered" : Draws == 0 ? "starting" : "visible";
   }



   internal void Publish(PlaybackInfo info)
   {
      if(_source is not null && Environment.TickCount64 >= _nextVisibilityCheck)
      {
         _nextVisibilityCheck = Environment.TickCount64 + 250;
         _feed.Covered = SceneVisibility.Covered(_window, _bounds);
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



   /// <summary>Fit the last frame immediately, then allocate native-resolution buffers once resizing settles.</summary>
   internal void Start(PointInt32 origin)
   {
      double w = _panel.ActualWidth;
      double h = _panel.ActualHeight;
      int width = (int)Math.Round(w * _panel.CompositionScaleX);
      int height = (int)Math.Round(h * _panel.CompositionScaleY);
      if(width < 1 || height < 1 || !_panel.IsLoaded)
      {
         Stop();
         return;
      }
      _feed.FitPanel(w, h);
      var bounds = new RectInt32(origin.X, origin.Y, width, height);
      if(_source is not null && (_bounds.Width != width || _bounds.Height != height))
      {
         if(_pending.Width != width || _pending.Height != height)
         {
            _pending = new SizeInt32(width, height);
            _resizeAfter = Environment.TickCount64 + 125;
         }
         if(Environment.TickCount64 < _resizeAfter)
         {
            return;
         }
         Stop();
      }
      _pending = default;
      _bounds = bounds;
      if(_source is null)
      {
         _feed.Covered = SceneVisibility.Covered(_window, bounds);
         _source = new CancellationTokenSource();
         _ = RenderAsync(_source, bounds);
      }
   }



   /// <summary>Run creation, draw and disposal on a worker. Keep errors local to this view.</summary>
   private async Task RenderAsync(CancellationTokenSource source, RectInt32 bounds)
   {
      CancellationToken token = source.Token;
      try
      {
         await Task.Run(() => BlueHour.Run(_feed, bounds.Width, bounds.Height, _reduced, surface => Bind(surface, token), token), token).ConfigureAwait(true);
      }
      catch(OperationCanceledException) when(token.IsCancellationRequested)
      {
         // A hide or explicit exit retired the worker.
      }
      catch(Exception error)
      {
         if(!token.IsCancellationRequested)
         {
            ((App)Application.Current).Activity.Error("Could not present the Blue Hour scene.", error);
            _failure();
         }
      }
      finally
      {
         source.Dispose();
      }
   }



   /// <summary>Hold the worker's COM reference until XAML owns its own reference or cancels.</summary>
   private void Bind(nint surface, CancellationToken token)
   {
      var attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      if(!_queue.TryEnqueue(() =>
      {
         if(token.IsCancellationRequested)
         {
            attached.TrySetCanceled(token);
            return;
         }
         try
         {
            _panel.As<ISwapChainPanelNative>().SetSwapChain(surface);
            attached.SetResult();
         }
         catch(Exception error)
         {
            attached.TrySetException(error);
         }
      }))
      {
         throw new InvalidOperationException("The graphics window is no longer available.");
      }
      attached.Task.Wait(token);
   }



   /// <summary>Cancel future frames and release the presentation surface before closing.</summary>
   internal void Stop()
   {
      if(_source is not null)
      {
         _source.Cancel();
         _source = null;
         try
         {
            _panel.As<ISwapChainPanelNative>().SetSwapChain(0);
         }
         catch(Exception error) when(error is System.Runtime.InteropServices.COMException or InvalidCastException)
         {
            ((App)Application.Current).Activity.Error("The presentation surface was already unavailable during exit.", error);
         }
      }
   }



   public void Dispose() => Stop();
}
